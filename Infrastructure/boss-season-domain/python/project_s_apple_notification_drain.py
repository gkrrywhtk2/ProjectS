"""Fair, bounded draining of a verified Apple notification inbox shard.

This is not scheduled or deployed. The caller must alarm on nonzero failures
and run notification-history recovery; a failed work item remains queued.
"""

from decimal import Decimal

from boto3.dynamodb.conditions import Key
from botocore.exceptions import ClientError

from project_s_apple_notification_worker import process_inbox_item


class AppleNotificationDrainError(ValueError):
    """A queue checkpoint or bounded drain cannot be completed safely."""


def _checkpoint_key(environment, shard):
    return {"pk": f"apple-notification-checkpoint#{environment}#{shard:02d}", "sk": "worker"}


def drain_shard(table, dynamodb, *, environment, shard, now, limit=20, processor=process_inbox_item):
    """Visit one page, advancing a cursor even when an individual item fails.

    At the end of the partition the cursor wraps. This prevents one unmatched
    or unsupported notification from starving newer events, while preserving
    failed items for later retry and monitoring. The processor is idempotent.
    """
    if (environment not in {"Sandbox", "Production"} or type(shard) is not int or not 0 <= shard < 16
            or type(limit) is not int or not 1 <= limit <= 100 or type(now) is not int or not 0 < now < 2**63):
        raise AppleNotificationDrainError("CONFIGURATION_INVALID")
    key = _checkpoint_key(environment, shard)
    previous = table.get_item(Key=key, ConsistentRead=True).get("Item")
    cursor = ""
    version = 0
    if previous is not None:
        cursor = previous.get("cursorSk")
        value = previous.get("version")
        if (not isinstance(cursor, str) or len(cursor) > 100 or isinstance(value, bool)
                or not isinstance(value, (int, Decimal)) or value != int(value)
                or not 1 <= value < 2_147_483_647):
            raise AppleNotificationDrainError("CHECKPOINT_INVALID")
        version = int(value)
    queue_pk = f"apple-notification-queue#{environment}#{shard:02d}"
    query = {"KeyConditionExpression": Key("pk").eq(queue_pk), "ConsistentRead": True, "Limit": limit}
    if cursor:
        query["ExclusiveStartKey"] = {"pk": queue_pk, "sk": cursor}
    page = table.query(**query)
    items = page.get("Items", [])
    failed = 0
    for item in items:
        event_pk = item.get("eventPk") if isinstance(item, dict) else None
        if not isinstance(event_pk, str) or not event_pk.startswith(f"apple-notification#{environment}#"):
            failed += 1
            continue
        try:
            processor(table, dynamodb, event_key={"pk": event_pk, "sk": "event"},
                      expected_environment=environment, now=now)
        except Exception:
            # Keep the item, advance to the next, and expose only counts. Raw
            # payloads, account identifiers and exception text stay out of logs.
            failed += 1
    next_key = page.get("LastEvaluatedKey")
    next_cursor = next_key.get("sk") if isinstance(next_key, dict) else ""
    if not isinstance(next_cursor, str) or len(next_cursor) > 100:
        raise AppleNotificationDrainError("QUEUE_CURSOR_INVALID")
    checkpoint = {**key, "cursorSk": next_cursor, "version": version + 1, "updatedAt": now}
    if previous is None:
        condition = "attribute_not_exists(pk)"
        values = None
    else:
        condition = "#v = :version AND cursorSk = :cursor"
        values = {":version": version, ":cursor": cursor}
    args = {"Item": checkpoint, "ConditionExpression": condition}
    if values is not None:
        args.update(ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues=values)
    try:
        table.put_item(**args)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "ConditionalCheckFailedException":
            raise
        raise AppleNotificationDrainError("CHECKPOINT_CONFLICT") from error
    return {"visited": len(items), "failed": failed, "wrapped": not bool(next_cursor)}
