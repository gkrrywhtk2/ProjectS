"""Bounded, observable workers for the verified Apple notification inbox."""

import json
import os
import time
from decimal import Decimal
from uuid import uuid4

import boto3
from botocore.exceptions import ClientError

from project_s_apple_notification_drain import drain_shard
from project_s_apple_notification_history import AppleNotificationHistoryError, recover_window


_MAX_WINDOW_MS = 3_600_000
_SANDBOX_LOOKBACK_MS = 30 * 60_000


class AppleNotificationRunnerError(RuntimeError):
    """A scheduled run did not finish safely and must be alerted on."""


def _acquire_lease(table, *, environment, job, now):
    """Prevent overlapping 300-second workers without reserved concurrency."""
    if environment not in {"Sandbox", "Production"} or job not in {"drain", "history"}:
        raise AppleNotificationRunnerError("CONFIGURATION_INVALID")
    key = {"pk": f"apple-notification-lease#{environment}", "sk": job}
    owner = str(uuid4())
    try:
        table.update_item(Key=key, UpdateExpression="SET #owner = :owner, leaseUntil = :until",
            ConditionExpression="attribute_not_exists(pk) OR leaseUntil < :now",
            ExpressionAttributeNames={"#owner": "owner"},
            ExpressionAttributeValues={":owner": owner, ":now": now, ":until": now + 330})
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
            return None
        raise
    return key, owner


def _release_lease(table, lease):
    key, owner = lease
    try:
        table.delete_item(Key=key, ConditionExpression="#owner = :owner",
                          ExpressionAttributeNames={"#owner": "owner"}, ExpressionAttributeValues={":owner": owner})
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "ConditionalCheckFailedException":
            raise


def _environment():
    environment = os.environ.get("APPLE_NOTIFICATION_ENVIRONMENT")
    if environment not in {"Sandbox", "Production"} or os.environ.get("APPLE_NOTIFICATION_TABLE_NAME") != "project-s-live-player-state":
        raise AppleNotificationRunnerError("CONFIGURATION_INVALID")
    return environment


def drain_all(table, dynamodb, *, environment, now, remaining_ms=None):
    if environment not in {"Sandbox", "Production"} or type(now) is not int or now <= 0:
        raise AppleNotificationRunnerError("CONFIGURATION_INVALID")
    totals = {"visited": 0, "failed": 0, "shards": 0}
    for shard in range(16):
        if remaining_ms is not None and remaining_ms() < 15_000:
            raise AppleNotificationRunnerError("DRAIN_TIME_BUDGET_EXCEEDED")
        result = drain_shard(table, dynamodb, environment=environment, shard=shard, now=now)
        totals["visited"] += result["visited"]
        totals["failed"] += result["failed"]
        totals["shards"] += 1
    return totals


def drain_handler(event, context):
    environment = _environment()
    table = boto3.resource("dynamodb").Table(os.environ["APPLE_NOTIFICATION_TABLE_NAME"])
    now = int(time.time())
    lease = _acquire_lease(table, environment=environment, job="drain", now=now)
    if lease is None:
        return {"skipped": "LEASE_HELD"}
    try:
        result = drain_all(table, boto3.client("dynamodb"), environment=environment, now=now,
                           remaining_ms=getattr(context, "get_remaining_time_in_millis", None))
    finally:
        _release_lease(table, lease)
    print(json.dumps({"appleNotificationDrain": environment, **result}, separators=(",", ":")))
    if result["failed"]:
        # Failed work stays queued; the error is observable by CloudWatch.
        raise AppleNotificationRunnerError("NOTIFICATION_WORK_PENDING")
    return result


