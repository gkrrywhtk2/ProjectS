from account_guard import withdrawal_guard
from project_s_localization import POLICY, LEGACY_CODES
import time
import uuid
import re

from authz import require_daily_login_write
from mail_catalog import MAIL_ITEMS, public_catalog
from service_control import _aws_error_code, _ddb_map, _request_hash
from validation import ApiError, decode_cursor, encode_cursor, json_compatible, validate_player_id, optional_reason


MAIL_LIFETIME_MAX = 90 * 24 * 60 * 60
LEDGER_LIFETIME = 30 * 24 * 60 * 60
MAIL_ID_PATTERN = re.compile(r"^[0-9]{10}-[0-9a-f]{32}$")


DEFAULT_TITLE = POLICY.default_text("mail.default_title")
DEFAULT_BODY = POLICY.default_text("mail.default_body")


def _mail_request_hash(payload, normalized):
    # Pre-expansion requests were hashed after filling the three legacy locales.
    # A rollout must not turn a retry of an already-sent reward into a conflict.
    uses_new_language = any(
        isinstance(payload.get(field), dict)
        and any(code not in LEGACY_CODES for code in payload[field])
        for field in ("title", "body")
    )
    if uses_new_language:
        return _request_hash(normalized)
    legacy = dict(normalized)
    for field in ("title", "body"):
        legacy[field] = {code: text for code, text in normalized[field].items() if code in LEGACY_CODES}
    return _request_hash(legacy)


def _localized(value, field, maximum, defaults):
    languages = POLICY.mail_codes
    defaults = {code: POLICY.resolve(defaults, code) for code in languages}
    if value is None:
        return dict(defaults)
    if isinstance(value, str):
        value = {POLICY.default: value}
    if not isinstance(value, dict) or set(value) - set(languages):
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be text or a language map.")
    texts = {}
    for language, text in value.items():
        if not isinstance(text, str) or len(text.strip()) > maximum:
            raise ApiError(422, "INVALID_REQUEST", f"{field}.{language} is invalid.")
        texts[language] = text.strip()
    fallback = next((texts.get(language) for language in languages if texts.get(language)), None)
    return {language: texts.get(language) or fallback or defaults[language] for language in languages}


def validate_mail_request(payload, now):
    expected = {"requestId", "scope", "playerId", "itemId", "quantity",
                "title", "body", "expiresAt", "reason"}
    optional = {"reason", "title", "body"}
    if not isinstance(payload, dict) or set(payload) - optional != expected - optional:
        raise ApiError(422, "INVALID_REQUEST", "Unexpected mail fields.")
    try:
        request_id = str(uuid.UUID(payload["requestId"]))
    except (ValueError, TypeError, AttributeError, KeyError):
        raise ApiError(422, "INVALID_REQUEST", "requestId must be a UUID.")
    scope = payload["scope"]
    if not isinstance(scope, str) or scope not in {"ALL", "PLAYER"}:
        raise ApiError(422, "INVALID_REQUEST", "scope must be ALL or PLAYER.")
    if scope == "PLAYER":
        player_id = validate_player_id(payload["playerId"])
    elif payload["playerId"] is None:
        player_id = None
    else:
        raise ApiError(422, "INVALID_REQUEST", "ALL mail cannot have playerId.")
    item_id = payload["itemId"]
    if not isinstance(item_id, str) or item_id not in MAIL_ITEMS:
        raise ApiError(422, "MAIL_ITEM_UNSUPPORTED")
    quantity = payload["quantity"]
    maximum = (10 if MAIL_ITEMS[item_id][0] == "Rune" else
               30 if MAIL_ITEMS[item_id][0] == "Energe" else 1_000_000)
    if isinstance(quantity, bool) or not isinstance(quantity, int) or not 1 <= quantity <= maximum:
        raise ApiError(422, "INVALID_REQUEST", "quantity is outside the supported range.")
    expires_at = payload["expiresAt"]
    if isinstance(expires_at, bool) or not isinstance(expires_at, int) or not now + 60 <= expires_at <= now + MAIL_LIFETIME_MAX:
        raise ApiError(422, "INVALID_REQUEST", "expiresAt must be within 90 days.")
    reason = optional_reason(payload.get("reason"))
    return {"requestId": request_id, "scope": scope, "playerId": player_id,
            "itemId": item_id, "quantity": quantity,
            "title": _localized(payload.get("title"), "title", 100, DEFAULT_TITLE),
            "body": _localized(payload.get("body"), "body", 1000, DEFAULT_BODY),
            "expiresAt": expires_at, "reason": reason.strip()}


def validate_cancel_request(mail_id, payload):
    if not isinstance(mail_id, str) or not MAIL_ID_PATTERN.fullmatch(mail_id):
        raise ApiError(404, "MAIL_NOT_FOUND")
    if not isinstance(payload, dict) or set(payload) - {"reason"} != {"requestId"}:
        raise ApiError(422, "INVALID_REQUEST", "Unexpected cancellation fields.")
    try:
        request_id = str(uuid.UUID(payload["requestId"]))
    except (ValueError, TypeError, AttributeError, KeyError):
        raise ApiError(422, "INVALID_REQUEST", "requestId must be a UUID.")
    reason = optional_reason(payload.get("reason"))
    return {"mailId": mail_id, "requestId": request_id, "reason": reason.strip()}


