import json
import pathlib
import sys
import unittest


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

import handler


class FakeService:
    def get_current(self):
        return {"version": 1, "mode": "OPEN"}


class FakePlayers:
    def list_users(self, limit, cursor=None):
        return {"items": [], "nextCursor": None, "indexedPlayerCount": 3}


class FakeAudit:
    pass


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

    def tearDown(self):
        handler._CONTEXT = None

    def test_dashboard_returns_only_contract_fields(self):
        response = handler.lambda_handler(event("/v1/dashboard"), FakeContext())
        body = json.loads(response["body"])
        self.assertEqual(response["statusCode"], 200)
        self.assertEqual(body["indexedPlayerCount"], 3)
        self.assertEqual(response["headers"]["X-Correlation-Id"], "correlation-one")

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
