"""Verified, idempotent production Apple gem-purchase primitives.

This is not a public endpoint. The caller must supply a DynamoDB client fenced
to the authenticated session and account lifecycle. Notification delivery,
unmatched purchase reconciliation, restoration, alerts, and an iOS production
client must be integrated and verified before this path is enabled.
"""

from uuid import UUID

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import (ApplePurchaseRejected, LIVE_BUNDLE, LIVE_APPLE_IAP_PRODUCTS,
                                 verify_current_live_transaction)
from project_s_google_live_iap import MAX_GEM_BALANCE, _wallet_values
from project_s_apple_unmatched_refund import initial_claim_refund_guards


def _encode(item):
    serializer = TypeSerializer()
    return {key: serializer.serialize(value) for key, value in item.items()}


def claim_live_consumable(table, dynamodb, *, player_id, signed_transaction, verifier, api_client, now):
    """Check Apple's current production transaction before one wallet credit."""
    try:
        player_id = str(UUID(str(player_id)))
    except (TypeError, ValueError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    if type(now) is not int or not 0 < now < 2**63:
        raise ApplePurchaseRejected("TIME_INVALID")
    grant = verify_current_live_transaction(signed_transaction, verifier, api_client, player_id=player_id,
                                            catalog=LIVE_APPLE_IAP_PRODUCTS)
    transaction_pk = f"apple-iap#Production#{LIVE_BUNDLE}#{grant.transaction_id}"
    receipt_key = {"pk": transaction_pk, "sk": "receipt"}
    revocation_key = {"pk": transaction_pk, "sk": "revocation"}
    state_key = {"pk": transaction_pk, "sk": "refund-state"}
    wallet_key = {"pk": "player#" + player_id, "sk": "gem-wallet"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    logical_product = grant.product_id.replace("projects.ios.", "projects.", 1)

    def replay(receipt):
        if (receipt.get("playerId") != player_id or receipt.get("productId") != grant.product_id
                or receipt.get("transactionId") != grant.transaction_id or receipt.get("gems") != grant.gems
                or receipt.get("mode") != "PURCHASE_LEDGER_V1"):
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        balance, version = _wallet_values(read(wallet_key))
        return {"replayed": True, "productId": logical_product, "gems": grant.gems,
                "gem": balance, "gemVersion": version}

    previous = read(receipt_key)
    if previous:
        return replay(previous)
    refund_guards = initial_claim_refund_guards(table, transaction_pk=transaction_pk,
        product_id=grant.product_id, player_id=player_id, no_ads=False, now=now)
    balance, version = _wallet_values(read(wallet_key))
    if balance > MAX_GEM_BALANCE - grant.gems or version >= 2_147_483_647:
        raise ApplePurchaseRejected("WALLET_LIMIT")
    receipt = {**receipt_key, "mode": "PURCHASE_LEDGER_V1", "playerId": player_id,
               "transactionId": grant.transaction_id, "productId": grant.product_id,
               "gems": grant.gems, "grantedAt": now}
    actions = [
        *refund_guards,
        {"Put": {"TableName": table.name, "Item": _encode(receipt),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Update": {"TableName": table.name, "Key": _encode(wallet_key),
            "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
            "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
            "ExpressionAttributeNames": {"#v": "version"},
            "ExpressionAttributeValues": _encode({":next": balance + grant.gems, ":nextVersion": version + 1,
                ":now": now, ":version": version, ":balance": balance})}},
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
    return {"replayed": False, "productId": logical_product, "gems": grant.gems,
            "gem": balance + grant.gems, "gemVersion": version + 1}
