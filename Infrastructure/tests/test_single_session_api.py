"""Concurrent provider sessions, including an in-flight write fence."""
import os
import unittest
from unittest.mock import patch

from botocore.exceptions import ClientError
from moto import mock_aws

import test_google_auth_api as google_fixture
import test_apple_auth_api as apple_fixture
from project_s_account_reset import AUTH_GUARD, PLAYER, WITHDRAWAL_GUARD, encoded
from project_s_boss.domain import BossError


@mock_aws
class SingleSessionApiTests(unittest.TestCase):
    request = google_fixture.GoogleAuthApiTests.request
    google_proof = google_fixture.GoogleAuthApiTests.google_proof
    make_guest = google_fixture.GoogleAuthApiTests.make_guest

    def setUp(self):
        google_fixture.GoogleAuthApiTests.setUp(self)
        self.addCleanup(google_fixture.GoogleAuthApiTests.tearDown, self)
        flag = patch.dict(os.environ, PROJECT_S_SINGLE_SESSION="true")
        flag.start()
        self.addCleanup(flag.stop)
        metadata = self.ns["client_metadata_from_event"]
        self.ns["client_metadata_from_event"] = lambda event: {
            **metadata(event), "build": 218536662, "environment": "dev"}

    def link_google(self):
        player = self.make_guest("session-guest")
        proof = self.google_proof("/auth/google/link", "same-google", "session-guest")
        status, reply = self.request("/auth/google/link", "session-guest",
            {"action": "link", "snapshotVersion": 7, **proof})
        self.assertEqual(status, 200, reply)
        return player, reply

    def test_second_device_fails_and_invalidates_first_until_a_fresh_login(self):
        player, first = self.link_google()
        identity, token = first["identityId"], first["refreshToken"]
        status, boot = self.request("/bootstrap", identity, google_session=token, platform="Android")
        self.assertEqual(status, 200, boot)
        self.assertTrue(boot["capabilities"]["singleSession"])
        auth_fence = AUTH_GUARD.get()
        withdrawal_fence = WITHDRAWAL_GUARD.get()
        proof = self.google_proof("/auth/google", "same-google")
        status, second = self.request("/auth/google", body={"action": "sign-in", **proof}, platform="iOS")
        self.assertEqual((status, second), (409, {"error": "GOOGLE_DUPLICATE_SESSION"}))
        self.assertEqual(self.request("/bootstrap", identity, google_session=token),
                         (401, {"error": "GOOGLE_SESSION_EXPIRED"}))
        # A request that passed authentication before the conflict must not
        # commit a save after both sessions have been invalidated.
        PLAYER.set(player)
        AUTH_GUARD.set(auth_fence)
        WITHDRAWAL_GUARD.set(withdrawal_fence)
        with self.assertRaises(ClientError):
            self.ns["DYNAMODB"].transact_write_items(TransactItems=[{"Update": {
                "TableName": self.ns["TABLE"].name,
                "Key": encoded({"pk": "player#" + player, "sk": "wallet"}),
                "UpdateExpression": "SET gold = :gold", "ExpressionAttributeValues": encoded({":gold": 999})}}])
        self.assertEqual(self.google.table.get_item(Key={"pk": "player#" + player, "sk": "wallet"})["Item"]["gold"], 612)
        proof = self.google_proof("/auth/google", "same-google")
        status, fresh = self.request("/auth/google", body={"action": "sign-in", **proof}, platform="iOS")
        self.assertEqual((status, fresh.get("playerId")), (200, player))
        self.assertEqual(self.request("/bootstrap", identity, google_session=fresh["refreshToken"])[0], 200)

    def test_clean_logout_releases_the_presence_without_invalidating_new_login(self):
        player, first = self.link_google()
        self.assertEqual(self.request("/auth/google", body={"action": "logout", "refreshToken": first["refreshToken"]})[0], 200)
        proof = self.google_proof("/auth/google", "same-google")
        status, second = self.request("/auth/google", body={"action": "sign-in", **proof})
        self.assertEqual((status, second.get("playerId")), (200, player))

    def test_legacy_session_rejected_during_rollout_does_not_revive_after_rollback(self):
        os.environ["PROJECT_S_SINGLE_SESSION"] = "false"
        player, old = self.link_google()
        self.assertEqual(self.request("/bootstrap", old["identityId"], google_session=old["refreshToken"])[0], 200)
        auth_fence, withdrawal_fence = AUTH_GUARD.get(), WITHDRAWAL_GUARD.get()
        os.environ["PROJECT_S_SINGLE_SESSION"] = "true"
        self.assertEqual(self.request("/bootstrap", old["identityId"], google_session=old["refreshToken"])[0], 401)
        PLAYER.set(player)
        AUTH_GUARD.set(auth_fence)
        WITHDRAWAL_GUARD.set(withdrawal_fence)
        with self.assertRaises(ClientError):
            self.ns["DYNAMODB"].transact_write_items(TransactItems=[{"Update": {
                "TableName": self.ns["TABLE"].name,
                "Key": encoded({"pk": "player#" + player, "sk": "wallet"}),
                "UpdateExpression": "SET gold = :gold", "ExpressionAttributeValues": encoded({":gold": 999})}}])
        os.environ["PROJECT_S_SINGLE_SESSION"] = "false"
        self.assertEqual(self.request("/bootstrap", old["identityId"], google_session=old["refreshToken"])[0], 401)

    def test_revoked_presence_session_stays_revoked_after_feature_rollback(self):
        _, first = self.link_google()
        proof = self.google_proof("/auth/google", "same-google")
        self.assertEqual(self.request("/auth/google", body={"action": "sign-in", **proof})[0], 409)
        os.environ["PROJECT_S_SINGLE_SESSION"] = "false"
        self.assertEqual(self.request("/bootstrap", first["identityId"], google_session=first["refreshToken"])[0], 401)
        proof = self.google_proof("/auth/google", "same-google")
        status, fresh = self.request("/auth/google", body={"action": "sign-in", **proof})
        self.assertEqual(status, 200, fresh)
        status, boot = self.request("/bootstrap", fresh["identityId"], google_session=fresh["refreshToken"])
        self.assertEqual(status, 200, boot)
        self.assertFalse(boot["capabilities"]["singleSession"])

    def test_competing_session_creation_invalidates_winner_even_if_both_read_empty(self):
        player, first = self.link_google()
        self.request("/auth/google", body={"action": "logout", "refreshToken": first["refreshToken"]})
        subject = self.google.read(self.google.key("player", player))["subject"]
        cognito, value = self.google.cognito(subject)
        _, actions_a = self.google.new_session(subject, player, cognito, value)
        _, actions_b = self.google.new_session(subject, player, cognito, value)
        self.google.commit(actions_a)
        with self.assertRaises(BossError) as failure:
            self.google.commit(actions_b)
        self.assertEqual(failure.exception.code, "GOOGLE_DUPLICATE_SESSION")
        self.assertEqual(self.google.presence.read(player)["status"], "REVOKED")

    def test_expired_presence_can_move_to_another_device_without_revoking_the_new_session(self):
        player, first = self.link_google()
        clock = [1000]
        self.google.presence.now = lambda: clock[0]
        self.google.presence.touch(player, self.google.session(first["refreshToken"])["sessionFamily"])
        clock[0] += 61
        proof = self.google_proof("/auth/google", "same-google")
        status, second = self.request("/auth/google", body={"action": "sign-in", **proof})
        self.assertEqual((status, second.get("playerId")), (200, player))
        self.assertEqual(self.request("/bootstrap", first["identityId"], google_session=first["refreshToken"])[0], 401)
        self.assertEqual(self.request("/bootstrap", second["identityId"], google_session=second["refreshToken"])[0], 200)

    def test_google_purchase_status_is_fenced_when_a_second_device_invalidates_the_session(self):
        from project_s_google_live_session import LiveGoogleAccountPurchaseDynamo
        from project_s_google_live_iap import LiveGooglePurchaseError
        player, first = self.link_google()
        token, identity = first["refreshToken"], first["identityId"]
        session = self.google.session(token)
        scoped = LiveGoogleAccountPurchaseDynamo(self.ns["RAW_DYNAMODB"], self.ns["TABLE"].name,
            identity, player, session["subject"], token, session.get("sessionEpoch"), session["sessionFamily"])
        request = [{"Get": {"TableName": self.ns["TABLE"].name,
                    "Key": encoded({"pk": "player#" + player, "sk": "wallet"})}}]
        self.assertTrue(scoped.transact_get_items(TransactItems=request)["Responses"][0].get("Item"))
        proof = self.google_proof("/auth/google", "same-google")
        self.assertEqual(self.request("/auth/google", body={"action": "sign-in", **proof})[0], 409)
        with self.assertRaisesRegex(LiveGooglePurchaseError, "ACCOUNT_CHANGED"):
            scoped.transact_get_items(TransactItems=request)


