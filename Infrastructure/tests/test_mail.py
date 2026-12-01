import ast
import json
import pathlib
import re
import sys
import unittest
import uuid


TEMPLATE = pathlib.Path(__file__).resolve().parents[1] / "cloudformation/project-s-dev-guest-crud.yml"
ROOT = TEMPLATE.parents[2]
sys.path.insert(0, str(ROOT / "Infrastructure/admin-api/src"))
from mail_catalog import MAIL_ITEMS
MAIL_ID = "1780000000-0123456789abcdef0123456789abcdef"


def mail_namespace():
    source = TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = source.index(marker) + len(marker)
    end = source.index("\n  GuestCrudFunctionLogGroup:", start)
    code = "\n".join(line[10:] if line.startswith("          ") else line
                     for line in source[start:end].splitlines())
    tree = ast.parse(code)
    names = {"mail_receipt_key", "find_mail", "public_mail", "list_mail",
             "dismiss_claimed_mail",
             "mail_reward_changes", "claim_mail", "snapshot_aggregate_item",
             "snapshot_conditional_put", "next_resource_state_after_grant"}
    nodes = [node for node in tree.body
             if isinstance(node, ast.FunctionDef) and node.name in names]
    namespace = {}
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), namespace)
    return namespace


def game_mail_catalog():
    source = TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = source.index(marker) + len(marker)
    end = source.index("\n  GuestCrudFunctionLogGroup:", start)
    code = "\n".join(line[10:] if line.startswith("          ") else line
                     for line in source[start:end].splitlines())
    tree = ast.parse(code)
    node = next(node for node in tree.body if isinstance(node, ast.Assign)
                and any(isinstance(target, ast.Name) and target.id == "MAIL_ITEM_CATALOG"
                        for target in node.targets))
    namespace = {}
    exec(compile(ast.Module(body=[node], type_ignores=[]), str(TEMPLATE), "exec"), namespace)
    return namespace["MAIL_ITEM_CATALOG"]


class ClaimError(Exception):
    def __init__(self, code, status_code=400, details=None):
        self.code = code
        self.status_code = status_code
        self.details = details or {}


class Predicate:
    def __init__(self, check):
        self.check = check

    def __and__(self, other):
        return Predicate(lambda row: self.check(row) and other.check(row))


class FakeKey:
    def __init__(self, field):
        self.field = field

    def eq(self, value):
        return Predicate(lambda row: row[self.field] == value)

    def begins_with(self, value):
        return Predicate(lambda row: row[self.field].startswith(value))


class FakeTable:
    name = "players"

    def __init__(self, rows):
        self.rows = rows

    def get_item(self, Key, **_kwargs):
        row = self.rows.get((Key["pk"], Key["sk"]))
        return {"Item": row} if row is not None else {}

    def update_item(self, Key, UpdateExpression, ConditionExpression,
                    ExpressionAttributeValues):
        self_row = self.rows[(Key["pk"], Key["sk"])]
        assert UpdateExpression == "SET dismissedAt = if_not_exists(dismissedAt, :now)"
        assert ConditionExpression == "attribute_exists(pk)"
        self_row.setdefault("dismissedAt", ExpressionAttributeValues[":now"])

    def query(self, KeyConditionExpression, Limit, ScanIndexForward, **kwargs):
        rows = sorted((row for row in self.rows.values()
                       if KeyConditionExpression.check(row)),
                      key=lambda row: row["sk"], reverse=not ScanIndexForward)
        if "ExclusiveStartKey" in kwargs:
            start = kwargs["ExclusiveStartKey"]
            rows = [row for row in rows if row["sk"] < start["sk"]]
        page = rows[:Limit]
        result = {"Items": page}
        if len(rows) > Limit:
            result["LastEvaluatedKey"] = {"pk": page[-1]["pk"], "sk": page[-1]["sk"]}
        return result


