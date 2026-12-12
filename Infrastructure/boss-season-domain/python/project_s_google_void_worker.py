"""Disabled-by-default scheduled reconciliation for the development Play app.

The job scans Google's complete rolling 30-day window on every run; it never
advances a purchase checkpoint. Receipt writes are idempotent. A missed window,
unsupported refund, unmatched receipt, or any transient error raises an alarm
and must be investigated; logs and status records never contain purchase tokens.
"""
import json
import os
import time
from uuid import uuid4

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

from project_s_google_iap import DEV_PACKAGE, GooglePurchaseRejected, GoogleVerificationUnavailable, reconcile_google_test_voids
from project_s_google_live_iap import LiveGooglePurchaseError, LiveGoogleVerificationUnavailable

WINDOW_SECONDS = 30 * 24 * 60 * 60
# The worker's Lambda timeout is 300 seconds. The longer lease ensures a
# successor cannot start while a normally timed-out invocation is still alive.
LEASE_SECONDS = 360
STATUS_KEY = {"pk": "google-iap#dev#" + DEV_PACKAGE + "#void-worker", "sk": "status"}


class _LeaseDynamo:
    """Fence every reconciliation transaction against a replaced lease."""
    def __init__(self, raw, table_name, owner, clock, status_key=STATUS_KEY):
        self.raw, self.table_name, self.owner, self.clock, self.status_key = raw, table_name, owner, clock, status_key

    def __getattr__(self, name):
        return getattr(self.raw, name)

    def transact_write_items(self, **kwargs):
        serializer = TypeSerializer()
        encoded = lambda values: {key: serializer.serialize(value) for key, value in values.items()}
        guard = {"ConditionCheck": {"TableName": self.table_name, "Key": encoded(self.status_key),
            "ConditionExpression": "leaseOwner = :owner AND leaseUntil > :now",
            "ExpressionAttributeValues": encoded({":owner": self.owner, ":now": int(self.clock())})}}
        return self.raw.transact_write_items(**{**kwargs, "TransactItems": [guard, *kwargs["TransactItems"]]})