def recover_next_window(table, dynamodb, *, verifier, api_client, environment, now, initial_start_ms,
                        recover=recover_window):
    """Advance a persisted watermark only after a fully verified history page range.

    Page overflow narrows the time range; a failed range never advances the
    watermark. Previously enqueued notifications are safe to replay.
    """
    if (environment not in {"Sandbox", "Production"} or type(now) is not int or now <= 0
            or type(initial_start_ms) is not int or initial_start_ms <= 0):
        raise AppleNotificationRunnerError("CONFIGURATION_INVALID")
    key = {"pk": f"apple-notification-history#{environment}", "sk": "watermark"}
    item = table.get_item(Key=key, ConsistentRead=True).get("Item")
    start = initial_start_ms
    version = 0
    if item is not None:
        start, version = item.get("nextStartMillis"), item.get("version")
        if (isinstance(start, bool) or not isinstance(start, (int, Decimal)) or start != int(start)
                or isinstance(version, bool) or not isinstance(version, (int, Decimal)) or version != int(version)
                or not 0 < start < 2**63 or not 1 <= version < 2_147_483_647):
            raise AppleNotificationRunnerError("HISTORY_WATERMARK_INVALID")
        start, version = int(start), int(version)
    earliest = now * 1000 - (30 if environment == "Sandbox" else 180) * 86_400_000
    if start < earliest:
        raise AppleNotificationRunnerError("HISTORY_RETENTION_EXCEEDED")
    if start > now * 1000:
        raise AppleNotificationRunnerError("HISTORY_WATERMARK_IN_FUTURE")
    end = min(start + _MAX_WINDOW_MS, now * 1000 - 300_000)
    if end <= start:
        return {"advanced": False, "startMillis": start}
    # Sandbox can return additional events for a previously successful range.
    # Recheck two schedule intervals in the same request when there is room.
    # Keep the logical start for the conditional write and never skip new work.
    lookup_start = start
    if environment == "Sandbox" and initial_start_ms < start and start - _SANDBOX_LOOKBACK_MS > earliest:
        lookup_start = max(initial_start_ms, start - _SANDBOX_LOOKBACK_MS, end - _MAX_WINDOW_MS)
    overlap_reduced = False
    while True:
        try:
            result = recover(table, dynamodb, verifier=verifier, api_client=api_client,
                             environment=environment, start_ms=lookup_start, end_ms=end, now=now)
            break
        except AppleNotificationHistoryError as error:
            if str(error) != "HISTORY_PAGE_LIMIT":
                raise
            if lookup_start < start:
                # A busy older range must not permanently block forward progress.
                lookup_start = start
                overlap_reduced = True
                continue
            if end - start <= 60_000:
                raise
            end = start + max(60_000, (end - start) // 2)
    updated = {**key, "nextStartMillis": end, "version": version + 1, "updatedAt": now}
    args = {"Item": updated}
    if item is None:
        args["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        args.update(ConditionExpression="#v = :version AND nextStartMillis = :start",
                    ExpressionAttributeNames={"#v": "version"},
                    ExpressionAttributeValues={":version": version, ":start": start})
    try:
        table.put_item(**args)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
            raise AppleNotificationRunnerError("HISTORY_WATERMARK_CONFLICT") from error
        raise
    counts = {field: result[field] for field in ("pages", "seen", "inserted", "replayed")
              if type(result.get(field)) is int}
    return {"advanced": True, "startMillis": start, "endMillis": end,
            "lookupStartMillis": lookup_start, "overlapReduced": overlap_reduced, **counts}


def history_handler(event, context):
    environment = _environment()
    table = boto3.resource("dynamodb").Table(os.environ["APPLE_NOTIFICATION_TABLE_NAME"])
    now = int(time.time())
    lease = _acquire_lease(table, environment=environment, job="history", now=now)
    if lease is None:
        return {"skipped": "LEASE_HELD"}
    try:
        try:
            start = int(os.environ["APPLE_NOTIFICATION_HISTORY_START_MILLIS"])
            secret = boto3.client("secretsmanager").get_secret_value(SecretId=os.environ["APPLE_IAP_API_SECRET_ARN"])
            from project_s_apple_server_api import make_app_store_client
            from project_s_apple_iap import make_live_sandbox_verifier, make_production_verifier
            api_client = make_app_store_client(secret["SecretString"], environment=environment)
            factory = make_production_verifier if environment == "Production" else make_live_sandbox_verifier
            verifier = factory("/opt/python/project_s_apple_root_ca_g3.cer")
        except Exception:
            raise AppleNotificationRunnerError("HISTORY_CONFIGURATION_UNAVAILABLE") from None
        result = recover_next_window(table, boto3.client("dynamodb"), verifier=verifier, api_client=api_client,
                                     environment=environment, now=now, initial_start_ms=start)
    finally:
        _release_lease(table, lease)
    print(json.dumps({"appleNotificationHistory": environment, **result}, separators=(",", ":")))
    return result
