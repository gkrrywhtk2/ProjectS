from boto3.dynamodb.types import TypeSerializer

from .domain import decode_cursor, plain

SERIALIZER = TypeSerializer()


def serialize(value):
    return {key: SERIALIZER.serialize(item) for key, item in value.items()}


def action(kind, table, row, condition=None, values=None, names=None):
    operation = {"TableName": table.name, "Item" if kind == "Put" else "Key": serialize(row)}
    if condition:
        operation["ConditionExpression"] = condition
    if values:
        operation["ExpressionAttributeValues"] = serialize(values)
    if names:
        operation["ExpressionAttributeNames"] = names
    return {kind: operation}


def put(table, row, version=None):
    if version is None:
        return action("Put", table, row, "attribute_not_exists(pk)")
    return action("Put", table, row, "#v = :v", {":v": version}, {"#v": "version"})


def get(table, key):
    return plain(table.get_item(Key=key, ConsistentRead=True).get("Item"))


def query(table, pk, prefix="", limit=25, cursor=None, reverse=False, environment=None):
    args = {"KeyConditionExpression": "pk = :pk",
            "ExpressionAttributeValues": {":pk": pk},
            "ConsistentRead": True, "ScanIndexForward": not reverse, "Limit": limit}
    if prefix:
        args["KeyConditionExpression"] += " AND begins_with(sk, :prefix)"
        args["ExpressionAttributeValues"][":prefix"] = prefix
    start = decode_cursor(cursor, pk, prefix, environment) if isinstance(cursor, str) else cursor
    if start:
        args["ExclusiveStartKey"] = start
    return plain(table.query(**args))


def cancelled(error):
    return getattr(error, "response", {}).get("Error", {}).get("Code") == "TransactionCanceledException"
