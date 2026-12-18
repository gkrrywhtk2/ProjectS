"""Process a subset of the durable Apple notification inbox.

Not connected to production. Unsupported events remain pending and must be
alarmed on; unmatched purchases, notification history recovery, scheduling and
a real Apple Sandbox delivery test remain required.
"""

from decimal import Decimal

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT
from project_s_apple_notification_inbox import VerifiedAppleNotification, _fingerprint, _record
from project_s_apple_refund_ledger import apply_consumable_refund
from project_s_apple_no_ads_refund import apply_no_ads_refund


class AppleNotificationProcessingError(ValueError):
    """A pending item could not be safely processed or acknowledged."""


def _encode(item):
    serializer = TypeSerializer()
    return {key: serializer.serialize(value) for key, value in item.items()}


def _number(value, *, optional=False):
    if optional and value is None:
        return None
    if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
            or (isinstance(value, Decimal) and not value.is_finite()) or value != int(value)):
        raise AppleNotificationProcessingError("INBOX_RECORD_INVALID")
    return int(value)


def _event_from_record(item, *, expected_environment):
    if not isinstance(item, dict) or item.get("environment") != expected_environment:
        raise AppleNotificationProcessingError("INBOX_RECORD_INVALID")
    event = VerifiedAppleNotification(
        item.get("environment"), item.get("notificationId"), item.get("notificationType"),
        _number(item.get("signedAtMillis")), item.get("transactionId"), item.get("productId"),
        item.get("playerToken"), _number(item.get("transactionSignedAtMillis"), optional=True),
        _number(item.get("revocationAtMillis"), optional=True),
        _number(item.get("revocationPercentage"), optional=True), item.get("revocationType"))
    if (item.get("pk") != f"apple-notification#{expected_environment}#{event.notification_id}"
            or item.get("sk") != "event" or item.get("fingerprint") != _fingerprint(_record(event))):
        raise AppleNotificationProcessingError("INBOX_RECORD_INVALID")
    return event


