"""DEV purchase parity through the real Lambda adapter, with fake Play and AWS."""
import json
import os
import unittest
from unittest.mock import patch
from uuid import uuid4
from types import SimpleNamespace

import boto3
from moto import mock_aws

import test_account_reset_api as fixture
from test_live_google_purchase_api import FakePlay, LiveGooglePurchaseApiTests
import project_s_google_live_iap as live


class TestPlay(FakePlay):
    __test__ = False
    def __init__(self, player):
        super().__init__(player)
        self.is_test = True
    def get(self, url, timeout):
        response = super().get(url, timeout)
        if self.is_test:
            response.body["testPurchaseContext"] = {"fopType": "TEST"}
        return response


@mock_aws
class DevParityPurchaseApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        self.metadata = dict(platform="Android", version="0.1.0", build=274,
                             environment="dev", deviceModel="test", region="KR")
        self.ns["client_metadata_from_event"] = lambda _: dict(self.metadata)
        _, prior = self.request("/bootstrap", "existing-dev-player")
        self.old_player = prior["state"]["playerId"]
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.kms_key_id = self.kms.create_key()["KeyMetadata"]["KeyId"]
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(
            Name="dev-play-secret", SecretString=json.dumps({"type": "external_account"}))
        flags = patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED="true", GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true",
            GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN="dev-play-secret", GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="false",
            GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED="true", GOOGLE_PLAY_DEV_PARITY_CHECKOUT_ENABLED="true",
            GOOGLE_PLAY_DEV_PARITY_ALL_PRODUCTS_ENABLED="true", GOOGLE_PLAY_DEV_PARITY_ALL_NEW_PLAYERS="true",
            GOOGLE_PLAY_DEV_PARITY_MIN_ANDROID_BUILD="274", GOOGLE_PLAY_DEV_PARITY_KMS_KEY_ARN=self.kms_key_id,
            GOOGLE_PLAY_DEV_PARITY_PLAYER_ID="")
        flags.start()
        self.addCleanup(flags.stop)
        status, self.bootstrap = self.request("/bootstrap", "parity-dev-player")
        self.assertEqual(status, 200, self.bootstrap)
        self.player = self.bootstrap["state"]["playerId"]
        self.play = TestPlay(self.player)
        for module in ("project_s_google_live_iap._google_session", "project_s_google_live_consume._google_session"):
            mock = patch(module, side_effect=lambda *_: self.play)
            mock.start()
            self.addCleanup(mock.stop)

    def api(self, route, token="dev-test-token", identity="parity-dev-player", package=live.DEV_TEST_PACKAGE):
        return self.request("/google-play-iap/" + route, identity,
                            {"purchaseToken": token, "packageName": package})

    def row(self, player, sk):
        return self.ns["TABLE"].get_item(Key={"pk": "player#" + player, "sk": sk},
                                         ConsistentRead=True).get("Item")

    def test_only_compatible_new_accounts_are_enrolled(self):
        capabilities = self.bootstrap["capabilities"]
        self.assertTrue(capabilities["googlePlayDevParityIap"])
        self.assertTrue(capabilities["googlePlayDevParityIapAllProducts"])
        self.assertFalse(capabilities["googlePlayLiveIap"])
        self.assertEqual(self.bootstrap["liveGemVersion"], 1)
        self.assertEqual(self.row(self.player, "google-parity-ledger")["enrollment"], "NEW_ACCOUNT")
        self.assertIsNone(self.row(self.player, "gem-authority"))
        status, old = self.request("/bootstrap", "existing-dev-player")
        self.assertEqual(status, 200, old)
        self.assertFalse(old["capabilities"]["googlePlayDevParityIap"])
        self.assertIsNone(self.row(self.old_player, "gem-wallet"))
        self.assertIsNone(self.row(self.old_player, "google-parity-ledger"))
        self.metadata["build"] = 273
        status, incompatible = self.request("/bootstrap", "old-app-new-player")
        self.assertEqual(status, 200, incompatible)
        self.assertIsNone(self.row(incompatible["state"]["playerId"], "gem-wallet"))
        self.assertEqual(self.request("/bootstrap", "parity-dev-player")[0], 426)

    def test_test_purchase_is_granted_once_consumed_and_safely_saved(self):
        self.assertEqual(self.api("status"), (200, {"granted": False}))
        status, granted = self.api("claim")
        self.assertEqual(status, 200, granted)
        self.assertEqual((granted["gems"], granted["gem"], granted["consumeState"]), (120, 120, "SETTLED"))
        status, replay = self.api("claim")
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay["replayed"])
        self.assertEqual(self.play.posts, 1)
        self.ns["progression_game"]().ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player, self.ns["get_state"](self.player))
        snapshot = json.loads(json.dumps(snapshot, default=int))
        snapshot["snapshotVersion"] = 0
        snapshot["wallet"]["gem"] = 120
        payload = {"requestId": uuid4().hex, "expectedSnapshotVersion": 0, "trigger": "ExplicitlyConfigured",
                   "snapshot": snapshot, "purchasedGemApplied": 120}
        status, saved = self.request("/save-all", "parity-dev-player", payload)
        self.assertEqual(status, 200, saved)
        self.assertEqual(saved["snapshot"]["wallet"]["purchasedGemApplied"], 120)

    def test_real_purchase_and_wrong_environment_or_other_player_are_rejected(self):
        self.play.is_test = False
        status, result = self.api("claim", token="real-payment")
        self.assertEqual((status, result["error"]), (400, "TEST_PURCHASE_REQUIRED"))
        self.assertEqual(self.row(self.player, "gem-wallet")["gem"], 0)
        self.assertEqual(self.api("claim", package=live.CURRENT_PACKAGE)[0], 400)
        self.assertEqual(self.api("claim", identity="existing-dev-player")[0], 503)

    def test_google_linked_new_player_uses_fenced_test_purchase_session(self):
        identity, subject, token = "dev-google-linked", "a" * 64, "g" * 40
        LiveGooglePurchaseApiTests.create_google_identity(self, identity, self.player, subject, token)
        google_request = LiveGooglePurchaseApiTests.google_request.__get__(self)
        status, linked = google_request("/bootstrap", identity, token)
        self.assertEqual(status, 200, linked)
        self.assertTrue(linked["capabilities"]["googlePlayDevParityIap"])
        status, result = google_request("/google-play-iap/claim", identity, token,
            {"purchaseToken": "dev-google-token", "packageName": live.DEV_TEST_PACKAGE})
        self.assertEqual(status, 200, result)
        self.assertEqual((result["gems"], result["gem"], result["consumeState"]), (120, 120, "SETTLED"))

    def test_same_google_account_can_use_ios_shared_wallet_and_replay_apple_purchase(self):
        identity, subject, token = "dev-google-ios", "b" * 64, "g" * 40
        LiveGooglePurchaseApiTests.create_google_identity(self, identity, self.player, subject, token)
        google_request = LiveGooglePurchaseApiTests.google_request.__get__(self)
        self.metadata.update(platform="iOS", build=218536661)
        self.assertEqual(google_request("/bootstrap", identity, token)[0], 426)
        self.metadata["build"] = 218536662
        transaction = SimpleNamespace(environment="Sandbox", bundleId=live.DEV_TEST_PACKAGE,
            appAccountToken=self.player, productId="projects.gems.pouch", type="Consumable",
            transactionId="123456789", quantity=1, revocationDate=None)
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction
        with patch.dict(os.environ, APPLE_IAP_SANDBOX_ENABLED="true"), \
             patch("project_s_apple_iap.make_dev_sandbox_verifier", return_value=Verifier()):
            status, boot = google_request("/bootstrap", identity, token)
            self.assertEqual(status, 200, boot)
            self.assertEqual(boot["state"]["playerId"], self.player)
            self.assertTrue(boot["capabilities"]["appleIapSandbox"])
            self.assertTrue(boot["capabilities"]["googlePlayDevParityIap"])
            claim = {"signedTransaction": "signed", "ledgerMode": True}
            status, first = google_request("/apple-iap/claim", identity, token, claim)
            self.assertEqual(status, 200, first)
            self.assertEqual((first["gems"], first["gem"], first["gemVersion"]), (330, 330, 2))
            status, replay = google_request("/apple-iap/claim", identity, token, claim)
            self.assertEqual((status, replay["replayed"], replay["gem"]), (200, True, 330))
            legacy = {"signedTransaction": "signed", "expectedSnapshotVersion": 0}
            self.assertEqual(google_request("/apple-iap/claim", identity, token, legacy),
                             (409, {"error": "APPLE_IAP_WALLET_MODE_MISMATCH"}))
            self.metadata.update(platform="Android", build=274)
            status, android = google_request("/bootstrap", identity, token)
            self.assertEqual(status, 200, android)
            self.assertEqual(android["economySnapshot"]["wallet"]["purchasedGem"], 330)

    def test_no_ads_owned_on_either_store_is_visible_on_both_platforms(self):
        identity, subject, token = "dev-google-no-ads-ios", "c" * 64, "g" * 40
        LiveGooglePurchaseApiTests.create_google_identity(self, identity, self.player, subject, token)
        google_request = LiveGooglePurchaseApiTests.google_request.__get__(self)
        self.metadata.update(platform="iOS", build=218536662)
        with patch.dict(os.environ, APPLE_IAP_SANDBOX_ENABLED="true"):
            self.ns["TABLE"].put_item(Item={"pk": "player#" + self.player, "sk": "google-no-ads",
                "owned": True, "tokenHashes": {"a" * 64}, "version": 1})
            status, result = google_request("/apple-iap/claim", identity, token, {"entitlementOnly": True})
            self.assertEqual((status, result["owned"]), (200, True))
            self.ns["TABLE"].delete_item(Key={"pk": "player#" + self.player, "sk": "google-no-ads"})
            self.ns["TABLE"].put_item(Item={"pk": "player#" + self.player, "sk": "apple-no-ads",
                "owned": True, "productId": "projects.noads.permanent", "transactionId": "123"})
            self.metadata.update(platform="Android", build=274)
            status, result = google_request("/google-play-iap/status", identity, token,
                {"packageName": live.DEV_TEST_PACKAGE, "productType": "noAds", "entitlementOnly": True})
            self.assertEqual((status, result["owned"]), (200, True))

    def test_marker_preserves_save_contract_when_checkout_switches_are_closed(self):
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED="false"):
            status, boot = self.request("/bootstrap", "parity-dev-player")
            self.assertEqual(status, 200, boot)
            self.assertFalse(boot["capabilities"]["googlePlayDevParityIap"])
            self.assertEqual(boot["liveGemVersion"], 1)
            self.assertEqual(self.api("claim")[0], 503)
            self.ns["progression_game"]().ensure(self.player)
            snapshot = self.ns["economy_snapshot"](self.player, self.ns["get_state"](self.player))
            snapshot = json.loads(json.dumps(snapshot, default=int))
            snapshot["snapshotVersion"] = 0
            payload = {"requestId": uuid4().hex, "expectedSnapshotVersion": 0,
                       "trigger": "ExplicitlyConfigured", "snapshot": snapshot}
            status, result = self.request("/save-all", "parity-dev-player", payload)
            self.assertEqual((status, result["error"]), (422, "PURCHASED_GEM_ACK_REQUIRED"))

    def test_old_snapshot_cannot_win_a_race_with_parity_enrollment(self):
        player = self.old_player
        self.ns["progression_game"]().ensure(player)
        snapshot = self.ns["economy_snapshot"](player, self.ns["get_state"](player))
        snapshot = json.loads(json.dumps(snapshot, default=int))
        snapshot["snapshotVersion"] = 0
        snapshot["wallet"]["gem"] = 999
        payload = {"requestId": uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "ExplicitlyConfigured", "snapshot": snapshot}
        raw, table, raced = self.ns["RAW_DYNAMODB"], self.ns["TABLE"].raw, []
        send = raw.transact_write_items
        def enroll_before_save(**kwargs):
            if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "player-snapshot"
                                 for item in kwargs["TransactItems"]):
                raced.append(True)
                table.put_item(Item={"pk": "player#" + player, "sk": "google-parity-ledger", "mode": "PURCHASE_LEDGER_V1",
                                     "enrollment": "NEW_ACCOUNT", "minimumAndroidBuild": 274})
                table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
            return send(**kwargs)
        with patch.object(raw, "transact_write_items", side_effect=enroll_before_save):
            status, _ = self.request("/save-all", "existing-dev-player", payload)
        self.assertTrue(raced)
        self.assertNotEqual(status, 200)
        self.assertIsNone(self.row(player, "player-snapshot"))
        self.assertNotEqual(self.row(player, "wallet")["gem"], 999)


if __name__ == "__main__":
    unittest.main()
