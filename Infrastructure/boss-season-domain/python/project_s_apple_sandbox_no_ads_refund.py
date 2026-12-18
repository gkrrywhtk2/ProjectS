"""Reconcile TestFlight no-ads refunds without touching production ownership."""

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT
from project_s_apple_no_ads_refund import AppleNoAdsRefundRejected, _number, _uuid
from project_s_apple_notification_inbox import VerifiedAppleNotification
from project_s_google_live_iap import _lifecycle_guards


def _encode(value):
    serializer = TypeSerializer()
    return {key: serializer.serialize(item) for key, item in value.items()}


def apply_sandbox_no_ads_refund(table, dynamodb, *, event, now):
    """Refund one verified Sandbox transaction; preserve other entitlement sources.

    The legacy TestFlight entitlement tracks its latest transaction rather than
    a set of all purchases. A refund never removes a different current
    transaction. Receipts which cannot be matched remain queued for review.
    """
    if not isinstance(event, VerifiedAppleNotification) or event.environment != "Sandbox" \
            or event.product_id not in {LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} or event.notification_type not in {"REFUND", "REFUND_REVERSED"}:
        raise AppleNoAdsRefundRejected("EVENT_INVALID")
    tx = event.transaction_id
    if not isinstance(tx, str) or not tx.isascii() or not tx.isdigit() or not 1 <= len(tx) <= 40:
        raise AppleNoAdsRefundRejected("EVENT_INVALID")
    _uuid(event.notification_id)
    signed_at = _number(event.signed_at, 1, 2**63 - 1)
    _number(now, 1, 2**63 - 1)
    pk = f"apple-iap#Sandbox#{LIVE_BUNDLE}#{tx}"
    receipt_key, state_key = {"pk": pk, "sk": "receipt"}, {"pk": pk, "sk": "refund-state"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    receipt, previous = read(receipt_key), read(state_key)
    if not isinstance(receipt, dict):
        raise AppleNoAdsRefundRejected("RECEIPT_MISSING")
    player = _uuid(receipt.get("playerId"))
    if (receipt.get("productId") != event.product_id or receipt.get("transactionId") != tx
            or receipt.get("productType") != "NON_CONSUMABLE_NO_ADS"
            or (event.player_token is not None and event.player_token != player)):
        raise AppleNoAdsRefundRejected("RECEIPT_MISMATCH")
    entitlement_key = {"pk": "player#" + player, "sk": "apple-testflight-no-ads"}
    entitlement = read(entitlement_key)
    if entitlement is not None and (entitlement.get("playerId") != player
            or entitlement.get("productId") not in {LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} or entitlement.get("owned") is not True
            or not isinstance(entitlement.get("transactionId"), str)):
        raise AppleNoAdsRefundRejected("ENTITLEMENT_INVALID")
    if previous is None:
        old_signed, old_id, old_state = 0, "", "ACTIVE"
    else:
        if previous.get("playerId") != player:
            raise AppleNoAdsRefundRejected("RECORD_INVALID")
        old_signed = _number(previous.get("lastSignedAtMillis"), 1, 2**63 - 1)
        old_id = _uuid(previous.get("lastNotificationId"))
        old_state = previous.get("entitlementState")
        if old_state not in {"ACTIVE", "REVOKED"}:
            raise AppleNoAdsRefundRejected("RECORD_INVALID")
    if signed_at < old_signed:
        return {"outcome": "STALE"}
    if event.notification_type == "REFUND_REVERSED":
        if event.revocation_at is not None or event.revocation_percentage is not None or event.revocation_type is not None:
            raise AppleNoAdsRefundRejected("REVERSAL_STATE_AMBIGUOUS")
        new_state = "ACTIVE"
    else:
        if event.revocation_at is None or event.revocation_type != "REFUND_FULL" \
                or event.revocation_percentage not in (None, 100_000):
            raise AppleNoAdsRefundRejected("REFUND_STATE_AMBIGUOUS")
        new_state = "REVOKED"
    if signed_at == old_signed:
        if new_state != old_state:
            raise AppleNoAdsRefundRejected("SAME_TIME_STATE_CONFLICT")
        return {"outcome": "DUPLICATE"}

    state = {**state_key, "playerId": player, "lastSignedAtMillis": signed_at,
             "lastNotificationId": event.notification_id, "entitlementState": new_state, "updatedAt": now}
    put_state = {"TableName": table.name, "Item": _encode(state)}
    if previous is None:
        put_state["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        put_state.update(ConditionExpression="lastSignedAtMillis = :signed AND entitlementState = :state AND lastNotificationId = :id",
                         ExpressionAttributeValues=_encode({":signed": old_signed, ":state": old_state, ":id": old_id}))
    receipt_check = {"TableName": table.name, "Key": _encode(receipt_key),
                     "ConditionExpression": "playerId = :player AND transactionId = :tx AND productId = :product AND productType = :type",
                     "ExpressionAttributeValues": _encode({":player": player, ":tx": tx,
                         ":product": event.product_id, ":type": "NON_CONSUMABLE_NO_ADS"})}
    actions = [*_lifecycle_guards(table.name, player), {"ConditionCheck": receipt_check}, {"Put": put_state}]
    if new_state == "REVOKED" and entitlement is not None and entitlement["transactionId"] == tx:
        actions.append({"Delete": {"TableName": table.name, "Key": _encode(entitlement_key),
            "ConditionExpression": "playerId = :player AND transactionId = :tx AND owned = :owned",
            "ExpressionAttributeValues": _encode({":player": player, ":tx": tx, ":owned": True})}})
    elif new_state == "ACTIVE" and entitlement is None:
        actions.append({"Put": {"TableName": table.name, "Item": _encode({**entitlement_key, "playerId": player,
            "owned": True, "productId": event.product_id, "transactionId": tx, "updatedAt": now}),
            "ConditionExpression": "attribute_not_exists(pk)"}})
    else:
        check = {"TableName": table.name, "Key": _encode(entitlement_key)}
        if entitlement is None:
            check["ConditionExpression"] = "attribute_not_exists(pk)"
        else:
            check.update(ConditionExpression="playerId = :player AND transactionId = :tx AND owned = :owned",
                         ExpressionAttributeValues=_encode({":player": player,
                             ":tx": entitlement["transactionId"], ":owned": True}))
        actions.append({"ConditionCheck": check})
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        raise AppleNoAdsRefundRejected("STATE_CONFLICT") from error
    return {"outcome": "APPLIED"}
