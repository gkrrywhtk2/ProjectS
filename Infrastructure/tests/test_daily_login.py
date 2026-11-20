#!/usr/bin/env python3

import ast
import pathlib
import unittest
from datetime import datetime, timedelta, timezone


TEMPLATE = pathlib.Path(__file__).resolve().parents[1] / "cloudformation/project-s-dev-guest-crud.yml"


def claim_namespace():
    source = TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = source.index(marker) + len(marker)
    end = source.index("\n  GuestCrudFunctionLogGroup:", start)
    code = "\n".join(
        line[10:] if line.startswith("          ") else line
        for line in source[start:end].splitlines()
    )
    tree = ast.parse(code)
    functions = {
        "claim_daily_login", "daily_login_key", "korean_day_key",
        "public_daily_login", "snapshot_aggregate_item", "snapshot_conditional_put",
    }
    nodes = [node for node in tree.body
             if isinstance(node, ast.FunctionDef) and node.name in functions]
    namespace = {"datetime": datetime, "timedelta": timedelta, "timezone": timezone}
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), namespace)
    return namespace


class ClaimError(Exception):
    def __init__(self, code, status_code=400, details=None):
        self.code = code
        self.status_code = status_code
        self.details = details or {}


class FakeTable:
    name = "player-state"


class FakeDynamo:
    def __init__(self, rows):
        self.rows = rows

    def transact_write_items(self, TransactItems):
        for entry in TransactItems:
            put = entry["Put"]
            item = put["Item"]
            key = (item["pk"], item["sk"])
            previous = self.rows.get(key)
            condition = put["ConditionExpression"]
            if condition == "attribute_not_exists(pk)":
                assert previous is None, key
            else:
                expected = put["ExpressionAttributeValues"][":expectedVersion"]
                field = "snapshotVersion" if item["sk"] == "player-snapshot" else "version"
                assert previous is not None and previous[field] == expected, key
        for entry in TransactItems:
            item = entry["Put"]["Item"]
            self.rows[(item["pk"], item["sk"])] = item


