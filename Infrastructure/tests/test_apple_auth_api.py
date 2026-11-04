"""Verify Apple account routing against the actual game Lambda and DynamoDB transactions."""
import json
from datetime import datetime, timedelta, timezone
import unittest
from unittest.mock import Mock
from moto import mock_aws

import test_account_reset_api as fixture
from project_s_account_reset import AUTH_GUARD
from project_s_apple_auth import identity_key


@mock_aws
class AppleAuthApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.auth = self.ns["APPLE_AUTH"]
        self.auth.secret_arn = "test-secret"
        self.auth.pool = "test-apple-pool"
        base_metadata = self.ns["client_metadata_from_event"]
        self.ns["client_metadata_from_event"] = lambda event: {
            **base_metadata(event), "platform": (event.get("headers") or {}).get("Platform", "iOS"),
            "environmentMatches": True,
        }
        self.auth.config = lambda: {"allowLink": True, "allowSignup": True}
        self.auth.proof = Mock(side_effect=lambda payload, *_: payload["subject"])
        self.cognito = Mock()
        self.cognito.get_credentials_for_identity.return_value = {
            "Credentials": {"AccessKeyId": "access", "SecretKey": "secret", "SessionToken": "aws-session",
                            "Expiration": datetime.now(timezone.utc) + timedelta(hours=1)}}
        self.auth.cognito = lambda subject: (self.cognito, {"IdentityId": "apple-" + subject, "Token": "cognito"})

    def tearDown(self):
        AUTH_GUARD.set(None)
        fixture.AccountResetApiTests.tearDown(self)

    def request(self, path, identity=None, body=None, session=None, platform="iOS"):
        headers = {"Platform": platform, "X-ProjectS-Apple-Session": session}
        event = {"resource": path, "httpMethod": "GET" if body is None else "POST", "headers": headers,
                 "requestContext": {"identity": {"cognitoIdentityId": identity}}}
        if body is not None:
            event["body"] = json.dumps(body)
        response = self.ns["lambda_handler"](event, None)
        return response["statusCode"], json.loads(response["body"])

    def make_guest(self, identity):
        status, bootstrap = self.request("/bootstrap", identity)
        self.assertEqual(status, 200, bootstrap)
        player = bootstrap["state"]["playerId"]
        table = self.auth.table
        table.update_item(Key={"pk": "player#" + player, "sk": "state"},
                          UpdateExpression="SET profile.tutorialComplete = :done",
                          ExpressionAttributeValues={":done": True})
        table.update_item(Key={"pk": "player#" + player, "sk": "wallet"},
                          UpdateExpression="SET gold = :gold", ExpressionAttributeValues={":gold": 612})
        _, progressed = self.request("/bootstrap", identity)
        self.assertEqual(progressed["economySnapshot"]["wallet"]["gold"], 612)
        # The fixture uses the same saved snapshot shape that bootstrap reads in production.
        from decimal import Decimal
        snapshot = json.loads(json.dumps(progressed["economySnapshot"]), parse_float=Decimal)
        table.put_item(Item={"pk": "player#" + player, "sk": "player-snapshot", "snapshotVersion": 7,
                             "snapshot": snapshot})
        return player

    def test_link_and_second_device_keep_canonical_uid_and_progress(self):
        uid = self.make_guest("guest-a")
        status, linked = self.request("/auth/apple/link", "guest-a",
                                      {"action": "link", "subject": "person", "snapshotVersion": 7})
        self.assertEqual(status, 200, linked)
        self.assertEqual(linked["playerId"], uid)
        self.assertEqual(self.request("/bootstrap", "guest-a"), (403, {"error": "APPLE_SIGN_IN_REQUIRED"}))
        self.assertEqual(self.request("/bootstrap", "apple-person")[0], 401)
        self.assertEqual(self.request("/account-reset", "guest-a", {})[0], 403)

        status, device_b = self.request("/auth/apple", body={"action": "sign-in", "subject": "person"})
        self.assertEqual(status, 200, device_b)
        self.assertEqual(device_b["playerId"], uid)
        self.assertNotEqual(device_b["refreshToken"], linked["refreshToken"])
        status, result = self.request("/bootstrap", "apple-person", session=device_b["refreshToken"])
        self.assertEqual(status, 200, result)
        self.assertFalse(result["created"])
        self.assertEqual(result["state"]["playerId"], uid)
        self.assertTrue(result["state"]["profile"]["tutorialComplete"])
        self.assertEqual(result["economySnapshot"]["wallet"]["gold"], 612)
        self.assertEqual(self.auth.read({"pk": "player#" + uid, "sk": "player-snapshot"})["snapshotVersion"], 7)
        self.assertEqual(self.request("/auth/apple", body={"action": "logout", "refreshToken": linked["refreshToken"]})[0], 200)
        self.assertEqual(self.request("/bootstrap", "apple-person", session=linked["refreshToken"])[0], 401)
        refresh = {"action": "refresh", "refreshToken": device_b["refreshToken"], "nextToken": "new" * 16}
        self.assertEqual(self.request("/auth/apple", body=refresh)[1]["playerId"], uid)
        self.assertEqual(self.request("/auth/apple", body=refresh)[1]["playerId"], uid)
        self.assertEqual(self.request("/bootstrap", "apple-person", session=device_b["refreshToken"])[0], 401)
        self.assertEqual(self.request("/bootstrap", "apple-person", session=refresh["nextToken"])[0], 200)

    def test_conflict_and_stale_snapshot_preserve_guest(self):
        first = self.make_guest("guest-a")
        second = self.make_guest("guest-b")
        def link(guest, version):
            return self.request("/auth/apple/link", guest, {"action": "link", "subject": "person", "snapshotVersion": version})
        self.assertEqual(link("guest-a", 6)[0], 409)
        self.assertNotIn("appleLinked", self.auth.read(identity_key("guest-a")))
        self.assertEqual(link("guest-a", 7)[1]["playerId"], first)
        self.assertEqual(link("guest-b", 7), (409, {"error": "APPLE_ALREADY_LINKED"}))
        self.assertEqual(self.request("/bootstrap", "guest-b")[1]["state"]["playerId"], second)

    def test_title_signup_requires_confirmation_and_editor_is_rejected(self):
        status, pending = self.request("/auth/apple", body={"action": "sign-in", "subject": "first"})
        self.assertEqual(status, 200, pending)
        self.assertIsNone(self.auth.read(identity_key("apple-first")))
        status, created = self.request("/auth/apple", body={"action": "signup", "signupTicket": pending["signupTicket"]})
        self.assertEqual(status, 200, created)
        status, result = self.request("/bootstrap", "apple-first", session=created["refreshToken"])
        self.assertEqual(status, 200, result)
        self.assertTrue(result["created"])
        self.assertEqual(result["state"]["playerId"], created["playerId"])
        self.assertEqual(self.request("/auth/apple", body={"action": "challenge"}, platform="EDITOR"),
                         (403, {"error": "APPLE_IOS_REQUIRED"}))


