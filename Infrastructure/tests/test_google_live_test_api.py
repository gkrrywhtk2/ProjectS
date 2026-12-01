"""Local-only HTTP integration of isolated approved Google tester sessions."""
import json
import base64
import copy
import os
import time
import unittest
import uuid
from unittest.mock import patch

import boto3
import rsa
from moto import mock_aws

import test_google_auth_api as fixture
from project_s_google_live_test_auth import GoogleLiveTestAuth
from project_s_google_live_test_identity import approval_digest
from test_live_google_purchase_api import FakePlay


@mock_aws
class GoogleLiveTestApiTests(unittest.TestCase):
    def setUp(self):
        fixture.GoogleAuthApiTests.setUp(self)
        self.request = fixture.GoogleAuthApiTests.request.__get__(self)
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.ns["read_service_control"] = lambda: {"mode": "HARD_MAINTENANCE"}
        self.ns["public_service_control"] = lambda control, _: {"mode": control["mode"], "access": "ALLOWED"}
        self.ns["client_metadata_from_event"] = lambda _: {"platform": "Android", "version": "1.0.0", "build": 1,
            "environment": "live", "environmentMatches": True, "isComplete": True, "region": "KR", "deviceModel": "test"}
        secret = b"k" * 32
        allowed = frozenset(approval_digest(x, secret) for x in ("one@gmail.com", "two@gmail.com"))
        self.auth = GoogleLiveTestAuth(self.ns["TABLE"].raw, self.ns["RAW_DYNAMODB"], "google-pool", "dev-client",
                                       "ap-northeast-2", approval_key=secret, approved_email_digests=allowed)
        self.auth.public_keys = self.google.public_keys
        self.auth.cognito = lambda subject: (self.cognito, {"IdentityId": "google-" + subject, "Token": "cognito"})
        for item in allowed:
            self.auth.table.put_item(Item={**self.auth.approval_key_for(item), "status": "ACTIVE"})
        self.ns["GOOGLE_LIVE_TEST_AUTH_OVERRIDE"] = self.auth
        self.flags = patch.dict(os.environ, GOOGLE_LIVE_MULTI_TEST_ENABLED="true",
                                GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="false", GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="false",
                                RESTRICTED_LIVE_TEST_ENABLED="true", RESTRICTED_LIVE_TEST_IDENTITY_ID="legacy-single-identity")
        self.flags.start()
        self.addCleanup(self.flags.stop)

    def proof(self, subject, email):
        status, challenge = self.request("/auth/google", body={"action": "challenge"}, platform="Android")
        self.assertEqual(status, 200, challenge)
        payload = {"iss": "https://accounts.google.com", "aud": "dev-client", "exp": int(time.time()) + 60,
                   "sub": subject, "nonce": challenge["nonce"], "email": email, "email_verified": True}
        data = fixture.b64(b'{"alg":"RS256","kid":"key"}') + "." + fixture.b64(json.dumps(payload).encode())
        token = data + "." + fixture.b64(rsa.sign(data.encode(), self.private, "SHA-256"))
        return {"action": "sign-in", "challenge": challenge["challenge"], "identityToken": token}

    def signup(self, subject, email):
        status, reply = self.request("/auth/google", body=self.proof(subject, email), platform="Android")
        self.assertEqual(status, 200, reply)
        status, reply = self.request("/auth/google", body={"action": "signup", "signupTicket": reply["signupTicket"]}, platform="Android")
        self.assertEqual(status, 200, reply)
        return reply

    def test_source_gate_is_closed_even_when_environment_requests_multi_test(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", False):
            status, body = self.request("/auth/google", body={"action": "challenge"}, platform="Android")
            self.assertEqual((status, body["error"]), (503, "GOOGLE_LIVE_TEST_UNAVAILABLE"))

    def test_admission_configuration_is_server_owned_and_malformed_fails_closed(self):
        self.ns["GOOGLE_LIVE_TEST_AUTH_OVERRIDE"] = None
        secrets = boto3.client("secretsmanager", region_name="ap-northeast-2")
        key = b"k" * 32
        config = {"hmacKeyBase64": base64.b64encode(key).decode(),
                  "approvedEmailDigests": [approval_digest("one@gmail.com", key), approval_digest("two@gmail.com", key)]}
        secrets.create_secret(Name="admission-config", SecretString=json.dumps(config))
        env = {"GOOGLE_LIVE_TEST_APPROVAL_SECRET_ARN": "admission-config", "GOOGLE_LIVE_TEST_IDENTITY_POOL": "google-pool",
               "GOOGLE_LIVE_TEST_AUDIENCE": "dev-client"}
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True), patch.dict(os.environ, env):
            status, result = self.request("/auth/google", body={"action": "challenge"}, platform="Android")
            self.assertEqual(status, 200, result)
            self.assertNotIn("hmacKeyBase64", repr(result))
            secrets.put_secret_value(SecretId="admission-config", SecretString='{"hmacKeyBase64":"bad","approvedEmailDigests":[]}')
            status, denied = self.request("/auth/google", body={"action": "challenge"}, platform="Android")
            self.assertEqual((status, denied["error"]), (503, "GOOGLE_TEST_CONFIGURATION_UNAVAILABLE"))

    def test_approved_sessions_only_bootstrap_and_billing_disabled_by_default(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
            self.assertNotEqual(one["playerId"], two["playerId"])
            status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, result)
            self.assertTrue(result["capabilities"]["googlePlayLiveGoogleAccount"])
            self.assertFalse(result["capabilities"]["googlePlayLiveIap"])
            self.assertFalse(result["capabilities"]["googlePlayLiveIapCheckout"])
            self.assertEqual((result["state"]["playerId"], result["economySnapshot"]["wallet"]["gem"]), (one["playerId"], 0))
            self.assertEqual(result["state"]["tutorialEligibleVersion"], 0)
            status, economy = self.request("/economy", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual((status, economy["wallet"]["gem"]), (200, 0))
            status, progression = self.request("/player-progression", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual((status, progression["snapshot"]["wallet"]["gem"]), (200, 0))
            self.assertEqual(self.request("/bootstrap", "unauth-guest", platform="Android")[0], 403)
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session="z" * 40)[0], 401)
            status, denied = self.request("/google-play-iap/status", one["identityId"], {"purchaseToken": "fake"},
                                          platform="Android", google_session=one["refreshToken"])
            self.assertEqual((status, denied["error"]), (503, "GOOGLE_LIVE_TEST_UNAVAILABLE"))

    def test_unapproved_google_email_and_revoked_session_are_rejected(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            status, denied = self.request("/auth/google", body=self.proof("outsider", "other@gmail.com"), platform="Android")
            self.assertEqual((status, denied["error"]), (403, "GOOGLE_TEST_NOT_APPROVED"))
            self.assertFalse(any(row["pk"].startswith("google-live-test-subject#") for row in self.auth.table.scan()["Items"]))
            one = self.signup("google-one", "one@gmail.com")
            key = self.auth.approval_key_for(approval_digest("one@gmail.com", b"k" * 32))
            self.auth.table.update_item(Key=key, UpdateExpression="SET #s = :v",
                ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
            status, denied = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual((status, denied["error"]), (403, "GOOGLE_TEST_NOT_APPROVED"))
            status, denied = self.request("/auth/google", body={"action": "refresh", "refreshToken": one["refreshToken"],
                                           "nextToken": "n" * 40}, platform="Android")
            self.assertEqual((status, denied["error"]), (403, "GOOGLE_TEST_NOT_APPROVED"))

    def test_approved_live_save_preserves_server_gems_and_replays(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            status, boot = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, boot)
            wallet_key = {"pk": "player#" + one["playerId"], "sk": "gem-wallet"}
            self.auth.table.update_item(Key=wallet_key, UpdateExpression="SET gem = :g, #v = :v",
                ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":g": 120, ":v": 2})
            status, progression = self.request("/player-progression", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, progression)
            snapshot = copy.deepcopy(progression["snapshot"])
            snapshot["snapshotVersion"] = 0
            snapshot["wallet"]["gold"] = 37
            snapshot["wallet"]["gem"] = 99999
            payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                       "trigger": "ExplicitlyConfigured", "snapshot": snapshot, "purchasedGemApplied": 0}
            def save():
                return self.request("/save-all", one["identityId"], payload, platform="Android", google_session=one["refreshToken"])
            status, saved = save()
            self.assertEqual(status, 200, saved)
            wallet = saved["snapshot"]["wallet"]
            # The client's gem balance is saved like gold; the ledger stays server-owned.
            self.assertEqual((wallet["gold"], wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]),
                             (37, 99999, 120, 0))
            status, replay = save()
            self.assertEqual(status, 200, replay)
            self.assertTrue(replay["replayed"])
            self.assertEqual(self.auth.table.get_item(Key=wallet_key, ConsistentRead=True)["Item"]["gem"], 120)

    def test_revocation_during_live_save_cannot_commit(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            status, boot = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, boot)
            status, progression = self.request("/player-progression", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, progression)
            snapshot = copy.deepcopy(progression["snapshot"])
            snapshot["snapshotVersion"] = 0
            payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                       "trigger": "ExplicitlyConfigured", "snapshot": snapshot, "purchasedGemApplied": 0}
            key = self.auth.approval_key_for(approval_digest("one@gmail.com", b"k" * 32))
            raw = self.ns["RAW_DYNAMODB"]
            original = raw.transact_write_items
            raced = []
            def revoke_before_write(**kwargs):
                if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "player-snapshot"
                                     for item in kwargs["TransactItems"]):
                    raced.append(True)
                    self.auth.table.update_item(Key=key, UpdateExpression="SET #s = :v",
                        ExpressionAttributeNames={"#s":"status"}, ExpressionAttributeValues={":v":"REVOKED"})
                return original(**kwargs)
            with patch.object(raw, "transact_write_items", side_effect=revoke_before_write):
                status, _ = self.request("/save-all", one["identityId"], payload, platform="Android", google_session=one["refreshToken"])
            self.assertEqual(raced, [True])
            self.assertNotEqual(status, 200)
            saved = self.auth.table.get_item(Key={"pk":"player#" + one["playerId"], "sk":"player-snapshot"}, ConsistentRead=True).get("Item")
            self.assertIsNone(saved)

    def test_third_server_approved_account_uses_same_http_flow(self):
        third_digest = approval_digest("third@gmail.com", b"k" * 32)
        self.auth.approved_email_digests = self.auth.approved_email_digests | {third_digest}
        self.auth.table.put_item(Item={**self.auth.approval_key_for(third_digest), "status": "ACTIVE"})
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            players = [self.signup("google-" + name, name + "@gmail.com") for name in ("one", "two", "third")]
            self.assertEqual(len({p["playerId"] for p in players}), 3)
            with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="true",
                            GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="true",
                            GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS=",".join(p["playerId"] for p in players)):
                for player in players:
                    status, reply = self.request("/bootstrap", player["identityId"], platform="Android",
                                                 google_session=player["refreshToken"])
                    self.assertEqual(status, 200, reply)
                    self.assertEqual(reply["economySnapshot"]["wallet"]["gem"], 0)
                    self.assertTrue(reply["capabilities"]["googlePlayLiveIapCheckout"])
                    self.assertFalse(reply["capabilities"]["googlePlayLiveIapAllProducts"])
                with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED="true"):
                    status, reply = self.request("/bootstrap", players[0]["identityId"], platform="Android",
                                                 google_session=players[0]["refreshToken"])
                    self.assertEqual(status, 200, reply)
                    self.assertTrue(reply["capabilities"]["googlePlayLiveIapAllProducts"])

    def test_multi_test_does_not_open_nonmaintenance_or_gameplay_routes(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            self.ns["read_service_control"] = lambda: {"mode": "OPEN"}
            status, denied = self.request("/auth/google", body={"action": "challenge"}, platform="Android")
            self.assertEqual((status, denied["error"]), (503, "RESTRICTED_LIVE_MAINTENANCE_REQUIRED"))
            self.ns["read_service_control"] = lambda: {"mode": "HARD_MAINTENANCE"}
            status, denied = self.request("/account-reset", "unauth-guest", {}, platform="Android")
            self.assertEqual((status, denied["error"]), (403, "RESTRICTED_LIVE_ROUTE_UNAVAILABLE"))
            status, denied = self.request("/save-all", "unauth-guest", {}, platform="Android")
            self.assertEqual((status, denied["error"]), (403, "GOOGLE_TEST_SIGN_IN_REQUIRED"))

    def test_http_refresh_rotation_retries_and_restores_same_player(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            next_token = "n" * 40
            body = {"action": "refresh", "refreshToken": one["refreshToken"], "nextToken": next_token}
            status, reply = self.request("/auth/google", body=body, platform="Android")
            self.assertEqual((status, reply["playerId"], reply["identityId"]), (200, one["playerId"], one["identityId"]))
            self.assertNotIn("refreshToken", reply)
            status, replay = self.request("/auth/google", body=body, platform="Android")
            self.assertEqual((status, replay["playerId"], replay["identityId"]), (200, one["playerId"], one["identityId"]))
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])[0], 401)
            status, restored = self.request("/bootstrap", one["identityId"], platform="Android", google_session=next_token)
            self.assertEqual((status, restored["state"]["playerId"], restored["economySnapshot"]["wallet"]["gem"]),
                             (200, one["playerId"], 0))

    def test_logout_invalidates_session_and_google_sign_in_restores_same_player(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            status, reply = self.request("/auth/google", body={"action": "logout", "refreshToken": one["refreshToken"]}, platform="Android")
            self.assertEqual((status, reply["completed"]), (200, True))
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])[0], 401)
            status, restored = self.request("/auth/google", body=self.proof("google-one", "one@gmail.com"), platform="Android")
            self.assertEqual((status, restored["playerId"], restored["identityId"]), (200, one["playerId"], one["identityId"]))
            status, bootstrap = self.request("/bootstrap", restored["identityId"], platform="Android", google_session=restored["refreshToken"])
            self.assertEqual((status, bootstrap["state"]["playerId"], bootstrap["economySnapshot"]["wallet"]["gem"]), (200, one["playerId"], 0))

    def test_checkout_hidden_until_player_is_in_explicit_recovery_scope(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])[0], 200)
            with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="true", GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="true",
                            GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS=two["playerId"]):
                status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
                self.assertEqual(status, 200, result)
                self.assertFalse(result["capabilities"]["googlePlayLiveIap"])
                self.assertFalse(result["capabilities"]["googlePlayLiveIapCheckout"])
                status, denied = self.request("/google-play-iap/claim", one["identityId"], {"purchaseToken": "fake"},
                                              platform="Android", google_session=one["refreshToken"])
                self.assertEqual((status, denied["error"]), (503, "GOOGLE_LIVE_TEST_RECOVERY_SCOPE_REQUIRED"))

    def test_http_routes_legacy_and_new_package_purchases_without_mixing_receipts(self):
        import project_s_google_live_iap as live
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])[0], 200)
            kms = boto3.client("kms", region_name="ap-northeast-2")
            key = kms.create_key()["KeyMetadata"]["KeyId"]
            boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(Name="play-packages", SecretString='{"type":"external_account"}')
            env = {"GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true",
                   "GOOGLE_PLAY_LIVE_IAP_SECRET_ARN": "play-packages", "GOOGLE_PLAY_LIVE_IAP_KMS_KEY_ARN": key,
                   "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": one["playerId"]}
            def call(route, body):
                return self.request("/google-play-iap/" + route, one["identityId"], body,
                                    platform="Android", google_session=one["refreshToken"])
            with patch.dict(os.environ, env):
                self.assertEqual(call("claim", {"purchaseToken": "x", "packageName": []})[0], 400)
                for body, expected in (({"purchaseToken": "old-token"}, 120),
                    ({"purchaseToken": "new-token", "packageName": live.CURRENT_PACKAGE}, 240)):
                    play = FakePlay(one["playerId"])
                    with patch("project_s_google_live_iap._google_session", return_value=play), \
                         patch("project_s_google_live_consume._google_session", return_value=play):
                        status, result = call("claim", body)
                        self.assertEqual((status, result["gem"]), (200, expected))
                        status, replay = call("claim", body)
                        self.assertEqual((status, replay["gem"], replay["replayed"]), (200, expected, True))
                self.assertFalse(call("status", {"purchaseToken": "old-token", "packageName": live.CURRENT_PACKAGE})[1]["granted"])
                self.assertTrue(call("status", {"purchaseToken": "old-token"})[1]["granted"])
                self.assertTrue(call("status", {"purchaseToken": "new-token", "packageName": live.CURRENT_PACKAGE})[1]["granted"])

    def test_approved_http_claim_grants_once_and_other_user_cannot_replay(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
            for reply in (one, two):
                self.assertEqual(self.request("/bootstrap", reply["identityId"], platform="Android", google_session=reply["refreshToken"])[0], 200)
            kms = boto3.client("kms", region_name="ap-northeast-2")
            key = kms.create_key()["KeyMetadata"]["KeyId"]
            boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(Name="play-config", SecretString='{"type":"external_account"}')
            env = {"GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true",
                   "GOOGLE_PLAY_LIVE_IAP_SECRET_ARN": "play-config", "GOOGLE_PLAY_LIVE_IAP_KMS_KEY_ARN": key,
                   "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": one["playerId"] + "," + two["playerId"]}
            play = FakePlay(one["playerId"])
            with patch.dict(os.environ, env), patch("project_s_google_live_iap._google_session", return_value=play), \
                 patch("project_s_google_live_consume._google_session", return_value=play):
                def claim(user):
                    return self.request("/google-play-iap/claim", user["identityId"], {"purchaseToken": "fake-token"},
                        platform="Android", google_session=user["refreshToken"])
                status, result = claim(one)
                self.assertEqual((status, result["gem"]), (200, 120))
                status, result = claim(one)
                self.assertEqual((status, result["gem"], result["replayed"], play.posts), (200, 120, True, 1))
                status, result = claim(two)
                self.assertEqual((status, result["error"]), (409, "TRANSACTION_ALREADY_BOUND"))
                status, restored = self.request("/auth/google", body=self.proof("google-one", "one@gmail.com"), platform="Android")
                self.assertEqual((status, restored["playerId"]), (200, one["playerId"]))
                status, resumed = self.request("/bootstrap", restored["identityId"], platform="Android", google_session=restored["refreshToken"])
                self.assertEqual((status, resumed["state"]["playerId"], resumed["economySnapshot"]["wallet"]["purchasedGem"]),
                                 (200, one["playerId"], 120))
                status, second = self.request("/bootstrap", two["identityId"], platform="Android", google_session=two["refreshToken"])
                self.assertEqual((status, second["economySnapshot"]["wallet"]["gem"]), (200, 0))

    def test_existing_unmarked_google_account_does_not_get_tutorial_exemption(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            self.auth.table.update_item(Key={"pk": "identity#" + one["identityId"], "sk": "mapping"},
                                        UpdateExpression="REMOVE googleLiveTestNewAccount")
            status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertEqual(status, 200, result)
            self.assertEqual(result["state"]["tutorialEligibleVersion"], self.ns["TUTORIAL_CONTENT_VERSION"])

    def test_revocation_during_initial_creation_cannot_create_exempt_wallet(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            raw, original, changed = self.ns["RAW_DYNAMODB"], self.ns["RAW_DYNAMODB"].transact_write_items, []
            def revoke(**kwargs):
                if not changed and any("Update" in item and item["Update"]["Key"].get("pk", {}).get("S") == "system#profile-name" for item in kwargs["TransactItems"]):
                    changed.append(True)
                    self.auth.table.update_item(Key=self.auth.approval_key_for(approval_digest("one@gmail.com", b"k" * 32)),
                        UpdateExpression="SET #s = :v", ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
                return original(**kwargs)
            with patch.object(raw, "transact_write_items", side_effect=revoke):
                status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertTrue(changed)
            self.assertNotEqual(status, 200, result)
            self.assertNotIn("Item", self.auth.table.get_item(Key={"pk": "player#" + one["playerId"], "sk": "state"}))
            self.assertNotIn("Item", self.auth.table.get_item(Key={"pk": "player#" + one["playerId"], "sk": "gem-wallet"}))

    def test_existing_bootstrap_cannot_follow_remapped_identity_to_other_wallet(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
            for reply in (one, two):
                self.assertEqual(self.request("/bootstrap", reply["identityId"], platform="Android", google_session=reply["refreshToken"])[0], 200)
            self.auth.table.update_item(Key={"pk": "player#" + two["playerId"], "sk": "gem-wallet"},
                UpdateExpression="SET gem = :gem", ExpressionAttributeValues={":gem": 555})
            original, changed = self.ns["load_or_create_state"], []
            def remap(*args, **kwargs):
                if not changed:
                    changed.append(True)
                    self.auth.table.update_item(Key={"pk": "identity#" + one["identityId"], "sk": "mapping"},
                        UpdateExpression="SET playerId = :other", ExpressionAttributeValues={":other": two["playerId"]})
                return original(*args, **kwargs)
            self.ns["load_or_create_state"] = remap
            status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertTrue(changed)
            self.assertEqual((status, result["error"]), (409, "GOOGLE_ACCOUNT_CHANGED"))
            self.assertNotIn("state", result)
            self.assertNotIn("economySnapshot", result)

    def test_revocation_before_final_bootstrap_read_returns_no_player_data(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one = self.signup("google-one", "one@gmail.com")
            self.assertEqual(self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])[0], 200)
            raw, original, changed = self.ns["RAW_DYNAMODB"], self.ns["RAW_DYNAMODB"].transact_get_items, []
            def revoke(**kwargs):
                if not changed:
                    changed.append(True)
                    self.auth.table.update_item(Key=self.auth.approval_key_for(approval_digest("one@gmail.com", b"k" * 32)),
                        UpdateExpression="SET #s = :v", ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
                return original(**kwargs)
            with patch.object(raw, "transact_get_items", side_effect=revoke):
                status, result = self.request("/bootstrap", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertTrue(changed)
            self.assertEqual((status, result["error"]), (409, "GOOGLE_ACCOUNT_CHANGED"))
            self.assertNotIn("state", result)

    def test_economy_response_is_fenced_against_midflight_identity_remap(self):
        with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
            for reply in (one, two):
                self.assertEqual(self.request("/bootstrap", reply["identityId"], platform="Android", google_session=reply["refreshToken"])[0], 200)
            original, changed = self.ns["economy_snapshot"], []
            def remap(*args, **kwargs):
                result = original(*args, **kwargs)
                if not changed:
                    changed.append(True)
                    self.auth.table.update_item(Key={"pk": "identity#" + one["identityId"], "sk": "mapping"},
                        UpdateExpression="SET playerId = :other", ExpressionAttributeValues={":other": two["playerId"]})
                return result
            self.ns["economy_snapshot"] = remap
            status, result = self.request("/economy", one["identityId"], platform="Android", google_session=one["refreshToken"])
            self.assertTrue(changed)
            self.assertEqual((status, result["error"]), (409, "GOOGLE_ACCOUNT_CHANGED"))
            self.assertNotIn("wallet", result)


if __name__ == "__main__": unittest.main()
