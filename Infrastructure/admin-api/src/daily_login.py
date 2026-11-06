from account_guard import withdrawal_guard
import time
import uuid
from datetime import datetime, timedelta, timezone

from authz import require_daily_login_write
from service_control import LEDGER_TTL_SECONDS, _aws_error_code, _ddb_map, _request_hash
from validation import ApiError, json_compatible, validate_daily_login_adjustment


def korean_day_key(now):
    return datetime.fromtimestamp(now, timezone.utc).astimezone(
        timezone(timedelta(hours=9))).date().isoformat()


def daily_login_projection(item, now=None):
    if now is None:
        now = int(time.time())
    today = korean_day_key(now)
    row = item or {}
    try:
        version = int(row.get("version", 0))
        next_day = int(row.get("nextDay", 1))
        last_claim = row.get("lastClaimDayKey", "")
    except (TypeError, ValueError):
        raise ApiError(409, "DAILY_LOGIN_STATE_CORRUPT")
    if version < 0 or next_day < 1 or next_day > 7 or not isinstance(last_claim, str):
        raise ApiError(409, "DAILY_LOGIN_STATE_CORRUPT")
    return {
        "version": version,
        "nextDay": next_day,
        "lastClaimDayKey": last_claim,
        "serverDayKey": today,
        "claimable": last_claim < today,
        "updatedAt": int(row["updatedAt"]) if row.get("updatedAt") is not None else None,
        "hasRecord": item is not None,
    }


class DailyLoginService:
    def __init__(self, player_table, audit_table, dynamodb_client, clock=None):
        self.player_table = player_table
        self.audit_table = audit_table
        self.dynamodb = dynamodb_client
        self.clock = clock or time.time

    def update(self, player_id, payload, actor):
        require_daily_login_write(actor)
        now = int(self.clock())
        mutation = validate_daily_login_adjustment(payload, korean_day_key(now))
        request_hash = _request_hash({"playerId": player_id, **mutation})
        ledger_key = {
            "pk": f"OPERATION#{actor['sub']}#{mutation['requestId']}",
            "sk": "RESULT",
        }
        replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if replay is not None:
            return self._replay(replay, request_hash)

        state_key = {"pk": f"player#{player_id}", "sk": "state"}
        daily_key = {"pk": f"player#{player_id}", "sk": "daily-login"}
        if self.player_table.get_item(Key=state_key, ConsistentRead=True).get("Item") is None:
            raise ApiError(404, "PLAYER_NOT_FOUND")
        current = self.player_table.get_item(Key=daily_key, ConsistentRead=True).get("Item")
        before = daily_login_projection(current, now)
        if before["version"] != mutation["expectedVersion"]:
            raise ApiError(409, "DAILY_LOGIN_VERSION_CONFLICT")
        if (before["nextDay"] == mutation["nextDay"]
                and before["lastClaimDayKey"] == mutation["lastClaimDayKey"]):
            raise ApiError(422, "DAILY_LOGIN_NO_CHANGES")

        next_row = {
            **(current or {}), **daily_key,
            "version": before["version"] + 1,
            "nextDay": mutation["nextDay"],
            "lastClaimDayKey": mutation["lastClaimDayKey"],
            "createdAt": int((current or {}).get("createdAt") or now),
            "updatedAt": now,
        }
        after = daily_login_projection(next_row, now)
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL",
            "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}",
            "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id,
            "eventType": "DAILY_LOGIN_ADJUSTED",
            "actorSub": actor["sub"],
            "actorUsername": actor["username"],
            "requestId": mutation["requestId"],
            "target": {"type": "DAILY_LOGIN", "id": player_id},
            "reason": mutation["reason"],
            "before": _audit_status(before),
            "after": _audit_status(after),
            "createdAt": now,
        }
        saved_response = {"dailyLogin": after, "replayed": False}
        ledger = {
            **ledger_key,
            "requestHash": request_hash,
            "response": saved_response,
            "createdAt": now,
            "expiresAt": now + LEDGER_TTL_SECONDS,
        }
        put_login = {
            "TableName": self.player_table.name,
            "Item": _ddb_map(next_row),
            "ConditionExpression": (
                "attribute_not_exists(pk)" if current is None
                else "attribute_exists(pk) AND #version = :expectedVersion"
            ),
        }
        if current is not None:
            put_login["ExpressionAttributeNames"] = {"#version": "version"}
            put_login["ExpressionAttributeValues"] = _ddb_map({
                ":expectedVersion": before["version"],
            })

        try:
            self.dynamodb.transact_write_items(TransactItems=[
                withdrawal_guard(self.player_table, player_id),
                {
                    "ConditionCheck": {
                        "TableName": self.player_table.name,
                        "Key": _ddb_map(state_key),
                        "ConditionExpression": "attribute_exists(pk)",
                    }
                },
                {"Put": put_login},
                {
                    "Put": {
                        "TableName": self.audit_table.name,
                        "Item": _ddb_map(event),
                        "ConditionExpression": "attribute_not_exists(pk)",
                    }
                },
                {
                    "Put": {
                        "TableName": self.audit_table.name,
                        "Item": _ddb_map(ledger),
                        "ConditionExpression": "attribute_not_exists(pk)",
                    }
                },
            ])
            return saved_response
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit_table.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay is not None:
                return self._replay(replay, request_hash)
            if self.player_table.get_item(Key=state_key, ConsistentRead=True).get("Item") is None:
                raise ApiError(404, "PLAYER_NOT_FOUND")
            latest = self.player_table.get_item(Key=daily_key, ConsistentRead=True).get("Item")
            if daily_login_projection(latest, now)["version"] != mutation["expectedVersion"]:
                raise ApiError(409, "DAILY_LOGIN_VERSION_CONFLICT")
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")

    @staticmethod
    def _replay(ledger, request_hash):
        if ledger.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSE_MISMATCH")
        response = json_compatible(ledger.get("response"))
        if not isinstance(response, dict) or "dailyLogin" not in response:
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        response["replayed"] = True
        return response


def _audit_status(value):
    return {field: value[field] for field in (
        "version", "nextDay", "lastClaimDayKey", "claimable", "serverDayKey",
    )}