@mock_aws
class SingleAppleSessionApiTests(unittest.TestCase):
    request = apple_fixture.AppleAuthApiTests.request
    make_guest = apple_fixture.AppleAuthApiTests.make_guest

    def setUp(self):
        apple_fixture.AppleAuthApiTests.setUp(self)
        self.addCleanup(apple_fixture.AppleAuthApiTests.tearDown, self)
        flag = patch.dict(os.environ, PROJECT_S_SINGLE_SESSION="true")
        flag.start()
        self.addCleanup(flag.stop)
        metadata = self.ns["client_metadata_from_event"]
        self.ns["client_metadata_from_event"] = lambda event: {
            **metadata(event), "build": 218536662, "environment": "dev"}

    def test_apple_login_conflict_invalidates_both_sessions(self):
        player = self.make_guest("apple-guest")
        status, first = self.request("/auth/apple/link", "apple-guest",
            {"action": "link", "subject": "apple-user", "snapshotVersion": 7})
        self.assertEqual(status, 200, first)
        status, conflict = self.request("/auth/apple", body={"action": "sign-in", "subject": "apple-user"})
        self.assertEqual((status, conflict), (409, {"error": "APPLE_DUPLICATE_SESSION"}))
        self.assertEqual(self.request("/bootstrap", first["identityId"], session=first["refreshToken"])[0], 401)
        status, fresh = self.request("/auth/apple", body={"action": "sign-in", "subject": "apple-user"})
        self.assertEqual((status, fresh.get("playerId")), (200, player))


if __name__ == "__main__":
    unittest.main()
