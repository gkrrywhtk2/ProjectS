"""Validate and durably queue App Store Server Notifications V2.

This module is an unconnected building block: it neither changes entitlements
nor acknowledges an HTTP request. A future endpoint must return success only
after ``enqueue_verified_notification`` succeeds, and a worker must reconcile
the verified transaction against Apple's current transaction state.
"""

from dataclasses import dataclass
import hashlib
import json
import re
from uuid import UUID

from project_s_apple_iap import LIVE_BUNDLE


_MAX_PAYLOAD_LENGTH = 131_072
_MAX_TRANSACTION_LENGTH = 32_768
_TRANSACTION_ID = re.compile(r"[0-9]{1,40}\Z")
_EVENT_NAME = re.compile(r"[A-Z][A-Z0-9_]{0,99}\Z")
_TRANSACTION_REQUIRED = frozenset({"ONE_TIME_CHARGE", "REFUND", "REFUND_REVERSED", "REVOKE"})
_APP_ID = 6842834484
_SHARDS = 16


class AppleNotificationRejected(ValueError):
    """Notification data is untrusted, inconsistent, or malformed."""


def _enum_value(value):
    return getattr(value, "value", value)


def _enum_field(item, name):
    value = getattr(item, name, None)
    # Apple can add enum values before the pinned server library knows them.
    # Preserve the raw, already verified value so a worker can fail closed.
    if value is None:
        value = getattr(item, "raw" + name[0].upper() + name[1:], None)
    return _enum_value(value)


def _uuid(value, code):
    try:
        return str(UUID(str(value)))
    except (TypeError, ValueError, AttributeError):
        raise AppleNotificationRejected(code) from None


def _millis(value, code):
    if type(value) is not int or not 0 < value < 2**63:
        raise AppleNotificationRejected(code)
    return value


@dataclass(frozen=True)
class VerifiedAppleNotification:
    """Only facts obtained from Apple's verified outer and nested signatures."""

    environment: str
    notification_id: str
    notification_type: str
    signed_at: int
    transaction_id: str | None
    product_id: str | None
    player_token: str | None
    transaction_signed_at: int | None
    revocation_at: int | None
    revocation_percentage: int | None
    revocation_type: str | None


def verify_notification(signed_payload, verifier, *, expected_environment):
    """Verify both JWS objects and bind them to the official app/environment.

    ``verifier`` must be the Apple's configured production or Sandbox verifier
    for the official app. The environment is checked again after verification;
    decoding an unverified JWS to select an environment is never sufficient.
    """
    if expected_environment not in {"Production", "Sandbox"}:
        raise AppleNotificationRejected("ENVIRONMENT_INVALID")
    if not isinstance(signed_payload, str) or not 1 <= len(signed_payload) <= _MAX_PAYLOAD_LENGTH:
        raise AppleNotificationRejected("PAYLOAD_INVALID")
    notification = verifier.verify_and_decode_notification(signed_payload)
    data = getattr(notification, "data", None)
    if (data is None or getattr(data, "bundleId", None) != LIVE_BUNDLE
            or _enum_field(data, "environment") != expected_environment
            or (expected_environment == "Production" and getattr(data, "appAppleId", None) != _APP_ID)):
        raise AppleNotificationRejected("APP_OR_ENVIRONMENT_MISMATCH")
    if getattr(notification, "version", None) != "2.0":
        raise AppleNotificationRejected("VERSION_INVALID")
    notification_id = _uuid(getattr(notification, "notificationUUID", None), "NOTIFICATION_ID_INVALID")
    notification_type = _enum_field(notification, "notificationType")
    if not isinstance(notification_type, str) or not _EVENT_NAME.fullmatch(notification_type):
        raise AppleNotificationRejected("NOTIFICATION_TYPE_INVALID")
    signed_at = _millis(getattr(notification, "signedDate", None), "SIGNED_DATE_INVALID")

    proof = getattr(data, "signedTransactionInfo", None)
    if proof is None:
        if notification_type in _TRANSACTION_REQUIRED:
            raise AppleNotificationRejected("TRANSACTION_MISSING")
        return VerifiedAppleNotification(expected_environment, notification_id, notification_type, signed_at,
                                         None, None, None, None, None, None, None)
    if not isinstance(proof, str) or not 1 <= len(proof) <= _MAX_TRANSACTION_LENGTH:
        raise AppleNotificationRejected("TRANSACTION_INVALID")
    transaction = verifier.verify_and_decode_signed_transaction(proof)
    if (getattr(transaction, "bundleId", None) != LIVE_BUNDLE
            or _enum_field(transaction, "environment") != expected_environment):
        raise AppleNotificationRejected("APP_OR_ENVIRONMENT_MISMATCH")
    transaction_id = getattr(transaction, "transactionId", None)
    product_id = getattr(transaction, "productId", None)
    if not isinstance(transaction_id, str) or not _TRANSACTION_ID.fullmatch(transaction_id):
        raise AppleNotificationRejected("TRANSACTION_ID_INVALID")
    if not isinstance(product_id, str) or not 1 <= len(product_id) <= 255:
        raise AppleNotificationRejected("PRODUCT_ID_INVALID")
    player_token = getattr(transaction, "appAccountToken", None)
    if player_token is not None:
        player_token = _uuid(player_token, "PLAYER_TOKEN_INVALID")
    transaction_signed_at = _millis(getattr(transaction, "signedDate", None), "TRANSACTION_DATE_INVALID")
    revocation_at = getattr(transaction, "revocationDate", None)
    if revocation_at is not None:
        revocation_at = _millis(revocation_at, "REVOCATION_DATE_INVALID")
    percentage = getattr(transaction, "revocationPercentage", None)
    if percentage is not None and (type(percentage) is not int or not 0 <= percentage <= 100_000):
        raise AppleNotificationRejected("REVOCATION_PERCENTAGE_INVALID")
    revocation_type = _enum_field(transaction, "revocationType")
    if revocation_type is not None and (not isinstance(revocation_type, str)
                                         or not _EVENT_NAME.fullmatch(revocation_type)):
        raise AppleNotificationRejected("REVOCATION_TYPE_INVALID")
    return VerifiedAppleNotification(expected_environment, notification_id, notification_type, signed_at,
                                     transaction_id, product_id, player_token, transaction_signed_at,
                                     revocation_at, percentage, revocation_type)