class DailyLoginClaimTests(unittest.TestCase):
    def setUp(self):
        self.ns = claim_namespace()
        self.rows = {}
        self.now = datetime(2026, 10, 6, 14, 59, tzinfo=timezone.utc).timestamp()
        pk = "player#test"
        self.rows[(pk, "wallet")] = {"pk": pk, "sk": "wallet", "version": 1,
                                      "gold": 0, "gem": 0}
        self.rows[(pk, "resource-state")] = {"pk": pk, "sk": "resource-state",
                                              "version": 1, "normalKey": 0, "epicKey": 0}
        self.rows[(pk, "hero-state")] = {"pk": pk, "sk": "hero-state", "version": 1,
                                          "heroes": [{"heroId": "hero_enerzen", "exp": 0}]}

        def row(name):
            return self.rows.get((pk, name))

        def economy_snapshot(_player, _state, allow_repairs=True):
            snapshot = row("player-snapshot")
            return {
                "snapshotVersion": (snapshot or {}).get("snapshotVersion", 0),
                "wallet": {"gold": row("wallet")["gold"], "gem": row("wallet")["gem"]},
                "resources": {"normalKey": row("resource-state")["normalKey"],
                              "epicKey": row("resource-state")["epicKey"]},
                "heroes": {"heroes": row("hero-state")["heroes"]},
                "dailyLogin": self.ns["public_daily_login"](row("daily-login"), self.now),
            }

        self.ns.update({
            "TABLE": FakeTable(), "DYNAMODB": FakeDynamo(self.rows),
            "time": type("Clock", (), {"time": lambda _clock: self.now})(),
            "CommandError": ClaimError, "ClientError": Exception,
            "SERVER_ONLY_STORAGE_MODE": "SERVER_ONLY_V1",
            "DAILY_LOGIN_REWARDS": (("gold", 1000), ("gem", 100), ("normal_key", 1),
                                    ("epic_key", 1), ("gold", 3000), ("gem", 300),
                                    ("hero_enerzen_exp", 50)),
            "HERO_CONTENT_VERSION": "test", "LEGACY_WALLET_MIGRATION_VERSION": "test",
            "MAX_HERO_MIGRATION_EXP": 1_000_000, "MAX_RESOURCE_COUNT": 1_000_000_000,
            "MAIL_ITEM_CATALOG": {"hero_enerzen_exp": ("HeroExp", "hero_enerzen"),
                                  "hero_hook_exp": ("HeroExp", "hero_hook")},
            "RESOURCE_STATE_MIGRATION_VERSION": "test",
            "LEGACY_HERO_PROGRESS_MIGRATION_VERSION": "test",
            "request_id_from": lambda payload: payload["requestId"],
            "integer_value": lambda value, _error, minimum: int(value) if int(value) >= minimum else None,
            "get_operation": lambda _player, request: row("operation#" + request),
            "get_player_snapshot": lambda _player: row("player-snapshot"),
            "get_daily_login": lambda _player: row("daily-login"),
            "get_wallet": lambda _player: row("wallet"),
            "ensure_resource_state": lambda _player: row("resource-state"),
            "get_hero_state": lambda _player: row("hero-state"),
            "wallet_key": lambda _player: {"pk": pk, "sk": "wallet"},
            "resource_state_key": lambda _player: {"pk": pk, "sk": "resource-state"},
            "hero_state_key": lambda _player: {"pk": pk, "sk": "hero-state"},
            "player_snapshot_key": lambda _player: {"pk": pk, "sk": "player-snapshot"},
            "checked_reward_add": lambda current, amount, minimum=0: current + amount,
            "public_wallet": lambda item: {"gold": item["gold"], "gem": item["gem"]},
            "public_resource_state": lambda item, now=None: {
                "normalKey": item["normalKey"], "epicKey": item["epicKey"]},
            "public_hero_state": lambda item: {"heroes": item["heroes"]},
            "economy_snapshot": economy_snapshot,
            "serialize_map": lambda item: item,
            "operation_key": lambda _player, request: {"pk": pk, "sk": "operation#" + request},
            "OPERATION_TTL_SECONDS": 30 * 86400,
            "operation_item": lambda _player, request, command, result, now: {
                "pk": pk, "sk": "operation#" + request, "command": command,
                "response": dict(result), "createdAt": now, "expiresAt": now + 30 * 86400},
            "replay_response": lambda item, _command: {**item["response"], "replayed": True},
        })

    def claim(self, request):
        version = (self.rows.get(("player#test", "player-snapshot")) or {}).get("snapshotVersion", 0)
        return self.ns["claim_daily_login"](
            "test", {"storageMode": "SERVER_ONLY_V1"},
            {"requestId": request, "expectedSnapshotVersion": version})

    def test_seventh_day_resolves_other_hero_from_catalog_without_unlocking(self):
        self.rows[("player#test", "daily-login")] = {
            "pk": "player#test", "sk": "daily-login", "version": 1, "nextDay": 7}
        self.rows[("player#test", "hero-state")]["heroes"].append(
            {"heroId": "hero_hook", "exp": 3, "isOwned": False, "level": 1})
        rewards = list(self.ns["DAILY_LOGIN_REWARDS"])
        rewards[6] = ("hero_hook_exp", 50)
        self.ns["DAILY_LOGIN_REWARDS"] = rewards
        result = self.claim("other-hero")
        target = next(h for h in result["snapshot"]["heroes"]["heroes"] if h["heroId"] == "hero_hook")
        self.assertEqual(target, {"heroId": "hero_hook", "exp": 53, "isOwned": False, "level": 1})
        self.assertTrue(self.claim("other-hero")["replayed"])

    def test_gem_login_reward_offsets_negative_balance_once(self):
        self.rows[("player#test", "wallet")]["gem"] = -120
        self.rows[("player#test", "daily-login")] = {
            "pk": "player#test", "sk": "daily-login", "version": 1, "nextDay": 2}
        result = self.claim("gem-debt")
        self.assertEqual(result["snapshot"]["wallet"]["gem"], -20)
        self.assertEqual(self.rows[("player#test", "wallet")]["gem"], -20)
        self.assertTrue(self.claim("gem-debt")["replayed"])
        self.assertEqual(self.rows[("player#test", "wallet")]["gem"], -20)

    def test_hero_overflow_keeps_seventh_day_claimable_without_partial_write(self):
        self.rows[("player#test", "daily-login")] = {
            "pk": "player#test", "sk": "daily-login", "version": 1, "nextDay": 7}
        self.rows[("player#test", "hero-state")]["heroes"][0]["exp"] = 999999
        with self.assertRaises(ClaimError) as error:
            self.claim("overflow")
        self.assertEqual(error.exception.code, "REWARD_OVERFLOW")
        self.assertEqual(self.rows[("player#test", "daily-login")]["nextDay"], 7)
        self.assertEqual(self.rows[("player#test", "hero-state")]["heroes"][0]["exp"], 999999)
        self.assertNotIn(("player#test", "operation#overflow"), self.rows)

    def test_korean_midnight_and_missed_days_keep_next_reward(self):
        first = self.claim("first")
        self.assertEqual(first["claimedDay"], 1)
        self.assertEqual(first["rewardItemId"], "gold")
        self.assertEqual(first["snapshot"]["wallet"]["gold"], 1000)
        self.assertEqual(first["snapshot"]["dailyLogin"]["nextDay"], 2)
        self.assertFalse(first["snapshot"]["dailyLogin"]["claimable"])
        with self.assertRaises(ClaimError) as duplicate:
            self.claim("different-request-same-day")
        self.assertEqual(duplicate.exception.code, "DAILY_LOGIN_ALREADY_CLAIMED")
        self.assertTrue(self.claim("first")["replayed"])
        self.assertEqual(self.rows[("player#test", "wallet")]["gold"], 1000)

        # 14:59 UTC is 23:59 KST; the next UTC minute is a new Korean day.
        self.now += 60
        self.assertEqual(self.claim("second")["claimedDay"], 2)
        self.now += 3 * 86400
        self.assertEqual(self.claim("third")["claimedDay"], 3)
        self.assertEqual(self.rows[("player#test", "resource-state")]["normalKey"], 1)

    def test_client_save_all_then_claim_updates_existing_snapshot(self):
        pk = "player#test"
        self.rows[(pk, "player-snapshot")] = {
            "pk": pk, "sk": "player-snapshot", "snapshotVersion": 7,
            "snapshot": {"snapshotVersion": 7, "wallet": {"gold": 0, "gem": 0}},
        }

        result = self.claim("saved-client-claim")

        self.assertEqual(result["claimedDay"], 1)
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 1000)
        saved = self.rows[(pk, "player-snapshot")]
        self.assertEqual(saved["snapshotVersion"], 8)
        self.assertEqual(saved["snapshot"]["wallet"]["gold"], 1000)
        self.assertEqual(saved["snapshot"]["dailyLogin"]["nextDay"], 2)
        self.assertTrue(result["replayed"] is False)

    def test_seventh_day_grants_funky_exp_then_loops_on_next_day(self):
        for day in range(1, 8):
            receipt = self.claim("day-" + str(day))
            self.assertEqual(receipt["claimedDay"], day)
            self.now += 86400
        self.assertEqual(self.rows[("player#test", "wallet")]["gold"], 4000)
        self.assertEqual(self.rows[("player#test", "wallet")]["gem"], 400)
        self.assertEqual(self.rows[("player#test", "resource-state")]["normalKey"], 1)
        self.assertEqual(self.rows[("player#test", "resource-state")]["epicKey"], 1)
        self.assertEqual(self.rows[("player#test", "hero-state")]["heroes"][0]["exp"], 50)
        self.assertEqual(self.claim("cycle-two")["claimedDay"], 1)

    def test_stale_device_cannot_claim_or_overwrite_newer_revision(self):
        self.claim("device-one")
        self.now += 86400
        with self.assertRaises(ClaimError) as stale:
            self.ns["claim_daily_login"](
                "test", {"storageMode": "SERVER_ONLY_V1"},
                {"requestId": "device-two", "expectedSnapshotVersion": 0})
        self.assertEqual(stale.exception.code, "STATE_REVISION_CONFLICT")
        self.assertEqual(self.rows[("player#test", "wallet")]["gold"], 1000)
        self.assertEqual(self.rows[("player#test", "daily-login")]["nextDay"], 2)

    def test_legacy_player_must_save_full_snapshot_before_claim(self):
        with self.assertRaises(ClaimError) as missing:
            self.ns["claim_daily_login"](
                "test", {"storageMode": "LEGACY"},
                {"requestId": "legacy", "expectedSnapshotVersion": 0})
        self.assertEqual(missing.exception.code, "PLAYER_SNAPSHOT_REQUIRED")


if __name__ == "__main__":
    unittest.main()
