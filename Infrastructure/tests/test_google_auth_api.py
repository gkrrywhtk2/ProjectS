"""Exercise Google proof, account linking, and session routing through the game Lambda."""
import base64
import json
import time
import unittest

import rsa
from moto import mock_aws

import test_apple_auth_api as fixture


def b64(value):
    return base64.urlsafe_b64encode(value).rstrip(b"=").decode("ascii")


def number(value):
    return b64(value.to_bytes((value.bit_length() + 7) // 8, "big"))


@mock_aws
class GoogleAuthApiTests(unittest.TestCase):
    make_guest = fixture.AppleAuthApiTests.make_guest

    def setUp(self):
        fixture.AppleAuthApiTests.setUp(self)
        self.google = self.ns["GOOGLE_AUTH"]
        self.google.pool, self.google.audience = "test-google-pool", "dev-client"
        self.google.allow_link = self.google.allow_signup = True
        public, self.private = rsa.newkeys(1024)
        self.google.public_keys = lambda: [
            {"kid": "key", "kty": "RSA", "n": number(public.n), "e": number(public.e)}]
        self.google.cognito = lambda subject: (
            self.cognito, {"IdentityId": "google-" + subject, "Token": "cognito"})

    def tearDown(self):
        fixture.AppleAuthApiTests.tearDown(self)

    def request(self, path, identity=None, body=None, session=None, platform="iOS", google_session=None):
        headers = {"Platform": platform, "X-ProjectS-Apple-Session": session,
                   "X-ProjectS-Google-Session": google_session}
        event = {"resource": path, "httpMethod": "GET" if body is None else "POST", "headers": headers,
                 "requestContext": {"identity": {"cognitoIdentityId": identity}}}
        if body is not None:
            event["body"] = json.dumps(body)
        response = self.ns["lambda_handler"](event, None)
        return response["statusCode"], json.loads(response["body"])

    def google_proof(self, path, subject, identity=None, apple_session=None, **claims):
        status, result = self.request(path, identity, {"action": "challenge"}, session=apple_session)
        self.assertEqual(status, 200, result)
        payload = {"iss": "https://accounts.google.com", "aud": "dev-client", "exp": int(time.time()) + 60,
                   "sub": subject, "nonce": result["nonce"], **claims}
        data = ".".join([b64(b'{"alg":"RS256","kid":"key"}'), b64(json.dumps(payload).encode())])
        token = data + "." + b64(rsa.sign(data.encode("ascii"), self.private, "SHA-256"))
        return {"challenge": result["challenge"], "identityToken": token}

    def test_guest_transition_and_android_sign_in_preserve_uid_and_progress(self):
        uid = self.make_guest("guest")
        route = "/auth/google/link"
        proof = self.google_proof(route, "user-b", "guest")
        body = {"action": "link", "snapshotVersion": 7, **proof}
        status, linked = self.request(route, "guest", body)
        self.assertEqual(status, 200, linked)
        self.assertEqual(linked["playerId"], uid)
        self.assertEqual(self.request("/bootstrap", "guest"), (403, {"error": "GOOGLE_SIGN_IN_REQUIRED"}))
        self.assertEqual(self.request("/account-reset", "guest", {})[0], 403)
        self.assertEqual(self.request("/bootstrap", linked["identityId"])[0], 401)
        self.assertIsNotNone(self.google.read(self.google.key("player", uid)))

        proof = self.google_proof("/auth/google", "user-b")
        status, android = self.request("/auth/google", body={"action": "sign-in", **proof}, platform="Android")
        self.assertEqual(status, 200, android)
        status, state = self.request("/bootstrap", android["identityId"], platform="Android",
                                     google_session=android["refreshToken"])
        self.assertEqual(status, 200, state)
        self.assertEqual(state["state"]["playerId"], uid)
        self.assertTrue(state["state"]["profile"]["tutorialComplete"])
        self.assertTrue(state["capabilities"]["googleLinked"])
        self.assertEqual(state["economySnapshot"]["wallet"]["gold"], 612)

    def test_apple_account_rejects_google_challenge_and_link(self):
        uid = self.make_guest("guest")
        route = "/auth/google/link"
        proof = self.google_proof(route, "user-c", "guest")
        status, apple = self.request("/auth/apple/link", "guest",
                                     {"action": "link", "subject": "apple-user", "snapshotVersion": 7})
        self.assertEqual(status, 200, apple)
        identity, session = apple["identityId"], apple["refreshToken"]
        expected = (409, {"error": "GOOGLE_ACCOUNT_CHANGED"})
        self.assertEqual(self.request(route, identity, {"action": "challenge"}, session), expected)
        self.assertEqual(self.request(route, identity, {"action": "link", **proof}, session), expected)
        self.assertEqual(self.request(route, "guest", {"action": "link", "snapshotVersion": 7, **proof}),
                         (403, {"error": "APPLE_SIGN_IN_REQUIRED"}))
        status, bootstrap = self.request("/bootstrap", identity, session=session)
        self.assertEqual(status, 200)
        self.assertTrue(bootstrap["capabilities"]["appleLinked"])
        self.assertFalse(bootstrap["capabilities"]["googleLink"])
        self.assertFalse(bootstrap["capabilities"]["googleLinked"])
        self.assertEqual(bootstrap["state"]["playerId"], uid)
        self.assertIsNone(self.google.read(self.google.key("player", uid)))

    def test_uid_condition_blocks_apple_after_google_on_a_different_guest_identity(self):
        uid = self.make_guest("guest")
        route = "/auth/google/link"
        proof = self.google_proof(route, "user-c", "guest")
        status, google = self.request(route, "guest", {"action": "link", "snapshotVersion": 7, **proof})
        self.assertEqual(status, 200, google)
        self.google.table.put_item(Item={"pk": "identity#second-guest", "sk": "mapping", "playerId": uid})
        status, _ = self.request("/auth/apple/link", "second-guest",
                                 {"action": "link", "subject": "apple-user", "snapshotVersion": 7})
        self.assertEqual(status, 409)
        self.assertIsNone(self.auth.read(self.auth.key("player", uid)))
        self.assertIsNotNone(self.google.read(self.google.key("player", uid)))

    def test_uid_condition_blocks_google_after_apple_on_a_different_guest_identity(self):
        uid = self.make_guest("guest")
        status, apple = self.request("/auth/apple/link", "guest",
                                     {"action": "link", "subject": "apple-user", "snapshotVersion": 7})
        self.assertEqual(status, 200, apple)
        self.google.table.put_item(Item={"pk": "identity#second-guest", "sk": "mapping", "playerId": uid})
        route = "/auth/google/link"
        proof = self.google_proof(route, "user-c", "second-guest")
        status, _ = self.request(route, "second-guest", {"action": "link", "snapshotVersion": 7, **proof})
        self.assertEqual(status, 409)
        self.assertIsNone(self.google.read(self.google.key("player", uid)))
        self.assertIsNotNone(self.auth.read(self.auth.key("player", uid)))

    def test_existing_dual_links_keep_both_login_routes(self):
        from project_s_apple_auth import digest, identity_key

        uid = self.make_guest("guest")
        status, apple = self.request("/auth/apple/link", "guest",
                                     {"action": "link", "subject": "apple-user", "snapshotVersion": 7})
        self.assertEqual(status, 200, apple)
        subject = digest("legacy-google")
        google_identity = "google-" + subject
        for row in (
            {**self.google.key("player", uid), "subject": subject},
            {**self.google.key("subject", subject), "playerId": uid, "identityId": google_identity},
            {**identity_key(google_identity), "playerId": uid, "googleSubject": subject},
        ):
            self.google.table.put_item(Item=row)
        proof = self.google_proof("/auth/google", "legacy-google")
        status, google = self.request("/auth/google", body={"action": "sign-in", **proof})
        self.assertEqual(status, 200, google)
        self.assertEqual(google["playerId"], uid)
        for status, bootstrap in (
            self.request("/bootstrap", apple["identityId"], session=apple["refreshToken"]),
            self.request("/bootstrap", google_identity, google_session=google["refreshToken"]),
        ):
            self.assertEqual(status, 200)
            self.assertEqual(bootstrap["state"]["playerId"], uid)
            self.assertTrue(bootstrap["capabilities"]["appleLinked"])
            self.assertTrue(bootstrap["capabilities"]["googleLinked"])
            self.assertEqual(bootstrap["economySnapshot"]["wallet"]["gold"], 612)

    def test_wrong_audience_replay_signup_and_flag_changes(self):
        route = "/auth/google"
        wrong = self.google_proof(route, "user-a", aud="other-client")
        self.assertEqual(self.request(route, body={"action": "sign-in", **wrong}),
                         (401, {"error": "GOOGLE_PROOF_INVALID"}))
        body = {"action": "sign-in", **self.google_proof(route, "user-a")}
        status, pending = self.request(route, body=body)
        self.assertEqual(status, 200)
        self.assertNotIn("playerId", pending)
        self.assertEqual(self.request(route, body=body), (409, {"error": "GOOGLE_CHALLENGE_EXPIRED"}))
        status, signup = self.request(route, body={"action": "signup", **pending})
        self.assertEqual(status, 200, signup)
        self.google.allow_signup = self.google.allow_link = False
        status, login = self.request(route, body={"action": "sign-in", **self.google_proof(route, "user-a")})
        self.assertEqual(status, 200, login)
        self.assertEqual(login["playerId"], signup["playerId"])
        self.assertEqual(self.request(route, body={"action": "challenge"}, platform="EDITOR"),
                         (403, {"error": "GOOGLE_MOBILE_REQUIRED"}))


@mock_aws
class GoogleAuthLiveEnvironmentTests(GoogleAuthApiTests):
    """Public launch: the same Google link and sign-in flow works against the live environment."""

    def setUp(self):
        super().setUp()
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"

    def test_guest_links_google_and_signs_in_again_with_live_gem_ledger(self):
        uid = self.make_guest("guest")
        route = "/auth/google/link"
        proof = self.google_proof(route, "user-live", "guest")
        status, linked = self.request(route, "guest", {"action": "link", "snapshotVersion": 7, **proof})
        self.assertEqual(status, 200, linked)
        self.assertEqual(linked["playerId"], uid)
        proof = self.google_proof("/auth/google", "user-live")
        status, android = self.request("/auth/google", body={"action": "sign-in", **proof}, platform="Android")
        self.assertEqual(status, 200, android)
        status, state = self.request("/bootstrap", android["identityId"], platform="Android",
                                     google_session=android["refreshToken"])
        self.assertEqual(status, 200, state)
        self.assertEqual(state["state"]["playerId"], uid)
        self.assertTrue(state["capabilities"]["googleLinked"])
        wallet = state["economySnapshot"]["wallet"]
        self.assertEqual((wallet["purchasedGem"], wallet["purchasedGemVersion"]), (0, 1))
        self.assertGreaterEqual(state["liveGemVersion"], 1)
