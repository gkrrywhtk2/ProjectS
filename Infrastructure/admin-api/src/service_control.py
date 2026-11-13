import hashlib
import json
import time
import uuid
from decimal import Decimal

from authz import require_service_control_write
from validation import ApiError, json_compatible, validate_service_control_request


LEDGER_TTL_SECONDS = 30 * 24 * 60 * 60


class ServiceControlService:
    def __init__(self, service_table, audit_table, dynamodb_client, clock=None):
        self.service_table = service_table
        self.audit_table = audit_table
        self.dynamodb = dynamodb_client
        self.clock = clock or time.time

    def get_current(self):
        item = self.service_table.get_item(
            Key={"pk": "SERVICE_CONTROL", "sk": "CURRENT"},
            ConsistentRead=True,
        ).get("Item")
        if not isinstance(item, dict):
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        return _control_projection(item)

    def update(self, payload, actor):
        now = int(self.clock())
        mutation = validate_service_control_request(payload, now)
        request_hash = _request_hash(mutation)
        ledger_key = {
            "pk": f"OPERATION#{actor['sub']}#{mutation['requestId']}",
            "sk": "RESULT",
        }
        replay = self.audit_table.get_item(
            Key=ledger_key,
            ConsistentRead=True,
        ).get("Item")
        if replay is not None:
            return self._replay(replay, request_hash)

        current = self.get_current()
        require_service_control_write(actor, current["mode"], mutation["control"]["mode"])
        if current["version"] != mutation["expectedVersion"]:
            raise ApiError(409, "CONTROL_VERSION_CONFLICT")

        next_control = {
            **mutation["control"],
            # Older admin clients send only their known platforms. Preserve any
            # newer policies they cannot edit; disabling one is explicit (0/0).
            "minimumClientBuilds": {
                **(current.get("minimumClientBuilds") or {}),
                **mutation["control"]["minimumClientBuilds"],
            },
            "version": current["version"] + 1,
            "updatedAt": now,
            "updatedBy": actor["sub"],
            "reason": mutation["reason"],
        }
        if len(next_control["minimumClientBuilds"]) > 16:
            raise ApiError(422, "INVALID_REQUEST", "Too many platform policies.")
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL",
            "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}",
            "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id,
            "eventType": "SERVICE_CONTROL_UPDATED",
            "actorSub": actor["sub"],
            "actorUsername": actor["username"],
            "requestId": mutation["requestId"],
            "target": {"type": "SERVICE_CONTROL", "id": "CURRENT"},
            "reason": mutation["reason"],
            "before": _audit_projection(current),
            "after": _audit_projection(next_control),
            "createdAt": now,
        }
        saved_response = {"serviceControl": next_control, "replayed": False}
        ledger = {
            **ledger_key,
            "requestHash": request_hash,
            "response": saved_response,
            "createdAt": now,
            "expiresAt": now + LEDGER_TTL_SECONDS,
        }

        try:
            self.dynamodb.transact_write_items(TransactItems=[
                {
                    "Update": {
                        "TableName": self.service_table.name,
                        "Key": _ddb_map({"pk": "SERVICE_CONTROL", "sk": "CURRENT"}),
                        "UpdateExpression": (
                            "SET #version = :nextVersion, #mode = :mode, #message = :message, "
                            "#retry = :retry, #builds = :builds, #grace = :grace, "
                            "#updatedAt = :updatedAt, #updatedBy = :updatedBy, #reason = :reason"
                        ),
                        "ConditionExpression": "attribute_exists(pk) AND #version = :expectedVersion",
                        "ExpressionAttributeNames": {
                            "#version": "version",
                            "#mode": "mode",
                            "#message": "message",
                            "#retry": "retryAfterSeconds",
                            "#builds": "minimumClientBuilds",
                            "#grace": "settlementGraceEndsAt",
                            "#updatedAt": "updatedAt",
                            "#updatedBy": "updatedBy",
                            "#reason": "reason",
                        },
                        "ExpressionAttributeValues": _ddb_map({
                            ":nextVersion": next_control["version"],
                            ":expectedVersion": current["version"],
                            ":mode": next_control["mode"],
                            ":message": next_control["message"],
                            ":retry": next_control["retryAfterSeconds"],
                            ":builds": next_control["minimumClientBuilds"],
                            ":grace": next_control["settlementGraceEndsAt"],
                            ":updatedAt": now,
                            ":updatedBy": actor["sub"],
                            ":reason": mutation["reason"],
                        }),
                    }
                },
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
            replay = self.audit_table.get_item(
                Key=ledger_key,
                ConsistentRead=True,
            ).get("Item")
            if replay is not None:
                return self._replay(replay, request_hash)
            latest = self.get_current()
            if latest["version"] != mutation["expectedVersion"]:
                raise ApiError(409, "CONTROL_VERSION_CONFLICT")
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")

    @staticmethod
    def _replay(ledger, request_hash):
        if ledger.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSE_MISMATCH")
        response = json_compatible(ledger.get("response"))
        if not isinstance(response, dict) or "serviceControl" not in response:
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        response["replayed"] = True
        return response


def _control_projection(item):
    required = (
        "version", "mode", "message", "retryAfterSeconds", "minimumClientBuilds",
        "settlementGraceEndsAt", "updatedAt", "updatedBy", "reason",
    )
    if any(field not in item for field in required[:7]):
        raise ApiError(500, "ADMIN_INTERNAL_ERROR")
    return {
        field: json_compatible(item.get(field))
        for field in required
        if field in item
    }


def _audit_projection(control):
    return {
        field: json_compatible(control.get(field))
        for field in (
            "version", "mode", "message", "retryAfterSeconds",
            "minimumClientBuilds", "settlementGraceEndsAt",
        )
    }


def _request_hash(mutation):
    payload = json.dumps(
        json_compatible(mutation),
        sort_keys=True,
        separators=(",", ":"),
        ensure_ascii=False,
    ).encode("utf-8")
    return hashlib.sha256(payload).hexdigest()


def _ddb_map(values):
    return {key: _ddb_value(value) for key, value in values.items()}


def _ddb_value(value):
    if value is None:
        return {"NULL": True}
    if isinstance(value, bool):
        return {"BOOL": value}
    if isinstance(value, str):
        return {"S": value}
    if isinstance(value, (int, Decimal)):
        return {"N": str(value)}
    if isinstance(value, dict):
        return {"M": _ddb_map(value)}
    if isinstance(value, (list, tuple)):
        return {"L": [_ddb_value(item) for item in value]}
    raise TypeError(f"Unsupported DynamoDB value: {type(value).__name__}")


def _aws_error_code(error):
    response = getattr(error, "response", None)
    if not isinstance(response, dict):
        return None
    return response.get("Error", {}).get("Code")