def run_reconciliation(table, dynamodb, credentials_config, *, now, reconcile=reconcile_google_test_voids, clock=None,
                       status_key=STATUS_KEY):
    """Run one complete window and retain only aggregate operational status."""
    if type(now) is not int or now <= 0:
        raise ValueError("RECONCILIATION_TIME_INVALID")
    started = time.monotonic()
    current_time = clock or (lambda: now + int(time.monotonic() - started))
    owner = uuid4().hex
    try:
        item = table.update_item(
            Key=status_key,
            UpdateExpression="SET firstAttemptAt = if_not_exists(firstAttemptAt, :now), lastAttemptAt = :now, #status = :running, leaseOwner = :owner, leaseUntil = :until",
            ConditionExpression="attribute_not_exists(leaseOwner) OR leaseUntil <= :now",
            ExpressionAttributeNames={"#status": "status"},
            ExpressionAttributeValues={":now": now, ":running": "running", ":owner": owner, ":until": now + LEASE_SECONDS},
            ReturnValues="ALL_NEW",
        ).get("Attributes", {})
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
            return {"status": "busy"}
        raise
    leased_dynamodb = _LeaseDynamo(dynamodb, table.name, owner, current_time, status_key)
    lease_condition = "leaseOwner = :owner AND leaseUntil > :leaseNow"
    def lease_values():
        return {":owner": owner, ":leaseNow": int(current_time())}
    try:
        result = reconcile(table, leased_dynamodb, credentials_config, now=now, enabled=True,
                           guard_snapshot_aggregates=True)
        if result.get("status") != "complete":
            raise GooglePurchaseRejected("SCOPED_VOID_REVIEW_REQUIRED" if result.get("out_of_scope", 0) else "UNMATCHED_VOID")
        previous_complete = int(item.get("lastCompletedAt", item.get("firstAttemptAt", now)))
        gap = item.get("historyGapAt") is not None or now - previous_complete >= WINDOW_SECONDS
        if gap:
            table.update_item(
                Key=status_key,
                UpdateExpression="SET historyGapAt = if_not_exists(historyGapAt, :now), #status = :gap",
                ConditionExpression=lease_condition,
                ExpressionAttributeNames={"#status": "status"},
                ExpressionAttributeValues={":now": now, ":gap": "history_gap", **lease_values()},
            )
            raise GooglePurchaseRejected("HISTORY_GAP")
        table.update_item(
            Key=status_key,
            UpdateExpression="SET lastCompletedAt = :now, #status = :complete, revokedCount = :revoked, replayedCount = :replayed, pageCount = :pages REMOVE failureReason, leaseOwner, leaseUntil",
            ConditionExpression=lease_condition,
            ExpressionAttributeNames={"#status": "status"},
            ExpressionAttributeValues={":now": now, ":complete": "complete", ":revoked": int(result["revoked"]),
                                       ":replayed": int(result["replayed"]), ":pages": int(result["pages"]), **lease_values()},
        )
        return {"status": "complete", "pages": int(result["pages"])}
    except Exception as error:
        # A failure cannot advance lastCompletedAt; the next run scans the full
        # window again. Do not record exception text: dependencies may include
        # sensitive URLs, credentials, or purchase tokens in exception strings.
        try:
            # Only safe, explicitly enumerated categories are persisted; never
            # copy exception text or store tokens, credentials or Google URLs.
            allowed_rejections = {"UNMATCHED_VOID", "SCOPED_VOID_REVIEW_REQUIRED", "HISTORY_GAP", "PARTIAL_VOID_UNSUPPORTED",
                                  "STATE_CONFLICT", "WALLET_LIMIT", "WALLET_SNAPSHOT_MISMATCH",
                                  "SNAPSHOT_AGGREGATE_CONFLICT", "GEM_AUTHORITY_REQUIRED",
                                  "VOID_QUANTITY_UNSUPPORTED", "LIVE_GEM_WALLET_INVALID", "RECEIPT_INVALID",
                                  "ACCOUNT_INACTIVE"}
            reason = (str(error) if isinstance(error, (GooglePurchaseRejected, LiveGooglePurchaseError)) and str(error) in allowed_rejections
                      else "GOOGLE_UNAVAILABLE" if isinstance(error, (GoogleVerificationUnavailable, LiveGoogleVerificationUnavailable))
                      else "OTHER_ERROR")
            table.update_item(Key=status_key, UpdateExpression="SET #status = :failed, failureReason = :reason REMOVE leaseOwner, leaseUntil",
                              ConditionExpression=lease_condition,
                              ExpressionAttributeNames={"#status": "status"},
                              ExpressionAttributeValues={":failed": "failed", ":reason": reason, **lease_values()})
        except Exception:
            pass
        raise RuntimeError("GOOGLE_VOID_RECONCILIATION_FAILED") from None


def lambda_handler(event, context):
    # Both the worker and EventBridge rule are disabled by default. A direct
    # invocation cannot override these environment-level guards.
    if (os.environ.get("PROJECT_S_ENVIRONMENT") != "dev"
            or os.environ.get("GOOGLE_VOID_RECONCILIATION_ENABLED") != "true"):
        return {"status": "disabled"}
    parity = os.environ.get("GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED") == "true"
    if parity and (os.environ.get("EXPECTED_CLIENT_ENVIRONMENT") != "dev"
                   or os.environ.get("TABLE_NAME") != "project-s-dev-player-state"):
        raise RuntimeError("GOOGLE_DEV_PARITY_SCOPE_INVALID")
    try:
        import boto3
        secret = boto3.client("secretsmanager").get_secret_value(SecretId=os.environ["GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN"])
        credentials = json.loads(secret["SecretString"])
        dynamodb = boto3.client("dynamodb")
        table = boto3.resource("dynamodb").Table(os.environ["TABLE_NAME"])
        if parity:
            # One scan and one existing lease cover both receipt formats.
            # Running the legacy-only worker beside a parity worker would
            # misclassify the new receipts as unmatched.
            from project_s_google_dev_mixed_voids import reconcile_dev_mixed_voids
            return run_reconciliation(table, dynamodb, credentials, now=int(time.time()),
                                      reconcile=reconcile_dev_mixed_voids)
        return run_reconciliation(table, dynamodb, credentials, now=int(time.time()))
    except Exception:
        raise RuntimeError("GOOGLE_VOID_WORKER_FAILED") from None
