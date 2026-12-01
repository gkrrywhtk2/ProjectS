"""Local-only two-tester Google admission and recovery tests."""
import json
import os
import time
import unittest
from unittest.mock import patch

import rsa
import boto3
from moto import mock_aws

import test_google_auth_api as fixture
from project_s_boss.domain import BossError
from project_s_google_live_test_auth import GoogleLiveTestAuth
from project_s_google_live_test_identity import approval_digest
from project_s_apple_auth import digest, identity_key
from project_s_google_live_consume import claim_and_consume_live_purchase
from project_s_google_live_consume_worker import run_live_consume_worker
from project_s_google_live_iap import LiveGooglePurchaseError
from project_s_google_live_session import LiveGoogleTestPurchaseDynamo, live_google_purchase_status
from test_live_google_purchase_api import FakePlay
from project_s_google_live_test_gateway import GoogleLiveTestGateway


@mock_aws
class GoogleLiveTestAuthTests(unittest.TestCase):
    def setUp(self):
        fixture.GoogleAuthApiTests.setUp(self)
        self.secret = b"k" * 32
        self.allowed = frozenset(approval_digest(x, self.secret) for x in ("one@gmail.com", "two@gmail.com"))
        self.auth = GoogleLiveTestAuth(self.ns["TABLE"].raw, self.ns["RAW_DYNAMODB"], "google-pool", "dev-client",
                                       "ap-northeast-2", approval_key=self.secret, approved_email_digests=self.allowed)
        self.auth.public_keys = self.google.public_keys
        self.auth.cognito = lambda subject: (self.cognito, {"IdentityId": "google-" + subject, "Token": "cognito"})
        for item in self.allowed:
            self.auth.table.put_item(Item={**self.auth.approval_key_for(item), "status": "ACTIVE"})

    def proof(self, subject, email, verified=True):
        challenge = self.auth.challenge("sign-in")
        payload = {"iss": "https://accounts.google.com", "aud": "dev-client", "exp": int(time.time()) + 60,
                   "sub": subject, "nonce": challenge["nonce"], "email": email, "email_verified": verified}
        body = fixture.b64(b'{"alg":"RS256","kid":"key"}') + "." + fixture.b64(json.dumps(payload).encode())
        token = body + "." + fixture.b64(rsa.sign(body.encode(), self.private, "SHA-256"))
        return {"challenge": challenge["challenge"], "identityToken": token}

    def signup(self, subject, email):
        ticket = self.auth.sign_in(self.proof(subject, email))["signupTicket"]
        return self.auth.finish_signup({"signupTicket": ticket})

    def test_two_users_are_distinct_and_same_user_recovers_account(self):
        one = self.signup("google-one", "one@gmail.com")
        two = self.signup("google-two", "two@gmail.com")
        self.assertNotEqual(one["playerId"], two["playerId"])
        restored = self.auth.sign_in(self.proof("google-one", "one@gmail.com"))
        self.assertEqual(restored["playerId"], one["playerId"])
        mapping = self.auth.read({"pk": "identity#" + one["identityId"], "sk": "mapping"})
        self.assertEqual(self.auth.authorize_mapping(one["identityId"], one["refreshToken"], mapping)["playerId"], one["playerId"])
        self.assertNotIn("gmail.com", repr(self.auth.table.scan()["Items"]))

    def test_test_auth_uses_separate_production_keys_and_identity_fields(self):
        reply = self.signup("google-one", "one@gmail.com")
        subject = digest("google-one")
        test_account = self.auth.read(self.auth.key("subject", subject))
        mapping = self.auth.read(identity_key(reply["identityId"]))
        session = next(row for row in self.auth.table.scan()["Items"]
                       if row.get("pk", "").startswith("google-live-test-session#"))
        self.assertTrue(self.auth.key("subject", subject)["pk"].startswith("google-live-test-subject#"))
        self.assertIsNone(self.google.read(self.google.key("subject", subject)))
        self.assertEqual(test_account["identityId"], reply["identityId"])
        self.assertEqual(mapping["googleLiveTestSubject"], subject)
        self.assertNotIn("googleSubject", mapping)
        self.assertTrue(session["pk"].startswith("google-live-test-session#"))

    def test_live_google_login_migrates_only_marked_legacy_account_and_preserves_purchase_rows(self):
        subject = digest("legacy-live-test-user")
        player, old_identity = "player-for-migration", "test-pool:legacy-identity"
        approval = "a" * 64
        subject_key = {"pk": "google-subject#" + subject, "sk": "auth"}
        old_mapping_key = identity_key(old_identity)
        legacy_package = "com.ninedragonsgames.shootshoothero"
        receipt_key = {"pk": "google-iap#live#" + legacy_package + "#receipt-hash", "sk": "receipt"}
        history_key = {"pk": "player#" + player, "sk": "google-purchase#legacy-entry"}
        for row in (
            {**subject_key, "playerId": player, "identityId": old_identity, "approvedEmailHash": approval},
            {**old_mapping_key, "playerId": player, "googleSubject": subject, "googleLiveTestNewAccount": True},
            {"pk": "google-player#" + player, "sk": "auth", "subject": subject},
            {**receipt_key, "playerId": player, "productId": "projects.gems.handful", "status": "CONSUMED"},
            {**history_key, "packageName": legacy_package, "productId": "projects.gems.handful"},
        ):
            self.auth.table.put_item(Item=row)
        self.google.cognito = lambda value: (self.cognito, {"IdentityId": "live-" + value, "Token": "cognito"})
        challenge = self.google.challenge("sign-in")
        payload = {"iss": "https://accounts.google.com", "aud": "dev-client", "exp": int(time.time()) + 60,
                   "sub": "legacy-live-test-user", "nonce": challenge["nonce"]}
        data = fixture.b64(b'{"alg":"RS256","kid":"key"}') + "." + fixture.b64(json.dumps(payload).encode())
        token = data + "." + fixture.b64(rsa.sign(data.encode("ascii"), self.private, "SHA-256"))
        status, reply = fixture.GoogleAuthApiTests.request(self, "/auth/google", body={
            "action": "sign-in", "challenge": challenge["challenge"], "identityToken": token}, platform="Android")
        self.assertEqual(status, 200, reply)
        self.assertEqual(reply["playerId"], player)
        self.assertEqual(reply["identityId"], "live-" + subject)
        migrated = self.google.read(subject_key)
        new_mapping = self.google.read(identity_key(reply["identityId"]))
        self.assertEqual(migrated["identityId"], reply["identityId"])
        self.assertNotIn("approvedEmailHash", migrated)
        self.assertIsNone(self.google.read(old_mapping_key))
        self.assertIsNone(self.google.read({"pk": "google-player#" + player, "sk": "auth"}))
        self.assertEqual(new_mapping["googleSubject"], subject)
        self.assertNotIn("googleLiveTestNewAccount", new_mapping)
        self.assertIsNotNone(self.google.read(receipt_key))
        self.assertIsNotNone(self.google.read(history_key))

    def test_unapproved_and_unverified_are_rejected(self):
        for email, verified in (("other@gmail.com", True), ("one@gmail.com", False)):
            with self.subTest(email=email, verified=verified), self.assertRaises(BossError) as error:
                self.auth.sign_in(self.proof("unknown-subject", email, verified))
            self.assertEqual(error.exception.code, "GOOGLE_TEST_NOT_APPROVED")

    def test_refresh_rotation_and_revoked_approval_fail_closed(self):
        reply = self.signup("google-one", "one@gmail.com")
        token = "n" * 40
        refreshed = self.auth.refresh({"refreshToken": reply["refreshToken"], "nextToken": token})
        self.assertEqual(refreshed["playerId"], reply["playerId"])
        self.assertEqual(self.auth.refresh({"refreshToken": reply["refreshToken"], "nextToken": token})["playerId"], reply["playerId"])
        key = self.auth.approval_key_for(approval_digest("one@gmail.com", self.secret))
        self.auth.table.update_item(Key=key, UpdateExpression="SET #s = :v",
            ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
        mapping = self.auth.read({"pk": "identity#" + reply["identityId"], "sk": "mapping"})
        with self.assertRaises(BossError): self.auth.authorize_mapping(reply["identityId"], token, mapping)
        with self.assertRaises(BossError): self.auth.refresh({"refreshToken": token, "nextToken": "m" * 40})

    def test_approval_revoked_before_signup_commit_creates_no_account(self):
        ticket = self.auth.sign_in(self.proof("google-one", "one@gmail.com"))["signupTicket"]
        raw, original, changed = self.ns["RAW_DYNAMODB"], self.ns["RAW_DYNAMODB"].transact_write_items, []
        def revoke(**kwargs):
            if not changed:
                changed.append(True)
                self.auth.table.update_item(Key=self.auth.approval_key_for(approval_digest("one@gmail.com", self.secret)),
                    UpdateExpression="SET #s = :v", ExpressionAttributeNames={"#s": "status"},
                    ExpressionAttributeValues={":v": "REVOKED"})
            return original(**kwargs)
        with patch.object(raw, "transact_write_items", side_effect=revoke), self.assertRaises(BossError):
            self.auth.finish_signup({"signupTicket": ticket})
        self.assertTrue(changed)
        self.assertFalse(any(row["pk"].startswith("google-live-test-subject#") for row in self.auth.table.scan()["Items"]))

    def test_approved_google_session_receives_one_grant_and_revocation_blocks_recovery(self):
        reply = self.signup("google-one", "one@gmail.com")
        player, identity = reply["playerId"], reply["identityId"]
        self.auth.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        approval = approval_digest("one@gmail.com", self.secret)
        guard = LiveGoogleTestPurchaseDynamo(self.ns["RAW_DYNAMODB"], self.auth.table.name, identity, player,
                                             digest("google-one"), reply["refreshToken"], approval)
        kms = boto3.client("kms", region_name="ap-northeast-2")
        key = kms.create_key()["KeyMetadata"]["KeyId"]
        play = FakePlay(player)
        with patch("project_s_google_live_iap._google_session", return_value=play), \
             patch("project_s_google_live_consume._google_session", return_value=play):
            kwargs = dict(player_id=player, purchase_token="fake-purchase-token", credentials_config={"type": "external_account"},
                          kms=kms, kms_key_id=key, now=int(time.time()), allowed_new_products={"projects.gems.handful"})
            first = claim_and_consume_live_purchase(self.auth.table, guard, **kwargs)
            replay = claim_and_consume_live_purchase(self.auth.table, guard, **kwargs)
        self.assertEqual((first["gem"], replay["gem"], replay["replayed"], play.posts), (120, 120, True, 1))
        self.auth.table.update_item(Key=self.auth.approval_key_for(approval), UpdateExpression="SET #s = :v",
            ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
        with self.assertRaises(LiveGooglePurchaseError):
            live_google_purchase_status(self.auth.table, guard, player_id=player, purchase_token="fake-purchase-token")

    def test_multi_tester_gateway_is_source_gated_and_requires_server_session(self):
        reply = self.signup("google-one", "one@gmail.com")
        player, identity = reply["playerId"], reply["identityId"]
        self.auth.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        gateway = GoogleLiveTestGateway(self.auth, self.auth.table, self.ns["RAW_DYNAMODB"])
        flags = {"GOOGLE_LIVE_MULTI_TEST_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true",
                 "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true", "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": player}
        with patch.dict(os.environ, flags):
            with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", False):
                with self.assertRaises(LiveGooglePurchaseError): gateway.capabilities(identity, reply["refreshToken"])
            with patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
                self.assertEqual(gateway.capabilities(identity, reply["refreshToken"]), {"recovery": True, "checkout": True, "allProducts": False})
                with self.assertRaises(BossError): gateway.capabilities(identity, "z" * 40)
                with self.assertRaises(BossError): gateway.capabilities("unknown-identity", reply["refreshToken"])
                self.assertEqual(gateway.status(identity, reply["refreshToken"], "test-token"), {"granted": False})
                with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="false"):
                    self.assertEqual(gateway.capabilities(identity, reply["refreshToken"]), {"recovery": True, "checkout": False, "allProducts": False})
                with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED="false"):
                    with self.assertRaises(LiveGooglePurchaseError): gateway.capabilities(identity, reply["refreshToken"])

    def test_multi_tester_gateway_grants_once_and_rejects_other_account_replay(self):
        one, two = self.signup("google-one", "one@gmail.com"), self.signup("google-two", "two@gmail.com")
        for reply in (one, two):
            self.auth.table.put_item(Item={"pk": "player#" + reply["playerId"], "sk": "gem-wallet", "gem": 0, "version": 1})
        gateway = GoogleLiveTestGateway(self.auth, self.auth.table, self.ns["RAW_DYNAMODB"])
        kms = boto3.client("kms", region_name="ap-northeast-2")
        key, play = kms.create_key()["KeyMetadata"]["KeyId"], FakePlay(one["playerId"])
        flags = {"GOOGLE_LIVE_MULTI_TEST_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true",
                 "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true",
                 "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": one["playerId"] + "," + two["playerId"]}
        kwargs = dict(credentials_config={"type": "external_account"}, kms=kms, kms_key_id=key, now=int(time.time()))
        with patch.dict(os.environ, flags), patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True), \
             patch("project_s_google_live_iap._google_session", return_value=play), \
             patch("project_s_google_live_consume._google_session", return_value=play):
            first = gateway.claim(one["identityId"], one["refreshToken"], "fake-purchase-token", **kwargs)
            replay = gateway.claim(one["identityId"], one["refreshToken"], "fake-purchase-token", **kwargs)
            with self.assertRaises(LiveGooglePurchaseError) as error:
                gateway.claim(two["identityId"], two["refreshToken"], "fake-purchase-token", **kwargs)
        self.assertEqual(error.exception.args[0], "TRANSACTION_ALREADY_BOUND")
        self.assertEqual((first["gem"], replay["gem"], replay["replayed"], play.posts), (120, 120, True, 1))
        self.assertEqual(self.auth.table.get_item(Key={"pk": "player#" + two["playerId"], "sk": "gem-wallet"})["Item"]["gem"], 0)

    def test_all_product_switch_gates_new_checkout_and_each_pack_grants_and_revokes_exactly_once(self):
        from project_s_google_live_iap import LIVE_PRODUCTS, revoke_live_google_purchase
        one = self.signup("google-one", "one@gmail.com")
        player = one["playerId"]
        self.auth.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        gateway = GoogleLiveTestGateway(self.auth, self.auth.table, self.ns["RAW_DYNAMODB"])
        kms = boto3.client("kms", region_name="ap-northeast-2")
        key = kms.create_key()["KeyMetadata"]["KeyId"]
        kwargs = dict(credentials_config={"type": "external_account"}, kms=kms, kms_key_id=key, now=int(time.time()))
        base = {"GOOGLE_LIVE_MULTI_TEST_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true",
                "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true", "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": player}

        def wallet():
            return int(self.auth.table.get_item(Key={"pk": "player#" + player, "sk": "gem-wallet"})["Item"]["gem"])

        # Switch off: only the first pack is a new checkout; paid-for packs are not accepted.
        play = FakePlay(player, "projects.gems.pouch")
        with patch.dict(os.environ, base), patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True), \
             patch("project_s_google_live_iap._google_session", return_value=play), \
             patch("project_s_google_live_consume._google_session", return_value=play):
            with self.assertRaises(LiveGooglePurchaseError) as error:
                gateway.claim(one["identityId"], one["refreshToken"], "pouch-token-off", **kwargs)
            self.assertEqual(error.exception.args[0], "PRODUCT_NOT_ENABLED")
            self.assertEqual((wallet(), play.posts), (0, 0))
        # Switch on: every pack grants its own amount once, replays without a second grant or consume, and
        # a Google void recovers exactly the amount in the original ledger entry.
        expected, tokens = 0, {}
        with patch.dict(os.environ, {**base, "GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED": "true"}), \
             patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True):
            self.assertEqual(gateway.capabilities(one["identityId"], one["refreshToken"]),
                             {"recovery": True, "checkout": True, "allProducts": True})
            for product, gems in LIVE_PRODUCTS.items():
                token = "token-" + product.split(".")[-1]
                tokens[product] = token
                play = FakePlay(player, product)
                with patch("project_s_google_live_iap._google_session", return_value=play), \
                     patch("project_s_google_live_consume._google_session", return_value=play):
                    first = gateway.claim(one["identityId"], one["refreshToken"], token, **kwargs)
                    replay = gateway.claim(one["identityId"], one["refreshToken"], token, **kwargs)
                expected += gems
                self.assertEqual((first["productId"], first["gems"], first["replayed"]), (product, gems, False))
                self.assertEqual((replay["productId"], replay["gems"], replay["replayed"]), (product, gems, True))
                self.assertEqual((wallet(), play.posts), (expected, 1), product)
            # Checkout requires the checkout switch even when all packs are enabled.
            with patch.dict(os.environ, GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED="false"):
                self.assertEqual(gateway.capabilities(one["identityId"], one["refreshToken"]),
                                 {"recovery": True, "checkout": False, "allProducts": False})
        self.assertEqual(expected, 120 + 330 + 720 + 1560 + 4200)
        for index, (product, gems) in enumerate(LIVE_PRODUCTS.items()):
            outcome = revoke_live_google_purchase(self.auth.table, self.ns["RAW_DYNAMODB"],
                voided_purchase={"purchaseToken": tokens[product], "voidedTimeMillis": "1790000000000"},
                now=1790000000 + index, allowed_player_ids={player})
            again = revoke_live_google_purchase(self.auth.table, self.ns["RAW_DYNAMODB"],
                voided_purchase={"purchaseToken": tokens[product], "voidedTimeMillis": "1790000000000"},
                now=1790000100 + index, allowed_player_ids={player})
            expected -= gems
            self.assertEqual(wallet(), expected, (product, outcome, again))
        self.assertEqual(wallet(), 0)

    def test_committed_purchase_consumes_after_tester_approval_is_revoked(self):
        one = self.signup("google-one", "one@gmail.com")
        player = one["playerId"]
        self.auth.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        gateway = GoogleLiveTestGateway(self.auth, self.auth.table, self.ns["RAW_DYNAMODB"])
        kms = boto3.client("kms", region_name="ap-northeast-2")
        key = kms.create_key()["KeyMetadata"]["KeyId"]
        class RecoverPlay(FakePlay):
            fail = True
            def post(self, url, timeout):
                if self.fail:
                    raise ConnectionError("simulated outage")
                return super().post(url, timeout)
        play = RecoverPlay(player)
        flags = {"GOOGLE_LIVE_MULTI_TEST_ENABLED": "true", "GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED": "true",
                 "GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED": "true", "GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS": player}
        with patch.dict(os.environ, flags), patch("project_s_google_live_test_gateway.LIVE_GOOGLE_MULTI_TEST_READY", True), \
             patch("project_s_google_live_iap._google_session", return_value=play), \
             patch("project_s_google_live_consume._google_session", return_value=play):
            result = gateway.claim(one["identityId"], one["refreshToken"], "pending-fake-token",
                credentials_config={"type": "external_account"}, kms=kms, kms_key_id=key, now=int(time.time()))
            self.assertEqual((result["gem"], result["consumeState"]), (120, "PENDING"))
            self.auth.table.update_item(Key=self.auth.approval_key_for(approval_digest("one@gmail.com", self.secret)),
                UpdateExpression="SET #s = :v", ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
            with self.assertRaises(BossError): gateway.status(one["identityId"], one["refreshToken"], "pending-fake-token")
            play.fail = False
            settled = run_live_consume_worker(self.auth.table, self.ns["RAW_DYNAMODB"], kms=kms, kms_key_id=key,
                credentials_config={"type": "external_account"}, now=int(time.time()) + 1,
                allowed_player_ids={player}, session_factory=lambda _: play)
        self.assertEqual((settled["status"], settled["consumed"], play.posts), ("complete", 1, 1))


if __name__ == "__main__": unittest.main()
