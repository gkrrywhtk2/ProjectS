"""App Store Server Notifications V2 receiver, not yet deployed.

The endpoint must be isolated per Apple environment and may acknowledge only
after the verified event and its work item are durably stored. Production use
also requires reconciliation scheduling, unmatched-transaction handling,
monitoring, notification-history recovery and end-to-end Sandbox testing.
"""

import base64
import binascii
import json
import os
import time

from appstoreserverlibrary.signed_data_verifier import VerificationException, VerificationStatus

from project_s_apple_iap import make_live_sandbox_verifier, make_production_verifier
from project_s_apple_notification_inbox import (AppleNotificationRejected, enqueue_verified_notification,
                                                verify_notification)


_MAX_BODY_BYTES = 196_608


def _response(status):
    # Do not echo JWS content, private account data, or exception strings.
    return {"statusCode": status, "headers": {"Content-Type": "application/json"}, "body": "{}"}


def handle_notification(request, *, verifier, table, dynamodb, expected_environment, now):
    if not isinstance(request, dict):
        return _response(400)
    body = request.get("body")
    if not isinstance(body, str) or len(body) > _MAX_BODY_BYTES:
        return _response(400)
    try:
        if request.get("isBase64Encoded", False) is True:
            decoded = base64.b64decode(body, validate=True)
        elif request.get("isBase64Encoded", False) is False:
            decoded = body.encode("utf-8")
        else:
            return _response(400)
        if len(decoded) > _MAX_BODY_BYTES:
            return _response(400)
        payload = json.loads(decoded)
        if not isinstance(payload, dict) or set(payload) != {"signedPayload"}:
            return _response(400)
    except (ValueError, UnicodeError, binascii.Error):
        return _response(400)
    try:
        event = verify_notification(payload["signedPayload"], verifier, expected_environment=expected_environment)
        enqueue_verified_notification(table, dynamodb, event=event, now=now)
    except VerificationException as error:
        return _response(503 if error.status == VerificationStatus.RETRYABLE_VERIFICATION_FAILURE else 400)
    except AppleNotificationRejected as error:
        return _response(503 if str(error).startswith("INBOX_") else 400)
    except Exception:
        # The queue may not have been persisted; tell Apple to retry instead of
        # acknowledging. An operational alarm must report repeated failures.
        return _response(503)
    return _response(200)


def lambda_handler(event, context):
    environment = os.environ.get("APPLE_NOTIFICATION_ENVIRONMENT")
    table_name = os.environ.get("APPLE_NOTIFICATION_TABLE_NAME")
    expected_table = "project-s-live-player-state"
    if environment not in {"Sandbox", "Production"} or table_name != expected_table:
        return _response(503)
    try:
        import boto3
        root = "/opt/python/project_s_apple_root_ca_g3.cer"
        verifier = make_production_verifier(root) if environment == "Production" else make_live_sandbox_verifier(root)
        return handle_notification(event, verifier=verifier, table=boto3.resource("dynamodb").Table(table_name),
                                   dynamodb=boto3.client("dynamodb"), expected_environment=environment,
                                   now=int(time.time()))
    except Exception:
        return _response(503)
