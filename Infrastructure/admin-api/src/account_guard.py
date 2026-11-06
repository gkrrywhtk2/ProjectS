"""Disallow writes to a withdrawing account, including races with a completed re-login."""
from boto3.dynamodb.types import TypeSerializer
from validation import ApiError

_SERIALIZER = TypeSerializer()


def _encode(values):
    return {k: _SERIALIZER.serialize(v) for k, v in values.items()}


def withdrawal_guard(table, player):
    key = {"pk": "account-withdrawal#" + player, "sk": "state"}
    row = table.get_item(Key=key, ConsistentRead=True).get("Item") or {}
    if row.get("withdrawalStatus", "ACTIVE") != "ACTIVE":
        raise ApiError(409, "ACCOUNT_WITHDRAWAL_PENDING")
    check = {"TableName": table.name, "Key": _encode(key), "ConditionExpression": "attribute_not_exists(pk)"}
    if row:
        check.update(ConditionExpression="withdrawalStatus = :active AND sessionEpoch = :epoch",
                     ExpressionAttributeValues=_encode({":active": "ACTIVE", ":epoch": row["sessionEpoch"]}))
    return {"ConditionCheck": check}
