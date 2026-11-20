import json
import pathlib
import sys
import unittest
from types import SimpleNamespace
from unittest.mock import patch


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

import handler


class FakeService:
    def get_current(self):
        return {"version": 1, "mode": "OPEN"}


class FakePlayers:
    def __init__(self, environment="dev"):
        self.environment = environment

    def list_users(self, limit, cursor=None):
        return {
            "items": [{"playerId": "player-one", "lastClientEnvironment": "dev"}],
            "nextCursor": None,
            "indexedPlayerCount": 3 if self.environment == "dev" else 7,
        }

    def get_player_detail(self, player_id):
        return {
            "player": {"playerId": player_id, "lastLogin": {"environment": "dev"}},
            "economy": {},
        }

    def list_runes(self, player_id, limit, cursor=None):
        return {"items": [], "nextCursor": None}

    def list_live_google_purchases(self, player_id, limit, cursor=None):
        if self.environment != "live":
            from validation import ApiError
            raise ApiError(404, "NOT_FOUND")
        return {"items": [{"productId": "projects.gems.handful"}], "nextCursor": None}


class FakeAudit:
    pass


class FakeDailyLogin:
    def update(self, player_id, payload, actor):
        return {
            "dailyLogin": {
                "version": payload["expectedVersion"] + 1,
                "nextDay": payload["nextDay"],
                "lastClaimDayKey": payload["lastClaimDayKey"],
                "serverDayKey": "2026-10-07",
                "claimable": True,
                "updatedAt": 1,
                "hasRecord": True,
            },
            "replayed": False,
        }


class FakePlayerData:
    def __init__(self):
        self.calls = []

    def adjust(self, actor, player_id, section, payload):
        self.calls.append((actor, player_id, section, payload))
        return {"playerId": player_id, "section": section,
                "version": payload["expectedVersion"] + 1,
                "auditEventId": "audit-event", "changedAt": 123, "replayed": False}


class FakeMail:
    def catalog(self):
        return {"items": [{"itemId": "gold", "itemType": "Gold", "maxQuantity": 1000000}]}

    def list_sent(self, limit, cursor=None):
        return {"items": [{"mailId": "mail-id", "scope": "ALL"}], "nextCursor": None}

    def send(self, payload, actor):
        return {"mail": {"mailId": "mail-id", "scope": payload["scope"]}, "replayed": False}

    def cancel(self, mail_id, payload, actor):
        return {"mailId": mail_id, "cancelledAt": 123, "replayed": False}


class FakeBossRanking:
    def list_entries(self, season_id, limit, cursor=None):
        return {"seasonId": season_id, "items": [], "nextCursor": None}

    def get_entry(self, season_id, player_id):
        return {"seasonId": season_id, "entry": {"playerId": player_id, "score": 100}}

    def change(self, season_id, player_id, payload, actor, remove=False):
        return {"seasonId": season_id,
                "entry": {"playerId": player_id, "score": 0 if remove else payload["score"]},
                "replayed": False}


class FakeContext:
    aws_request_id = "correlation-one"


def event(path):
    return {
        "rawPath": path,
        "requestContext": {
            "http": {"method": "GET"},
            "authorizer": {
                "jwt": {
                    "claims": {
                        "sub": "viewer-sub",
                        "email": "viewer@example.com",
                        "cognito:groups": "viewer",
                    }
                }
            },
        },
    }


