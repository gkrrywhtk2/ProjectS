"""Verified, idempotent production Apple no-ads purchase primitives.

Not wired to a public API. Caller must provide an authenticated, account- and
withdrawal-fenced DynamoDB client. Granting, ownership union with Google,
notification delivery, refund recovery and restoring purchases across account
changes must be integrated and tested before production is enabled.
"""

from uuid import UUID

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import (ApplePurchaseRejected, LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT,
                                 LIVE_APPLE_IAP_PRODUCTS, verify_current_live_transaction)
from project_s_apple_no_ads_refund import AppleNoAdsRefundRejected, _number
from project_s_apple_unmatched_refund import initial_claim_refund_guards


def _encode(item):
    serializer = TypeSerializer()
    return {key: serializer.serialize(value) for key, value in item.items()}


def _player(value):
    try:
        return str(UUID(str(value)))
    except (TypeError, ValueError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None


def _validate_entitlement(item, player_id):
    if item is None:
        return set(), 0
    if (not isinstance(item, dict) or item.get("playerId") != player_id
            or item.get("mode") != "NO_ADS_ENTITLEMENT_V1"):
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    try:
        version = _number(item.get("version"), 1, 2_147_483_647)
    except AppleNoAdsRefundRejected:
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID") from None
    active = item.get("activeTransactionIds", set())
    if not isinstance(active, set) or len(active) > 100 or any(
            not isinstance(value, str) or not value.isascii() or not value.isdigit() or len(value) > 40
            for value in active):
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    return set(active), version


def live_apple_no_ads_status(table, *, player_id):
    """Read only Apple's production entitlement; caller combines other stores."""
    player_id = _player(player_id)
    item = table.get_item(Key={"pk": "player#" + player_id, "sk": "apple-live-no-ads"},
                          ConsistentRead=True).get("Item")
    active, _ = _validate_entitlement(item, player_id)
    return {"owned": bool(active), "productId": "projects.noads.permanent" if active else None}


def claim_live_no_ads(table, dynamodb, *, player_id, signed_transaction, verifier, api_client, now):
    """Check Apple's current production state and bind a transaction exactly once."""
    player_id = _player(player_id)
    if type(now) is not int or not 0 < now < 2**63:
        raise ApplePurchaseRejected("TIME_INVALID")
    grant = verify_current_live_transaction(signed_transaction, verifier, api_client, player_id=player_id,
                                            catalog=LIVE_APPLE_IAP_PRODUCTS, no_ads=True)
    transaction_pk = f"apple-iap#Production#{LIVE_BUNDLE}#{grant.transaction_id}"
    receipt_key = {"pk": transaction_pk, "sk": "receipt"}
    revocation_key = {"pk": transaction_pk, "sk": "revocation"}
    state_key = {"pk": transaction_pk, "sk": "refund-state"}
    entitlement_key = {"pk": "player#" + player_id, "sk": "apple-live-no-ads"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")

    def replay(receipt):
        if (receipt.get("playerId") != player_id or receipt.get("productId") != LIVE_NO_ADS_PRODUCT
                or receipt.get("transactionId") != grant.transaction_id or receipt.get("mode") != "NO_ADS_ENTITLEMENT_V1"):
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        return {**live_apple_no_ads_status(table, player_id=player_id), "replayed": True}

    previous = read(receipt_key)
    if previous:
        return replay(previous)
    refund_guards = initial_claim_refund_guards(table, transaction_pk=transaction_pk,
        product_id=LIVE_NO_ADS_PRODUCT, player_id=player_id, no_ads=True, now=now)
    entitlement = read(entitlement_key)
    active, version = _validate_entitlement(entitlement, player_id)
    if grant.transaction_id in active:
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    if len(active) >= 100 or version >= 2_147_483_647:
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_LIMIT")
    updated = dict(entitlement or entitlement_key)
    updated.update(playerId=player_id, mode="NO_ADS_ENTITLEMENT_V1", version=version + 1,
                   activeTransactionIds={*active, grant.transaction_id}, updatedAt=now)
    receipt = {**receipt_key, "mode": "NO_ADS_ENTITLEMENT_V1", "playerId": player_id,
               "transactionId": grant.transaction_id, "productId": LIVE_NO_ADS_PRODUCT, "grantedAt": now}
    entitlement_put = {"TableName": table.name, "Item": _encode(updated)}
    if entitlement is None:
        entitlement_put["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        entitlement_put.update(ConditionExpression="attribute_exists(pk) AND #v = :version "
                                                    "AND playerId = :player AND #m = :mode",
                               ExpressionAttributeNames={"#v": "version", "#m": "mode"},
                               ExpressionAttributeValues=_encode({":version": version, ":player": player_id,
                                                                   ":mode": "NO_ADS_ENTITLEMENT_V1"}))
    actions = [
        *refund_guards,
        {"Put": {"TableName": table.name, "Item": _encode(receipt),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": entitlement_put},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        previous = read(receipt_key)
        if previous:
            return replay(previous)
        if read(revocation_key) or read(state_key):
            raise ApplePurchaseRejected("TRANSACTION_REQUIRES_RECONCILIATION") from error
        raise ApplePurchaseRejected("STATE_CONFLICT") from error
    return {"owned": True, "productId": "projects.noads.permanent", "replayed": False}
