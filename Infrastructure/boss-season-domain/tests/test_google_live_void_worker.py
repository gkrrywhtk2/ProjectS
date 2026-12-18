"""Live void reconciliation tests; Google and AWS calls are simulated."""
import json
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_google_live_iap import (account_id_for_live_player, claim_live_google_purchase, _digest,
    _test_void_key, LEGACY_PACKAGE, CURRENT_PACKAGE, live_package_scope, selected_live_package)
from project_s_google_live_void_worker import STATUS_KEY, lambda_handler, run_live_reconciliation
from project_s_google_void_worker import STATUS_KEY as DEV_STATUS_KEY, WINDOW_SECONDS


class Response:
    status_code = 200
    def __init__(self, payload): self.payload = payload
    def json(self): return self.payload


class Session:
    def __init__(self, payload): self.payload = payload
    def get(self, *args, **kwargs): return Response(self.payload)


@mock_aws
class LiveGoogleVoidWorkerTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="live-void-test", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.kms_key_id = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.credentials = {"type": "external_account"}
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "version": 1, "gem": 0})

    def claim(self, token):
        purchase = {"purchaseStateContext": {"purchaseState": "PURCHASED"},
            "obfuscatedExternalAccountId": account_id_for_live_player(self.player),
            "productLineItem": [{"productId": "projects.gems.handful", "productOfferDetails": {
                "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        return claim_live_google_purchase(self.table, self.db, player_id=self.player,
            purchase_token=token, credentials_config=self.credentials, now=10,
            kms=self.kms, kms_key_id=self.kms_key_id,
            session_factory=lambda _: Session(purchase))

    def run_worker(self, now, entries):
        return run_live_reconciliation(self.table, self.db, self.credentials, now=now,
            session_factory=lambda _: Session({"voidedPurchases": entries}))

    def status(self):
        return self.table.get_item(Key=STATUS_KEY, ConsistentRead=True)["Item"]

    def test_unready_live_lambda_fails_loudly_without_any_external_calls(self):
        environment = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": "project-s-live-player-state",
                       "GOOGLE_VOID_RECONCILIATION_ENABLED": "true"}
        with patch.dict(os.environ, environment, clear=True), \
             patch("project_s_google_live_void_worker.LIVE_WORKER_READY", False), \
             patch("boto3.client") as client, patch("boto3.resource") as resource:
            with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_VOID_WORKER_NOT_READY$"):
                lambda_handler({}, None)
            client.assert_not_called()
            resource.assert_not_called()
        with patch.dict(os.environ, {}, clear=True):
            self.assertEqual(lambda_handler({}, None), {"status": "disabled"})
        with patch.dict(os.environ, {**environment, "GOOGLE_VOID_INTERNAL_TEST": "true",
                                    "GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS": self.player}, clear=True), \
             patch("project_s_google_live_void_worker.LIVE_VOID_INTERNAL_TEST_READY", False):
            with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_VOID_WORKER_NOT_READY$"):
                lambda_handler({}, None)

    def test_google_void_is_reconciled_once_and_status_is_environment_scoped(self):
        self.claim("live-worker-token")
        entry = {"purchaseToken": "live-worker-token", "voidedTimeMillis": "1000"}
        self.assertEqual(self.run_worker(1000, [entry])["status"], "complete")
        self.assertEqual(self.run_worker(1001, [entry])["status"], "complete")
        wallet = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)
        self.assertEqual((self.status()["revokedCount"], self.status()["replayedCount"]), (0, 1))
        self.assertNotIn("live-worker-token", json.dumps(self.status(), default=str))
        self.assertNotIn("Item", self.table.get_item(Key=DEV_STATUS_KEY))

    def test_uid_no_ads_void_revokes_only_its_purchasing_player(self):
        from project_s_google_no_ads import claim_live_no_ads_purchase, no_ads_entitlement_key

        other_player = str(uuid4())
        with live_package_scope(CURRENT_PACKAGE):
            for player, token in ((self.player, "uid-no-ads-a"), (other_player, "uid-no-ads-b")):
                purchase = {"purchaseStateContext": {"purchaseState": "PURCHASED"},
                    "obfuscatedExternalAccountId": account_id_for_live_player(player),
                    "productLineItem": [{"productId": "projects.noads.uid", "productOfferDetails": {
                        "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
                claim_live_no_ads_purchase(self.table, self.db, player_id=player, purchase_token=token,
                    credentials_config=self.credentials, now=10, session_factory=lambda _, p=purchase: Session(p))
            entry = {"purchaseToken": "uid-no-ads-b", "voidedTimeMillis": "1000"}
            self.assertEqual(self.run_worker(1000, [entry])["status"], "complete")
            self.assertEqual(self.run_worker(1001, [entry])["status"], "complete")
            self.assertTrue(self.table.get_item(Key=no_ads_entitlement_key(self.player))["Item"]["owned"])
            self.assertFalse(self.table.get_item(Key=no_ads_entitlement_key(other_player))["Item"]["owned"])

    def test_unknown_void_does_not_advance_success_or_store_token(self):
        with self.assertRaisesRegex(RuntimeError, "^GOOGLE_VOID_RECONCILIATION_FAILED$"):
            self.run_worker(1000, [{"purchaseToken": "unknown-private-token", "voidedTimeMillis": "1000"}])
        self.assertEqual(self.status()["failureReason"], "UNMATCHED_VOID")
        self.assertNotIn("lastCompletedAt", self.status())
        self.assertNotIn("unknown-private-token", json.dumps(self.status(), default=str))

    def test_uncovered_thirty_day_outage_is_not_marked_complete(self):
        self.run_worker(1000, [])
        with self.assertRaisesRegex(RuntimeError, "^GOOGLE_VOID_RECONCILIATION_FAILED$"):
            self.run_worker(1000 + WINDOW_SECONDS, [])
        self.assertEqual(self.status()["lastCompletedAt"], 1000)
        self.assertIn("historyGapAt", self.status())

    def test_scoped_unknown_void_is_retriable_and_alarms_without_global_tombstone(self):
        entry = {"purchaseToken": "unknown-scoped", "voidedTimeMillis": "1000"}
        with self.assertRaisesRegex(RuntimeError, "^GOOGLE_VOID_RECONCILIATION_FAILED$"):
            run_live_reconciliation(self.table, self.db, self.credentials, now=1000,
                allowed_player_ids={self.player}, session_factory=lambda _: Session({"voidedPurchases": [entry]}))
        self.assertEqual(self.status()["failureReason"], "UNMATCHED_VOID")
        self.assertEqual(self.table.get_item(Key=_test_void_key(_digest("unknown-scoped")))["Item"]["status"], "PENDING_MATCH")
        self.assertNotIn("unknown-scoped", repr(self.table.scan()["Items"]))
        self.assertNotIn("lastCompletedAt", self.status())

    def test_scoped_outside_receipt_is_untouched_and_alarms(self):
        self.claim("outside-scope")
        other = str(uuid4())
        with self.assertRaisesRegex(RuntimeError, "^GOOGLE_VOID_RECONCILIATION_FAILED$"):
            run_live_reconciliation(self.table, self.db, self.credentials, now=1000,
                allowed_player_ids={other}, session_factory=lambda _: Session({"voidedPurchases": [
                    {"purchaseToken": "outside-scope", "voidedTimeMillis": "1000"}]}))
        self.assertEqual(self.status()["failureReason"], "SCOPED_VOID_REVIEW_REQUIRED")
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 120)

    def test_internal_worker_requires_valid_bounded_player_scope(self):
        second = str(uuid4())
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(Name="void-config", SecretString='{"type":"external_account"}')
        env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": "project-s-live-player-state",
               "GOOGLE_VOID_RECONCILIATION_ENABLED": "true", "GOOGLE_VOID_INTERNAL_TEST": "true",
               "GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS": self.player + "," + second,
               "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "void-config", "AWS_DEFAULT_REGION": "ap-northeast-2"}
        with patch.dict(os.environ, env, clear=True), \
             patch("project_s_google_live_void_worker.LIVE_VOID_INTERNAL_TEST_READY", True), \
             patch("project_s_google_live_void_worker.run_live_reconciliation", return_value={"status": "complete"}) as run:
            self.assertEqual(lambda_handler({}, None), {"status": "complete"})
            self.assertEqual(run.call_args.kwargs["allowed_player_ids"], frozenset((self.player, second)))
            max_scope = [self.player] + [str(uuid4()) for _ in range(49)]
            with patch.dict(os.environ, GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS=",".join(max_scope)):
                self.assertEqual(lambda_handler({}, None), {"status": "complete"})
                self.assertEqual(run.call_args.kwargs["allowed_player_ids"], frozenset(max_scope))
            with patch.dict(os.environ, GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS=",".join(max_scope + [str(uuid4())])):
                with self.assertRaisesRegex(RuntimeError, "SCOPE_INVALID"):
                    lambda_handler({}, None)
            with patch.dict(os.environ, GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS=self.player + "," + self.player):
                with self.assertRaisesRegex(RuntimeError, "SCOPE_INVALID"):
                    lambda_handler({}, None)

    def test_packages_reconcile_independently_with_separate_status_and_replay(self):
        token = "identical-token-for-isolation"
        for package in (LEGACY_PACKAGE, CURRENT_PACKAGE):
            with live_package_scope(package):
                self.claim(token)
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 240)
        for package, expected in ((LEGACY_PACKAGE, 120), (CURRENT_PACKAGE, 0)):
            with live_package_scope(package):
                self.run_worker(1000, [{"purchaseToken": token, "voidedTimeMillis": "1000"}])
                self.run_worker(1001, [{"purchaseToken": token, "voidedTimeMillis": "1000"}])
                self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], expected)
                status_key = {"pk": "google-iap#live#" + package + "#void-worker", "sk": "status"}
                self.assertEqual(self.table.get_item(Key=status_key)["Item"]["replayedCount"], 1)

    def test_dual_package_worker_attempts_both_even_if_one_fails(self):
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(Name="void-config", SecretString='{"type":"external_account"}')
        env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": "project-s-live-player-state",
               "GOOGLE_VOID_RECONCILIATION_ENABLED": "true", "GOOGLE_VOID_INTERNAL_TEST": "true",
               "GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS": self.player, "GOOGLE_VOID_INCLUDE_CURRENT_PACKAGE": "true",
               "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "void-config", "AWS_DEFAULT_REGION": "ap-northeast-2"}
        calls = []
        def run(*args, **kwargs):
            package = selected_live_package()
            calls.append(package)
            if package == LEGACY_PACKAGE:
                raise RuntimeError("old package temporarily unavailable")
            return {"status": "complete"}
        with patch.dict(os.environ, env, clear=True), patch("project_s_google_live_void_worker.run_live_reconciliation", side_effect=run):
            with self.assertRaisesRegex(RuntimeError, "GOOGLE_LIVE_VOID_WORKER_FAILED"):
                lambda_handler({}, None)
        self.assertEqual(calls, [LEGACY_PACKAGE, CURRENT_PACKAGE])
        self.assertEqual(selected_live_package(), LEGACY_PACKAGE)


if __name__ == "__main__":
    unittest.main()