def _record(event):
    return {"environment": event.environment, "notificationId": event.notification_id,
            "notificationType": event.notification_type, "signedAtMillis": event.signed_at,
            "transactionId": event.transaction_id, "productId": event.product_id,
            "playerToken": event.player_token, "transactionSignedAtMillis": event.transaction_signed_at,
            "revocationAtMillis": event.revocation_at, "revocationPercentage": event.revocation_percentage,
            "revocationType": event.revocation_type}


def _fingerprint(record):
    return hashlib.sha256(json.dumps(record, sort_keys=True, separators=(",", ":"),
                                     ensure_ascii=True).encode("utf-8")).hexdigest()


def enqueue_verified_notification(table, dynamodb, *, event, now):
    """Atomically persist a validated notification and its sharded work item.

    Delivery retries are idempotent; a UUID collision with different verified
    facts fails closed. Only validated, minimal fields are stored, never raw
    JWS payloads. Pending work has no TTL and must not be silently discarded.
    The caller must not construct ``event`` from unverified client data.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError

    if not isinstance(event, VerifiedAppleNotification):
        raise AppleNotificationRejected("NOTIFICATION_NOT_VERIFIED")
    if type(now) is not int or not 0 < now < 2**63:
        raise AppleNotificationRejected("TIME_INVALID")
    # Defend against accidentally constructed records at the call boundary.
    if (event.environment not in {"Production", "Sandbox"}
            or _uuid(event.notification_id, "NOTIFICATION_ID_INVALID") != event.notification_id
            or not isinstance(event.notification_type, str) or not _EVENT_NAME.fullmatch(event.notification_type)):
        raise AppleNotificationRejected("NOTIFICATION_INVALID")
    _millis(event.signed_at, "SIGNED_DATE_INVALID")
    facts = _record(event)
    digest = _fingerprint(facts)
    event_key = {"pk": f"apple-notification#{event.environment}#{event.notification_id}", "sk": "event"}
    shard = int(event.notification_id.replace("-", "")[:2], 16) % _SHARDS
    queue_key = {"pk": f"apple-notification-queue#{event.environment}#{shard:02d}",
                 "sk": f"{event.signed_at:019d}#{event.notification_id}"}
    event_item = {**event_key, **facts, "fingerprint": digest, "status": "PENDING", "observedAt": now,
                  "queuePk": queue_key["pk"], "queueSk": queue_key["sk"]}
    queue_item = {**queue_key, "eventPk": event_key["pk"], "fingerprint": digest}
    serializer = TypeSerializer()
    encode = lambda value: {key: serializer.serialize(item) for key, item in value.items()}

    try:
        dynamodb.transact_write_items(TransactItems=[
            {"Put": {"TableName": table.name, "Item": encode(event_item),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": {"TableName": table.name, "Item": encode(queue_item),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        previous = table.get_item(Key=event_key, ConsistentRead=True).get("Item")
        if not previous:
            raise AppleNotificationRejected("INBOX_STATE_CONFLICT") from error
        if previous.get("fingerprint") != digest or previous.get("queuePk") != queue_key["pk"] \
                or previous.get("queueSk") != queue_key["sk"]:
            raise AppleNotificationRejected("NOTIFICATION_ID_CONFLICT") from error
        if previous.get("status") == "PENDING":
            queued = table.get_item(Key=queue_key, ConsistentRead=True).get("Item")
            if not queued or queued.get("eventPk") != event_key["pk"] or queued.get("fingerprint") != digest:
                # A worker may finish atomically while the reads are in flight.
                latest = table.get_item(Key=event_key, ConsistentRead=True).get("Item")
                if not latest or latest.get("fingerprint") != digest or latest.get("status") != "PROCESSED":
                    raise AppleNotificationRejected("INBOX_QUEUE_INCONSISTENT") from error
        elif previous.get("status") != "PROCESSED":
            raise AppleNotificationRejected("INBOX_STATUS_INVALID") from error
        return {"replayed": True, "notificationId": event.notification_id}
    return {"replayed": False, "notificationId": event.notification_id}
