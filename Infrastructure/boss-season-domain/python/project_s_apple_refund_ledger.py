"""Atomic ledger application for a verified Apple consumable refund plan.

Unconnected to the live service: the notification endpoint, worker, durable
queue acknowledgement, purchase-before-refund fencing, and monitoring must be
completed before production billing can be enabled.
"""

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_refund_plan import AppleRefundPlanRejected, plan_consumable_refund
from project_s_google_live_iap import MAX_GEM_BALANCE, _lifecycle_guards, _wallet_values


def _encode(item):
    serializer = TypeSerializer()
    return {key: serializer.serialize(value) for key, value in item.items()}


def apply_consumable_refund(table, dynamodb, *, event, now, expected_environment):
    """Apply an already verified event once, or require the worker to retry.

    Receipt, refund state, and wallet are protected by conditional transaction
    writes. The caller must keep the durable inbox item pending until success,
    and retry state conflicts. No Apple or Google refund is initiated here.
    """
    if type(now) is not int or not 0 < now < 2**63:
        raise AppleRefundPlanRejected("TIME_INVALID")
    if expected_environment not in {"Production", "Sandbox"}:
        raise AppleRefundPlanRejected("ENVIRONMENT_INVALID")
    # Read only the transaction from an already verified notification. The
    # planner checks its environment, player token, and receipt consistency.
    transaction_id = getattr(event, "transaction_id", None)
    if not isinstance(transaction_id, str) or not transaction_id.isascii() \
            or not transaction_id.isdigit() or not 1 <= len(transaction_id) <= 40:
        raise AppleRefundPlanRejected("EVENT_INVALID")
    transaction_pk = f"apple-iap#{expected_environment}#{LIVE_BUNDLE}#{transaction_id}"
    receipt_key = {"pk": transaction_pk, "sk": "receipt"}
    state_key = {"pk": transaction_pk, "sk": "refund-state"}
    read = lambda key: table.get_item(Key=key, ConsistentRead=True).get("Item")
    receipt, previous = read(receipt_key), read(state_key)
    plan = plan_consumable_refund(event=event, receipt=receipt, previous=previous,
                                  expected_environment=expected_environment)
    if plan.outcome != "APPLY":
        return {"outcome": plan.outcome, "walletDelta": 0, "removedGems": plan.removed_gems}

    player_id = receipt["playerId"]
    receipt_check = {"TableName": table.name, "Key": _encode(receipt_key),
                     "ConditionExpression": "attribute_exists(pk) AND playerId = :player AND productId = :product "
                                            "AND transactionId = :transaction AND #m = :mode AND gems = :gems",
                     "ExpressionAttributeNames": {"#m": "mode"},
                     "ExpressionAttributeValues": _encode({":player": player_id, ":product": receipt["productId"],
                         ":transaction": transaction_id, ":mode": "PURCHASE_LEDGER_V1", ":gems": receipt["gems"]})}
    state = {**state_key, "playerId": player_id, "lastSignedAtMillis": plan.last_signed_at,
             "lastNotificationId": plan.last_notification_id, "refundPercentage": plan.refund_percentage,
             "removedGems": plan.removed_gems, "updatedAt": now}
    put_state = {"TableName": table.name, "Item": _encode(state)}
    if previous is None:
        put_state["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        put_state.update(ConditionExpression="lastSignedAtMillis = :signed AND removedGems = :removed "
                                             "AND refundPercentage = :percentage AND lastNotificationId = :id",
                         ExpressionAttributeValues=_encode({":signed": previous["lastSignedAtMillis"],
                             ":removed": previous["removedGems"], ":percentage": previous["refundPercentage"],
                             ":id": previous["lastNotificationId"]}))
    actions = [*_lifecycle_guards(table.name, player_id), {"ConditionCheck": receipt_check}, {"Put": put_state}]
    result = {"outcome": "APPLIED", "walletDelta": plan.wallet_delta, "removedGems": plan.removed_gems}
    if plan.wallet_delta:
        wallet_key = {"pk": "player#" + player_id, "sk": "gem-wallet"}
        balance, version = _wallet_values(read(wallet_key))
        new_balance = balance + plan.wallet_delta
        if not -MAX_GEM_BALANCE <= new_balance <= MAX_GEM_BALANCE or version >= 2_147_483_647:
            raise AppleRefundPlanRejected("WALLET_LIMIT")
        actions.append({"Update": {"TableName": table.name, "Key": _encode(wallet_key),
            "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
            "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
            "ExpressionAttributeNames": {"#v": "version"},
            "ExpressionAttributeValues": _encode({":next": new_balance, ":nextVersion": version + 1,
                ":now": now, ":version": version, ":balance": balance})}})
        result.update(gem=new_balance, gemVersion=version + 1)
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        raise AppleRefundPlanRejected("STATE_CONFLICT") from error
    return result
