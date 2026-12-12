"""DEV-only reuse of the live consume queue, with a simulated Play API."""
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
import project_s_google_live_iap as live
from project_s_google_dev_parity_consume_worker import lambda_handler
from project_s_google_live_consume_worker import STATUS_KEY, run_live_consume_worker
from test_google_live_consume import Play


@mock_aws
class DevParityConsumeWorkerTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="project-s-dev-player-state", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.key = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.play = Play(self.player)
        self.play.override["dev-token"] = {"testPurchaseContext": {"fopType": "TEST"}}
        self.env = patch.dict(os.environ, PROJECT_S_ENVIRONMENT="dev", EXPECTED_CLIENT_ENVIRONMENT="dev",
                              GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED="true")
        self.env.start()
        self.addCleanup(self.env.stop)

    def claim(self, token, package):
        with live.live_package_scope(package):
            return live.claim_live_google_purchase(self.table, self.db, player_id=self.player,
                purchase_token=token, credentials_config={"type": "external_account"}, now=1000,
                kms=self.kms, kms_key_id=self.key, session_factory=lambda _: self.play)

    def test_dev_retry_is_durable_and_never_processes_live_package_queue(self):
        self.claim("dev-token", live.DEV_TEST_PACKAGE)
        self.claim("live-token", live.CURRENT_PACKAGE)
        self.play.mode["dev-token"] = "unavailable"
        args = dict(kms=self.kms, kms_key_id=self.key, credentials_config={"type": "external_account"},
                    session_factory=lambda _: self.play, development_package_only=True)
        with self.assertRaisesRegex(RuntimeError, "GOOGLE_LIVE_CONSUME_WORKER_FAILED"):
            run_live_consume_worker(self.table, self.db, now=1001, **args)
        self.assertNotIn("live-token", self.play.post_count)
        self.play.mode["dev-token"] = "ok"
        result = run_live_consume_worker(self.table, self.db, now=1002, **args)
        self.assertEqual((result["status"], result["consumed"]), ("complete", 1))
        with live.live_package_scope(live.DEV_TEST_PACKAGE):
            self.assertIsNone(self.table.get_item(Key=live._consume_queue_key(live._digest("dev-token"), 1000)).get("Item"))
        with live.live_package_scope(live.CURRENT_PACKAGE):
            self.assertIsNotNone(self.table.get_item(Key=live._consume_queue_key(live._digest("live-token"), 1000)).get("Item"))
        self.assertIsNone(self.table.get_item(Key=STATUS_KEY).get("Item"))
        status = {"pk": "google-iap#dev#" + live.DEV_TEST_PACKAGE + "#parity-consume-worker", "sk": "status"}
        self.assertEqual(self.table.get_item(Key=status)["Item"]["status"], "complete")

    def test_dev_scope_is_not_available_in_live_or_without_explicit_gate(self):
        args = dict(kms=self.kms, kms_key_id=self.key, credentials_config={}, now=1001,
                    development_package_only=True)
        for override in ({"PROJECT_S_ENVIRONMENT": "live"}, {"EXPECTED_CLIENT_ENVIRONMENT": "live"},
                         {"GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": "false"}):
            with self.subTest(override=override), patch.dict(os.environ, override):
                with self.assertRaisesRegex(ValueError, "CONSUME_WORKER_PACKAGE_SCOPE_INVALID"):
                    run_live_consume_worker(self.table, self.db, **args)
        with self.assertRaisesRegex(ValueError, "CONSUME_WORKER_PACKAGE_SCOPE_INVALID"):
            run_live_consume_worker(self.table, self.db, include_current_package=True, **args)

    def test_handler_fails_closed_before_aws_for_wrong_table_or_environment(self):
        valid = {"PROJECT_S_ENVIRONMENT": "dev", "EXPECTED_CLIENT_ENVIRONMENT": "dev",
                 "TABLE_NAME": "project-s-dev-player-state", "GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": "true",
                 "GOOGLE_DEV_PARITY_CONSUME_RETRY_ENABLED": "true"}
        for override in ({"PROJECT_S_ENVIRONMENT": "live"}, {"EXPECTED_CLIENT_ENVIRONMENT": "live"},
                         {"TABLE_NAME": "project-s-live-player-state"},
                         {"GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": "false"},
                         {"GOOGLE_DEV_PARITY_CONSUME_RETRY_ENABLED": "false"}):
            with self.subTest(override=override), patch.dict(os.environ, {**valid, **override}, clear=True), \
                    patch("boto3.client") as client, patch("boto3.resource") as resource:
                self.assertEqual(lambda_handler({}, None), {"status": "disabled"})
                client.assert_not_called()
                resource.assert_not_called()


if __name__ == "__main__":
    unittest.main()
