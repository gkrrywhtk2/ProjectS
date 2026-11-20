"""Scheduled reconciliation of Google-approved live purchase voids.

The Lambda remains hard-disabled until the live purchase flow, account
lifecycle guards, alert routing, and server-side consumption are integrated.
It does not approve or initiate a customer's monetary refund.
"""
import json
import os
import time

from project_s_google_live_iap import (LIVE_PACKAGE, LEGACY_PACKAGE, CURRENT_PACKAGE, _player_id,
                                       live_package_scope, selected_live_package, reconcile_live_google_voids)
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS
from project_s_google_void_worker import run_reconciliation


STATUS_KEY = {"pk": "google-iap#live#" + LIVE_PACKAGE + "#void-worker", "sk": "status"}
LIVE_WORKER_READY = False
# Only the explicitly scoped internal trial may be enabled. The unrestricted
# live worker remains gated until the broader launch checks are complete.
LIVE_VOID_INTERNAL_TEST_READY = True


def run_live_reconciliation(table, dynamodb, credentials_config, *, now, clock=None, session_factory=None,
                            allowed_player_ids=None):
    def reconcile(table_arg, db_arg, config, *, now, enabled, guard_snapshot_aggregates):
        return reconcile_live_google_voids(table_arg, db_arg, config, now=now, enabled=enabled,
                                           session_factory=session_factory, allowed_player_ids=allowed_player_ids)
    status_key = {"pk": "google-iap#live#" + selected_live_package() + "#void-worker", "sk": "status"}
    return run_reconciliation(table, dynamodb, credentials_config, now=now, reconcile=reconcile,
                              clock=clock, status_key=status_key)


def lambda_handler(event, context):
    if (os.environ.get("PROJECT_S_ENVIRONMENT") != "live"
            or os.environ.get("TABLE_NAME") != "project-s-live-player-state"
            or os.environ.get("GOOGLE_VOID_RECONCILIATION_ENABLED") != "true"):
        return {"status": "disabled"}
    internal = os.environ.get("GOOGLE_VOID_INTERNAL_TEST") == "true"
    scope_text = os.environ.get("GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS", "")
    if (internal and not LIVE_VOID_INTERNAL_TEST_READY) or (not internal and not LIVE_WORKER_READY):
        # An accidentally enabled schedule must trigger the worker error alarm,
        # rather than appearing healthy while never checking refunds.
        raise RuntimeError("GOOGLE_LIVE_VOID_WORKER_NOT_READY")
    scope = None
    if internal:
        try:
            values = scope_text.split(",") if scope_text else []
            if not 1 <= len(values) <= MAX_INTERNAL_TEST_PLAYERS:
                raise ValueError()
            scope = frozenset(_player_id(value) for value in values)
            if len(scope) != len(values):
                raise ValueError()
        except Exception:
            raise RuntimeError("GOOGLE_LIVE_VOID_SCOPE_INVALID") from None
    try:
        import boto3
        secret = boto3.client("secretsmanager").get_secret_value(SecretId=os.environ["GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN"])
        credentials = json.loads(secret["SecretString"])
        table = boto3.resource("dynamodb").Table(os.environ["TABLE_NAME"])
        dynamodb = boto3.client("dynamodb")
        include_current = os.environ.get("GOOGLE_VOID_INCLUDE_CURRENT_PACKAGE", "false")
        if include_current not in ("true", "false"):
            raise RuntimeError("GOOGLE_LIVE_VOID_PACKAGE_CONFIG_INVALID")
        if include_current == "false":
            return run_live_reconciliation(table, dynamodb, credentials, now=int(time.time()), allowed_player_ids=scope)
        # Each package has its own status and lease. Try both even if one fails,
        # so a new-app outage cannot prevent recovery of a legacy refund.
        results, failed = {}, False
        for package in (LEGACY_PACKAGE, CURRENT_PACKAGE):
            try:
                with live_package_scope(package):
                    results[package] = run_live_reconciliation(
                        table, dynamodb, credentials, now=int(time.time()), allowed_player_ids=scope)
            except Exception:
                failed = True
        if failed:
            raise RuntimeError("GOOGLE_LIVE_VOID_PACKAGE_FAILED")
        return {"status": "complete" if all(r.get("status") == "complete" for r in results.values()) else "busy",
                "packages": len(results)}
    except Exception:
        # Never include a purchase token, credential, Google URL, or exception
        # text in CloudWatch logs.
        raise RuntimeError("GOOGLE_LIVE_VOID_WORKER_FAILED") from None