class HandlerTests(unittest.TestCase):
    def setUp(self):
        handler._CONTEXT = handler.AppContext.__new__(handler.AppContext)
        handler._CONTEXT.service = FakeService()
        handler._CONTEXT.players = FakePlayers()
        handler._CONTEXT.audit = FakeAudit()
        handler._CONTEXT.daily_login = FakeDailyLogin()
        handler._CONTEXT.player_data = FakePlayerData()
        handler._CONTEXT.mail = FakeMail()
        handler._CONTEXT.boss_ranking = FakeBossRanking()
        live = handler.AppContext.__new__(handler.AppContext)
        live.service = FakeService()
        live.players = FakePlayers("live")
        live.audit = FakeAudit()
        live.daily_login = FakeDailyLogin()
        live.player_data = FakePlayerData()
        live.mail = FakeMail()
        live.boss_ranking = FakeBossRanking()
        handler._CONTEXTS = {"dev": handler._CONTEXT, "live": live}

    def tearDown(self):
        handler._CONTEXT = None
        handler._CONTEXTS = {}

    def test_dashboard_returns_only_contract_fields(self):
        response = handler.lambda_handler(event("/v1/dashboard"), FakeContext())
        body = json.loads(response["body"])
        self.assertEqual(response["statusCode"], 200)
        self.assertEqual(body["indexedPlayerCount"], 3)
        self.assertEqual(body["dataEnvironment"], "dev")
        self.assertEqual(response["headers"]["X-Correlation-Id"], "correlation-one")

    def test_live_user_responses_identify_the_data_server_not_the_client_report(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        for path in (
            "/v1/environments/live/dashboard",
            "/v1/environments/live/users",
            f"/v1/environments/live/users/{player_id}",
            f"/v1/environments/live/users/{player_id}/runes",
        ):
            with self.subTest(path=path):
                response = handler.lambda_handler(event(path), FakeContext())
                body = json.loads(response["body"])
                self.assertEqual(response["statusCode"], 200)
                self.assertEqual(body["dataEnvironment"], "live")
                if path.endswith("/users"):
                    self.assertEqual(body["indexedPlayerCount"], 7)
                    self.assertEqual(body["items"][0]["lastClientEnvironment"], "dev")

    def test_unknown_environment_is_rejected(self):
        response = handler.lambda_handler(event("/v1/environments/staging/users"), FakeContext())
        self.assertEqual(response["statusCode"], 404)

    def test_purchase_history_requires_operator_and_live_environment(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        request = event(f"/v1/environments/live/users/{player_id}/google-purchases")
        self.assertEqual(handler.lambda_handler(request, FakeContext())["statusCode"], 403)
        request["requestContext"]["authorizer"]["jwt"]["claims"]["cognito:groups"] = "operator"
        response = handler.lambda_handler(request, FakeContext())
        self.assertEqual(response["statusCode"], 200)
        self.assertEqual(json.loads(response["body"])["dataEnvironment"], "live")
        request["rawPath"] = f"/v1/environments/dev/users/{player_id}/google-purchases"
        self.assertEqual(handler.lambda_handler(request, FakeContext())["statusCode"], 404)

    def test_daily_login_update_routes_to_selected_environment(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        request = event(f"/v1/environments/live/users/{player_id}/daily-login")
        request["requestContext"]["http"]["method"] = "PUT"
        request["body"] = json.dumps({"expectedVersion": 1, "nextDay": 2, "lastClaimDayKey": "2026-10-06"})
        response = handler.lambda_handler(request, FakeContext())
        body = json.loads(response["body"])
        self.assertEqual(response["statusCode"], 200)
        self.assertEqual(body["dataEnvironment"], "live")
        self.assertEqual(body["dailyLogin"]["nextDay"], 2)

    @patch.dict("os.environ", {"LIVE_ADMIN_READ_ONLY": "true"})
    def test_read_only_gate_blocks_live_mutations_without_blocking_development(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        request = event(f"/v1/environments/live/users/{player_id}/daily-login")
        request["requestContext"]["http"]["method"] = "PUT"
        request["body"] = json.dumps({"expectedVersion": 1, "nextDay": 2, "lastClaimDayKey": "2026-10-06"})
        live = handler.lambda_handler(request, FakeContext())
        self.assertEqual(live["statusCode"], 403)
        self.assertEqual(json.loads(live["body"])["error"], "LIVE_ADMIN_READ_ONLY")
        request["rawPath"] = f"/v1/environments/dev/users/{player_id}/daily-login"
        self.assertEqual(handler.lambda_handler(request, FakeContext())["statusCode"], 200)
        self.assertEqual(handler.lambda_handler(event("/v1/environments/live/users"), FakeContext())["statusCode"], 200)

    def test_mail_routes_use_selected_environment(self):
        catalog = handler.lambda_handler(event("/v1/environments/live/mails/catalog"), FakeContext())
        self.assertEqual(json.loads(catalog["body"])["items"][0]["itemId"], "gold")
        listing = handler.lambda_handler(event("/v1/environments/live/mails"), FakeContext())
        self.assertEqual(json.loads(listing["body"])["dataEnvironment"], "live")
        request = event("/v1/environments/live/mails")
        request["requestContext"]["http"]["method"] = "POST"
        request["body"] = json.dumps({"scope": "ALL"})
        sent = handler.lambda_handler(request, FakeContext())
        self.assertEqual(sent["statusCode"], 201)
        self.assertEqual(json.loads(sent["body"])["dataEnvironment"], "live")
        cancel = event("/v1/environments/live/mails/mail-id/cancel")
        cancel["requestContext"]["http"]["method"] = "POST"
        cancel["body"] = json.dumps({"requestId": "request-id", "reason": "Reason for cancellation"})
        cancelled = handler.lambda_handler(cancel, FakeContext())
        self.assertEqual(cancelled["statusCode"], 200)
        self.assertEqual(json.loads(cancelled["body"])["mailId"], "mail-id")
        self.assertEqual(json.loads(cancelled["body"])["dataEnvironment"], "live")

    def test_json_edit_routes_to_selected_player_and_environment(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        for prefix, environment in (("/v1", "dev"), ("/v1/environments/dev", "dev"),
                                    ("/v1/environments/live", "live")):
            with self.subTest(prefix=prefix):
                request = event(f"{prefix}/users/{player_id}/data/wallet")
                request["requestContext"]["http"]["method"] = "PUT"
                payload = {"requestId": "d13f6385-5a32-41bf-b40b-ac09c4059518",
                           "expectedVersion": 4, "reason": "Correct support request balance",
                           "value": {"gold": 200, "gem": 10}}
                request["body"] = json.dumps(payload)
                response = handler.lambda_handler(request, FakeContext())
                body = json.loads(response["body"])
                self.assertEqual(response["statusCode"], 200)
                self.assertEqual(body["dataEnvironment"], environment)
                self.assertEqual(body["version"], 5)
                call = handler._CONTEXTS[environment].player_data.calls[-1]
                self.assertEqual(call[1:], (player_id, "wallet", payload))

    def test_json_edit_validates_player_id_before_writing(self):
        request = event("/v1/users/invalid-id/data/wallet")
        request["requestContext"]["http"]["method"] = "PUT"
        request["body"] = "{}"
        response = handler.lambda_handler(request, FakeContext())
        self.assertEqual(response["statusCode"], 422)
        self.assertEqual(handler._CONTEXT.player_data.calls, [])

    def test_boss_ranking_routes_use_selected_environment(self):
        player_id = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
        listing = event("/v1/environments/live/boss-ranking")
        listing["queryStringParameters"] = {"seasonId": "season-01"}
        response = handler.lambda_handler(listing, FakeContext())
        self.assertEqual(response["statusCode"], 200)
        self.assertEqual(json.loads(response["body"])["dataEnvironment"], "live")
        path = f"/v1/environments/live/boss-ranking/season-01/players/{player_id}"
        detail = handler.lambda_handler(event(path), FakeContext())
        self.assertEqual(json.loads(detail["body"])["entry"]["playerId"], player_id)
        mutation = event(path)
        mutation["requestContext"]["http"]["method"] = "DELETE"
        mutation["body"] = json.dumps({"requestId": "request-id"})
        removed = handler.lambda_handler(mutation, FakeContext())
        self.assertEqual(removed["statusCode"], 200)
        self.assertEqual(json.loads(removed["body"])["entry"]["score"], 0)

    def test_context_maps_live_to_live_tables(self):
        class FakeDynamo:
            def Table(self, name):
                return SimpleNamespace(name=name)

        fake_boto3 = SimpleNamespace(resource=lambda _name: FakeDynamo(), client=lambda _name: object())
        table_names = {
            "LIVE_PLAYER_STATE_TABLE_NAME": "project-s-live-player-state",
            "LIVE_USER_DIRECTORY_TABLE_NAME": "project-s-live-user-directory",
            "LIVE_SERVICE_CONTROL_TABLE_NAME": "project-s-live-service-control",
            "LIVE_ADMIN_AUDIT_TABLE_NAME": "project-s-live-admin-audit",
            "LIVE_BOSS_SEASON_TABLE_NAME": "project-s-live-boss-season",
        }
        handler._CONTEXTS = {}
        with patch.dict(sys.modules, {"boto3": fake_boto3}), patch.dict(handler.os.environ, table_names):
            context = handler._context("live")
        self.assertEqual(context.players.player_table.name, "project-s-live-player-state")
        self.assertEqual(context.players.directory_table.name, "project-s-live-user-directory")
        self.assertEqual(context.service.service_table.name, "project-s-live-service-control")
        self.assertEqual(context.audit.audit_table.name, "project-s-live-admin-audit")

    def test_missing_claims_returns_admin_auth_required(self):
        request = event("/v1/me")
        request["requestContext"].pop("authorizer")
        response = handler.lambda_handler(request, FakeContext())
        self.assertEqual(response["statusCode"], 401)
        self.assertEqual(json.loads(response["body"])["error"], "ADMIN_AUTH_REQUIRED")

    def test_cors_preflight_does_not_require_admin_claims(self):
        request = {
            "rawPath": "/v1/dashboard",
            "requestContext": {"http": {"method": "OPTIONS"}},
        }
        response = handler.lambda_handler(request, FakeContext())
        self.assertEqual(response["statusCode"], 204)


if __name__ == "__main__":
    unittest.main()
