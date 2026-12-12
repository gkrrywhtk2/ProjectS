"""Restricted live IAP HTTP adapter; Moto and a fake Play service only."""
import json
import hashlib
import os
import time
import unittest
from unittest.mock import patch

import boto3
from moto import mock_aws

import test_account_reset_api as fixture
import project_s_google_live_iap as live


class Response:
    status_code = 200
    def __init__(self, body=None): self.body = body
    def json(self): return self.body


class FakePlay:
    def __init__(self, player, product="projects.gems.handful"):
        self.player, self.product, self.posts, self.consumed = player, product, 0, False
        self.purchase_state = "PURCHASED"
    def get(self, url, timeout):
        return Response({"purchaseStateContext": {"purchaseState": self.purchase_state}, "orderId": "GPA.111-222",
            "obfuscatedExternalAccountId": live.account_id_for_live_player(self.player),
            "productLineItem": [{"productId": self.product, "productOfferDetails": {"quantity": 1,
                "consumptionState": "CONSUMPTION_STATE_CONSUMED" if self.consumed else "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]})
    def post(self, url, timeout):
        self.posts += 1
        self.consumed = True
        return Response()


@mock_aws
class LiveGooglePurchaseApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        status, bootstrap = self.request("/bootstrap", "guest-one")
        self.assertEqual(status, 200, bootstrap)
        self.player = bootstrap["state"]["playerId"]
        self.assertEqual(bootstrap["liveGemVersion"], 1)
        self.play = FakePlay(self.player)
        kms = boto3.client("kms", region_name="ap-northeast-2")
        self.key_id = kms.create_key()["KeyMetadata"]["KeyId"]
        secret = boto3.client("secretsmanager", region_name="ap-northeast-2")
        secret.create_secret(Name="live-play-secret", SecretString=json.dumps({"type": "external_account"}))
        flags = patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="true",
            GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="true", GOOGLE_PLAY_LIVE_IAP_PLAYER_ID=self.player,
            GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED="true",
            GOOGLE_PLAY_LIVE_IAP_SECRET_ARN="live-play-secret", GOOGLE_PLAY_LIVE_IAP_KMS_KEY_ARN=self.key_id)
        flags.start()
        self.addCleanup(flags.stop)
        self.ns["LIVE_IAP_ROUTE_READY"] = True
        for module in ("project_s_google_live_iap._google_session", "project_s_google_live_consume._google_session"):
            mock = patch(module, side_effect=lambda *_: self.play)
            mock.start()
            self.addCleanup(mock.stop)

    def api(self, route, token="private-test-token", identity="guest-one"):
        return self.request("/google-play-iap/" + route, identity,
                            {"purchaseToken": token, "packageName": live.CURRENT_PACKAGE})

    def google_request(self, path, identity, token, body=None):
        event = {"resource": path, "httpMethod": "GET" if body is None else "POST",
            "headers": {"X-ProjectS-Google-Session": token, "Platform": "Android"},
            "requestContext": {"identity": {"cognitoIdentityId": identity}}}
        if body is not None:
            event["body"] = json.dumps(body)
        response = self.ns["lambda_handler"](event, None)
        return response["statusCode"], json.loads(response["body"])

    def create_google_identity(self, identity, player, subject, token):
        auth = self.ns["GOOGLE_AUTH"]
        auth.table.put_item(Item={"pk": "identity#" + identity, "sk": "mapping",
                                  "playerId": player, "googleSubject": subject})
        auth.table.put_item(Item={**auth.key("subject", subject), "playerId": player, "identityId": identity})
        auth.table.put_item(Item={**auth.key("session", hashlib.sha256(token.encode()).hexdigest()),
                                  "playerId": player, "identityId": identity, "subject": subject,
                                  "expiresAt": int(time.time()) + 3600})

    def test_scoped_live_claim_and_replay_produces_exactly_one_grant_and_consumes(self):
        _, bootstrap = self.request("/bootstrap", "guest-one")
        self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
        self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIapCheckout"])
        self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIapAllProducts"])
        self.assertEqual(self.api("status"), (200, {"granted": False}))
        status, first = self.api("claim")
        self.assertEqual(status, 200, first)
        self.assertEqual((first["gems"], first["gem"], first["gemVersion"], first["consumePending"]),
                         (120, 120, 2, False))
        self.assertEqual(first["consumeState"], "SETTLED")
        status, replay = self.api("claim")
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay["replayed"])
        self.assertEqual((replay["gem"], self.play.posts), (120, 1))
        status, checked = self.api("status")
        self.assertEqual(status, 200, checked)
        self.assertEqual((checked["granted"], checked["gem"], checked["gemVersion"]), (True, 120, 2))
        self.assertEqual(checked["consumeState"], "SETTLED")
        _, bootstrap = self.request("/bootstrap", "guest-one")
        self.assertEqual((bootstrap["economySnapshot"]["wallet"]["purchasedGem"], bootstrap["liveGemVersion"]), (120, 2))

    def test_checkout_flag_can_close_without_losing_recovery(self):
        status, first = self.api("claim")
        self.assertEqual(status, 200, first)
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="false"):
            _, bootstrap = self.request("/bootstrap", "guest-one")
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
            self.assertFalse(bootstrap["capabilities"]["googlePlayLiveIapCheckout"])
            self.assertFalse(bootstrap["capabilities"]["googlePlayLiveIapAllProducts"])
            self.assertTrue(self.api("claim")[1]["replayed"])
            self.assertEqual(self.api("claim", token="unsubmitted-new-purchase"),
                             (400, {"error": "PRODUCT_NOT_ENABLED"}))

    def test_no_ads_checkout_can_close_without_changing_live_purchase_recovery(self):
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_NO_ADS_CHECKOUT_ENABLED="true"):
            status, opened = self.request("/bootstrap", "guest-one")
            self.assertEqual(status, 200)
            self.assertTrue(opened["capabilities"]["googlePlayLiveIap"])
            self.assertTrue(opened["capabilities"]["googlePlayLiveNoAds"])
            self.assertTrue(opened["capabilities"]["googlePlayLiveNoAdsCheckout"])
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_NO_ADS_CHECKOUT_ENABLED="false"):
            status, closed = self.request("/bootstrap", "guest-one")
            self.assertEqual(status, 200)
            self.assertTrue(closed["capabilities"]["googlePlayLiveIap"])
            self.assertTrue(closed["capabilities"]["googlePlayLiveNoAds"])
            self.assertFalse(closed["capabilities"]["googlePlayLiveNoAdsCheckout"])

    def test_disabled_source_gate_and_other_player_never_verify_or_purchase(self):
        self.ns["LIVE_IAP_ROUTE_READY"] = False
        self.assertEqual(self.api("claim"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
        self.ns["LIVE_IAP_ROUTE_READY"] = True
        self.request("/bootstrap", "other-guest")
        self.assertEqual(self.api("claim", identity="other-guest"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
        self.assertEqual(self.play.posts, 0)

    def test_public_launch_scope_admits_every_existing_guest_but_never_creates_one(self):
        _, other = self.request("/bootstrap", "other-guest")
        other_play = FakePlay(other["state"]["playerId"])
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PLAYERS="true"), \
                patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED="true"), \
                patch("project_s_google_live_iap._google_session", side_effect=lambda *_: other_play), \
                patch("project_s_google_live_consume._google_session", side_effect=lambda *_: other_play):
            _, bootstrap = self.request("/bootstrap", "other-guest")
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIapCheckout"])
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIapAllProducts"])
            status, claimed = self.api("claim", token="other-token", identity="other-guest")
            self.assertEqual(status, 200, claimed)
            self.assertEqual((claimed["gems"], claimed["gem"]), (120, 120))
            # An identity with no existing player is never created by a claim.
            self.assertEqual(self.api("claim", token="x", identity="never-seen"),
                             (403, {"error": "LIVE_PURCHASE_ACCOUNT_REQUIRED"}))

    def test_internal_source_gate_requires_exact_identity_and_player(self):
        self.ns["LIVE_IAP_ROUTE_READY"] = False
        self.ns["LIVE_IAP_INTERNAL_TEST_READY"] = True
        self.ns["read_service_control"] = lambda: {"mode": "HARD_MAINTENANCE"}
        with patch.dict(os.environ, RESTRICTED_LIVE_TEST_ENABLED="true", RESTRICTED_LIVE_TEST_IDENTITY_ID="guest-one"):
            _, bootstrap = self.request("/bootstrap", "guest-one")
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
            self.assertEqual(self.api("claim", identity="guest-two"),
                             (403, {"error": "RESTRICTED_LIVE_IDENTITY_REQUIRED"}))
            with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_PLAYER_ID="11111111-1111-4111-8111-111111111111"):
                self.assertEqual(self.api("claim"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
            with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="false"):
                self.assertEqual(self.api("claim"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
            self.assertEqual(self.api("claim")[0], 200)
        # The test gate cannot open general live access when restricted mode is off.
        self.assertEqual(self.api("claim", token="new-token"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
        self.assertEqual(self.play.posts, 1)

    def test_internal_gate_requires_the_source_level_switch(self):
        self.ns["LIVE_IAP_ROUTE_READY"] = False
        self.ns["LIVE_IAP_INTERNAL_TEST_READY"] = False
        self.ns["read_service_control"] = lambda: {"mode": "HARD_MAINTENANCE"}
        with patch.dict(os.environ, RESTRICTED_LIVE_TEST_ENABLED="true", RESTRICTED_LIVE_TEST_IDENTITY_ID="guest-one"):
            self.assertEqual(self.api("claim"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
            self.assertEqual(self.play.posts, 0)

    def test_other_products_cannot_start_a_new_grant(self):
        self.play.product = "projects.gems.unknown"
        self.assertEqual(self.api("claim"), (400, {"error": "PRODUCT_NOT_SUPPORTED"}))
        wallet = self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)
        self.assertEqual(self.play.posts, 0)

    def test_all_products_switch_limits_new_claims_to_handful_when_disabled(self):
        self.play.product = "projects.gems.pouch"
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED="false"):
            self.assertEqual(self.api("claim"), (400, {"error": "PRODUCT_NOT_ENABLED"}))
        wallet = self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)
        self.assertEqual(self.play.posts, 0)

    def test_pending_and_cancelled_play_orders_never_grant_or_consume(self):
        self.play.purchase_state = "PENDING"
        self.assertEqual(self.api("claim"), (409, {"error": "PAYMENT_PENDING"}))
        self.play.purchase_state = "CANCELLED"
        self.assertEqual(self.api("claim", token="cancelled-purchase"),
                         (400, {"error": "PURCHASE_NOT_COMPLETED"}))
        wallet = self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)
        self.assertEqual(self.play.posts, 0)

    def test_all_five_live_products_grant_the_server_catalog_amount_once(self):
        for index, (product, gems) in enumerate(live.LIVE_PRODUCTS.items(), start=1):
            with self.subTest(product=product):
                self.play.product = product
                self.play.consumed = False
                status, result = self.api("claim", token=f"purchase-token-{index}")
                self.assertEqual(status, 200, result)
                self.assertEqual(result["gems"], gems)
                self.assertEqual(result["gem"], sum(list(live.LIVE_PRODUCTS.values())[:index]))
                self.assertEqual(result["consumeState"], "SETTLED")
        self.assertEqual(self.play.posts, 5)

    def test_live_claim_requires_exact_current_package(self):
        for package in (live.LEGACY_PACKAGE, "com.ninedragonsgames.shootshoothero.dev", "com.attacker.game"):
            with self.subTest(package=package):
                status, result = self.request("/google-play-iap/claim", "guest-one",
                    {"purchaseToken": "private-test-token", "packageName": package})
                self.assertEqual((status, result), (400, {"error": "GOOGLE_PLAY_IAP_REQUEST_INVALID"}))
        self.assertEqual(self.play.posts, 0)

    def test_google_linked_android_player_gets_public_checkout_and_can_claim(self):
        _, bootstrap = self.request("/bootstrap", "linked-guest")
        identity, subject, token = "google-linked", "a" * 64, "g" * 40
        self.create_google_identity(identity, bootstrap["state"]["playerId"], subject, token)
        self.play = FakePlay(bootstrap["state"]["playerId"])
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PLAYERS="true"):
            status, linked = self.google_request("/bootstrap", identity, token)
            self.assertEqual(status, 200, linked)
            self.assertTrue(linked["capabilities"]["googlePlayLiveIap"])
            self.assertTrue(linked["capabilities"]["googlePlayLiveIapCheckout"])
            self.assertTrue(linked["capabilities"]["googlePlayLiveIapAllProducts"])
            status, result = self.google_request("/google-play-iap/claim", identity, token,
                {"purchaseToken": "linked-google-token", "packageName": live.CURRENT_PACKAGE})
            self.assertEqual(status, 200, result)
            self.assertEqual((result["gems"], result["gem"]), (120, 120))

    def test_apple_only_account_does_not_receive_android_google_purchase_capability(self):
        _, bootstrap = self.request("/bootstrap", "apple-owner")
        auth = self.ns["APPLE_AUTH"]
        identity, subject, token = "apple-linked", "b" * 64, "a" * 40
        auth.table.put_item(Item={"pk": "identity#" + identity, "sk": "mapping",
                                  "playerId": bootstrap["state"]["playerId"], "appleSubject": subject})
        auth.table.put_item(Item={**auth.key("subject", subject), "playerId": bootstrap["state"]["playerId"],
                                  "identityId": identity})
        auth.table.put_item(Item={**auth.key("session", hashlib.sha256(token.encode()).hexdigest()),
                                  "playerId": bootstrap["state"]["playerId"], "identityId": identity,
                                  "subject": subject, "expiresAt": int(time.time()) + 3600})
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PLAYERS="true"):
            event = {"resource": "/bootstrap", "httpMethod": "GET",
                "headers": {"X-ProjectS-Apple-Session": token, "Platform": "Android"},
                "requestContext": {"identity": {"cognitoIdentityId": identity}}}
            response = self.ns["lambda_handler"](event, None)
            result = json.loads(response["body"])
            self.assertEqual(response["statusCode"], 200, result)
            self.assertFalse(result["capabilities"]["googlePlayLiveIap"])
            self.assertFalse(result["capabilities"]["googlePlayLiveIapCheckout"])

    def test_google_void_before_grant_is_observable_but_never_granted(self):
        token = "voided-before-grant"
        with live.live_package_scope(live.CURRENT_PACKAGE):
            outcome = live.revoke_live_google_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
                voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1790000000000"}, now=1790000000)
        self.assertEqual(outcome["status"], "pending_match")
        self.assertEqual(self.api("status", token), (200, {"granted": False, "revoked": True}))
        self.assertEqual(self.api("claim", token), (409, {"error": "PURCHASE_VOIDED"}))
        self.assertEqual(self.play.posts, 0)

    def test_mapping_change_before_commit_prevents_stale_guest_grant(self):
        raw = self.ns["RAW_DYNAMODB"]
        send, raced = raw.transact_write_items, []
        def change_identity(**kwargs):
            if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "receipt"
                                 for item in kwargs["TransactItems"]):
                raced.append(True)
                self.ns["TABLE"].raw.update_item(Key={"pk": "identity#guest-one", "sk": "mapping"},
                    UpdateExpression="SET playerId = :other", ExpressionAttributeValues={":other": "11111111-1111-4111-8111-111111111111"})
            return send(**kwargs)
        with patch.object(raw, "transact_write_items", side_effect=change_identity):
            status, response = self.api("claim")
        self.assertEqual((status, response["error"]), (409, "STATE_CONFLICT"))
        self.assertEqual(self.play.posts, 0)
        self.assertEqual(self.ns["TABLE"].raw.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 0)

    def test_retired_identity_during_atomic_status_read_is_rejected(self):
        self.assertEqual(self.api("claim")[0], 200)
        raw, retired = self.ns["RAW_DYNAMODB"], []
        send = raw.transact_get_items
        def retirement(**kwargs):
            if not retired:
                retired.append(True)
                self.ns["TABLE"].raw.put_item(Item={"pk": "retired-identity#guest-one", "sk": "reset"})
            return send(**kwargs)
        with patch.object(raw, "transact_get_items", side_effect=retirement):
            self.assertEqual(self.api("status"), (409, {"error": "ACCOUNT_CHANGED"}))


if __name__ == "__main__": unittest.main()
