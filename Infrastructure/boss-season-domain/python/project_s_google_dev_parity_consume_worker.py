"""DEV-only retry adapter for the shared Play consumable settlement code.

This module is not a deployment or an activation switch. The separate scheduled
worker must be wired to DEV credentials, table, key, and alerts before use.
"""
import json
import os
import time

from project_s_google_live_consume_worker import run_live_consume_worker


def lambda_handler(event, context):
    if (os.environ.get("PROJECT_S_ENVIRONMENT") != "dev"
            or os.environ.get("EXPECTED_CLIENT_ENVIRONMENT") != "dev"
            or os.environ.get("TABLE_NAME") != "project-s-dev-player-state"
            or os.environ.get("GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED") != "true"
            or os.environ.get("GOOGLE_DEV_PARITY_CONSUME_RETRY_ENABLED") != "true"):
        return {"status": "disabled"}
    try:
        import boto3
        secret = boto3.client("secretsmanager").get_secret_value(
            SecretId=os.environ["GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN"])
        return run_live_consume_worker(
            boto3.resource("dynamodb").Table(os.environ["TABLE_NAME"]),
            boto3.client("dynamodb"), kms=boto3.client("kms"),
            kms_key_id=os.environ["GOOGLE_DEV_PARITY_CONSUME_KMS_KEY_ARN"],
            credentials_config=json.loads(secret["SecretString"]), now=int(time.time()),
            development_package_only=True)
    except Exception:
        # Never publish exception messages that may contain credentials or tokens.
        raise RuntimeError("GOOGLE_DEV_PARITY_CONSUME_WORKER_FAILED") from None
