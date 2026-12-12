"""Exercise guest Apple purchases followed by provider linking in isolated Moto AWS."""

import os
import time
import unittest
from types import SimpleNamespace
from unittest.mock import patch

import boto3
from moto import mock_aws

import test_google_auth_api as fixture
import test_live_google_purchase_api as play_fixture
import project_s_google_live_iap as live_google


@mock_aws
class GuestPurchaseLinkPreservationTests(unittest.TestCase):
    # Reuse the existing handler, Cognito/session fixtures and real DynamoDB
    # transaction code. Apple signatures are verified by a fake verifier.
    setUp = fixture.GoogleAuthApiTests.setUp
    tearDown = fixture.GoogleAuthApiTests.tearDown
    make_guest = fixture.GoogleAuthApiTests.make_guest
    request = fixture.GoogleAuthApiTests.request
    google_proof = fixture.GoogleAuthApiTests.google_proof

    def check_purchases_survive_link(self, provider):
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["client_metadata_from_event"] = lambda event: dict(
            platform="iOS", version="1.0.9", build=1, environment="live",
            deviceModel="test", region="ap-northeast-2", environmentMatches=True)
        player = self.make_guest("purchased-guest")
        table = self.ns["TABLE"].raw
        table.put_item(Item={"pk": "apple-testflight-policy#all", "sk": "approval", "scope": "ALL",
                             "status": "ACTIVE", "expiresAt": int(time.time()) + 3600})
        transaction = SimpleNamespace(environment="Sandbox", bundleId="com.komopirates.shootshoothero",
            appAccountToken=player, productId="projects.ios.gems.handful", type="Consumable",
            transactionId="70001", quantity=1, revocationDate=None)

        class Verifier:
            def verify_and_decode_signed_transaction(self, signed):
                return transaction

        with patch.dict(os.environ, APPLE_IAP_LIVE_SANDBOX_ENABLED="true"), \
             patch("project_s_apple_iap.make_live_sandbox_verifier", return_value=Verifier()):
            status, gem = self.request("/apple-iap/claim", "purchased-guest",
                                       {"signedTransaction": "signed-gems", "ledgerMode": True})
            self.assertEqual((status, gem.get("gem")), (200, 120), gem)
            transaction.productId = "projects.ios.noads.permanent"
            transaction.type, transaction.transactionId = "Non-Consumable", "70002"
            status, noads = self.request("/apple-iap/claim", "purchased-guest",
                                         {"signedTransaction": "signed-noads", "productType": "noAds"})
            self.assertEqual((status, noads.get("owned")), (200, True), noads)

            if provider == "google":
                proof = self.google_proof("/auth/google/link", "purchase-owner", "purchased-guest")
                status, linked = self.request("/auth/google/link", "purchased-guest",
                    {"action": "link", "snapshotVersion": 7, **proof})
                session = {"google_session": linked.get("refreshToken")}
            else:
                status, linked = self.request("/auth/apple/link", "purchased-guest",
                    {"action": "link", "subject": "purchase-owner", "snapshotVersion": 7})
                session = {"session": linked.get("refreshToken")}
            self.assertEqual(status, 200, linked)
            self.assertEqual(linked.get("playerId"), player)
            identity = linked.get("identityId")

            status, bootstrap = self.request("/bootstrap", identity, **session)
            self.assertEqual(status, 200, bootstrap)
            self.assertEqual(bootstrap["state"]["playerId"], player)
            self.assertEqual(bootstrap["economySnapshot"]["wallet"]["purchasedGem"], 120)
            status, owned = self.request("/apple-iap/claim", identity, {"entitlementOnly": True}, **session)
            self.assertEqual((status, owned.get("owned")), (200, True), owned)
            status, replay = self.request("/apple-iap/claim", identity,
                {"signedTransaction": "signed-noads", "productType": "noAds"}, **session)
            self.assertEqual((status, replay.get("owned"), replay.get("replayed")), (200, True, True), replay)

            # Reauthenticate the same provider as a returning player, as after
            # reinstalling the app or signing in on another device.
            if provider == "google":
                proof = self.google_proof("/auth/google", "purchase-owner")
                status, again = self.request("/auth/google", body={"action": "sign-in", **proof})
                session = {"google_session": again.get("refreshToken")}
            else:
                status, again = self.request("/auth/apple", body={"action": "sign-in", "subject": "purchase-owner"})
                session = {"session": again.get("refreshToken")}
            self.assertEqual(status, 200, again)
            self.assertEqual(again.get("playerId"), player)
            identity = again.get("identityId")
            status, restored = self.request("/bootstrap", identity, **session)
            self.assertEqual(status, 200, restored)
            self.assertEqual(restored["state"]["playerId"], player)
            self.assertEqual(restored["economySnapshot"]["wallet"]["purchasedGem"], 120)
            status, owned = self.request("/apple-iap/claim", identity, {"entitlementOnly": True}, **session)
            self.assertEqual((status, owned.get("owned")), (200, True), owned)

    def test_apple_guest_purchases_survive_google_link(self):
        self.check_purchases_survive_link("google")

    def test_apple_guest_purchases_survive_apple_link(self):
        self.check_purchases_survive_link("apple")

    def test_google_play_guest_purchases_survive_google_link(self):
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["client_metadata_from_event"] = lambda event: dict(
            platform="Android", version="1.0.9", build=1, environment="live",
            deviceModel="test", region="ap-northeast-2", environmentMatches=True)
        player = self.make_guest("android-purchased-guest")
        play = play_fixture.FakePlay(player)
        secret = boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(
            Name="mock-guest-google-iap", SecretString='{"type":"external_account"}')['ARN']
        kms_key = boto3.client("kms", region_name="ap-northeast-2").create_key()["KeyMetadata"]["KeyId"]
        flags = dict(EXPECTED_CLIENT_ENVIRONMENT="live", GOOGLE_PLAY_LIVE_IAP_ALL_PLAYERS="true",
            GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="true", GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="true",
            GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED="true", GOOGLE_PLAY_LIVE_NO_ADS_CHECKOUT_ENABLED="true",
            GOOGLE_PLAY_LIVE_IAP_SECRET_ARN=secret, GOOGLE_PLAY_LIVE_IAP_KMS_KEY_ARN=kms_key)
        with patch.dict(os.environ, flags), \
             patch("project_s_google_live_iap._google_session", side_effect=lambda *_: play), \
             patch("project_s_google_live_consume._google_session", side_effect=lambda *_: play):
            payload = {"purchaseToken": "mock-google-gems", "packageName": live_google.CURRENT_PACKAGE}
            status, gem = self.request("/google-play-iap/claim", "android-purchased-guest", payload)
            self.assertEqual((status, gem.get("gem")), (200, 120), gem)
            play.product, play.consumed = "projects.noads.permanent", False
            payload = {"purchaseToken": "mock-google-noads", "packageName": live_google.CURRENT_PACKAGE,
                       "productType": "noAds"}
            status, noads = self.request("/google-play-iap/claim", "android-purchased-guest", payload)
            self.assertEqual((status, noads.get("owned")), (200, True), noads)

            proof = self.google_proof("/auth/google/link", "android-purchase-owner", "android-purchased-guest")
            status, linked = self.request("/auth/google/link", "android-purchased-guest",
                {"action": "link", "snapshotVersion": 7, **proof})
            self.assertEqual(status, 200, linked)
            self.assertEqual(linked.get("playerId"), player)
            identity, session = linked.get("identityId"), {"google_session": linked.get("refreshToken")}
            status, bootstrap = self.request("/bootstrap", identity, **session)
            self.assertEqual(status, 200, bootstrap)
            self.assertEqual(bootstrap["state"]["playerId"], player)
            self.assertEqual(bootstrap["economySnapshot"]["wallet"]["purchasedGem"], 120)
            status, owned = self.request("/google-play-iap/status", identity,
                {"packageName": live_google.CURRENT_PACKAGE, "productType": "noAds", "entitlementOnly": True},
                **session)
            self.assertEqual((status, owned.get("owned")), (200, True), owned)

            proof = self.google_proof("/auth/google", "android-purchase-owner")
            status, again = self.request("/auth/google", body={"action": "sign-in", **proof})
            self.assertEqual(status, 200, again)
            self.assertEqual(again.get("playerId"), player)
            identity, session = again.get("identityId"), {"google_session": again.get("refreshToken")}
            status, restored = self.request("/bootstrap", identity, **session)
            self.assertEqual(status, 200, restored)
            self.assertEqual(restored["economySnapshot"]["wallet"]["purchasedGem"], 120)
            status, owned = self.request("/google-play-iap/status", identity,
                {"packageName": live_google.CURRENT_PACKAGE, "productType": "noAds", "entitlementOnly": True},
                **session)
            self.assertEqual((status, owned.get("owned")), (200, True), owned)


if __name__ == "__main__":
    unittest.main()