class MailAdminService:
    def __init__(self, player_table, audit_table, dynamodb_client, clock=None):
        self.player_table = player_table
        self.audit_table = audit_table
        self.dynamodb = dynamodb_client
        self.clock = clock or time.time

    def catalog(self):
        return {"items": public_catalog()}

    def send(self, payload, actor):
        require_daily_login_write(actor)
        now = int(self.clock())
        value = validate_mail_request(payload, now)
        request_hash = _mail_request_hash(payload, value)
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{value['requestId']}", "sk": "RESULT"}
        replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if replay is not None:
            return self._replay(replay, request_hash)

        player_id = value["playerId"]
        if player_id is not None:
            state = self.player_table.get_item(
                Key={"pk": f"player#{player_id}", "sk": "state"},
                ConsistentRead=True).get("Item")
            if state is None:
                raise ApiError(404, "PLAYER_NOT_FOUND")

        mail_id = f"{now:010d}-{uuid.uuid4().hex}"
        mail = {
            "pk": "mail#all" if player_id is None else f"player#{player_id}",
            "sk": f"mail#{mail_id}",
            "mailId": mail_id,
            "scope": value["scope"],
            "playerId": player_id or "",
            "itemId": value["itemId"],
            "quantity": value["quantity"],
            "title": value["title"],
            "body": value["body"],
            "sentAt": now,
            "expiresAt": value["expiresAt"],
        }
        public_mail = {key: json_compatible(value) for key, value in mail.items()
                       if key not in {"pk", "sk"}}
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL", "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}", "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id, "eventType": "MAIL_SENT", "actorSub": actor["sub"],
            "actorUsername": actor["username"], "requestId": value["requestId"],
            "target": {"type": value["scope"], "id": player_id or "ALL"},
            "reason": value["reason"], "before": {}, "after": public_mail, "createdAt": now,
        }
        result = {"mail": public_mail, "replayed": False}
        ledger = {**ledger_key, "requestHash": request_hash,
                  "response": result, "createdAt": now,
                  "expiresAt": now + LEDGER_LIFETIME}
        # Keep the sent history after the deliverable expires. DynamoDB TTL
        # watches only expiresAt, so the index row uses a separate field.
        admin_index = {**mail, "pk": "mail#admin",
                       "mailExpiresAt": mail["expiresAt"]}
        del admin_index["expiresAt"]
        transaction = []
        if player_id is not None:
            transaction.append(withdrawal_guard(self.player_table, player_id))
            transaction.append({"ConditionCheck": {
                "TableName": self.player_table.name,
                "Key": _ddb_map({"pk": f"player#{player_id}", "sk": "state"}),
                "ConditionExpression": "attribute_exists(pk)",
            }})
        for row, table in ((mail, self.player_table), (admin_index, self.player_table),
                           (event, self.audit_table), (ledger, self.audit_table)):
            transaction.append({"Put": {"TableName": table.name, "Item": _ddb_map(row),
                                        "ConditionExpression": "attribute_not_exists(pk)"}})
        try:
            self.dynamodb.transact_write_items(TransactItems=transaction)
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay is not None:
                return self._replay(replay, request_hash)
            if player_id is not None and self.player_table.get_item(
                    Key={"pk": f"player#{player_id}", "sk": "state"},
                    ConsistentRead=True).get("Item") is None:
                raise ApiError(404, "PLAYER_NOT_FOUND")
            raise ApiError(503, "RETRY_LATER")
        return result

    def list_sent(self, limit, cursor=None):
        from boto3.dynamodb.conditions import Key
        arguments = {"KeyConditionExpression": Key("pk").eq("mail#admin"),
                     "ScanIndexForward": False, "ConsistentRead": True,
                     "Limit": limit}
        start = decode_cursor(cursor, required_fields={"pk", "sk"},
                              allowed_fields={"pk", "sk"})
        if start:
            arguments["ExclusiveStartKey"] = start
        page = self.player_table.query(**arguments)
        items = []
        for row in page.get("Items", []):
            result = {key: json_compatible(value) for key, value in row.items()
                      if key not in {"pk", "sk", "mailExpiresAt"}}
            result["expiresAt"] = json_compatible(row.get("mailExpiresAt", row.get("expiresAt")))
            result["claimedAt"] = None
            if row.get("scope") == "PLAYER":
                player_id = row.get("playerId")
                receipt = self.player_table.get_item(
                    Key={"pk": f"player#{player_id}",
                         "sk": f"mail-claim#{row['mailId']}"},
                    ConsistentRead=True).get("Item")
                if receipt is not None:
                    result["claimedAt"] = json_compatible(receipt.get("claimedAt"))
            items.append(result)
        return {"items": items,
                "nextCursor": encode_cursor(page.get("LastEvaluatedKey"))}

    def cancel(self, mail_id, payload, actor):
        require_daily_login_write(actor)
        value = validate_cancel_request(mail_id, payload)
        now = int(self.clock())
        request_hash = _request_hash({"action": "CancelMail", **value})
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{value['requestId']}", "sk": "RESULT"}
        replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if replay is not None:
            return self._replay(replay, request_hash)

        index_key = {"pk": "mail#admin", "sk": f"mail#{mail_id}"}
        index = self.player_table.get_item(Key=index_key, ConsistentRead=True).get("Item")
        if index is None:
            raise ApiError(404, "MAIL_NOT_FOUND")
        if index.get("sourceType") == "BOSS_SEASON":
            raise ApiError(409, "BOSS_SEASON_MAIL_CANNOT_CANCEL")
        if index.get("cancelledAt") is not None:
            raise ApiError(409, "MAIL_ALREADY_CANCELLED")
        expires_at = int(index.get("mailExpiresAt", index.get("expiresAt", 0)))
        if expires_at <= now:
            raise ApiError(409, "MAIL_EXPIRED")
        scope = index.get("scope")
        player_id = index.get("playerId") if scope == "PLAYER" else None
        if scope not in {"ALL", "PLAYER"} or (scope == "PLAYER" and not player_id):
            raise ApiError(500, "MAIL_RECORD_INVALID")
        delivery_key = {"pk": "mail#all" if scope == "ALL" else f"player#{player_id}",
                        "sk": f"mail#{mail_id}"}
        delivery = self.player_table.get_item(
            Key=delivery_key, ConsistentRead=True).get("Item")
        if delivery is None:
            raise ApiError(409, "MAIL_EXPIRED")
        if delivery.get("cancelledAt") is not None:
            raise ApiError(409, "MAIL_ALREADY_CANCELLED")
        receipt_key = None
        if player_id is not None:
            receipt_key = {"pk": f"player#{player_id}", "sk": f"mail-claim#{mail_id}"}
            if self.player_table.get_item(
                    Key=receipt_key, ConsistentRead=True).get("Item") is not None:
                raise ApiError(409, "MAIL_ALREADY_CLAIMED")

        cancellation = {"cancelledAt": now, "cancelledBy": actor["sub"],
                        "cancelReason": value["reason"]}
        next_delivery = {**delivery, **cancellation}
        next_index = {**index, **cancellation}
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL", "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}", "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id, "eventType": "MAIL_CANCELLED",
            "actorSub": actor["sub"], "actorUsername": actor["username"],
            "requestId": value["requestId"],
            "target": {"type": scope, "id": player_id or "ALL", "mailId": mail_id},
            "reason": value["reason"],
            "before": {"cancelledAt": None}, "after": cancellation,
            "createdAt": now,
        }
        result = {"mailId": mail_id, "cancelledAt": now, "replayed": False}
        ledger = {**ledger_key, "requestHash": request_hash, "response": result,
                  "createdAt": now, "expiresAt": now + LEDGER_LIFETIME}
        transaction = []
        if receipt_key is not None:
            transaction.append(withdrawal_guard(self.player_table, player_id))
            transaction.append({"ConditionCheck": {
                "TableName": self.player_table.name, "Key": _ddb_map(receipt_key),
                "ConditionExpression": "attribute_not_exists(pk)"}})
        transaction.extend([
            {"Put": {"TableName": self.player_table.name,
                     "Item": _ddb_map(next_delivery),
                     "ConditionExpression": (
                         "attribute_exists(pk) AND attribute_not_exists(cancelledAt) "
                         "AND expiresAt > :now"),
                     "ExpressionAttributeValues": _ddb_map({":now": now})}},
            {"Put": {"TableName": self.player_table.name,
                     "Item": _ddb_map(next_index),
                     "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(cancelledAt)"}},
            {"Put": {"TableName": self.audit_table.name, "Item": _ddb_map(event),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": {"TableName": self.audit_table.name, "Item": _ddb_map(ledger),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
        try:
            self.dynamodb.transact_write_items(TransactItems=transaction)
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay is not None:
                return self._replay(replay, request_hash)
            if receipt_key is not None and self.player_table.get_item(
                    Key=receipt_key, ConsistentRead=True).get("Item") is not None:
                raise ApiError(409, "MAIL_ALREADY_CLAIMED")
            current = self.player_table.get_item(
                Key=index_key, ConsistentRead=True).get("Item")
            if current is not None and current.get("cancelledAt") is not None:
                raise ApiError(409, "MAIL_ALREADY_CANCELLED")
            raise ApiError(503, "RETRY_LATER")
        return result

    @staticmethod
    def _replay(row, request_hash):
        if row.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSED")
        result = json_compatible(row.get("response"))
        if not isinstance(result, dict):
            raise ApiError(500, "MAIL_LEDGER_INVALID")
        return {**result, "replayed": True}
