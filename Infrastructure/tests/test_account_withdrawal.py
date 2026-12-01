"""Exercise the game Lambda and real transaction shapes on isolated test accounts."""
import json
import secrets
import unittest

from moto import mock_aws
from unittest.mock import Mock
from test_apple_auth_api import AppleAuthApiTests as Fixture
from project_s_account_withdrawal import GRACE, key, queue_key

ROUTE = "/account-withdrawal"


@mock_aws
class WithdrawalTests(unittest.TestCase):
    make_guest = Fixture.make_guest

    def setUp(self):
        Fixture.setUp(self)
        self.google = self.ns["GOOGLE_AUTH"]
        self.google.pool = "test-google-pool"
        self.google.config = self.auth.config
        self.google.proof = self.auth.proof
        self.google.cognito = lambda subject: (self.cognito, {"IdentityId": "google-" + subject, "Token": "cognito"})
        self.withdrawal = self.ns["WITHDRAWAL"]
        self.clock = 2_000_000_000
        self.withdrawal.now = self.auth.withdrawal.now = self.google.withdrawal.now = lambda: self.clock

    def tearDown(self):
        Fixture.tearDown(self)

    def request(self, path, identity=None, body=None, session=None, guest=None, google=None):
        event = {"resource": path, "httpMethod": "GET" if body is None else "POST",
                 "headers": {"X-ProjectS-Apple-Session": session, "X-ProjectS-Google-Session": google,
                             "X-ProjectS-Guest-Session": guest},
                 "requestContext": {"identity": {"cognitoIdentityId": identity}}}
        if body is not None:
            event["body"] = json.dumps(body)
        result = self.ns["lambda_handler"](event, None)
        return result["statusCode"], json.loads(result["body"])

    def start(self, identity, **headers):
        status, result = self.request(ROUTE, identity, {"action": "challenge"}, **headers)
        self.assertEqual(status, 200, result)
        return {"action": "submit", **result}

    def submit(self, identity, request, **headers):
        status, result = self.request(ROUTE, identity, request, **headers)
        self.assertEqual(status, 200, result)
        return result

    def test_guest_confirmation_replay_and_explicit_login_preserve_progress(self):
        uid = self.make_guest("guest")
        request = self.start("guest")
        wrong = "0001" if request["confirmationCode"] == "0000" else "0000"
        self.assertEqual(self.request(ROUTE, "guest", {**request, "confirmationCode": wrong})[0], 400)
        self.assertEqual(self.request(ROUTE, "someone-else", request)[0], 400)
        self.assertEqual(self.request("/bootstrap", "guest")[0], 200)
        receipt = self.submit("guest", request)
        self.assertEqual(receipt["deletionDueAt"], self.clock + GRACE)
        self.assertEqual(self.submit("guest", request), receipt)
        self.assertEqual(self.request("/bootstrap", "guest"), (403, {"error": "ACCOUNT_WITHDRAWAL_PENDING"}))

        self.clock += GRACE - 1
        status, login = self.request(ROUTE, "guest", {"action": "guest-sign-in"})
        self.assertEqual(status, 200, login)
        self.assertEqual(self.request("/bootstrap", "guest")[0], 401)
        status, state = self.request("/bootstrap", "guest", guest=login["guestSession"])
        self.assertEqual(status, 200, state)
        self.assertEqual(state["state"]["playerId"], uid)
        self.assertEqual(state["economySnapshot"]["wallet"]["gold"], 612)
        self.assertFalse(self.withdrawal.read(queue_key(receipt["deletionDueAt"], request["requestId"])))

    def test_exact_deadline_blocks_cancellation_and_worker_retires_old_guest(self):
        uid = self.make_guest("guest")
        self.submit("guest", self.start("guest"))
        self.clock += GRACE
        self.assertEqual(self.request(ROUTE, "guest", {"action": "guest-sign-in"})[0], 403)
        for _ in range(4):
            self.ns["lambda_handler"]({"source": "aws.events", "detail-type": "Scheduled Event"}, None)
        self.assertFalse(self.withdrawal.read({"pk": "player#" + uid, "sk": "state"}))
        self.assertFalse(self.withdrawal.read(key(uid)))
        self.assertEqual(self.request(ROUTE, "guest", {"action": "guest-sign-in"}), (403, {"error": "ACCOUNT_RETIRED"}))
        self.assertNotEqual(self.request("/bootstrap", "new-guest")[1]["state"]["playerId"], uid)

    def test_old_schedule_cannot_delete_new_request(self):
        uid = self.make_guest("guest")
        request = self.start("guest")
        due = self.submit("guest", request)["deletionDueAt"]
        queued = self.withdrawal.read(queue_key(due, request["requestId"]))
        self.clock += 1
        token = self.request(ROUTE, "guest", {"action": "guest-sign-in"})[1]["guestSession"]
        second = self.start("guest", guest=token)
        self.submit("guest", second, guest=token)
        self.clock = due
        self.withdrawal.purge_step(queued, self.ns["account_reset_service"]())
        self.assertEqual(self.withdrawal.read(key(uid))["requestId"], second["requestId"])
        self.assertTrue(self.withdrawal.read({"pk": "player#" + uid, "sk": "state"}))

    def test_apple_and_google_refresh_cannot_cancel_other_login_does_not_cancel(self):
        for provider in ("apple", "google"):
            with self.subTest(provider=provider):
                owner = f"guest-{provider}"
                uid = self.make_guest(owner)
                status, linked = self.request(f"/auth/{provider}/link", owner,
                    {"action": "link", "subject": "owner", "snapshotVersion": 7})
                self.assertEqual(status, 200, linked)
                header = "session" if provider == "apple" else "google"
                tokens = {header: linked["refreshToken"]}
                identity = linked["identityId"]
                self.submit(identity, self.start(identity, **tokens), **tokens)
                status, refresh = self.request(f"/auth/{provider}", body={"action": "refresh",
                    "refreshToken": linked["refreshToken"], "nextToken": secrets.token_urlsafe(32)})
                self.assertEqual((status, refresh["error"]), (401, provider.upper() + "_SESSION_EXPIRED"))
                other = self.request(f"/auth/{provider}", body={"action": "sign-in", "subject": "another"})[1]
                self.assertIn("signupTicket", other)
                self.assertEqual(self.withdrawal.read(key(uid))["withdrawalStatus"], "PENDING_DELETION")
                status, login = self.request(f"/auth/{provider}", body={"action": "sign-in", "subject": "owner"})
                self.assertEqual(status, 200, login)
                self.assertEqual(login["playerId"], uid)
                self.assertEqual(self.request("/bootstrap", identity, **tokens)[0], 401)
                status, state = self.request("/bootstrap", identity, **{header: login["refreshToken"]})
                self.assertEqual(status, 200, state)
                self.assertEqual(state["economySnapshot"]["wallet"]["gold"], 612)

    def test_purge_retries_apple_revocation_then_allows_fresh_signup(self):
        uid = self.make_guest("guest")
        status, login = self.request("/auth/apple/link", "guest", {
            "action": "link", "subject": "owner", "snapshotVersion": 7})
        self.assertEqual(status, 200, login)
        identity, token = login["identityId"], login["refreshToken"]
        self.submit(identity, self.start(identity, session=token), session=token)
        self.auth.table.update_item(Key=self.auth.key("subject", "owner"),
            UpdateExpression="SET revocationCiphertext = :value",
            ExpressionAttributeValues={":value": "encrypted-token"})
        self.clock += GRACE
        schedule = {"source": "aws.events", "detail-type": "Scheduled Event"}
        self.auth.revoke_for_withdrawal = Mock(side_effect=OSError("temporary"))
        with self.assertLogs(level="ERROR"):
            for _ in range(4):
                self.ns["lambda_handler"](schedule, None)
        self.assertEqual(self.withdrawal.read(key(uid))["withdrawalStatus"], "DELETING")
        self.assertFalse(self.withdrawal.read({"pk": "player#" + uid, "sk": "state"}))
        self.assertIsNotNone(self.auth.read(self.auth.key("subject", "owner")))
        self.auth.revoke_for_withdrawal = Mock()
        self.ns["lambda_handler"](schedule, None)
        self.auth.revoke_for_withdrawal.assert_called_once_with("encrypted-token")
        self.assertIsNone(self.auth.read(self.auth.key("subject", "owner")))
        self.assertEqual(self.request("/bootstrap", identity, session=token)[0], 401)
        status, pending = self.request("/auth/apple", body={"action": "sign-in", "subject": "owner"})
        self.assertEqual(status, 200, pending)
        status, fresh = self.request("/auth/apple", body={"action": "signup", **pending})
        self.assertEqual(status, 200, fresh)
        self.assertNotEqual(fresh["playerId"], uid)
        status, state = self.request("/bootstrap", identity, session=fresh["refreshToken"])
        self.assertEqual(status, 200, state)
        self.assertEqual(state["economySnapshot"]["wallet"]["gold"], 0)

    def test_admin_filter_pages_pending_accounts_and_removes_restored_account(self):
        import sys
        from pathlib import Path
        sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "admin-api" / "src"))
        try:
            from player_reader import PlayerReader
        finally:
            sys.path.pop(0)
        first = self.make_guest("guest-first")
        second = self.make_guest("guest-second")
        self.submit("guest-first", self.start("guest-first"))
        self.clock += 60
        self.submit("guest-second", self.start("guest-second"))
        reader = PlayerReader(self.auth.table, self.ns["USER_DIRECTORY_TABLE"].raw)
        page = reader.list_users(1, status="withdrawal")
        self.assertEqual(page["items"][0]["playerId"], first)
        self.assertEqual(page["items"][0]["accountStatus"], "PENDING_DELETION")
        page2 = reader.list_users(1, cursor=page["nextCursor"], status="withdrawal")
        self.assertEqual(page2["items"][0]["playerId"], second)
        self.assertEqual(reader.get_player_detail(first)["player"]["deletionDueAt"], self.clock + GRACE - 60)
        self.request(ROUTE, "guest-first", {"action": "guest-sign-in"})
        self.assertEqual([p["playerId"] for p in reader.list_users(10, status="withdrawal")["items"]], [second])
        self.assertEqual(reader.get_player_detail(first)["player"]["withdrawalCancelledAt"], self.clock)

    def test_confirmation_is_bound_to_provider_session_family(self):
        self.make_guest("guest")
        _, first = self.request("/auth/apple/link", "guest",
            {"action": "link", "subject": "owner", "snapshotVersion": 7})
        identity, first_token = first["identityId"], first["refreshToken"]
        confirmation = self.start(identity, session=first_token)
        _, second = self.request("/auth/apple", body={"action": "sign-in", "subject": "owner"})
        self.assertEqual(self.request(ROUTE, identity, confirmation, session=second["refreshToken"])[0], 409)
        rotated = secrets.token_urlsafe(32)
        self.assertEqual(self.request("/auth/apple", body={"action": "refresh",
            "refreshToken": first_token, "nextToken": rotated})[0], 200)
        self.submit(identity, confirmation, session=rotated)


@mock_aws
class WithdrawalLiveEnvironmentTests(WithdrawalTests):
    """Play requires in-app account deletion; the same flows must work in live."""

    def setUp(self):
        super().setUp()
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
