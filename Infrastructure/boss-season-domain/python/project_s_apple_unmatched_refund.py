"""Fence verified production refunds received before a purchase is claimed.

An unmatched event never grants or removes game content.  Its latest signed
state is recorded alongside a receipt-absence condition; a later authenticated
claim can proceed only after a verified reversal and current Apple lookup.
"""

from decimal import Decimal
from uuid import UUID

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import ApplePurchaseRejected, LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT, LIVE_APPLE_IAP_PRODUCTS
from project_s_apple_notification_inbox import VerifiedAppleNotification


def _encode(item):
    return {key: TypeSerializer().serialize(value) for key, value in item.items()}


def _uuid(value):
    try:
        canonical = str(UUID(str(value)))
        if canonical != value:
            raise ValueError()
        return canonical
    except (TypeError, ValueError, AttributeError):
        raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID") from None


def _number(value):
    if isinstance(value, bool) or not isinstance(value, (int, Decimal)) or value != int(value) or not 0 < value < 2**63:
        raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
    return int(value)


def _validate_state(item, *, product_id, player_id=None):
    if (not isinstance(item, dict) or item.get("mode") != "UNMATCHED_APPLE_REFUND_V1"
            or item.get("productId") != product_id or item.get("state") not in {"ACTIVE", "REVOKED"}):
        raise ApplePurchaseRejected("TRANSACTION_REQUIRES_RECONCILIATION")
    _number(item.get("lastSignedAtMillis"))
    _uuid(item.get("lastNotificationId"))
    token = item.get("playerToken")
    if token is not None:
        _uuid(token)
        if player_id is not None and token != player_id:
            raise ApplePurchaseRejected("TRANSACTION_REQUIRES_RECONCILIATION")
    return item


def record_unmatched_refund(table, dynamodb, *, event, now):
    if (not isinstance(event, VerifiedAppleNotification) or event.environment != "Production"
            or event.notification_type not in {"REFUND", "REFUND_REVERSED"}
            or event.product_id not in {*LIVE_APPLE_IAP_PRODUCTS, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT}
            or not isinstance(event.transaction_id, str) or not event.transaction_id.isascii()
            or not event.transaction_id.isdigit() or not 1 <= len(event.transaction_id) <= 40):
        raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
    _uuid(event.notification_id)
    _number(event.signed_at)
    _number(now)
    if event.player_token is not None:
        _uuid(event.player_token)
    if event.notification_type == "REFUND_REVERSED":
        if event.revocation_at is not None or event.revocation_percentage is not None or event.revocation_type is not None:
            raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
        state = "ACTIVE"
    else:
        if event.revocation_at is None:
            raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
        _number(event.revocation_at)
        full = event.revocation_type == "REFUND_FULL" and event.revocation_percentage in (None, 100_000)
        partial = (event.product_id not in {LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} and event.revocation_type == "REFUND_PRORATED"
                   and type(event.revocation_percentage) is int and 1 <= event.revocation_percentage < 100_000)
        if not (full or partial):
            raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
        state = "REVOKED"
    pk = f"apple-iap#Production#{LIVE_BUNDLE}#{event.transaction_id}"
    receipt_key, fence_key = {"pk": pk, "sk": "receipt"}, {"pk": pk, "sk": "revocation"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    if read(receipt_key):
        raise ApplePurchaseRejected("RECEIPT_NOW_EXISTS")
    previous = read(fence_key)
    if previous is not None:
        _validate_state(previous, product_id=event.product_id, player_id=event.player_token)
        old_token = previous.get("playerToken")
        if old_token is not None and event.player_token is not None and old_token != event.player_token:
            raise ApplePurchaseRejected("UNMATCHED_REFUND_INVALID")
        old_time = _number(previous["lastSignedAtMillis"])
        if event.signed_at < old_time:
            return {"outcome": "STALE"}
        if event.signed_at == old_time:
            if previous["state"] != state:
                raise ApplePurchaseRejected("UNMATCHED_REFUND_CONFLICT")
            return {"outcome": "DUPLICATE"}
    item = {**fence_key, "mode": "UNMATCHED_APPLE_REFUND_V1", "productId": event.product_id,
            "state": state, "lastSignedAtMillis": event.signed_at,
            "lastNotificationId": event.notification_id, "updatedAt": now}
    token = event.player_token or (previous or {}).get("playerToken")
    if token is not None:
        item["playerToken"] = token
    put = {"TableName": table.name, "Item": _encode(item)}
    if previous is None:
        put["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        put.update(ConditionExpression="lastSignedAtMillis = :time AND lastNotificationId = :id AND #s = :state",
                   ExpressionAttributeNames={"#s": "state"},
                   ExpressionAttributeValues=_encode({":time": previous["lastSignedAtMillis"],
                      ":id": previous["lastNotificationId"], ":state": previous["state"]}))
    try:
        dynamodb.transact_write_items(TransactItems=[
            {"ConditionCheck": {"TableName": table.name, "Key": _encode(receipt_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": put},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        raise ApplePurchaseRejected("UNMATCHED_REFUND_STATE_CONFLICT") from error
    return {"outcome": "UNMATCHED_" + state}


def initial_claim_refund_guards(table, *, transaction_pk, product_id, player_id, no_ads, now):
    """Create transaction guards including any earlier verified reversal."""
    fence_key, state_key = {"pk": transaction_pk, "sk": "revocation"}, {"pk": transaction_pk, "sk": "refund-state"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    fence, existing_state = read(fence_key), read(state_key)
    if existing_state is not None:
        raise ApplePurchaseRejected("TRANSACTION_REQUIRES_RECONCILIATION")
    if fence is None:
        return [
            {"ConditionCheck": {"TableName": table.name, "Key": _encode(fence_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
            {"ConditionCheck": {"TableName": table.name, "Key": _encode(state_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
        ]
    _validate_state(fence, product_id=product_id, player_id=player_id)
    if fence["state"] != "ACTIVE":
        raise ApplePurchaseRejected("TRANSACTION_REQUIRES_RECONCILIATION")
    state = {**state_key, "playerId": player_id, "lastSignedAtMillis": fence["lastSignedAtMillis"],
             "lastNotificationId": fence["lastNotificationId"], "updatedAt": now}
    if no_ads:
        state["entitlementState"] = "ACTIVE"
    else:
        state.update(refundPercentage=0, removedGems=0)
    return [
        {"ConditionCheck": {"TableName": table.name, "Key": _encode(fence_key),
            "ConditionExpression": "lastSignedAtMillis = :time AND lastNotificationId = :id AND #s = :state",
            "ExpressionAttributeNames": {"#s": "state"},
            "ExpressionAttributeValues": _encode({":time": fence["lastSignedAtMillis"],
                ":id": fence["lastNotificationId"], ":state": "ACTIVE"})}},
        {"Put": {"TableName": table.name, "Item": _encode(state),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
    ]
