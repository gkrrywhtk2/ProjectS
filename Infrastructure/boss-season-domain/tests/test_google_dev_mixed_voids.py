"""DEV refund dispatch for old purchase records and the shared gem ledger."""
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
from project_s_google_dev_mixed_voids import reconcile_dev_mixed_voids
from project_s_google_iap import (account_id_for_player, _token_hash, _void_before_grant_key,
                                 commit_google_test_grant, validate_google_test_consumable)
from project_s_google_no_ads import claim_dev_no_ads_purchase, dev_no_ads_entitlement
from project_s_google_void_worker import lambda_handler as void_handler
from test_google_live_consume import Play
from test_google_iap import test_purchase


class NoWait:
    def wait(self): pass


class VoidSession:
    def __init__(self, entries): self.entries = entries
    def get(self, url, **kwargs):
        class Response:
            status_code = 200
            def json(inner): return {"voidedPurchases": self.entries}
        return Response()


@mock_aws
class DevMixedVoidTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="dev-void-test", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.key = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.play = Play(self.player)
        self.env = patch.dict(os.environ, EXPECTED_CLIENT_ENVIRONMENT="dev", GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED="true")
        self.env.start()
        self.addCleanup(self.env.stop)

    def claim_gems(self, token, dynamodb=None):
        self.play.override[token] = {"testPurchaseContext": {"fopType": "TEST"}}
        with live.live_package_scope(live.DEV_TEST_PACKAGE):
            return live.claim_live_google_purchase(self.table, dynamodb or self.db, player_id=self.player,
                purchase_token=token, credentials_config={"type": "external_account"}, now=1000,
                kms=self.kms, kms_key_id=self.key, session_factory=lambda _: self.play)

    def claim_no_ads(self, token):
        purchase = {"testPurchaseContext": {"fopType": "TEST"},
                    "purchaseStateContext": {"purchaseState": "PURCHASED"},
                    "obfuscatedExternalAccountId": account_id_for_player(self.player),
                    "productLineItem": [{"productId": "projects.noads.permanent", "productOfferDetails": {
                        "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        with patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            return claim_dev_no_ads_purchase(self.table, self.db, player_id=self.player, purchase_token=token,
                credentials_config={"type": "external_account"}, now=1000)

    def test_no_ads_restore_never_moves_dev_purchase_to_another_player(self):
        original = self.player
        friend = str(uuid4())
        self.claim_no_ads("original-no-ads-token")
        purchase = {"testPurchaseContext": {"fopType": "TEST"},
                    "purchaseStateContext": {"purchaseState": "PURCHASED"},
                    "obfuscatedExternalAccountId": account_id_for_player(original),
                    "productLineItem": [{"productId": "projects.noads.permanent", "productOfferDetails": {
                        "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        with patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            with self.assertRaisesRegex(ValueError, "ACCOUNT_MISMATCH"):
                claim_dev_no_ads_purchase(self.table, self.db, player_id=friend,
                    purchase_token="original-no-ads-token", credentials_config={}, now=1001, restore=True)
            with self.assertRaisesRegex(ValueError, "ACCOUNT_MISMATCH"):
                claim_dev_no_ads_purchase(self.table, self.db, player_id=friend,
                    purchase_token="unrecorded-no-ads-token", credentials_config={}, now=1001, restore=True)
        self.assertTrue(dev_no_ads_entitlement(self.table, player_id=original)["owned"])
        self.assertFalse(dev_no_ads_entitlement(self.table, player_id=friend)["owned"])

    def test_repeatable_dev_no_ads_grants_independent_players(self):
        original, friend = self.player, str(uuid4())
        def purchase(player):
            return {"testPurchaseContext": {"fopType": "TEST"},
                "purchaseStateContext": {"purchaseState": "PURCHASED"},
                "obfuscatedExternalAccountId": account_id_for_player(player),
                "productLineItem": [{"productId": "projects.noads.uid", "productOfferDetails": {
                    "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        def claim(player, token, enabled):
            with patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase(player)):
                return claim_dev_no_ads_purchase(self.table, self.db, player_id=player, purchase_token=token,
                    credentials_config={}, now=1001, checkout_enabled=enabled)
        self.assertTrue(claim(original, "uid-first", False)["owned"])
        self.assertTrue(claim(original, "uid-first", False)["replayed"])
        consumed = purchase(original)
        consumed["productLineItem"][0]["productOfferDetails"]["consumptionState"] = "CONSUMPTION_STATE_CONSUMED"
        with patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=consumed):
            self.assertTrue(claim_dev_no_ads_purchase(self.table, self.db, player_id=original,
                purchase_token="uid-first", credentials_config={}, now=1002)["replayed"])
            with self.assertRaisesRegex(ValueError, "NON_CONSUMABLE_STATE_INVALID"):
                claim_dev_no_ads_purchase(self.table, self.db, player_id=original,
                    purchase_token="not-recorded", credentials_config={}, now=1002)
        self.assertFalse(dev_no_ads_entitlement(self.table, player_id=friend)["owned"])
        self.assertTrue(claim(friend, "uid-second", True)["owned"])
        self.assertTrue(dev_no_ads_entitlement(self.table, player_id=original)["owned"])

    def run_voids(self, tokens, dynamodb=None):
        entries = [{"purchaseToken": value, "voidedTimeMillis": "1000000"} for value in tokens]
        return reconcile_dev_mixed_voids(self.table, dynamodb or self.db, {"type": "external_account"},
            now=1001, enabled=True, session_factory=lambda _: VoidSession(entries), page_pacer=NoWait())

    def test_routes_old_no_ads_and_new_gem_voids_to_their_own_ledgers_once(self):
        self.claim_gems("new-gem-token")
        self.claim_no_ads("old-no-ads-token")
        self.assertTrue(dev_no_ads_entitlement(self.table, player_id=self.player)["owned"])
        first = self.run_voids(["new-gem-token", "old-no-ads-token"])
        self.assertEqual((first["status"], first["revoked"]), ("complete", 2))
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 0)
        self.assertFalse(dev_no_ads_entitlement(self.table, player_id=self.player)["owned"])
        again = self.run_voids(["new-gem-token", "old-no-ads-token"])
        self.assertEqual((again["status"], again["replayed"]), ("complete", 2))

    def test_existing_legacy_gem_refund_remains_on_legacy_wallet(self):
        player = str(uuid4())
        wallet = {"pk": "player#" + player, "sk": "wallet", "version": 3, "gem": 100, "gold": 42}
        snapshot = {"snapshotVersion": 7, "wallet": {"version": 3, "gem": 100, "gold": 42},
                    "profileState": {"version": 1, "profile": {"progressionVersion": 1}}}
        self.table.put_item(Item=wallet)
        self.table.put_item(Item={"pk": "player#" + player, "sk": "gem-authority", "mode": "SERVER_OWNED_GEM_TEST_V1"})
        for field, sk in (("profileState", "state"), ("resources", "resource-state"), ("heroes", "hero-state"),
                          ("skills", "skill-state"), ("stages", "stage-state"), ("box", "box-state"),
                          ("runes", "rune-state")):
            snapshot.setdefault(field, {"version": 1})
            self.table.put_item(Item={"pk": "player#" + player, "sk": sk, "version": 1})
        self.table.put_item(Item={"pk": "player#" + player, "sk": "player-progression", "version": 1})
        self.table.put_item(Item={"pk": "player#" + player, "sk": "player-snapshot", "snapshotVersion": 7, "snapshot": snapshot})
        grant = validate_google_test_consumable(test_purchase(player), "legacy-gem-token", player_id=player)
        commit_google_test_grant(self.table, self.db, player_id=player, grant=grant,
                                 expected_snapshot_version=7, now=1000, guard_snapshot_aggregates=True)
        self.claim_gems("new-gem-token")
        self.assertEqual(self.run_voids(["legacy-gem-token"])["revoked"], 1)
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + player, "sk": "wallet"})["Item"]["gem"], 100)
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 120)

    def test_worker_selects_mixed_reconciliation_and_fences_wrong_table(self):
        env = {"PROJECT_S_ENVIRONMENT": "dev", "EXPECTED_CLIENT_ENVIRONMENT": "dev",
               "TABLE_NAME": "project-s-dev-player-state", "GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": "true",
               "GOOGLE_VOID_RECONCILIATION_ENABLED": "true", "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "dev-secret",
               "AWS_DEFAULT_REGION": "ap-northeast-2"}
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(
            Name="dev-secret", SecretString='{"type":"external_account"}')
        with patch.dict(os.environ, env, clear=True), \
                patch("project_s_google_void_worker.run_reconciliation", return_value={"status": "complete"}) as run:
            self.assertEqual(void_handler({}, None), {"status": "complete"})
            self.assertIs(run.call_args.kwargs["reconcile"], reconcile_dev_mixed_voids)
        with patch.dict(os.environ, {**env, "TABLE_NAME": "project-s-live-player-state"}, clear=True), \
                patch("boto3.client") as client:
            with self.assertRaisesRegex(RuntimeError, "GOOGLE_DEV_PARITY_SCOPE_INVALID"):
                void_handler({}, None)
            client.assert_not_called()

    def test_unknown_void_blocks_both_old_and_new_grant_paths(self):
        result = self.run_voids(["unknown-token"])
        self.assertEqual((result["status"], result["unmatched"]), ("incomplete", 1))
        marker = self.table.get_item(Key=_void_before_grant_key(_token_hash("unknown-token"))).get("Item")
        self.assertIsNotNone(marker)
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
            self.claim_gems("unknown-token")
        self.assertNotIn("unknown-token", repr(self.table.scan()["Items"]))

    def test_parity_grant_racing_unknown_void_is_reversed_on_retry(self):
        table, db, testcase = self.table, self.db, self
        class GrantBeforeMarker:
            raced = False
            def transact_write_items(self, **kwargs):
                if not self.raced:
                    self.raced = True
                    testcase.claim_gems("race-token")
                return db.transact_write_items(**kwargs)
        raced = self.run_voids(["race-token"], GrantBeforeMarker())
        self.assertEqual((raced["status"], raced["unmatched"]), ("incomplete", 1))
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
            self.claim_gems("race-token")
        self.assertEqual(self.run_voids(["race-token"])["revoked"], 1)
        self.assertEqual(table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 0)

    def test_legacy_void_created_during_parity_grant_prevents_credit(self):
        table, db = self.table, self.db
        class VoidBeforeGrant:
            def transact_write_items(self, **kwargs):
                key = _void_before_grant_key(_token_hash("void-race"))
                table.put_item(Item={**key, "tokenHash": _token_hash("void-race")})
                return db.transact_write_items(**kwargs)
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
            self.claim_gems("void-race", VoidBeforeGrant())
        self.assertEqual(table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 0)


if __name__ == "__main__":
    unittest.main()
