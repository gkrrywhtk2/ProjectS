import pathlib
import sys
import time
import unittest


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from authz import actor_from_event, require_service_control_write
from validation import ApiError, decode_cursor, encode_cursor, validate_service_control_request


def event(groups):
    return {
        "requestContext": {
            "authorizer": {
                "jwt": {
                    "claims": {
                        "sub": "actor-sub",
                        "email": "operator@example.com",
                        "cognito:groups": groups,
                    }
                }
            }
        }
    }


def payload(mode="OPEN", grace=None):
    return {
        "requestId": "c392e8b7-c03e-4374-a0db-c383230e0e5a",
        "expectedVersion": 1,
        "mode": mode,
        "message": {"ko": "점검 안내", "en": "Maintenance notice"},
        "retryAfterSeconds": 300,
        "minimumClientBuilds": {
            platform: {
                "minimumVersion": "1.0.0",
                "minimumBuild": 1,
                "storeUrl": "",
            }
            for platform in ("iOS", "Android", "macOS")
        },
        "settlementGraceEndsAt": grace,
        "reason": "Release deployment validation",
    }


class AuthzValidationTests(unittest.TestCase):
    def test_highest_cognito_group_wins(self):
        actor = actor_from_event(event('["viewer","operator"]'))
        self.assertEqual(actor["role"], "operator")
        self.assertEqual(actor["username"], "operator@example.com")

    def test_api_gateway_unquoted_array_group_is_accepted(self):
        actor = actor_from_event(event("[admin]"))
        self.assertEqual(actor["role"], "admin")

    def test_user_without_admin_group_is_rejected(self):
        with self.assertRaises(ApiError) as raised:
            actor_from_event(event("players"))
        self.assertEqual(raised.exception.status_code, 403)

    def test_operator_cannot_exit_admin_only_mode(self):
        actor = actor_from_event(event("operator"))
        with self.assertRaises(ApiError) as raised:
            require_service_control_write(actor, "HARD_MAINTENANCE", "OPEN")
        self.assertEqual(raised.exception.code, "ADMIN_ROLE_REQUIRED")

    def test_admin_can_change_every_mode(self):
        actor = actor_from_event(event("admin"))
        require_service_control_write(actor, "HARD_MAINTENANCE", "OPEN")
        require_service_control_write(actor, "OPEN", "READ_ONLY")

    def test_service_control_payload_is_normalized(self):
        result = validate_service_control_request(payload(), int(time.time()))
        self.assertEqual(result["control"]["mode"], "OPEN")
        self.assertEqual(result["control"]["minimumClientBuilds"]["iOS"]["minimumBuild"], 1)

    def test_optional_reason_and_non_soft_grace_validation(self):
        for reason in (None, "", "복구"):
            request = payload()
            if reason is None:
                request.pop("reason")
            else:
                request["reason"] = reason
            self.assertEqual(validate_service_control_request(request, int(time.time()))["reason"], reason or "")

        invalid = payload(grace=int(time.time()) + 60)
        with self.assertRaises(ApiError):
            validate_service_control_request(invalid, int(time.time()))

    def test_cursor_round_trip_and_invalid_cursor(self):
        cursor = encode_cursor({"playerId": "one", "recentSort": "0001#one"})
        self.assertEqual(decode_cursor(cursor)["playerId"], "one")
        with self.assertRaises(ApiError):
            decode_cursor("not valid **")


if __name__ == "__main__":
    unittest.main()
