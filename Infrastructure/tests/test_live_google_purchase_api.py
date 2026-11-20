"""Restricted live IAP HTTP adapter; Moto and a fake Play service only."""
import json
import os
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
    def get(self, url, timeout):
        return Response({"purchaseStateContext": {"purchaseState": "PURCHASED"}, "orderId": "GPA.111-222",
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
            GOOGLE_PLAY_LIVE_IAP_SECRET_ARN="live-play-secret", GOOGLE_PLAY_LIVE_IAP_KMS_KEY_ARN=self.key_id)
        flags.start()
        self.addCleanup(flags.stop)
        self.ns["LIVE_IAP_ROUTE_READY"] = True
        for module in ("project_s_google_live_iap._google_session", "project_s_google_live_consume._google_session"):
            mock = patch(module, side_effect=lambda *_: self.play)
            mock.start()
            self.addCleanup(mock.stop)

    def api(self, route, token="private-test-token", identity="guest-one"):
        return self.request("/google-play-iap/" + route, identity, {"purchaseToken": token})

    def test_scoped_live_claim_and_replay_produces_exactly_one_grant_and_consumes(self):
        _, bootstrap = self.request("/bootstrap", "guest-one")
        self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
        self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIapCheckout"])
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
        self.assertEqual((bootstrap["economySnapshot"]["wallet"]["gem"], bootstrap["liveGemVersion"]), (120, 2))

    def test_checkout_flag_can_close_without_losing_recovery(self):
        status, first = self.api("claim")
        self.assertEqual(status, 200, first)
        with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="false"):
            _, bootstrap = self.request("/bootstrap", "guest-one")
            self.assertTrue(bootstrap["capabilities"]["googlePlayLiveIap"])
            self.assertFalse(bootstrap["capabilities"]["googlePlayLiveIapCheckout"])
            self.assertTrue(self.api("claim")[1]["replayed"])

    def test_disabled_source_gate_and_other_player_never_verify_or_purchase(self):
        self.ns["LIVE_IAP_ROUTE_READY"] = False
        self.assertEqual(self.api("claim"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
        self.ns["LIVE_IAP_ROUTE_READY"] = True
        self.request("/bootstrap", "other-guest")
        self.assertEqual(self.api("claim", identity="other-guest"), (503, {"error": "GOOGLE_PLAY_LIVE_IAP_UNAVAILABLE"}))
        self.assertEqual(self.play.posts, 0)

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
        self.play.product = "projects.gems.pouch"
        self.assertEqual(self.api("claim"), (400, {"error": "PRODUCT_NOT_ENABLED"}))
        wallet = self.ns["TABLE"].get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)
        self.assertEqual(self.play.posts, 0)

    def test_google_void_before_grant_is_observable_but_never_granted(self):
        token = "voided-before-grant"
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
