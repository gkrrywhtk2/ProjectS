"""Prepare atomic refund/reversal of individual Apple no-ads purchases.

This schema is for future production purchases only and is not wired into the
live application. The Android entitlement and TestFlight entitlement use
separate records. Apple no-ads grants, restoration, alerting, and deployment
must be completed before this module can be used for public sales.
"""

from decimal import Decimal
from uuid import UUID

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT
from project_s_apple_notification_inbox import VerifiedAppleNotification
from project_s_google_live_iap import _lifecycle_guards


class AppleNoAdsRefundRejected(ValueError):
    """No-ads ownership cannot safely be reconciled without investigation."""


def _encode(item):
    serializer = TypeSerializer()
    return {key: serializer.serialize(value) for key, value in item.items()}


def _number(value, minimum, maximum):
    if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
            or (isinstance(value, Decimal) and not value.is_finite())
            or not minimum <= value <= maximum or value != int(value)):
        raise AppleNoAdsRefundRejected("RECORD_INVALID")
    return int(value)


def _uuid(value):
    try:
        canonical = str(UUID(str(value)))
        if canonical != value:
            raise ValueError()
        return canonical
    except (TypeError, ValueError, AttributeError):
        raise AppleNoAdsRefundRejected("RECORD_INVALID") from None


def apply_no_ads_refund(table, dynamodb, *, event, now):
    """Update just this Apple transaction, retaining other purchase sources.

    Partial refunds are left for investigation because a permanent no-ads
    entitlement is indivisible. The caller must retry conflicts and keep the
    notification pending until this function and queue acknowledgement succeed.
    """
    if not isinstance(event, VerifiedAppleNotification) or event.environment != "Production" \
            or event.product_id not in {LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} or event.notification_type not in {"REFUND", "REFUND_REVERSED"}:
        raise AppleNoAdsRefundRejected("EVENT_INVALID")
    transaction_id = event.transaction_id
    if (not isinstance(transaction_id, str) or not transaction_id.isascii()
            or not transaction_id.isdigit() or not 1 <= len(transaction_id) <= 40):
        raise AppleNoAdsRefundRejected("EVENT_INVALID")
    _uuid(event.notification_id)
    signed_at = _number(event.signed_at, 1, 2**63 - 1)
    _number(now, 1, 2**63 - 1)
    transaction_pk = f"apple-iap#Production#{LIVE_BUNDLE}#{transaction_id}"
    receipt_key = {"pk": transaction_pk, "sk": "receipt"}
    state_key = {"pk": transaction_pk, "sk": "refund-state"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    receipt, previous = read(receipt_key), read(state_key)
    if not isinstance(receipt, dict):
        raise AppleNoAdsRefundRejected("RECEIPT_MISSING")
    player_id = _uuid(receipt.get("playerId"))
    if (receipt.get("productId") != event.product_id or receipt.get("transactionId") != transaction_id
            or receipt.get("mode") != "NO_ADS_ENTITLEMENT_V1"
            or (event.player_token is not None and event.player_token != player_id)):
        raise AppleNoAdsRefundRejected("RECEIPT_MISMATCH")
    entitlement_key = {"pk": "player#" + player_id, "sk": "apple-live-no-ads"}
    entitlement = read(entitlement_key)
    if not isinstance(entitlement, dict) or entitlement.get("playerId") != player_id \
            or entitlement.get("mode") != "NO_ADS_ENTITLEMENT_V1":
        raise AppleNoAdsRefundRejected("ENTITLEMENT_INVALID")
    version = _number(entitlement.get("version"), 1, 2_147_483_647)
    active = entitlement.get("activeTransactionIds", set())
    if not isinstance(active, set) or len(active) > 100 or any(
            not isinstance(value, str) or not value.isascii() or not value.isdigit() or len(value) > 40
            for value in active):
        raise AppleNoAdsRefundRejected("ENTITLEMENT_INVALID")
    if previous is None:
        old_signed_at, old_id, old_state = 0, "", "ACTIVE"
    elif isinstance(previous, dict):
        if previous.get("playerId") != player_id:
            raise AppleNoAdsRefundRejected("RECORD_INVALID")
        old_signed_at = _number(previous.get("lastSignedAtMillis"), 1, 2**63 - 1)
        old_id = _uuid(previous.get("lastNotificationId"))
        old_state = previous.get("entitlementState")
        if old_state not in {"ACTIVE", "REVOKED"}:
            raise AppleNoAdsRefundRejected("RECORD_INVALID")
    else:
        raise AppleNoAdsRefundRejected("RECORD_INVALID")
    if (transaction_id in active) != (old_state == "ACTIVE"):
        raise AppleNoAdsRefundRejected("ENTITLEMENT_INCONSISTENT")
    if signed_at < old_signed_at:
        return {"outcome": "STALE", "owned": bool(active)}
    if event.notification_type == "REFUND_REVERSED":
        if event.revocation_at is not None or event.revocation_percentage is not None or event.revocation_type is not None:
            raise AppleNoAdsRefundRejected("REVERSAL_STATE_AMBIGUOUS")
        new_state = "ACTIVE"
    else:
        if event.revocation_at is None or event.revocation_type != "REFUND_FULL" \
                or event.revocation_percentage not in (None, 100_000):
            raise AppleNoAdsRefundRejected("REFUND_STATE_AMBIGUOUS")
        new_state = "REVOKED"
    if signed_at == old_signed_at:
        if new_state != old_state:
            raise AppleNoAdsRefundRejected("SAME_TIME_STATE_CONFLICT")
        return {"outcome": "DUPLICATE", "owned": bool(active)}
    updated_active = set(active)
    if new_state == "ACTIVE":
        updated_active.add(transaction_id)
    else:
        updated_active.discard(transaction_id)
    if len(updated_active) > 100:
        raise AppleNoAdsRefundRejected("ENTITLEMENT_LIMIT")
    state = {**state_key, "playerId": player_id, "lastSignedAtMillis": signed_at,
             "lastNotificationId": event.notification_id, "entitlementState": new_state, "updatedAt": now}
    put_state = {"TableName": table.name, "Item": _encode(state)}
    if previous is None:
        put_state["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        put_state.update(ConditionExpression="lastSignedAtMillis = :signed AND entitlementState = :state "
                                             "AND lastNotificationId = :id",
                         ExpressionAttributeValues=_encode({":signed": old_signed_at, ":state": old_state, ":id": old_id}))
    actions = [*_lifecycle_guards(table.name, player_id),
        {"ConditionCheck": {"TableName": table.name, "Key": _encode(receipt_key),
            "ConditionExpression": "attribute_exists(pk) AND playerId = :player AND productId = :product "
                                   "AND transactionId = :transaction AND #m = :mode",
            "ExpressionAttributeNames": {"#m": "mode"},
            "ExpressionAttributeValues": _encode({":player": player_id, ":product": event.product_id,
                ":transaction": transaction_id, ":mode": "NO_ADS_ENTITLEMENT_V1"})}},
        {"Put": put_state}]
    if new_state != old_state:
        if version == 2_147_483_647:
            raise AppleNoAdsRefundRejected("ENTITLEMENT_LIMIT")
        updated = dict(entitlement)
        updated.update(version=version + 1, updatedAt=now)
        if updated_active:
            updated["activeTransactionIds"] = updated_active
        else:
            updated.pop("activeTransactionIds", None)
        actions.append({"Put": {"TableName": table.name, "Item": _encode(updated),
            "ConditionExpression": "attribute_exists(pk) AND #v = :version AND playerId = :player AND #m = :mode",
            "ExpressionAttributeNames": {"#v": "version", "#m": "mode"},
            "ExpressionAttributeValues": _encode({":version": version, ":player": player_id,
                                                    ":mode": "NO_ADS_ENTITLEMENT_V1"})}})
    else:
        actions.append({"ConditionCheck": {"TableName": table.name, "Key": _encode(entitlement_key),
            "ConditionExpression": "attribute_exists(pk) AND #v = :version AND playerId = :player AND #m = :mode",
            "ExpressionAttributeNames": {"#v": "version", "#m": "mode"},
            "ExpressionAttributeValues": _encode({":version": version, ":player": player_id,
                                                    ":mode": "NO_ADS_ENTITLEMENT_V1"})}})
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        raise AppleNoAdsRefundRejected("STATE_CONFLICT") from error
    return {"outcome": "APPLIED", "owned": bool(updated_active)}
