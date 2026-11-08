import pathlib
import sys
import unittest
from datetime import datetime, timezone


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from daily_login import DailyLoginService, daily_login_projection, korean_day_key
from service_control import _request_hash
from validation import ApiError, validate_daily_login_adjustment


PLAYER_ID = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
REQUEST_ID = "e09ad4e2-3d3d-4ee0-b86b-5d35395347d0"
NOW = int(datetime(2026, 10, 7, 3, 0, tzinfo=timezone.utc).timestamp())
ACTOR = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}


class FakeTable:
    def __init__(self, name, items=None):
        self.name = name
        self.items = items or {}

    def get_item(self, Key, **_kwargs):
        item = self.items.get((Key["pk"], Key["sk"]))
        return {"Item": item} if item is not None else {}


class FakeClient:
    def __init__(self):
        self.transactions = []

    def transact_write_items(self, **kwargs):
        self.transactions.append(kwargs["TransactItems"])


class TransactionCanceled(Exception):
    response = {"Error": {"Code": "TransactionCanceledException"}}


def player_table(login=None):
    items = {(f"player#{PLAYER_ID}", "state"): {"playerId": PLAYER_ID}}
    if login is not None:
        items[(f"player#{PLAYER_ID}", "daily-login")] = login
    return FakeTable("player", items)


def payload(expected_version=0, next_day=2, last_claim="2026-10-06"):
    return {
        "requestId": REQUEST_ID,
        "expectedVersion": expected_version,
        "nextDay": next_day,
        "lastClaimDayKey": last_claim,
        "reason": "Missed attendance reward due to a client bug",
    }


def login_row(version=2, next_day=3, last_claim="2026-10-07"):
    return {
        "pk": f"player#{PLAYER_ID}", "sk": "daily-login",
        "version": version, "nextDay": next_day,
        "lastClaimDayKey": last_claim,
        "createdAt": NOW - 86400, "updatedAt": NOW - 10,
    }