def process_inbox_item(table, dynamodb, *, event_key, expected_environment, now):
    """Process one verified item; errors leave its work item pending for retry.

    Applying the refund and acknowledging the queue are deliberately separate:
    the refund transaction is idempotent, so a lost acknowledgement retries
    without a second wallet adjustment. The queue item is deleted only while
    changing its matching inbox entry to PROCESSED in the same transaction.
    """
    if expected_environment not in {"Production", "Sandbox"} or type(now) is not int or not 0 < now < 2**63:
        raise AppleNotificationProcessingError("CONFIGURATION_INVALID")
    if not isinstance(event_key, dict) or set(event_key) != {"pk", "sk"} or event_key.get("sk") != "event":
        raise AppleNotificationProcessingError("INBOX_KEY_INVALID")
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    item = read(event_key)
    event = _event_from_record(item, expected_environment=expected_environment)
    queue_key = {"pk": item.get("queuePk"), "sk": item.get("queueSk")}
    if not all(isinstance(value, str) and value for value in queue_key.values()):
        raise AppleNotificationProcessingError("INBOX_RECORD_INVALID")
    queued = read(queue_key)
    if item.get("status") == "PROCESSED" and queued is None:
        return {"outcome": "REPLAYED"}
    if (item.get("status") != "PENDING" or not queued or queued.get("eventPk") != event_key["pk"]
            or queued.get("fingerprint") != item.get("fingerprint")):
        raise AppleNotificationProcessingError("INBOX_QUEUE_INCONSISTENT")

    if event.notification_type == "TEST" and event.transaction_id is None:
        outcome = "TEST"
    elif event.notification_type == "ONE_TIME_CHARGE":
        # A notification can arrive before the device's purchase claim. Keep
        # it queued until the authenticated claim has durably bound the same
        # receipt; never grant money solely from a notification.
        receipt = read({"pk": f"apple-iap#{expected_environment}#{LIVE_BUNDLE}#{event.transaction_id}",
                        "sk": "receipt"})
        if not isinstance(receipt, dict):
            # A refund can be final before the app ever claims the purchase.
            # A verified, matching, later refund fence accounts for that case
            # without granting anything or leaving a permanent queue alarm.
            fence = read({"pk": f"apple-iap#{expected_environment}#{LIVE_BUNDLE}#{event.transaction_id}",
                          "sk": "revocation"})
            if expected_environment != "Production" or not isinstance(fence, dict):
                raise AppleNotificationProcessingError("PURCHASE_RECEIPT_NOT_YET_BOUND")
            from project_s_apple_unmatched_refund import _validate_state
            _validate_state(fence, product_id=event.product_id, player_id=event.player_token)
            if fence["state"] != "REVOKED" or _number(fence["lastSignedAtMillis"]) < event.signed_at:
                raise AppleNotificationProcessingError("PURCHASE_RECEIPT_NOT_YET_BOUND")
            outcome = "PURCHASE_REFUNDED_BEFORE_CLAIM"
        else:
            if (receipt.get("transactionId") != event.transaction_id
                    or receipt.get("productId") != event.product_id
                    or (event.player_token is not None and receipt.get("playerId") != event.player_token)):
                raise AppleNotificationProcessingError("PURCHASE_RECEIPT_MISMATCH")
            outcome = "PURCHASE_RECORDED"
    elif event.notification_type == "REFUND_DECLINED":
        # The entitlement has not changed. A later approved refund is a
        # separate verified event and will still be processed.
        outcome = "REFUND_DECLINED"
    elif event.notification_type == "CONSUMPTION_REQUEST":
        # We have no recorded customer consent to disclose consumption data.
        # Apple instructs developers not to send it without such consent.
        outcome = "CONSUMPTION_NOT_SENT_NO_CONSENT"
    elif event.notification_type in {"REFUND", "REFUND_REVERSED"}:
        receipt = read({"pk": f"apple-iap#{expected_environment}#{LIVE_BUNDLE}#{event.transaction_id}",
                        "sk": "receipt"})
        if expected_environment == "Production" and receipt is None:
            from project_s_apple_unmatched_refund import record_unmatched_refund
            outcome = record_unmatched_refund(table, dynamodb, event=event, now=now)["outcome"]
        elif event.product_id in {LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT}:
            if expected_environment == "Sandbox":
                from project_s_apple_sandbox_no_ads_refund import apply_sandbox_no_ads_refund
                outcome = apply_sandbox_no_ads_refund(table, dynamodb, event=event, now=now)["outcome"]
            else:
                outcome = apply_no_ads_refund(table, dynamodb, event=event, now=now)["outcome"]
        else:
            outcome = apply_consumable_refund(table, dynamodb, event=event, now=now,
                                              expected_environment=expected_environment)["outcome"]
    else:
        raise AppleNotificationProcessingError("NOTIFICATION_TYPE_NOT_IMPLEMENTED")

    digest = item["fingerprint"]
    try:
        dynamodb.transact_write_items(TransactItems=[
            {"Update": {"TableName": table.name, "Key": _encode(event_key),
                        "UpdateExpression": "SET #s = :processed, processedAt = :now, processingOutcome = :outcome",
                        "ConditionExpression": "#s = :pending AND fingerprint = :digest",
                        "ExpressionAttributeNames": {"#s": "status"},
                        "ExpressionAttributeValues": _encode({":processed": "PROCESSED", ":pending": "PENDING",
                            ":digest": digest, ":now": now, ":outcome": outcome})}},
            {"Delete": {"TableName": table.name, "Key": _encode(queue_key),
                        "ConditionExpression": "eventPk = :event AND fingerprint = :digest",
                        "ExpressionAttributeValues": _encode({":event": event_key["pk"], ":digest": digest})}},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = read(event_key)
        if (latest and latest.get("status") == "PROCESSED" and latest.get("fingerprint") == digest
                and read(queue_key) is None):
            return {"outcome": "REPLAYED"}
        raise AppleNotificationProcessingError("INBOX_STATE_CONFLICT") from error
    return {"outcome": outcome}
