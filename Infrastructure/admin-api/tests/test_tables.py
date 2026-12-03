import os
import pathlib
import sys
import unittest

SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

import boto3
from moto import mock_aws

import tables
from validation import ApiError

ADMIN = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}
OPERATOR = {"sub": "op-sub", "username": "op@example.com", "role": "operator"}
R1, R2, R3, R4 = ("00000000-0000-4000-8000-00000000000%d" % i for i in range(1, 5))
HERO = tables.TABLES["hero_upgrade"]
BOX = tables.TABLES["box_upgrade"]
COSTS = tables.TABLES["costs"]
ENERGY = tables.TABLES["energy"]


def make_csv(table, overrides=None):
    values = table.defaults()
    values.update(overrides or {})
    return table.to_csv(values)


@mock_aws
class TableServiceTests(unittest.TestCase):
    def setUp(self):
        os.environ.setdefault("AWS_DEFAULT_REGION", "ap-northeast-2")
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        for name in ("players", "audit"):
            resource.create_table(
                TableName=name, BillingMode="PAY_PER_REQUEST",
                KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
                AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                      {"AttributeName": "sk", "AttributeType": "S"}])
        self.players, self.audit = resource.Table("players"), resource.Table("audit")
        self.service = tables.TableService(
            self.players, self.audit, boto3.client("dynamodb", region_name="ap-northeast-2"), clock=lambda: 1_800_000_000)

    def publish(self, table_id, csv_text, expected=0, request=R1, actor=ADMIN, reason="test"):
        return self.service.publish(
            table_id, {"requestId": request, "expectedVersion": expected, "csv": csv_text, "reason": reason}, actor)

    # --- CSV parsing -----------------------------------------------------------------
    def test_every_default_table_round_trips_through_csv(self):
        for table in tables.TABLES.values():
            values, errors = table.parse_csv(table.to_csv(table.defaults()))
            self.assertEqual((table.table_id, errors, values), (table.table_id, [], table.defaults()))

    def test_dungeon_reward_tables_use_their_own_currency_and_warn_on_inversions(self):
        gold, gem = tables.TABLES["gold_dungeon"], tables.TABLES["gem_dungeon"]
        self.assertEqual((gold.currency, gem.currency), ("gold", "gem"))
        self.assertEqual(gold.defaults()["gold_dungeon.clear.1"], 500)
        self.assertEqual(gem.defaults()["gem_dungeon.perfect.9"], 130)
        text = gem.to_csv(gem.defaults()).replace(",gold,", ",gem,")
        self.assertEqual(gem.parse_csv(text)[1], [])
        self.assertTrue(gem.parse_csv(text.replace("gem_dungeon.clear,gem,1,50", "gem_dungeon.clear,gold,1,50"))[1])
        after = {**gem.defaults(), "gem_dungeon.perfect.3": 10}
        warnings = gem.warnings(gem.defaults(), after)
        self.assertTrue(any("퍼펙트" in warning for warning in warnings))
        self.assertEqual(gem.view(gem.defaults())["groups"][0]["label"], "클리어")

    def test_stage_box_csv_supports_multiple_items_and_rejects_bad_rows(self):
        box = tables.TABLES["stage_box"]
        base = box.to_csv(box.defaults())
        added = base.replace("1-2,1,gold,1000", "1-2,1,gold,1000\n1-2,1,gem,5\n1-2,1,skill_3_piece,10")
        values, errors = box.parse_csv(added)
        self.assertEqual(errors, [])
        self.assertEqual(box._boxes(values)["1-2-1"], [("gold", 1000), ("gem", 5), ("skill_3_piece", 10)])
        self.assertEqual(box.to_csv(values).count("1-2,1,"), 3)
        changes = tables.diff_values(box, box.defaults(), values)
        self.assertEqual([(c["before"], c["after"]) for c in changes], [(0, 5), (0, 10)])
        removed, _ = box.parse_csv(base.replace("1-1,3,skill_0_piece,50\n", ""))
        self.assertEqual([(c["before"], c["after"]) for c in tables.diff_values(box, box.defaults(), removed)], [(50, 0)])
        for bad in (base.replace("1-1,2,gold,1000", "9-9,2,gold,1000"),
                    base.replace("1-1,2,gold,1000", "1-1,2,rune_100101,1"),
                    base.replace("1-1,2,gold,1000", "1-1,2,gold,0"),
                    base.replace("1-1,2,gold,1000\n", ""),
                    base + "1-1,1,gold,5\n"):
            self.assertTrue(box.parse_csv(bad)[1], bad)

    def test_excel_style_csv_bom_crlf_blank_rows_and_case_are_accepted(self):
        text = "﻿" + make_csv(HERO).replace("\n", "\r\n") + ",,,\r\n"
        text = text.replace("costId,currency,level,amount", "CostId,Currency,Level,Amount")
        self.assertEqual(HERO.parse_csv(text)[1], [])

    def test_level_table_reports_line_numbers_and_requires_every_level(self):
        rows = make_csv(HERO).splitlines()
        rows[1] = "hero_upgrade.Normal,gold,1,0"
        rows[2] = "hero_upgrade.Normal,gem,2,100"
        rows[3] = "hero_upgrade.Mythic,gold,3,100"
        rows[4] = "hero_upgrade.Normal,gold,x,100"
        rows.append("hero_upgrade.Rare,gold,1,150")
        values, errors = HERO.parse_csv("\n".join(rows))
        self.assertIsNone(values)
        joined = "\n".join(errors)
        for needle in ("2행", "3행", "4행", "5행", "중복"):
            self.assertIn(needle, joined)
        rows = [r for r in make_csv(HERO).splitlines() if not r.startswith("hero_upgrade.Epic,gold,9,")]
        self.assertTrue(any("hero_upgrade.Epic" in e for e in HERO.parse_csv("\n".join(rows))[1]))

    def test_wrong_header_and_out_of_range_values_are_rejected(self):
        self.assertTrue(HERO.parse_csv("a,b,c,d\n1,2,3,4")[1])
        rows = make_csv(HERO).splitlines()
        rows[1] = "hero_upgrade.Normal,gold,1,100000001"
        self.assertTrue(HERO.parse_csv("\n".join(rows))[1])
        self.assertTrue(ENERGY.parse_csv("key,value\nenergy_max,0\nenergy_recovery_seconds,300")[1])
        self.assertTrue(ENERGY.parse_csv("key,value\nenergy_max,30")[1])       # missing key
        self.assertTrue(ENERGY.parse_csv("key,value\nnope,1")[1])              # unknown key
        self.assertTrue(COSTS.parse_csv(make_csv(COSTS) + "profile_rename_gem_cost,5\n")[1])  # duplicate

    def test_settings_csv_may_omit_description_column(self):
        text = "key,value\nenergy_max,40\nenergy_recovery_seconds,120\n"
        self.assertEqual(ENERGY.parse_csv(text), ({"energy_max": 40, "energy_recovery_seconds": 120}, []))

    # --- preview ---------------------------------------------------------------------
    def test_preview_reports_diff_and_warnings_without_writing(self):
        result = self.service.preview("hero_upgrade", {"csv": make_csv(HERO, {"hero_upgrade.Normal.3": 1000, "hero_upgrade.Normal.4": 100})})
        self.assertTrue(result["valid"])
        self.assertEqual(result["changeCount"], 2)
        self.assertTrue(any("낮습니다" in w for w in result["warnings"]))
        self.assertTrue(any("5배" in w for w in result["warnings"]))
        self.assertNotIn("Item", self.players.get_item(Key=tables.current_key("hero_upgrade")))

    def test_preview_of_invalid_csv_returns_errors(self):
        result = self.service.preview("energy", {"csv": "key,value\nenergy_max,x"})
        self.assertFalse(result["valid"])
        self.assertTrue(result["errors"])

    def test_unknown_table_is_404(self):
        with self.assertRaises(ApiError) as raised:
            self.service.get("nope")
        self.assertEqual(raised.exception.code, "TABLE_NOT_FOUND")

    # --- publish ---------------------------------------------------------------------
    def test_publish_writes_current_history_and_audit_atomically(self):
        result = self.publish("hero_upgrade", make_csv(HERO, {"hero_upgrade.Normal.2": 555}))
        self.assertEqual((result["version"], result["changeCount"], result["replayed"]), (1, 1, False))
        row = self.players.get_item(Key=tables.current_key("hero_upgrade"))["Item"]
        self.assertEqual(int(row["version"]), 1)
        self.assertEqual(int(row["values"]["hero_upgrade.Normal.2"]), 555)
        self.assertIn("Item", self.players.get_item(Key={"pk": "system#table#hero_upgrade", "sk": "HISTORY#0000000001"}))
        events = self.audit.query(KeyConditionExpression="pk = :pk", ExpressionAttributeValues={":pk": "GLOBAL"})["Items"]
        self.assertEqual([(e["eventType"], e["target"]["id"]) for e in events], [("TABLE_PUBLISHED", "hero_upgrade")])
        self.assertIn("hero_upgrade.Normal,gold,2,555", result["table"]["csv"])

    def test_tables_are_versioned_independently(self):
        self.publish("energy", make_csv(ENERGY, {"energy_max": 40}))
        self.publish("costs", make_csv(COSTS, {"profile_rename_gem_cost": 500}), request=R2)
        versions = {t["tableId"]: t["version"] for t in self.service.list_tables()["tables"]}
        self.assertEqual(versions, {"hero_upgrade": 0, "box_upgrade": 0, "skill_upgrade": 0, "rune_fusion": 0, "gold_dungeon": 0, "gem_dungeon": 0, "stage_box": 0, "costs": 1, "energy": 1})
        self.assertEqual(self.service.get("energy")["view"]["items"][0]["value"], 40)

    def test_box_table_publish(self):
        result = self.publish("box_upgrade", make_csv(BOX, {"box_upgrade.5": 2222}))
        self.assertEqual(result["version"], 1)
        self.assertEqual(int(self.players.get_item(Key=tables.current_key("box_upgrade"))["Item"]["values"]["box_upgrade.5"]), 2222)

    def test_stale_expected_version_is_rejected(self):
        self.publish("energy", make_csv(ENERGY, {"energy_max": 40}))
        with self.assertRaises(ApiError) as raised:
            self.publish("energy", make_csv(ENERGY, {"energy_max": 50}), expected=0, request=R2)
        self.assertEqual(raised.exception.code, "TABLE_VERSION_CONFLICT")

    def test_same_request_replays_and_changed_body_with_same_id_is_rejected(self):
        first = self.publish("energy", make_csv(ENERGY, {"energy_max": 40}))
        replay = self.publish("energy", make_csv(ENERGY, {"energy_max": 40}))
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["version"], first["version"])
        with self.assertRaises(ApiError) as raised:
            self.publish("energy", make_csv(ENERGY, {"energy_max": 41}))
        self.assertEqual(raised.exception.code, "REQUEST_ID_REUSE_MISMATCH")

    def test_publishing_identical_values_after_a_publish_is_rejected(self):
        csv_text = make_csv(ENERGY, {"energy_max": 40})
        self.publish("energy", csv_text)
        with self.assertRaises(ApiError) as raised:
            self.publish("energy", csv_text, expected=1, request=R2)
        self.assertEqual(raised.exception.code, "TABLE_NO_CHANGES")

    def test_only_admins_may_publish_or_roll_back(self):
        for call in (lambda: self.publish("energy", make_csv(ENERGY, {"energy_max": 40}), actor=OPERATOR),
                     lambda: self.service.rollback("energy", {"requestId": R3, "expectedVersion": 0, "targetVersion": 1}, OPERATOR)):
            with self.assertRaises(ApiError) as raised:
                call()
            self.assertEqual(raised.exception.status_code, 403)
        self.assertNotIn("Item", self.players.get_item(Key=tables.current_key("energy")))

    def test_invalid_csv_is_never_published(self):
        with self.assertRaises(ApiError) as raised:
            self.publish("hero_upgrade", "costId,currency,level,amount\nhero_upgrade.Normal,gold,1,100")
        self.assertEqual(raised.exception.code, "TABLE_INVALID")

    # --- rollback --------------------------------------------------------------------
    def test_rollback_republishes_an_old_version_as_a_new_version(self):
        self.publish("energy", make_csv(ENERGY, {"energy_max": 40}))
        self.publish("energy", make_csv(ENERGY, {"energy_max": 50}), expected=1, request=R2)
        result = self.service.rollback("energy", {"requestId": R3, "expectedVersion": 2, "targetVersion": 1, "reason": "oops"}, ADMIN)
        self.assertEqual(result["version"], 3)
        self.assertEqual(result["table"]["view"]["items"][0]["value"], 40)
        self.assertEqual([h["version"] for h in result["table"]["history"]], [3, 2, 1])
        with self.assertRaises(ApiError) as raised:
            self.service.rollback("energy", {"requestId": R4, "expectedVersion": 3, "targetVersion": 99}, ADMIN)
        self.assertEqual(raised.exception.code, "TABLE_VERSION_NOT_FOUND")

    # --- copy from another environment (dev -> live) -----------------------------------
    def make_source(self):
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        resource.create_table(
            TableName="dev-players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        resource.create_table(
            TableName="dev-audit", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        source = tables.TableService(
            resource.Table("dev-players"), resource.Table("dev-audit"),
            boto3.client("dynamodb", region_name="ap-northeast-2"), clock=lambda: 1_800_000_000)
        source.publish("energy", {"requestId": R1, "expectedVersion": 0,
                                  "csv": make_csv(ENERGY, {"energy_max": 45}), "reason": "dev test"}, ADMIN)
        return source

    def copy(self, source, source_version=1, expected=0, request=R2, actor=ADMIN):
        return self.service.copy_from(source, "energy", {
            "requestId": request, "expectedVersion": expected, "sourceVersion": source_version, "reason": "go live"}, actor)

    def test_copy_preview_shows_what_dev_would_change_in_live(self):
        source = self.make_source()
        preview = self.service.copy_preview(source, "energy")
        self.assertEqual((preview["changeCount"], preview["sourceVersion"], preview["sourceHasPublished"]), (1, 1, True))
        self.assertEqual(preview["diff"][0]["key"], "energy_max")
        self.assertEqual((preview["diff"][0]["before"], preview["diff"][0]["after"]), (30, 45))
        self.assertNotIn("Item", self.players.get_item(Key=tables.current_key("energy")))

    def test_copy_publishes_dev_values_to_live_with_its_own_history_and_audit(self):
        source = self.make_source()
        result = self.copy(source)
        self.assertEqual((result["version"], result["changeCount"]), (1, 1))
        row = self.players.get_item(Key=tables.current_key("energy"))["Item"]
        self.assertEqual(int(row["values"]["energy_max"]), 45)
        history = self.players.get_item(Key={"pk": "system#table#energy", "sk": "HISTORY#0000000001"})["Item"]
        self.assertEqual((history["eventType"], history["sourceEnvironment"], int(history["sourceVersion"])),
                         ("TABLE_COPIED_FROM_DEV", "dev", 1))
        events = self.audit.query(KeyConditionExpression="pk = :pk", ExpressionAttributeValues={":pk": "GLOBAL"})["Items"]
        self.assertEqual([e["eventType"] for e in events], ["TABLE_COPIED_FROM_DEV"])
        self.assertEqual(events[0]["after"]["sourceVersion"], 1)

    def test_copy_is_rejected_when_dev_changed_after_the_preview(self):
        source = self.make_source()
        source.publish("energy", {"requestId": R3, "expectedVersion": 1,
                                  "csv": make_csv(ENERGY, {"energy_max": 50}), "reason": ""}, ADMIN)
        with self.assertRaises(ApiError) as raised:
            self.copy(source, source_version=1)
        self.assertEqual(raised.exception.code, "TABLE_SOURCE_CHANGED")
        self.assertNotIn("Item", self.players.get_item(Key=tables.current_key("energy")))

    def test_copy_requires_admin_matching_live_version_and_real_changes(self):
        source = self.make_source()
        with self.assertRaises(ApiError) as raised:
            self.copy(source, actor=OPERATOR)
        self.assertEqual(raised.exception.status_code, 403)
        self.copy(source)
        with self.assertRaises(ApiError) as raised:
            self.copy(source, expected=0, request=R3)
        self.assertEqual(raised.exception.code, "TABLE_VERSION_CONFLICT")
        with self.assertRaises(ApiError) as raised:
            self.copy(source, expected=1, request=R4)
        self.assertEqual(raised.exception.code, "TABLE_NO_CHANGES")

    def test_copy_replay_does_not_publish_twice(self):
        source = self.make_source()
        first = self.copy(source)
        replay = self.copy(source)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["version"], first["version"])

    def test_get_before_any_publish_shows_defaults(self):
        for table in tables.TABLES.values():
            state = self.service.get(table.table_id)
            self.assertEqual((state["version"], state["hasPublished"]), (0, False))
            self.assertEqual(table.parse_csv(state["csv"])[0], table.defaults())


if __name__ == "__main__":
    unittest.main()