class FakeDynamo:
    def __init__(self, rows):
        self.rows = rows
        self.transactions = []

    def transact_write_items(self, TransactItems):
        self.transactions.append(TransactItems)
        for operation in TransactItems:
            if "ConditionCheck" in operation:
                data = operation["ConditionCheck"]
                key = data["Key"]
                row = self.rows.get((key["pk"], key["sk"]))
                assert row is not None
                if "expiresAt >" in data["ConditionExpression"]:
                    assert row["expiresAt"] > data["ExpressionAttributeValues"][":now"]
                if "createdAt <=" in data["ConditionExpression"]:
                    assert row["createdAt"] <= data["ExpressionAttributeValues"][":sentAt"]
                continue
            data = operation["Put"]
            row = data["Item"]
            previous = self.rows.get((row["pk"], row["sk"]))
            if data["ConditionExpression"] == "attribute_not_exists(pk)":
                assert previous is None
            elif "#version" in data["ConditionExpression"]:
                field = "snapshotVersion" if row["sk"] == "player-snapshot" else "version"
                assert previous[field] == data["ExpressionAttributeValues"][":expectedVersion"]
        for operation in TransactItems:
            if "Put" in operation:
                row = operation["Put"]["Item"]
                self.rows[(row["pk"], row["sk"])] = row