class DailyLoginAdminTests(unittest.TestCase):
    def test_projection_uses_korean_midnight_and_defaults_without_row(self):
        just_before = int(datetime(2026, 10, 6, 14, 59, tzinfo=timezone.utc).timestamp())
        just_after = just_before + 60
        self.assertEqual(korean_day_key(just_before), "2026-10-06")
        self.assertEqual(korean_day_key(just_after), "2026-10-07")
        self.assertEqual(daily_login_projection(None, NOW)["version"], 0)
        self.assertTrue(daily_login_projection(None, NOW)["claimable"])
        self.assertFalse(daily_login_projection(login_row(), NOW)["claimable"])

    def test_update_creates_login_row_and_audit_in_one_transaction(self):
        client = FakeClient()
        service = DailyLoginService(player_table(), FakeTable("audit"), client, clock=lambda: NOW)

        result = service.update(PLAYER_ID, payload(), ACTOR)

        self.assertEqual(result["dailyLogin"]["version"], 1)
        self.assertEqual(result["dailyLogin"]["nextDay"], 2)
        self.assertTrue(result["dailyLogin"]["claimable"])
        self.assertEqual(len(client.transactions), 1)
        transaction = client.transactions[0]
        self.assertEqual(len(transaction), 5)
        checks = {action["ConditionCheck"]["Key"]["pk"]["S"]: action["ConditionCheck"]
                  for action in transaction if "ConditionCheck" in action}
        self.assertEqual(checks[f"account-withdrawal#{PLAYER_ID}"], {
            "TableName": "player", "Key": {"pk": {"S": f"account-withdrawal#{PLAYER_ID}"}, "sk": {"S": "state"}},
            "ConditionExpression": "attribute_not_exists(pk)",
        })
        self.assertEqual(checks[f"player#{PLAYER_ID}"]["ConditionExpression"], "attribute_exists(pk)")
        puts = [action["Put"] for action in transaction if "Put" in action]
        login = next(put for put in puts if put["TableName"] == "player" and put["Item"]["sk"] == {"S": "daily-login"})
        event = next(put for put in puts if put["Item"].get("eventType") == {"S": "DAILY_LOGIN_ADJUSTED"})
        ledger = next(put for put in puts if put["Item"]["sk"] == {"S": "RESULT"})
        self.assertEqual(login["ConditionExpression"], "attribute_not_exists(pk)")
        self.assertEqual(login["Item"]["nextDay"], {"N": "2"})
        self.assertEqual(event["Item"]["target"]["M"]["id"], {"S": PLAYER_ID})
        self.assertEqual(event["TableName"], "audit")
        self.assertEqual(ledger["TableName"], "audit")
        self.assertEqual(ledger["ConditionExpression"], "attribute_not_exists(pk)")

    def test_update_existing_row_checks_version_and_preserves_history(self):
        client = FakeClient()
        service = DailyLoginService(player_table(login_row()), FakeTable("audit"), client, clock=lambda: NOW)

        result = service.update(PLAYER_ID, payload(2, 3, "2026-10-06"), ACTOR)

        self.assertEqual(result["dailyLogin"]["version"], 3)
        puts = [action["Put"] for action in client.transactions[0] if "Put" in action]
        put = next(put for put in puts if put["TableName"] == "player" and put["Item"]["sk"] == {"S": "daily-login"})
        self.assertIn("#version = :expectedVersion", put["ConditionExpression"])
        self.assertEqual(put["ExpressionAttributeValues"][":expectedVersion"], {"N": "2"})
        self.assertEqual(put["Item"]["createdAt"], {"N": str(NOW - 86400)})
        event = next(put for put in puts if put["Item"].get("eventType") == {"S": "DAILY_LOGIN_ADJUSTED"})
        self.assertEqual(event["Item"]["before"]["M"]["lastClaimDayKey"], {"S": "2026-10-07"})

    def test_only_admin_can_write_and_stale_version_is_rejected(self):
        client = FakeClient()
        service = DailyLoginService(player_table(login_row()), FakeTable("audit"), client, clock=lambda: NOW)
        with self.assertRaises(ApiError) as forbidden:
            service.update(PLAYER_ID, payload(2), {**ACTOR, "role": "operator"})
        self.assertEqual(forbidden.exception.status_code, 403)
        with self.assertRaises(ApiError) as conflict:
            service.update(PLAYER_ID, payload(1), ACTOR)
        self.assertEqual(conflict.exception.code, "DAILY_LOGIN_VERSION_CONFLICT")
        self.assertEqual(client.transactions, [])

    def test_player_must_exist_and_unchanged_values_are_rejected(self):
        client = FakeClient()
        service = DailyLoginService(FakeTable("player"), FakeTable("audit"), client, clock=lambda: NOW)
        with self.assertRaises(ApiError) as missing:
            service.update(PLAYER_ID, payload(), ACTOR)
        self.assertEqual(missing.exception.code, "PLAYER_NOT_FOUND")

        service = DailyLoginService(player_table(login_row()), FakeTable("audit"), client, clock=lambda: NOW)
        with self.assertRaises(ApiError) as unchanged:
            service.update(PLAYER_ID, payload(2, 3, "2026-10-07"), ACTOR)
        self.assertEqual(unchanged.exception.code, "DAILY_LOGIN_NO_CHANGES")
        self.assertEqual(client.transactions, [])

    def test_claim_racing_with_admin_adjustment_returns_version_conflict(self):
        table = player_table(login_row())

        class RacingClient(FakeClient):
            def transact_write_items(self, **kwargs):
                super().transact_write_items(**kwargs)
                table.items[(f"player#{PLAYER_ID}", "daily-login")] = login_row(version=3)
                raise TransactionCanceled()

        service = DailyLoginService(table, FakeTable("audit"), RacingClient(), clock=lambda: NOW)
        with self.assertRaises(ApiError) as conflict:
            service.update(PLAYER_ID, payload(2, 3, "2026-10-06"), ACTOR)
        self.assertEqual(conflict.exception.code, "DAILY_LOGIN_VERSION_CONFLICT")

    def test_request_replay_is_idempotent_and_bound_to_player_and_payload(self):
        mutation = validate_daily_login_adjustment(payload(), "2026-10-07")
        ledger = {
            "pk": f"OPERATION#{ACTOR['sub']}#{REQUEST_ID}", "sk": "RESULT",
            "requestHash": _request_hash({"playerId": PLAYER_ID, **mutation}),
            "response": {"dailyLogin": daily_login_projection(login_row(), NOW), "replayed": False},
        }
        client = FakeClient()
        audit = FakeTable("audit", {(ledger["pk"], ledger["sk"]): ledger})
        service = DailyLoginService(player_table(), audit, client, clock=lambda: NOW)

        self.assertTrue(service.update(PLAYER_ID, payload(), ACTOR)["replayed"])
        with self.assertRaises(ApiError) as mismatch:
            service.update(PLAYER_ID, payload(next_day=4), ACTOR)
        self.assertEqual(mismatch.exception.code, "REQUEST_ID_REUSE_MISMATCH")
        self.assertEqual(client.transactions, [])

    def test_future_or_invalid_claim_date_is_rejected(self):
        for claim_day in ("2026-10-08", "2026-02-30", "yesterday"):
            with self.subTest(claim_day=claim_day), self.assertRaises(ApiError):
                validate_daily_login_adjustment(payload(last_claim=claim_day), "2026-10-07")
        with self.assertRaises(ApiError):
            validate_daily_login_adjustment(payload(next_day=8), "2026-10-07")


if __name__ == "__main__":
    unittest.main()
