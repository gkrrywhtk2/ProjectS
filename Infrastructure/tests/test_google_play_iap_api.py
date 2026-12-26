"""Exercise the real development API route with isolated test purchases."""
import json
import os
import unittest
from unittest.mock import patch

import boto3
from moto import mock_aws

import test_account_reset_api as fixture
from test_player_progression import unity_hero_prices
from project_s_google_iap import account_id_for_player, commit_google_test_voided_purchase


@mock_aws
class GooglePlayIapApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        _, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.player = bootstrap["state"]["playerId"]
        self.snapshot = bootstrap["economySnapshot"]
        self.version = self.snapshot.get("snapshotVersion", 0)
        self.snapshot["snapshotVersion"] = self.version
        table = self.ns["TABLE"]
        table.put_item(Item={"pk": "player#" + self.player, "sk": "player-snapshot",
                             "snapshotVersion": self.version, "snapshot": self.snapshot})
        secrets = boto3.client("secretsmanager", region_name="ap-northeast-2")
        secrets.create_secret(Name="test-play-config", SecretString='{"type":"external_account"}')
        self.flags = patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED="true",
                                GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN="test-play-config",
                                GOOGLE_PLAY_IAP_TEST_PLAYER_ID=self.player,
                                GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="false",
                                GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="true")
        self.flags.start()
        self.addCleanup(self.flags.stop)
        self.purchase = {
            "testPurchaseContext": {"fopType": "TEST"},
            "purchaseStateContext": {"purchaseState": "PURCHASED"},
            "obfuscatedExternalAccountId": account_id_for_player(self.player),
            "productLineItem": [{"productId": "projects.gems.handful", "productOfferDetails": {
                "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}],
        }

    def claim(self, token="test-token", identity="iap-test-guest", version=None):
        return self.request("/google-play-iap/claim", identity, {
            "purchaseToken": token, "expectedSnapshotVersion": self.version if version is None else version})

    def test_authorized_test_purchase_is_committed_once(self):
        _, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.assertTrue(bootstrap["capabilities"]["googlePlayIapTest"])
        self.assertEqual(self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"}),
                         (200, {"granted": False}))
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            status, first = self.claim()
            self.assertEqual(status, 200, first)
            self.assertFalse(first["replayed"])
            self.assertEqual(first["snapshot"]["wallet"]["gem"], self.snapshot["wallet"]["gem"] + 120)
            status, second = self.claim()
            self.assertEqual(status, 200, second)
            self.assertTrue(second["replayed"])
            self.assertEqual(second["snapshot"]["wallet"]["gem"], first["snapshot"]["wallet"]["gem"])
        status, checked = self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"})
        self.assertEqual(status, 200, checked)
        self.assertTrue(checked["granted"])
        self.assertFalse(checked["revoked"])
        self.assertEqual(checked["snapshot"]["wallet"]["gem"], self.snapshot["wallet"]["gem"] + 120)

    def test_dev_no_ads_capabilities_follow_test_checkout_without_enabling_live_purchase(self):
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="true"):
            status, opened = self.request("/bootstrap", "iap-test-guest")
            self.assertEqual(status, 200)
            self.assertTrue(opened["capabilities"]["googlePlayDevNoAds"])
            self.assertTrue(opened["capabilities"]["googlePlayDevNoAdsCheckout"])
            self.assertFalse(opened["capabilities"]["googlePlayLiveNoAdsCheckout"])
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="false"):
            status, closed = self.request("/bootstrap", "iap-test-guest")
            self.assertEqual(status, 200)
            self.assertTrue(closed["capabilities"]["googlePlayDevNoAds"])
            self.assertFalse(closed["capabilities"]["googlePlayDevNoAdsCheckout"])

    def test_dev_no_ads_claim_through_guarded_api_grants_and_replays(self):
        purchase = json.loads(json.dumps(self.purchase))
        purchase["productLineItem"][0]["productId"] = "projects.noads.permanent"
        body = {"purchaseToken": "no-ads-test-token", "productType": "noAds",
                "packageName": "com.ninedragonsgames.shootshoothero.dev"}
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="true"), \
                patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            status, first = self.request("/google-play-iap/claim", "iap-test-guest", body)
            self.assertEqual(status, 200, first)
            self.assertTrue(first["owned"])
            self.assertFalse(first["replayed"])
            status, second = self.request("/google-play-iap/claim", "iap-test-guest", body)
            self.assertEqual(status, 200, second)
            self.assertTrue(second["owned"])
            self.assertTrue(second["replayed"])

    def test_dev_no_ads_claim_fails_closed_if_current_account_is_retired_or_withdrawn(self):
        purchase = json.loads(json.dumps(self.purchase))
        purchase["productLineItem"][0]["productId"] = "projects.noads.permanent"
        body = {"purchaseToken": "no-ads-race-token", "productType": "noAds",
                "packageName": "com.ninedragonsgames.shootshoothero.dev"}
        raw = self.ns["RAW_DYNAMODB"]
        original_transact = raw.transact_write_items
        table = self.ns["TABLE"].raw
        for kind in ("retired", "withdrawn"):
            with self.subTest(kind=kind):
                def race(**kwargs):
                    if any(action.get("Put", {}).get("Item", {}).get("sk") == {"S": "google-no-ads"}
                           for action in kwargs["TransactItems"]):
                        item = ({"pk": "retired-player#" + self.player, "sk": "reset"} if kind == "retired"
                                else {"pk": "account-withdrawal#" + self.player, "sk": "state",
                                      "withdrawalStatus": "DELETING"})
                        table.put_item(Item=item)
                    return original_transact(**kwargs)
                with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="true"), \
                        patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase), \
                        patch.object(raw, "transact_write_items", side_effect=race):
                    status, result = self.request("/google-play-iap/claim", "iap-test-guest", body)
                self.assertEqual((status, result.get("error")), (409, "STATE_CONFLICT"))
                self.assertNotIn("Item", table.get_item(Key={"pk": "player#" + self.player, "sk": "google-no-ads"}))
                table.delete_item(Key=({"pk": "retired-player#" + self.player, "sk": "reset"} if kind == "retired"
                                       else {"pk": "account-withdrawal#" + self.player, "sk": "state"}))

    def test_dev_no_ads_restore_does_not_move_ownership_to_another_uid(self):
        purchase = json.loads(json.dumps(self.purchase))
        purchase["productLineItem"][0]["productId"] = "projects.noads.permanent"
        body = {"purchaseToken": "no-ads-restore-token", "productType": "noAds",
                "packageName": "com.ninedragonsgames.shootshoothero.dev"}
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="true",
                        GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true"), \
                patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            self.assertEqual(self.request("/google-play-iap/claim", "iap-test-guest", body)[0], 200)
            status, other = self.request("/bootstrap", "restore-guest")
            self.assertEqual(status, 200, other)
            new_player = other["state"]["playerId"]
            body["restore"] = True
            status, restored = self.request("/google-play-iap/claim", "restore-guest", body)
            self.assertEqual((status, restored.get("error")), (400, "ACCOUNT_MISMATCH"))
            table = self.ns["TABLE"].raw
            self.assertTrue(table.get_item(Key={"pk": "player#" + self.player, "sk": "google-no-ads"})["Item"]["owned"])
            self.assertNotIn("Item", table.get_item(Key={"pk": "player#" + new_player, "sk": "google-no-ads"}))

    def test_dev_uid_no_ads_two_guests_have_independent_entitlements(self):
        from project_s_google_iap import account_id_for_player
        _, other = self.request("/bootstrap", "other-uid-guest")
        friend = other["state"]["playerId"]
        purchase = json.loads(json.dumps(self.purchase))
        purchase["productLineItem"][0]["productId"] = "projects.noads.uid"
        body = {"purchaseToken": "uid-first", "productType": "noAds",
                "packageName": "com.ninedragonsgames.shootshoothero.dev"}
        flags = dict(GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="true",
                     GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true", GOOGLE_UID_NO_ADS_CHECKOUT_ENABLED="true")
        with patch.dict(os.environ, **flags), \
                patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            self.assertTrue(self.request("/bootstrap", "iap-test-guest")[1]["capabilities"]["googleUidNoAdsCheckout"])
            self.assertTrue(self.request("/google-play-iap/claim", "iap-test-guest", body)[1]["owned"])
            self.assertNotIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "player#" + friend, "sk": "google-no-ads"}))
            purchase["obfuscatedExternalAccountId"] = account_id_for_player(friend)
            body["purchaseToken"] = "uid-second"
            self.assertTrue(self.request("/google-play-iap/claim", "other-uid-guest", body)[1]["owned"])
            for player in (self.player, friend):
                self.assertTrue(self.ns["TABLE"].raw.get_item(
                    Key={"pk": "player#" + player, "sk": "google-no-ads"})["Item"]["owned"])

    def test_uid_order_accepted_before_checkout_was_disabled_can_be_settled(self):
        purchase = json.loads(json.dumps(self.purchase))
        purchase["productLineItem"][0]["productId"] = "projects.noads.uid"
        body = {"purchaseToken": "uid-paid-before-disable", "productType": "noAds",
                "packageName": "com.ninedragonsgames.shootshoothero.dev", "restore": False}
        with patch.dict(os.environ, GOOGLE_PLAY_DEV_NO_ADS_CHECKOUT_ENABLED="false",
                        GOOGLE_UID_NO_ADS_CHECKOUT_ENABLED="false"), \
                patch("project_s_google_no_ads._fetch_dev_google_purchase", return_value=purchase):
            capabilities = self.request("/bootstrap", "iap-test-guest")[1]["capabilities"]
            self.assertFalse(capabilities["googlePlayDevNoAdsCheckout"])
            status, first = self.request("/google-play-iap/claim", "iap-test-guest", body)
            self.assertEqual(status, 200, first)
            self.assertTrue(first["owned"])
            self.assertFalse(first["replayed"])
            status, replay = self.request("/google-play-iap/claim", "iap-test-guest", body)
            self.assertEqual(status, 200, replay)
            self.assertTrue(replay["replayed"])

    def test_server_owned_wallet_capability_is_scoped_to_isolated_test_account(self):
        with patch.dict(os.environ, GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="false"):
            _, default = self.request("/bootstrap", "iap-test-guest")
            self.assertFalse(default["capabilities"]["googlePlayTestServerOwnedGem"])
            self.assertFalse(default["capabilities"]["googlePlayIapTest"])
            with patch("project_s_google_iap.fetch_google_purchase") as verify:
                self.assertEqual(self.claim(), (503, {"error": "SERVER_OWNED_GEM_REQUIRED"}))
                verify.assert_not_called()
        with patch.dict(os.environ, GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="true"):
            _, selected = self.request("/bootstrap", "iap-test-guest")
            self.assertTrue(selected["capabilities"]["googlePlayTestServerOwnedGem"])
            _, other = self.request("/bootstrap", "other-guest")
            self.assertFalse(other["capabilities"]["googlePlayTestServerOwnedGem"])
            self.assertFalse(other["capabilities"].get("googlePlayTestHeroPriceCheck"))
            with patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED="false"):
                _, disabled = self.request("/bootstrap", "iap-test-guest")
                self.assertTrue(disabled["capabilities"]["googlePlayTestServerOwnedGem"])
                self.assertFalse(disabled["capabilities"].get("googlePlayTestHeroPriceCheck"))

    def test_all_development_players_receive_persistent_authority_and_test_capabilities(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true",
                        GOOGLE_PLAY_IAP_TEST_PLAYER_ID="", APPLE_IAP_SANDBOX_ENABLED="true"):
            ids = []
            for identity in ("iap-test-guest", "all-players-other-guest"):
                status, bootstrap = self.request("/bootstrap", identity)
                self.assertEqual(status, 200, bootstrap)
                ids.append(bootstrap["state"]["playerId"])
                for capability in ("googlePlayTestServerOwnedGem", "googlePlayIapTest",
                                   "googlePlayTestHeroPurchase", "googlePlayTestHeroPriceCheck", "googlePlayTestEnergyPurchase"):
                    self.assertTrue(bootstrap["capabilities"][capability], capability)
                self.assertFalse(bootstrap["capabilities"]["appleIapSandbox"])
                marker = self.ns["TABLE"].get_item(Key={"pk": "player#" + ids[-1], "sk": "gem-authority"})
                self.assertEqual(marker["Item"]["mode"], "SERVER_OWNED_GEM_TEST_V1")
            self.assertNotEqual(*ids)
            with patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED="false"):
                _, disabled = self.request("/bootstrap", "all-players-other-guest")
                self.assertTrue(disabled["capabilities"]["googlePlayTestServerOwnedGem"])
                self.assertFalse(disabled["capabilities"]["googlePlayIapTest"])
            with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
                self.assertFalse(self.ns["google_play_test_player_enabled"](ids[0]))
                self.assertFalse(self.ns["google_play_test_server_owned_gem"](ids[0]))

    def test_all_players_requires_protection_before_activating_new_wallet(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true",
                        GOOGLE_PLAY_IAP_TEST_PLAYER_ID="", GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="false"):
            status, bootstrap = self.request("/bootstrap", "unprotected-guest")
            self.assertEqual(status, 200, bootstrap)
            self.assertFalse(bootstrap["capabilities"]["googlePlayTestServerOwnedGem"])
            self.assertFalse(bootstrap["capabilities"]["googlePlayIapTest"])
            self.assertEqual(self.request("/google-play-iap/claim", "unprotected-guest", {
                "purchaseToken": "unprotected-token", "expectedSnapshotVersion": 0}),
                (503, {"error": "SERVER_OWNED_GEM_REQUIRED"}))

    def test_all_players_test_purchases_are_account_bound_and_granted_once(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true", GOOGLE_PLAY_IAP_TEST_PLAYER_ID=""):
            accounts = []
            for identity in ("iap-test-guest", "all-players-purchaser"):
                status, bootstrap = self.request("/bootstrap", identity)
                self.assertEqual(status, 200, bootstrap)
                player = bootstrap["state"]["playerId"]
                self.ns["progression_game"]().ensure(player)
                status, bootstrap = self.request("/bootstrap", identity)
                self.assertEqual(status, 200, bootstrap)
                snapshot = bootstrap["economySnapshot"]
                status, saved = self.request("/save-all", identity, {
                    "requestId": "presave-" + identity,
                    "expectedSnapshotVersion": snapshot.get("snapshotVersion", 0),
                    "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
                self.assertEqual(status, 200, saved)
                accounts.append((identity, player, saved["snapshot"], saved["snapshotVersion"]))

            for index, (identity, player, snapshot, version) in enumerate(accounts):
                token = "all-player-purchase-" + str(index)
                purchase = json.loads(json.dumps(self.purchase))
                purchase["obfuscatedExternalAccountId"] = account_id_for_player(player)
                body = {"purchaseToken": token, "expectedSnapshotVersion": version}
                with patch("project_s_google_iap.fetch_google_purchase", return_value=purchase):
                    status, first = self.request("/google-play-iap/claim", identity, body)
                    self.assertEqual(status, 200, first)
                    status, replay = self.request("/google-play-iap/claim", identity, body)
                    self.assertEqual(status, 200, replay)
                    self.assertFalse(first["replayed"])
                    self.assertTrue(replay["replayed"])
                    self.assertEqual(first["snapshot"]["wallet"]["gem"], snapshot["wallet"]["gem"] + 120)
                    self.assertEqual(replay["snapshot"]["wallet"]["gem"], first["snapshot"]["wallet"]["gem"])
                    other_identity = accounts[1 - index][0]
                    self.assertNotEqual(self.request("/google-play-iap/claim", other_identity, body)[0], 200)

    def test_all_players_still_rejects_non_test_google_purchase(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS="true", GOOGLE_PLAY_IAP_TEST_PLAYER_ID=""):
            status, bootstrap = self.request("/bootstrap", "real-payment-guest")
            self.assertEqual(status, 200, bootstrap)
            player = bootstrap["state"]["playerId"]
            purchase = json.loads(json.dumps(self.purchase))
            purchase["obfuscatedExternalAccountId"] = account_id_for_player(player)
            purchase.pop("testPurchaseContext")
            with patch("project_s_google_iap.fetch_google_purchase", return_value=purchase):
                self.assertEqual(self.request("/google-play-iap/claim", "real-payment-guest", {
                    "purchaseToken": "real-payment", "expectedSnapshotVersion": 0}),
                    (400, {"error": "TEST_CARD_REQUIRED"}))
            wallet = self.ns["TABLE"].get_item(Key={"pk": "player#" + player, "sk": "wallet"})["Item"]
            self.assertEqual(wallet["gem"], bootstrap["economySnapshot"]["wallet"]["gem"])

    def test_server_owned_wallet_api_refuses_client_grant_but_accepts_verified_purchase(self):
        with patch.dict(os.environ, GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="true"):
            self.ns["progression_game"]().ensure(self.player)
            self.snapshot = json.loads(json.dumps(self.ns["economy_snapshot"](self.player), default=int))
            body = {"requestId": "local-gem-invention", "expectedSnapshotVersion": self.version,
                    "trigger": "ExplicitlyConfigured", "snapshot": json.loads(json.dumps(self.snapshot))}
            body["snapshot"]["wallet"]["gem"] += 120
            self.assertEqual(self.request("/save-all", "iap-test-guest", body),
                             (409, {"error": "SERVER_OWNED_GEM_CONFLICT"}))
            # The Unity purchase flow durably pre-saves its current snapshot
            # before asking the server to verify and grant the purchase.
            body.update(requestId="purchase-presave", snapshot=self.snapshot)
            status, presaved = self.request("/save-all", "iap-test-guest", body)
            self.assertEqual(status, 200, presaved)
            self.version = presaved["snapshotVersion"]
            with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
                status, committed = self.claim()
            self.assertEqual(status, 200, committed)
            body.update(requestId="save-after-verified-purchase", expectedSnapshotVersion=committed["snapshot"]["snapshotVersion"],
                        snapshot=committed["snapshot"])
            status, saved = self.request("/save-all", "iap-test-guest", body)
            self.assertEqual(status, 200, saved)
            self.assertEqual(saved["snapshot"]["wallet"]["gem"], self.snapshot["wallet"]["gem"] + 120)

    def test_account_reset_retires_test_authority_without_leaking_it_to_new_guest(self):
        table = self.ns["TABLE"]
        key = {"pk": "player#" + self.player, "sk": "gem-authority"}
        with patch.dict(os.environ, GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="true"):
            _, old = self.request("/bootstrap", "iap-test-guest")
            self.assertTrue(old["capabilities"]["googlePlayTestServerOwnedGem"])
            self.assertEqual(table.get_item(Key=key)["Item"]["mode"], "SERVER_OWNED_GEM_TEST_V1")
            fixture.AccountResetApiTests.reset(self, "iap-test-guest", self.player)
            self.assertNotIn("Item", table.get_item(Key=key))
            self.assertEqual(self.request("/bootstrap", "iap-test-guest")[0], 403)
            _, new = self.request("/bootstrap", "iap-new-guest")
            self.assertNotEqual(new["state"]["playerId"], self.player)
            self.assertFalse(new["capabilities"]["googlePlayTestServerOwnedGem"])

    def test_legacy_apple_sandbox_does_not_mutate_google_test_wallet(self):
        with patch.dict(os.environ, APPLE_IAP_SANDBOX_ENABLED="true"):
            _, bootstrap = self.request("/bootstrap", "iap-test-guest")
            self.assertTrue(bootstrap["capabilities"]["googlePlayTestServerOwnedGem"])
            self.assertFalse(bootstrap["capabilities"]["appleIapSandbox"])
            self.assertEqual(self.request("/apple-iap/claim", "iap-test-guest", {
                "signedTransaction": "unused", "expectedSnapshotVersion": self.version}),
                (503, {"error": "APPLE_IAP_UNAVAILABLE_FOR_TEST_WALLET"}))
            self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                             self.snapshot["wallet"]["gem"])

    def test_isolated_test_hero_purchase_api_charges_once_and_excludes_other_accounts(self):
        table = self.ns["TABLE"]
        self.ns["progression_game"]().ensure(self.player)
        key = {"pk": "player#" + self.player, "sk": "wallet"}
        wallet = table.get_item(Key=key)["Item"]
        price = unity_hero_prices()["hero_cozic"]
        wallet["gem"] = price + 600
        table.put_item(Item=wallet)
        status, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.assertEqual(status, 200)
        self.assertTrue(bootstrap["capabilities"]["googlePlayTestHeroPurchase"])
        self.assertTrue(bootstrap["capabilities"]["googlePlayTestHeroPriceCheck"])
        snapshot = bootstrap["economySnapshot"]
        status, saved = self.request("/save-all", "iap-test-guest", {
            "requestId": "hero-test-presave", "expectedSnapshotVersion": self.version,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        self.assertEqual(status, 200, saved)
        snapshot = saved["snapshot"]
        body = {"command": "PurchaseHeroTest", "requestId": "hero-test-1", "heroId": "hero_cozic",
                "contentVersion": self.ns["HERO_CONTENT_VERSION"], "expectedGemCost": price,
                "expectedSnapshotVersion": snapshot["snapshotVersion"],
                "expectedWalletVersion": snapshot["wallet"]["version"],
                "expectedHeroVersion": snapshot["heroes"]["version"]}
        status, result = self.request("/commands", "iap-test-guest", body)
        self.assertEqual(status, 200, result)
        self.assertEqual((result["gemCost"], result["snapshot"]["wallet"]["gem"]), (price, 600))
        self.assertTrue(next(h for h in result["snapshot"]["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
        status, replay = self.request("/commands", "iap-test-guest", body)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshot"]["wallet"]["gem"], 600)
        tampered = json.loads(json.dumps(result["snapshot"]))
        next(h for h in tampered["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"] = False
        self.assertEqual(self.request("/save-all", "iap-test-guest", {
            "requestId": "hero-ownership-tamper", "expectedSnapshotVersion": tampered["snapshotVersion"],
            "trigger": "ExplicitlyConfigured", "snapshot": tampered}),
            (409, {"error": "SERVER_OWNED_HERO_CONFLICT"}))
        self.assertEqual(self.request("/commands", "other-guest", body)[0], 503)

    def test_one_pack_energy_purchase_and_refund_leaves_negative_100(self):
        self.ns["progression_game"]().ensure(self.player)
        status, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.assertEqual(status, 200)
        self.assertTrue(bootstrap["capabilities"]["googlePlayTestEnergyPurchase"])
        snapshot = bootstrap["economySnapshot"]
        status, saved = self.request("/save-all", "iap-test-guest", {
            "requestId": "energy-test-presave", "expectedSnapshotVersion": self.version,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        self.assertEqual(status, 200, saved)
        self.version = saved["snapshotVersion"]
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            status, granted = self.claim()
        self.assertEqual(status, 200, granted)
        self.assertEqual(granted["snapshot"]["wallet"]["gem"], 120)
        before = granted["snapshot"]
        request = {"command": "PurchaseEnergyTest", "requestId": "energy-test-1",
                   "expectedSnapshotVersion": before["snapshotVersion"],
                   "expectedWalletVersion": before["wallet"]["version"],
                   "expectedResourceVersion": before["resources"]["version"]}
        status, energy = self.request("/commands", "iap-test-guest", request)
        self.assertEqual(status, 200, energy)
        self.assertEqual((energy["gemCost"], energy["energyGranted"], energy["snapshot"]["wallet"]["gem"]), (100, 20, 20))
        self.assertEqual(energy["snapshot"]["resources"]["energy"], before["resources"]["energy"] + 20)
        status, replay = self.request("/commands", "iap-test-guest", request)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay["replayed"])
        tampered = json.loads(json.dumps(energy["snapshot"]))
        tampered["resources"]["energyPurchasesToday"] = 0
        self.assertEqual(self.request("/save-all", "iap-test-guest", {
            "requestId": "energy-counter-tamper", "expectedSnapshotVersion": tampered["snapshotVersion"],
            "trigger": "ExplicitlyConfigured", "snapshot": tampered}),
            (409, {"error": "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT"}))
        void = {"purchaseToken": "test-token", "voidedTimeMillis": "1770000000000"}
        result = commit_google_test_voided_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase=void, now=1_790_000_000, guard_snapshot_aggregates=True)
        self.assertEqual(result["status"], "revoked")
        self.assertEqual(commit_google_test_voided_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase=void, now=1_790_000_001, guard_snapshot_aggregates=True)["status"], "replayed")
        status, checked = self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"})
        self.assertEqual(status, 200, checked)
        self.assertTrue(checked["granted"])
        self.assertTrue(checked["revoked"])
        self.assertEqual(checked["snapshot"]["wallet"]["gem"], -100)
        _, latest = self.request("/bootstrap", "iap-test-guest")
        self.assertEqual(latest["economySnapshot"]["wallet"]["gem"], -100)
        self.assertEqual(latest["economySnapshot"]["resources"]["energy"], before["resources"]["energy"] + 20)

    def test_refund_before_test_energy_purchase_yields_durable_final_rejection(self):
        self.ns["progression_game"]().ensure(self.player)
        _, bootstrap = self.request("/bootstrap", "iap-test-guest")
        status, saved = self.request("/save-all", "iap-test-guest", {
            "requestId": "energy-refund-race-presave", "expectedSnapshotVersion": self.version,
            "trigger": "ExplicitlyConfigured", "snapshot": bootstrap["economySnapshot"]})
        self.assertEqual(status, 200, saved)
        self.version = saved["snapshotVersion"]
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            status, granted = self.claim()
        self.assertEqual(status, 200, granted)
        before = granted["snapshot"]
        request = {"command": "PurchaseEnergyTest", "requestId": "energy-refund-race",
                   "expectedSnapshotVersion": before["snapshotVersion"],
                   "expectedWalletVersion": before["wallet"]["version"],
                   "expectedResourceVersion": before["resources"]["version"]}
        result = commit_google_test_voided_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase={"purchaseToken": "test-token", "voidedTimeMillis": "1770000000000"},
            now=1_790_000_000, guard_snapshot_aggregates=True)
        self.assertEqual(result["status"], "revoked")
        for _ in range(2):
            self.assertEqual(self.request("/commands", "iap-test-guest", request),
                             (409, {"error": "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT"}))
        self.assertEqual(self.request("/commands", "other-guest", request)[0], 503)
        _, latest = self.request("/bootstrap", "iap-test-guest")
        self.assertEqual(latest["economySnapshot"]["wallet"]["gem"], 0)
        self.assertEqual(latest["economySnapshot"]["resources"]["energy"], before["resources"]["energy"])

    def test_status_is_account_scoped_and_validates_token(self):
        self.assertEqual(self.request("/google-play-iap/status", "other-guest", {"purchaseToken": "test-token"})[0], 503)
        self.assertEqual(self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "bad token"}),
                         (400, {"error": "PURCHASE_TOKEN_INVALID"}))
        self.assertEqual(self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token", "other": 1})[0], 400)

    def test_disabled_wrong_player_and_non_test_payment_do_not_grant(self):
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase) as verify:
            self.assertEqual(self.claim(identity="other-guest")[0], 503)
            verify.assert_not_called()
            with patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED="false"):
                self.assertEqual(self.claim()[0], 503)
            self.purchase.pop("testPurchaseContext")
            self.assertEqual(self.claim(), (400, {"error": "TEST_CARD_REQUIRED"}))
        self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         self.snapshot["wallet"]["gem"])

    def test_pending_and_snapshot_conflict_never_grant(self):
        self.purchase["purchaseStateContext"]["purchaseState"] = "PENDING"
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim(), (409, {"error": "PAYMENT_PENDING"}))
            self.purchase["purchaseStateContext"]["purchaseState"] = "PURCHASED"
            self.assertEqual(self.claim(version=self.version + 1), (409, {"error": "SNAPSHOT_CONFLICT"}))

    def test_cancelled_test_purchase_is_final_only_after_durable_grant_fence(self):
        self.purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            for _ in range(2):
                self.assertEqual(self.claim(), (409, {"error": "PURCHASE_FINAL_CANCELLED"}))
            self.purchase["purchaseStateContext"]["purchaseState"] = "PURCHASED"
            self.assertEqual(self.claim(), (409, {"error": "PURCHASE_FINAL_CANCELLED"}))
        self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         self.snapshot["wallet"]["gem"])
        self.assertEqual(self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"}),
                         (200, {"granted": False}))

    def test_cancellation_after_grant_does_not_claim_final_cancellation(self):
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim()[0], 200)
            self.purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
            self.assertEqual(self.claim(), (409, {"error": "PURCHASE_ALREADY_GRANTED"}))
        self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         self.snapshot["wallet"]["gem"] + 120)

    def test_cancellation_cannot_fence_another_account_purchase(self):
        self.purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
        self.purchase["obfuscatedExternalAccountId"] = account_id_for_player("a9625a33-8b3f-4f3b-a986-03ec0b692dbc")
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim(), (400, {"error": "ACCOUNT_MISMATCH"}))

    def test_recorded_void_before_grant_is_a_durable_final_cancellation(self):
        _, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.assertTrue(bootstrap["capabilities"]["googlePlayTestServerOwnedGem"])
        outcome = commit_google_test_voided_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase={"purchaseToken": "test-token", "voidedTimeMillis": "1770000000000"},
            now=1_790_000_000, guard_snapshot_aggregates=True)
        self.assertEqual(outcome["status"], "unmatched")
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            for _ in range(2):
                self.assertEqual(self.claim(), (409, {"error": "PURCHASE_FINAL_CANCELLED"}))
        self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         self.snapshot["wallet"]["gem"])

    def test_void_does_not_become_final_without_verified_tombstone(self):
        from project_s_google_iap import GooglePurchaseRejected
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase), \
             patch("project_s_google_iap.commit_google_test_grant", side_effect=GooglePurchaseRejected("PURCHASE_VOIDED")):
            self.assertEqual(self.claim(), (409, {"error": "STATE_CONFLICT"}))
        self.assertEqual(self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         self.snapshot["wallet"]["gem"])

    def test_void_resolution_preserves_receipt_if_grant_won_the_race(self):
        from project_s_google_iap import GooglePurchaseRejected
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim()[0], 200)
            with patch("project_s_google_iap.commit_google_test_grant", side_effect=GooglePurchaseRejected("PURCHASE_VOIDED")):
                self.assertEqual(self.claim(), (409, {"error": "PURCHASE_ALREADY_GRANTED"}))
        status, checked = self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"})
        self.assertEqual(status, 200, checked)
        self.assertTrue(checked["granted"])
        self.assertEqual(checked["snapshot"]["wallet"]["gem"], self.snapshot["wallet"]["gem"] + 120)

    def test_void_finality_never_accepts_unverified_other_account_or_paid_card(self):
        _, bootstrap = self.request("/bootstrap", "iap-test-guest")
        self.assertTrue(bootstrap["capabilities"]["googlePlayTestServerOwnedGem"])
        self.assertEqual(commit_google_test_voided_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase={"purchaseToken": "test-token", "voidedTimeMillis": "1770000000000"},
            now=1_790_000_000, guard_snapshot_aggregates=True)["status"], "unmatched")
        self.purchase["obfuscatedExternalAccountId"] = account_id_for_player("a9625a33-8b3f-4f3b-a986-03ec0b692dbc")
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim(), (400, {"error": "ACCOUNT_MISMATCH"}))
            self.purchase["obfuscatedExternalAccountId"] = account_id_for_player(self.player)
            self.purchase.pop("testPurchaseContext")
            self.assertEqual(self.claim(), (400, {"error": "TEST_CARD_REQUIRED"}))

    def test_purchase_rejects_an_independent_aggregate_change(self):
        self.ns["progression_game"]().ensure(self.player)
        snapshot = json.loads(json.dumps(self.ns["economy_snapshot"](self.player), default=int))
        status, saved = self.request("/save-all", "iap-test-guest", {
            "requestId": "pre-save-before-purchase", "expectedSnapshotVersion": self.version,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        self.assertEqual(status, 200, saved)
        self.version = saved["snapshotVersion"]
        table = self.ns["TABLE"]
        key = {"pk": "player#" + self.player, "sk": "hero-state"}
        heroes = table.get_item(Key=key)["Item"]
        heroes["version"] += 1
        table.put_item(Item=heroes)
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim(), (409, {"error": "SNAPSHOT_AGGREGATE_CONFLICT"}))
        self.assertEqual(table.get_item(Key={"pk": "player#" + self.player, "sk": "wallet"})["Item"]["gem"],
                         snapshot["wallet"]["gem"])

    def test_grant_status_holds_if_independent_aggregate_changed(self):
        with patch("project_s_google_iap.fetch_google_purchase", return_value=self.purchase):
            self.assertEqual(self.claim()[0], 200)
        table = self.ns["TABLE"]
        key = {"pk": "player#" + self.player, "sk": "hero-state"}
        heroes = table.get_item(Key=key)["Item"]
        heroes["version"] += 1
        table.put_item(Item=heroes)
        self.assertEqual(self.request("/google-play-iap/status", "iap-test-guest", {"purchaseToken": "test-token"}),
                         (409, {"error": "SNAPSHOT_AGGREGATE_CONFLICT"}))

    def test_obsolete_startup_refund_route_is_not_exposed(self):
        with patch.dict(os.environ, GOOGLE_PLAY_REFUND_AT_STARTUP_ENABLED="true"):
            _, bootstrap = self.request("/bootstrap", "iap-test-guest")
            self.assertNotIn("googlePlayRefundAtStartup", bootstrap["capabilities"])
            self.assertEqual(self.request("/google-play-iap/apply-pending-voids", "iap-test-guest", {
                "requestId": "startup-1", "expectedSnapshotVersion": self.version}),
                (404, {"error": "route_not_found"}))


if __name__ == "__main__":
    unittest.main()