class MailClaimTests(unittest.TestCase):
    def setUp(self):
        self.ns = mail_namespace()
        self.now = 1_780_000_100
        self.rows = {
            ("player#test", "state"): {"pk": "player#test", "sk": "state", "createdAt": self.now - 1000},
            ("player#test", "wallet"): {"pk": "player#test", "sk": "wallet", "version": 1,
                                           "gold": 50, "gem": 0},
            ("player#test", "player-snapshot"): {
                "pk": "player#test", "sk": "player-snapshot", "snapshotVersion": 5,
                "snapshot": {"snapshotVersion": 5,
                             "wallet": {"gold": 50, "gem": 0}},
            },
            ("mail#all", "mail#" + MAIL_ID): {
                "pk": "mail#all", "sk": "mail#" + MAIL_ID,
                "mailId": MAIL_ID, "scope": "ALL", "itemId": "gold", "quantity": 100,
                "title": {"ko": "보상", "en": "Reward", "ja": "報酬"},
                "body": {"ko": "본문", "en": "Body", "ja": "本文"},
                "sentAt": self.now - 100, "expiresAt": self.now + 86400,
            },
        }
        table = FakeTable(self.rows)
        dynamo = FakeDynamo(self.rows)
        self.ns.update({
            "TABLE": table, "DYNAMODB": dynamo,
            "json": json,
            "time": type("Clock", (), {"time": lambda _clock: self.now})(),
            "MAIL_ID_PATTERN": re.compile(r"^[0-9]{10}-[0-9a-f]{32}$"),
            "MAIL_RECEIPT_RETENTION_SECONDS": 30 * 86400,
            "MAIL_ITEM_CATALOG": {"gold": ("Gold", None)},
            "Key": FakeKey,
            "CommandError": ClaimError, "ClientError": type("ClientError", (Exception,), {}),
            "request_id_from": lambda value: value["requestId"],
            "integer_value": lambda value, _error, minimum: value if isinstance(value, int) and value >= minimum else None,
            "get_player_snapshot": lambda _id: self.rows.get(("player#test", "player-snapshot")),
            "get_wallet": lambda _id: self.rows[("player#test", "wallet")],
            "wallet_key": lambda _id: {"pk": "player#test", "sk": "wallet"},
            "player_snapshot_key": lambda _id: {"pk": "player#test", "sk": "player-snapshot"},
            "state_key": lambda _id: {"pk": "player#test", "sk": "state"},
            "checked_reward_add": lambda current, amount, minimum=0: current + amount,
            "MAX_RESOURCE_COUNT": 1_000_000_000,
            "public_wallet": lambda item: {"gold": item["gold"], "gem": item["gem"]},
            "LEGACY_WALLET_MIGRATION_VERSION": "test",
            "serialize_map": lambda value: value,
            "economy_snapshot": lambda _id, _state, **_kwargs: dict(
                self.rows[("player#test", "player-snapshot")]["snapshot"]),
        })
        self.dynamo = dynamo
        self.state = self.rows[("player#test", "state")]

    def test_code_aware_mail_is_language_independent_and_legacy_content_survives(self):
        item = self.rows[("mail#all", "mail#" + MAIL_ID)]
        item.update(titleCode="MAIL_DEFAULT_TITLE", bodyCode="MAIL_DEFAULT_BODY")
        public = self.ns["public_mail"]
        coded = public(item, False, True)
        self.assertEqual(coded["title"], {"code": "MAIL_DEFAULT_TITLE"})
        self.assertEqual(coded["body"], {"code": "MAIL_DEFAULT_BODY"})
        self.assertEqual(public(item, False, False)["title"]["ko"], "보상")
        item.update(titleCode="MAIL_FUTURE_CAMPAIGN", bodyCode="MAIL_FUTURE_CAMPAIGN")
        self.assertEqual(public(item, False, True)["title"], {"code": "MAIL_FUTURE_CAMPAIGN"})
        self.assertEqual(public(item, False, True)["body"], {"code": "MAIL_FUTURE_CAMPAIGN"})
        self.assertEqual(public(item, False, False)["title"]["ko"], "보상")
        item.pop("titleCode")
        item.pop("bodyCode")
        self.assertEqual(public(item, False, True)["title"]["ko"], "보상")

    def test_boss_mail_sends_codes_and_values_but_old_rows_keep_their_text(self):
        item = self.rows[("mail#all", "mail#" + MAIL_ID)]
        item.update(sourceType="BOSS_SEASON", seasonNumber=12, finalRank=17, rewardTier=3)
        public = self.ns["public_mail"]
        coded = public(item, False, True)
        self.assertEqual(coded["title"], {"code": "BOSS_SEASON_REWARD_TITLE", "seasonNumber": 12})
        self.assertEqual(coded["body"], {"code": "BOSS_SEASON_REWARD_BODY", "rank": 17, "tier": 3})
        del item["seasonNumber"], item["rewardTier"]
        self.assertEqual(public(item, False, True)["title"]["ko"], "보상")
        self.assertEqual(public(item, False, True)["body"]["ko"], "본문")

    def test_global_claim_is_atomic_and_replay_does_not_grant_twice(self):
        result = self.ns["claim_mail"]("test", self.state, {
            "mailId": MAIL_ID, "requestId": "first", "expectedSnapshotVersion": 5})
        self.assertFalse(result["replayed"])
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 150)
        self.assertEqual(self.rows[("player#test", "wallet")]["gold"], 150)
        self.assertEqual(self.rows[("player#test", "player-snapshot")]["snapshotVersion"], 6)
        self.assertIn(("player#test", "mail-claim#" + MAIL_ID), self.rows)
        self.assertEqual(len(self.dynamo.transactions), 1)
        replay = self.ns["claim_mail"]("test", self.state, {
            "mailId": MAIL_ID, "requestId": "again", "expectedSnapshotVersion": 5})
        self.assertTrue(replay["replayed"])
        self.assertEqual(self.rows[("player#test", "wallet")]["gold"], 150)
        self.assertEqual(len(self.dynamo.transactions), 1)

    def test_global_mail_excludes_accounts_created_after_sending(self):
        self.state["createdAt"] = self.now
        with self.assertRaises(ClaimError) as missing:
            self.ns["claim_mail"]("test", self.state, {
                "mailId": MAIL_ID, "requestId": "first", "expectedSnapshotVersion": 5})
        self.assertEqual(missing.exception.code, "MAIL_NOT_FOUND")
        self.assertEqual(len(self.dynamo.transactions), 0)

    def test_invalid_id_rejected_before_dynamodb_key(self):
        with self.assertRaises(ClaimError) as missing:
            self.ns["claim_mail"]("test", self.state, {
                "mailId": [], "requestId": "first", "expectedSnapshotVersion": 5})
        self.assertEqual(missing.exception.code, "MAIL_NOT_FOUND")

    def test_list_merges_personal_and_global_and_reads_claim_receipts(self):
        personal_id = "1780000001-0123456789abcdef0123456789abcdef"
        self.rows[("player#test", "mail#" + personal_id)] = {
            **self.rows[("mail#all", "mail#" + MAIL_ID)],
            "pk": "player#test", "sk": "mail#" + personal_id,
            "mailId": personal_id, "scope": "PLAYER",
        }
        self.rows[("player#test", "mail-claim#" + MAIL_ID)] = {
            "pk": "player#test", "sk": "mail-claim#" + MAIL_ID,
        }
        result = self.ns["list_mail"]("test", self.state)
        self.assertEqual([item["mailId"] for item in result["items"]], [personal_id, MAIL_ID])
        self.assertFalse(result["items"][0]["claimed"])
        self.assertTrue(result["items"][1]["claimed"])
        self.assertEqual(len(self.dynamo.transactions), 0)

    def test_cancelled_mail_disappears_and_cannot_be_claimed(self):
        self.rows[("mail#all", "mail#" + MAIL_ID)]["cancelledAt"] = self.now - 1
        self.assertEqual(self.ns["list_mail"]("test", self.state)["items"], [])
        with self.assertRaises(ClaimError) as cancelled:
            self.ns["claim_mail"]("test", self.state, {
                "mailId": MAIL_ID, "requestId": "first", "expectedSnapshotVersion": 5})
        self.assertEqual(cancelled.exception.code, "MAIL_CANCELLED")
        self.assertEqual(len(self.dynamo.transactions), 0)
        self.rows[("player#test", "mail-claim#" + MAIL_ID)] = {
            "pk": "player#test", "sk": "mail-claim#" + MAIL_ID}
        replay = self.ns["claim_mail"]("test", self.state, {
            "mailId": MAIL_ID, "requestId": "again", "expectedSnapshotVersion": 5})
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshot"]["wallet"]["gold"], 50)

    def test_only_claimed_mail_can_be_dismissed_and_dismissal_persists(self):
        personal_id = "1780000001-0123456789abcdef0123456789abcdef"
        self.rows[("player#test", "mail#" + personal_id)] = {
            **self.rows[("mail#all", "mail#" + MAIL_ID)],
            "pk": "player#test", "sk": "mail#" + personal_id,
            "mailId": personal_id, "scope": "PLAYER",
        }
        receipt_key = ("player#test", "mail-claim#" + MAIL_ID)
        self.rows[receipt_key] = {"pk": receipt_key[0], "sk": receipt_key[1],
                                  "claimedAt": self.now - 1}
        before_count = len(self.rows)
        result = self.ns["dismiss_claimed_mail"]("test", {"mailIds": [MAIL_ID, personal_id]})
        self.assertEqual(result["dismissedMailIds"], [MAIL_ID])
        self.assertEqual(len(self.rows), before_count)
        self.assertEqual(self.rows[receipt_key]["dismissedAt"], self.now)
        self.assertEqual([row["mailId"] for row in self.ns["list_mail"]("test", self.state)["items"]],
                         [personal_id])
        replay = self.ns["dismiss_claimed_mail"]("test", {"mailIds": [MAIL_ID]})
        self.assertEqual(replay["dismissedMailIds"], [MAIL_ID])
        for invalid in ({"mailIds": [[MAIL_ID]]}, {"mailIds": [MAIL_ID, MAIL_ID]},
                        {"mailIds": ["bad-id"]}):
            with self.subTest(invalid=invalid), self.assertRaises(ClaimError) as error:
                self.ns["dismiss_claimed_mail"]("test", invalid)
            self.assertEqual(error.exception.code, "MAIL_REQUEST_INVALID")

    def test_many_dismissed_mails_do_not_hide_older_unclaimed_mail(self):
        old_mail = self.rows[("mail#all", "mail#" + MAIL_ID)]
        for offset in range(1, 102):
            mail_id = f"{1780000000 + offset:010d}-{offset:032x}"
            self.rows[("mail#all", "mail#" + mail_id)] = {
                **old_mail, "sk": "mail#" + mail_id, "mailId": mail_id,
            }
            self.rows[("player#test", "mail-claim#" + mail_id)] = {
                "pk": "player#test", "sk": "mail-claim#" + mail_id,
                "dismissedAt": self.now - 1,
            }
        result = self.ns["list_mail"]("test", self.state)
        self.assertEqual([mail["mailId"] for mail in result["items"]], [MAIL_ID])

    def test_claim_transaction_checks_cancellation_atomically(self):
        self.ns["claim_mail"]("test", self.state, {
            "mailId": MAIL_ID, "requestId": "first", "expectedSnapshotVersion": 5})
        condition = self.dynamo.transactions[0][0]["ConditionCheck"]["ConditionExpression"]
        self.assertIn("attribute_not_exists(cancelledAt)", condition)

    def test_zero_resource_deltas_do_not_fail_other_reward_types(self):
        self.ns.update({
            "materialized_resource_values": lambda _row, _now: {
                "normalKey": 2, "epicKey": 1, "dungeonKey": 3,
                "energy": 20, "energyUpdatedAt": self.now,
            },
            "checked_reward_add": lambda current, amount, minimum=0: current + amount
            if amount > 0 else self.fail("zero passed to checked_reward_add"),
            "RESOURCE_MAX_ENERGY": 30,
            "energy_max": lambda: 30,
        })
        next_row = self.ns["next_resource_state_after_grant"](
            {"version": 2}, 2, self.now, {"normalKey": 1, "epicKey": 0,
                                           "dungeonKey": 0, "energy": 0})
        self.assertEqual(next_row["normalKey"], 3)
        self.assertEqual(next_row["epicKey"], 1)
        self.assertEqual(next_row["energy"], 20)

    def test_admin_game_and_unity_catalogs_agree(self):
        self.assertEqual(game_mail_catalog(), MAIL_ITEMS)
        # Includes Resources/RewardItem_PlayerExp as well as every rune grade.
        content = json.loads((ROOT / "Docs/BackendContent/content.v1.json").read_text())
        ids = {item["itemId"] for item in content["rewardItems"]}
        self.assertEqual(ids, set(MAIL_ITEMS))

    def test_mail_reward_builder_updates_each_economy_domain(self):
        ns = self.ns
        resource = {"pk": "player#test", "sk": "resource-state", "version": 1,
                    "normalKey": 2, "epicKey": 1, "dungeonKey": 0,
                    "energy": 20, "energyUpdatedAt": self.now}
        skill = {"pk": "player#test", "sk": "skill-state", "version": 1,
                 "skills": [{"skillId": 3, "isOwned": False, "level": 1, "exp": 2}]}
        hero = {"pk": "player#test", "sk": "hero-state", "version": 1,
                "heroes": [{"heroId": "hero_enerzen", "exp": 10}]}
        rune = {"pk": "player#test", "sk": "rune-state", "version": 1,
                "migrationStatus": "COMPLETE", "totalCount": 0,
                "expectedCount": 0, "uploadedCount": 0, "inventoryCounts": {}}
        ns.update({
            "MAIL_ITEM_CATALOG": {"normal_key": ("NormalKey", None),
                                  "skill_3_piece": ("SkillPiece", 3),
                                  "hero_enerzen_exp": ("HeroExp", "hero_enerzen"),
                                  "rune_100101": ("Rune", "100101")},
            "get_resource_state": lambda _id: resource,
            "resource_state_key": lambda _id: {"pk": "player#test", "sk": "resource-state"},
            "materialized_resource_values": lambda _row, _now: {
                "normalKey": 2, "epicKey": 1, "dungeonKey": 0,
                "energy": 20, "energyUpdatedAt": self.now},
            "RESOURCE_MAX_ENERGY": 30,
            "energy_max": lambda: 30,
            "public_resource_state": lambda row, _now: {"normalKey": row["normalKey"]},
            "get_skill_state": lambda _id: skill,
            "normalized_skill_progress_by_id": lambda _row: {
                "3": {"skillId": 3, "isOwned": False, "level": 1, "exp": 2}},
            "skill_progress_list": lambda by_id: list(by_id.values()),
            "skill_state_key": lambda _id: {"pk": "player#test", "sk": "skill-state"},
            "public_skill_state": lambda row: {"skills": row["skills"]},
            "SKILL_CONTENT_VERSION": "test", "MAX_SKILL_MIGRATION_EXP": 1_000_000,
            "LEGACY_SKILLS_MIGRATION_VERSION": "test",
            "get_hero_state": lambda _id: hero,
            "hero_state_key": lambda _id: {"pk": "player#test", "sk": "hero-state"},
            "public_hero_state": lambda row: {"heroes": row["heroes"]},
            "HERO_CONTENT_VERSION": "test", "MAX_HERO_MIGRATION_EXP": 1_000_000,
            "LEGACY_HERO_PROGRESS_MIGRATION_VERSION": "test",
            "get_rune_state": lambda _id: rune,
            "normalized_inventory_counts": lambda _row: {},
            "rune_key": lambda _id, owned: {"pk": "player#test", "sk": "rune#" + owned},
            "rune_state_key": lambda _id: {"pk": "player#test", "sk": "rune-state"},
            "public_rune_state": lambda row: {"totalCount": row["totalCount"]},
            "public_rune": lambda row: {"ownedRuneId": row["ownedRuneId"],
                                        "runeDefinitionId": row["runeDefinitionId"],
                                        "location": row["location"]},
            "inventory_stack_count": lambda counts: len(counts),
            "MAX_RUNE_COUNT": 1000, "MAX_RUNE_STACK_COUNT": 100,
            "RUNE_CATALOG": {"100101": {}},
            "LEGACY_RUNES_MIGRATION_VERSION": "test",
            "uuid": uuid,
        })

        snapshot = {}
        changes, rows = ns["mail_reward_changes"]("test", "normal_key", 3, snapshot, self.now)
        self.assertEqual(changes[0][0]["normalKey"], 5)
        self.assertEqual(snapshot["resources"]["normalKey"], 5)
        self.assertEqual(rows, [])

        snapshot = {}
        changes, _ = ns["mail_reward_changes"]("test", "skill_3_piece", 4, snapshot, self.now)
        self.assertEqual(changes[0][0]["skills"][0]["exp"], 6)
        # Pieces accumulate while the player-level unlock remains locked.
        self.assertFalse(changes[0][0]["skills"][0]["isOwned"])

        snapshot = {}
        changes, _ = ns["mail_reward_changes"]("test", "hero_enerzen_exp", 7, snapshot, self.now)
        self.assertEqual(changes[0][0]["heroes"][0]["exp"], 17)

        snapshot = {"runeInstances": []}
        changes, rows = ns["mail_reward_changes"]("test", "rune_100101", 2, snapshot, self.now)
        self.assertEqual(changes[0][0]["totalCount"], 2)
        self.assertEqual(len(rows), 2)
        self.assertEqual(len(snapshot["runeInstances"]), 2)


if __name__ == "__main__":
    unittest.main()