class AppleTokenVerificationTests(unittest.TestCase):
    def test_signature_audience_expiry_and_nonce_are_enforced(self):
        import base64
        import rsa
        from project_s_apple_auth import ISSUER, verify_token
        from project_s_boss.domain import BossError

        def b64(value):
            return base64.urlsafe_b64encode(value).rstrip(b"=").decode()

        def number(value):
            return b64(value.to_bytes((value.bit_length() + 7) // 8, "big"))

        public, private = rsa.newkeys(1024)
        keys = [{"kid": "key", "kty": "RSA", "n": number(public.n), "e": number(public.e)}]
        now = datetime.now(timezone.utc).timestamp()
        baseline = {"iss": ISSUER, "aud": "dev.bundle", "exp": now + 60, "nonce": "once", "sub": "apple-user"}
        header = b64(b'{"kid":"key","alg":"RS256"}')

        def sign(claims):
            signed = header + "." + b64(json.dumps(claims).encode())
            return signed + "." + b64(rsa.sign(signed.encode(), private, "SHA-256"))

        self.assertEqual(verify_token(sign(baseline), "dev.bundle", keys, "once"), "apple-user")
        for changed in ({"aud": "live.bundle"}, {"exp": now - 1}, {"nonce": "replayed"}, {"iss": "https://example.invalid"}):
            with self.assertRaises(BossError):
                verify_token(sign({**baseline, **changed}), "dev.bundle", keys, "once")
        signed = sign(baseline)
        tampered = header + "." + b64(json.dumps({**baseline, "sub": "other"}).encode()) + "." + signed.split(".")[2]
        with self.assertRaises(BossError):
            verify_token(tampered, "dev.bundle", keys, "once")
