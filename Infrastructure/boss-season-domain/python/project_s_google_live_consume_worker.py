"""Disabled-by-default retry worker for live Play consumption."""
import json
import os
import time
from uuid import uuid4

from botocore.exceptions import ClientError

from project_s_google_live_consume import process_live_consume_queue
from project_s_google_live_iap import CURRENT_PACKAGE, DEV_TEST_PACKAGE, LEGACY_PACKAGE, LIVE_PACKAGE, _player_id, live_package_scope
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS
from project_s_google_void_worker import _LeaseDynamo, LEASE_SECONDS


STATUS_KEY = {"pk": "google-iap#live#" + LIVE_PACKAGE + "#consume-worker", "sk": "status"}
# Public live checkout requires consumption recovery for every current and
# legacy package receipt. The handler still requires live environment, an
# enabled schedule, configured Google auth/KMS, and a lease-fenced queue.
LIVE_CONSUME_WORKER_READY = True
# The bounded internal-test worker may be enabled with its separate schedule,
# player scope and alerts. General live consumption remains source-gated.
LIVE_CONSUME_INTERNAL_TEST_READY = True


def run_live_consume_worker(table, dynamodb, *, kms, kms_key_id, credentials_config, now,
                            clock=None, session_factory=None, per_shard_limit=100, allowed_player_id=None,
                            allowed_player_ids=None, include_current_package=False, development_package_only=False):
    if type(now) is not int or now <= 0:
        raise ValueError("CONSUME_WORKER_TIME_INVALID")
    if type(include_current_package) is not bool or type(development_package_only) is not bool:
        raise ValueError("CONSUME_WORKER_PACKAGE_SCOPE_INVALID")
    if development_package_only:
        if (include_current_package or os.environ.get("PROJECT_S_ENVIRONMENT") != "dev"
                or os.environ.get("EXPECTED_CLIENT_ENVIRONMENT") != "dev"
                or os.environ.get("GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED") != "true"):
            raise ValueError("CONSUME_WORKER_PACKAGE_SCOPE_INVALID")
        status_key = {"pk": "google-iap#dev#" + DEV_TEST_PACKAGE + "#parity-consume-worker", "sk": "status"}
    else:
        status_key = STATUS_KEY
    started = time.monotonic()
    current_time = clock or (lambda: now + int(time.monotonic() - started))
    owner = uuid4().hex
    try:
        table.update_item(Key=status_key,
            UpdateExpression="SET lastAttemptAt = :now, #status = :running, leaseOwner = :owner, leaseUntil = :until",
            ConditionExpression="attribute_not_exists(leaseOwner) OR leaseUntil <= :now",
            ExpressionAttributeNames={"#status": "status"},
            ExpressionAttributeValues={":now": now, ":running": "running", ":owner": owner, ":until": now + LEASE_SECONDS})
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
            return {"status": "busy"}
        raise
    leased = _LeaseDynamo(dynamodb, table.name, owner, current_time, status_key)
    lease_condition = "leaseOwner = :owner AND leaseUntil > :now"
    def values(): return {":owner": owner, ":now": int(current_time())}
    try:
        packages = ((DEV_TEST_PACKAGE,) if development_package_only else
                    ((LEGACY_PACKAGE, CURRENT_PACKAGE) if include_current_package else (LIVE_PACKAGE,)))
        result = {"consumed": 0, "cancelled": 0, "failed": 0, "saturatedShards": 0}
        for package in packages:
            with live_package_scope(package):
                batch = process_live_consume_queue(table, leased, kms=kms, kms_key_id=kms_key_id,
                    credentials_config=credentials_config, now=now, session_factory=session_factory,
                    per_shard_limit=per_shard_limit, allowed_player_id=allowed_player_id, allowed_player_ids=allowed_player_ids)
            for key in result:
                result[key] += batch[key]
        failed = result["failed"] > 0 or result["saturatedShards"] > 0
        table.update_item(Key=status_key,
            UpdateExpression="SET #status = :status, lastFinishedAt = :finished, consumedCount = :consumed, "
                "cancelledCount = :cancelled, failedCount = :failed, saturatedShards = :saturated "
                "REMOVE leaseOwner, leaseUntil",
            ConditionExpression=lease_condition, ExpressionAttributeNames={"#status": "status"},
            ExpressionAttributeValues={**values(), ":status": "failed" if failed else "complete", ":finished": now,
                ":consumed": result["consumed"], ":cancelled": result["cancelled"], ":failed": result["failed"],
                ":saturated": result["saturatedShards"]})
        if failed:
            raise RuntimeError("GOOGLE_LIVE_CONSUME_BACKLOG")
        return {"status": "complete", "consumed": result["consumed"], "cancelled": result["cancelled"]}
    except Exception:
        # Never persist exception text: it may contain a purchase token or URL.
        try:
            table.update_item(Key=status_key, UpdateExpression="SET #status = :failed REMOVE leaseOwner, leaseUntil",
                ConditionExpression=lease_condition, ExpressionAttributeNames={"#status": "status"},
                ExpressionAttributeValues={**values(), ":failed": "failed"})
        except Exception:
            pass
        raise RuntimeError("GOOGLE_LIVE_CONSUME_WORKER_FAILED") from None


def lambda_handler(event, context):
    if (os.environ.get("PROJECT_S_ENVIRONMENT") != "live"
            or os.environ.get("TABLE_NAME") != "project-s-live-player-state"
            or os.environ.get("GOOGLE_CONSUME_RETRY_ENABLED") != "true"):
        return {"status": "disabled"}
    internal = os.environ.get("GOOGLE_CONSUME_INTERNAL_TEST") == "true"
    test_player = os.environ.get("GOOGLE_CONSUME_TEST_PLAYER_ID", "")
    test_players = os.environ.get("GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS", "")
    include_current = os.environ.get("GOOGLE_CONSUME_INCLUDE_CURRENT_PACKAGE", "false")
    if include_current not in {"true", "false"}:
        raise RuntimeError("GOOGLE_LIVE_CONSUME_WORKER_PACKAGE_SCOPE_INVALID")
    if internal and (not LIVE_CONSUME_INTERNAL_TEST_READY or bool(test_player) == bool(test_players)):
        raise RuntimeError("GOOGLE_LIVE_CONSUME_WORKER_NOT_READY")
    if not internal and not LIVE_CONSUME_WORKER_READY:
        raise RuntimeError("GOOGLE_LIVE_CONSUME_WORKER_NOT_READY")
    try:
        recovery_players = None
        if internal:
            values = (test_players or test_player).split(",")
            if not 1 <= len(values) <= MAX_INTERNAL_TEST_PLAYERS:
                raise ValueError()
            recovery_players = frozenset(_player_id(value) for value in values)
            if len(recovery_players) != len(values):
                raise ValueError()
    except Exception:
        raise RuntimeError("GOOGLE_LIVE_CONSUME_SCOPE_INVALID") from None
    try:
        import boto3
        secret = boto3.client("secretsmanager").get_secret_value(SecretId=os.environ["GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN"])
        return run_live_consume_worker(boto3.resource("dynamodb").Table(os.environ["TABLE_NAME"]),
            boto3.client("dynamodb"), kms=boto3.client("kms"), kms_key_id=os.environ["GOOGLE_CONSUME_KMS_KEY_ARN"],
            credentials_config=json.loads(secret["SecretString"]), now=int(time.time()),
            allowed_player_ids=recovery_players, include_current_package=include_current == "true")
    except Exception:
        raise RuntimeError("GOOGLE_LIVE_CONSUME_WORKER_FAILED") from None
