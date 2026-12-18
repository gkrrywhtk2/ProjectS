"""Exercise the DEV Apple Sandbox routes with a stub signed-transaction verifier."""
import os
import time
import unittest
from types import SimpleNamespace
from unittest.mock import patch

from moto import mock_aws
import test_account_reset_api as fixture


@mock_aws
class AppleIapApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        _, bootstrap = self.request("/bootstrap", "ios-test-guest")
        self.player = bootstrap["state"]["playerId"]
        snapshot = bootstrap["economySnapshot"]
        self.version = snapshot.get("snapshotVersion", 0)
        snapshot["snapshotVersion"] = self.version
        self.ns["TABLE"].put_item(Item={"pk": "player#" + self.player, "sk": "player-snapshot",
                                       "snapshotVersion": self.version, "snapshot": snapshot})
        self.transaction = SimpleNamespace(environment="Sandbox", bundleId="com.ninedragonsgames.shootshoothero.dev",
            appAccountToken=self.player, productId="projects.gems.pouch", type="Consumable",
            transactionId="123456", quantity=1, revocationDate=None)
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction
        self.verifier = patch("project_s_apple_iap.make_dev_sandbox_verifier", return_value=Verifier())
        self.flags = patch.dict(os.environ, APPLE_IAP_SANDBOX_ENABLED="true")
        self.verifier.start()
        self.flags.start()
        self.addCleanup(self.verifier.stop)
        self.addCleanup(self.flags.stop)

    def test_consumable_status_claim_and_replay_share_one_receipt(self):
        status_body = {"signedTransaction": "signed", "statusOnly": True}
        claim = {"signedTransaction": "signed", "expectedSnapshotVersion": self.version}
        status, initial = self.request("/apple-iap/claim", "ios-test-guest", status_body)
        self.assertEqual((status, initial["granted"], initial["gems"]), (200, False, 330))
        status, first = self.request("/apple-iap/claim", "ios-test-guest", claim)
        self.assertEqual(status, 200, first)
        self.assertFalse(first["replayed"])
        status, replay = self.request("/apple-iap/claim", "ios-test-guest", claim)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay["replayed"])
        status, checked = self.request("/apple-iap/claim", "ios-test-guest", status_body)
        self.assertEqual((status, checked["granted"], checked["snapshot"]["wallet"]["gem"]),
                         (200, True, first["snapshot"]["wallet"]["gem"]))

    def test_no_ads_entitlement_stays_account_scoped(self):
        self.transaction.type = "Non-Consumable"
        self.transaction.productId = "projects.noads.permanent"
        request = {"signedTransaction": "signed", "productType": "noAds"}
        status, before = self.request("/apple-iap/claim", "ios-test-guest", {"entitlementOnly": True})
        self.assertEqual((status, before["owned"]), (200, False))
        status, first = self.request("/apple-iap/claim", "ios-test-guest", request)
        self.assertEqual((status, first["owned"], first["replayed"]), (200, True, False))
        status, second = self.request("/apple-iap/claim", "ios-test-guest", request)
        self.assertEqual((status, second["owned"], second["replayed"]), (200, True, True))
        _, other = self.request("/bootstrap", "other-guest")
        status, denied = self.request("/apple-iap/claim", "other-guest", request)
        self.assertEqual((status, denied["error"]), (400, "ACCOUNT_MISMATCH"))
        self.assertFalse(self.request("/apple-iap/claim", "other-guest", {"entitlementOnly": True})[1]["owned"])

    def test_uid_no_ads_two_guests_require_separate_verified_transactions(self):
        _, other = self.request("/bootstrap", "other-guest")
        other_player = other["state"]["playerId"]
        self.transaction.productId = "projects.noads.uid"
        request = {"signedTransaction": "signed", "productType": "noAds"}
        self.assertFalse(self.request("/bootstrap", "ios-test-guest")[1]["capabilities"]["appleUidNoAdsCheckout"])
        with patch.dict(os.environ, APPLE_UID_NO_ADS_CHECKOUT_ENABLED="true"):
            self.assertTrue(self.request("/bootstrap", "ios-test-guest")[1]["capabilities"]["appleUidNoAdsCheckout"])
            status, first = self.request("/apple-iap/claim", "ios-test-guest", request)
            self.assertEqual((status, first["owned"]), (200, True))
            self.assertFalse(self.request("/apple-iap/claim", "other-guest", {"entitlementOnly": True})[1]["owned"])
            self.transaction.appAccountToken = other_player
            self.transaction.transactionId = "123457"
            status, second = self.request("/apple-iap/claim", "other-guest", request)
            self.assertEqual((status, second["owned"]), (200, True))
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", {"entitlementOnly": True})[1]["owned"])

    def test_unauthenticated_wrong_or_live_requests_fail_closed(self):
        request = {"signedTransaction": "signed", "productType": "noAds"}
        self.assertNotEqual(self.request("/apple-iap/claim", None, request)[0], 200)
        self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", {"entitlementOnly": False})[0], 400)
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", request)[0], 503)

    def test_snapshot_conflict_does_not_grant_and_can_retry_with_new_version(self):
        claim = {"signedTransaction": "signed", "expectedSnapshotVersion": self.version + 1}
        self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", claim),
                         (409, {"error": "SNAPSHOT_CONFLICT"}))
        claim["expectedSnapshotVersion"] = self.version
        self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", claim)[0], 200)

    def test_live_testflight_is_explicitly_scoped_and_sandbox_only(self):
        _, other = self.request("/bootstrap", "other-test-guest")
        other_player = other["state"]["playerId"]
        for player in (self.player, other_player):
            self.ns["TABLE"].put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["client_metadata_from_event"] = lambda _: dict(platform="iOS", version="1.0.9", build=1,
            environment="live", deviceModel="test", region="ap-northeast-2")
        self.transaction.bundleId = "com.komopirates.shootshoothero"
        self.transaction.productId = "projects.ios.gems.pouch"
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction
        approval_key = lambda player: {"pk": "apple-testflight-player#" + player, "sk": "approval"}
        self.ns["TABLE"].raw.put_item(Item={**approval_key(self.player), "playerId": self.player,
            "status": "ACTIVE", "expiresAt": int(time.time()) + 3600})
        with patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=Verifier()), \
             patch.dict(os.environ, APPLE_IAP_LIVE_SANDBOX_ENABLED="true"):
            status, bootstrap = self.request("/bootstrap", "ios-test-guest")
            self.assertEqual(status, 200, bootstrap)
            self.assertTrue(bootstrap["capabilities"]["appleIapLiveSandbox"])
            _, other_bootstrap = self.request("/bootstrap", "other-test-guest")
            self.assertFalse(other_bootstrap["capabilities"]["appleIapSandbox"])
            claim = {"signedTransaction": "signed", "ledgerMode": True}
            self.assertEqual(self.request("/apple-iap/claim", "other-test-guest", claim)[0], 503)
            status, result = self.request("/apple-iap/claim", "ios-test-guest", claim)
            self.assertEqual((status, result.get("productId"), result.get("gem")), (200, "projects.gems.pouch", 330))
            _, replay = self.request("/apple-iap/claim", "ios-test-guest", claim)
            self.assertEqual((replay["replayed"], replay["gem"]), (True, 330))
            self.transaction.transactionId = "123457"
            table = self.ns["TABLE"].raw
            class RevokingVerifier:
                def verify_and_decode_signed_transaction(self, signed):
                    table.update_item(Key=approval_key(transaction.appAccountToken), UpdateExpression="SET #s = :revoked",
                        ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":revoked": "REVOKED"})
                    return transaction
            with patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=RevokingVerifier()):
                status, rejected = self.request("/apple-iap/claim", "ios-test-guest", claim)
                self.assertEqual((status, rejected.get("error")), (409, "STATE_CONFLICT"))
            wallet = table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
            self.assertEqual(wallet["gem"], 330)
            table.update_item(Key=approval_key(self.player), UpdateExpression="SET #s = :active",
                ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":active": "ACTIVE"})
            self.transaction.environment = "Production"
            self.transaction.transactionId = "999999"
            self.assertNotEqual(self.request("/apple-iap/claim", "ios-test-guest", claim)[0], 200)
            self.transaction.environment = "Sandbox"
            self.transaction.type = "Non-Consumable"
            self.transaction.productId = "projects.ios.noads.permanent"
            status, no_ads = self.request("/apple-iap/claim", "ios-test-guest",
                {"signedTransaction": "signed", "productType": "noAds"})
            self.assertEqual((status, no_ads.get("owned"), no_ads.get("productId")), (200, True, "projects.noads.permanent"))
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", {"entitlementOnly": True})[1]["owned"])
            self.ns["client_metadata_from_event"] = lambda _: dict(platform="Android", environment="live", build=1, version="1.0.9")
            self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", claim)[0], 503)
            self.ns["client_metadata_from_event"] = lambda _: dict(platform="iOS", environment="live", build=1,
                version="1.0.9", deviceModel="test", region="ap-northeast-2")
            self.ns["TABLE"].raw.put_item(Item={**approval_key(other_player), "playerId": other_player,
                "status": "ACTIVE", "expiresAt": int(time.time()) + 3600})
            _, other_bootstrap = self.request("/bootstrap", "other-test-guest")
            self.assertTrue(other_bootstrap["capabilities"]["appleIapLiveSandbox"])
            self.ns["TABLE"].raw.update_item(Key=approval_key(other_player), UpdateExpression="SET #s = :revoked",
                ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":revoked": "REVOKED"})
            self.assertEqual(self.request("/apple-iap/claim", "other-test-guest", claim)[0], 503)
            self.ns["TABLE"].raw.update_item(Key=approval_key(other_player), UpdateExpression="SET #s = :active, expiresAt = :past",
                ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":active": "ACTIVE", ":past": int(time.time()) - 1})
            self.assertEqual(self.request("/apple-iap/claim", "other-test-guest", claim)[0], 503)

    def test_live_testflight_all_players_policy_preserves_sandbox_and_atomic_revocation(self):
        _, other = self.request("/bootstrap", "other-test-guest")
        other_player = other["state"]["playerId"]
        for player in (self.player, other_player):
            self.ns["TABLE"].put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["client_metadata_from_event"] = lambda _: dict(platform="iOS", version="1.0.9", build=1,
            environment="live", deviceModel="test", region="ap-northeast-2")
        self.transaction.bundleId = "com.komopirates.shootshoothero"
        self.transaction.productId = "projects.ios.gems.pouch"
        transaction = self.transaction
        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction
        table = self.ns["TABLE"].raw
        policy = {"pk": "apple-testflight-policy#all", "sk": "approval"}
        with patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=Verifier()), \
             patch.dict(os.environ, APPLE_IAP_LIVE_SANDBOX_ENABLED="true"):
            self.assertFalse(self.request("/bootstrap", "other-test-guest")[1]["capabilities"]["appleIapSandbox"])
            table.put_item(Item={**policy, "scope": "ALL", "status": "ACTIVE", "expiresAt": int(time.time()) + 3600})
            for identity in ("ios-test-guest", "other-test-guest"):
                self.assertTrue(self.request("/bootstrap", identity)[1]["capabilities"]["appleIapLiveSandbox"])
            claim = {"signedTransaction": "signed", "ledgerMode": True}
            self.assertEqual(self.request("/apple-iap/claim", "ios-test-guest", claim)[0], 200)
            self.transaction.appAccountToken = other_player
            self.transaction.transactionId = "123457"
            status, result = self.request("/apple-iap/claim", "other-test-guest", claim)
            self.assertEqual((status, result.get("gem")), (200, 330))
            self.transaction.transactionId = "123458"
            class RevokingVerifier:
                def verify_and_decode_signed_transaction(self, signed):
                    table.update_item(Key=policy, UpdateExpression="SET #s = :revoked",
                        ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":revoked": "REVOKED"})
                    return transaction
            with patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=RevokingVerifier()):
                status, rejected = self.request("/apple-iap/claim", "other-test-guest", claim)
            self.assertEqual((status, rejected.get("error")), (409, "STATE_CONFLICT"))
            self.assertEqual(table.get_item(Key={"pk": "player#" + other_player, "sk": "gem-wallet"})["Item"]["gem"], 330)
            self.assertFalse(self.request("/bootstrap", "other-test-guest")[1]["capabilities"]["appleIapSandbox"])
            table.update_item(Key=policy, UpdateExpression="SET #s = :active, expiresAt = :expired",
                ExpressionAttributeNames={"#s": "status"},
                ExpressionAttributeValues={":active": "ACTIVE", ":expired": int(time.time()) - 1})
            self.assertFalse(self.request("/bootstrap", "other-test-guest")[1]["capabilities"]["appleIapSandbox"])
            table.update_item(Key=policy, UpdateExpression="SET expiresAt = :future",
                ExpressionAttributeValues={":future": int(time.time()) + 3600})
            self.transaction.environment = "Production"
            self.assertNotEqual(self.request("/apple-iap/claim", "other-test-guest", claim)[0], 200)
            self.transaction.environment = "Sandbox"
            self.ns["client_metadata_from_event"] = lambda _: dict(platform="Android", environment="live", build=1, version="1.0.9")
            self.assertEqual(self.request("/apple-iap/claim", "other-test-guest", claim)[0], 503)

    def test_live_production_grant_and_sandbox_have_distinct_verified_paths(self):
        from appstoreserverlibrary.signed_data_verifier import VerificationException, VerificationStatus
        from project_s_apple_iap import LIVE_BUNDLE
        table = self.ns["TABLE"].raw
        table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["client_metadata_from_event"] = lambda _: dict(platform="iOS", version="1.0.9", build=1,
            environment="live", deviceModel="test", region="ap-northeast-2")
        self.transaction.bundleId = LIVE_BUNDLE
        self.transaction.productId = "projects.ios.gems.pouch"
        self.transaction.environment = "Production"
        transaction = self.transaction
        class ProductionVerifier:
            def verify_and_decode_signed_transaction(self, signed):
                if transaction.environment != "Production":
                    raise VerificationException(VerificationStatus.INVALID_ENVIRONMENT)
                return transaction
        class SandboxVerifier:
            def verify_and_decode_signed_transaction(self, signed):
                if transaction.environment != "Sandbox":
                    raise VerificationException(VerificationStatus.INVALID_ENVIRONMENT)
                return transaction
        class AppleApi:
            def get_transaction_info(self, transaction_id):
                return SimpleNamespace(signedTransactionInfo="server")
        import boto3
        secret_arn = boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(
            Name="test-apple-iap", SecretString="mock")['ARN']
        flags = dict(APPLE_IAP_LIVE_RECOVERY_ENABLED="true", APPLE_IAP_LIVE_CHECKOUT_ENABLED="false",
                     APPLE_IAP_LIVE_SECRET_ARN=secret_arn, APPLE_IAP_LIVE_SANDBOX_ENABLED="true")
        with patch.dict(os.environ, flags), \
             patch("project_s_apple_iap.make_production_verifier", return_value=ProductionVerifier()), \
             patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=SandboxVerifier()), \
             patch("project_s_apple_server_api.make_app_store_client", return_value=AppleApi()):
            capabilities = self.request("/bootstrap", "ios-test-guest")[1]["capabilities"]
            self.assertTrue(capabilities["appleIapLive"])
            self.assertFalse(capabilities["appleIapLiveCheckout"])
            self.assertFalse(capabilities["appleIapLiveSandbox"])
            claim = {"signedTransaction": "signed", "ledgerMode": True}
            status, result = self.request("/apple-iap/claim", "ios-test-guest", claim)
            self.assertEqual((status, result.get("gem"), result.get("replayed")), (200, 330, False), result)
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", claim)[1]["replayed"])
            self.transaction.type = "Non-Consumable"
            self.transaction.productId = "projects.ios.noads.permanent"
            self.transaction.transactionId = "987654"
            no_ads = {"signedTransaction": "signed", "productType": "noAds"}
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", no_ads)[1]["owned"])
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", {"entitlementOnly": True})[1]["owned"])
            self.transaction.environment = "Sandbox"
            self.transaction.transactionId = "987655"
            self.assertNotEqual(self.request("/apple-iap/claim", "ios-test-guest", no_ads)[0], 200)
            policy = {"pk": "apple-testflight-policy#all", "sk": "approval", "scope": "ALL",
                      "status": "ACTIVE", "expiresAt": int(time.time()) + 3600}
            table.put_item(Item=policy)
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", no_ads)[1]["owned"])
            self.transaction.environment = "Production"
            self.transaction.transactionId = "987656"
            table.update_item(Key={"pk": policy["pk"], "sk": policy["sk"]}, UpdateExpression="SET #s = :revoked",
                ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":revoked": "REVOKED"})
            self.assertTrue(self.request("/apple-iap/claim", "ios-test-guest", no_ads)[1]["owned"])


if __name__ == "__main__":
    unittest.main()
