"""Admin portal publishes -> game Lambda charges. Also keeps admin defaults == game defaults."""
import pathlib
import sys
import unittest

import boto3
from moto import mock_aws
import test_account_reset_api as fixture

ADMIN_SRC = pathlib.Path(__file__).resolve().parents[1] / "admin-api" / "src"
sys.path.insert(0, str(ADMIN_SRC))
import tables  # noqa: E402

ADMIN = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}
R = "00000000-0000-4000-8000-00000000000%d"


@mock_aws
class TablesAdminGameContractTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        resource.create_table(
            TableName="audit", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.service = tables.TableService(
            resource.Table("players"), resource.Table("audit"),
            boto3.client("dynamodb", region_name="ap-northeast-2"), clock=lambda: 1_800_000_000)

    def publish(self, table_id, overrides, request=1, expected=0):
        table = tables.TABLES[table_id]
        values = {**table.defaults(), **overrides}
        return self.service.publish(table_id, {
            "requestId": R % request, "expectedVersion": expected, "csv": table.to_csv(values), "reason": "contract"}, ADMIN)

    def test_admin_defaults_and_ranges_match_the_game_lambda(self):
        game_hero = {rank: (int(c["baseGoldCost"]), int(c["increaseGoldCostPerLevel"]))
                     for rank, c in self.ns["HERO_RANK_UPGRADE_COSTS"].items()}
        self.assertEqual(tables.HERO_DEFAULTS, game_hero)
        self.assertEqual(tables.HERO_MAX_LEVEL, self.ns["HERO_MAX_LEVEL"])
        self.assertEqual(tables.MAX_GOLD, self.ns["TABLE_MAX_GOLD_COST"])
        catalog = self.ns["BOX_LEVEL_CATALOG"]
        box_default = {f"box_upgrade.{level}": int(cost) for level, cost in catalog.items() if int(cost) > 0}
        self.assertEqual(tables.TABLES["box_upgrade"].defaults(), box_default)
        game_settings = self.ns["SETTING_SPECS"]
        admin_settings = {}
        for table_id in ("costs", "energy"):
            for key, spec in tables.TABLES[table_id].settings.items():
                admin_settings[key] = (spec["default"], spec["min"], spec["max"], table_id)
        self.assertEqual(admin_settings, game_settings)
        self.assertEqual(self.ns["RESOURCE_MAX_ENERGY"], game_settings["energy_max"][0])
        self.assertEqual(self.ns["RESOURCE_ENERGY_RECOVERY_SECONDS"], game_settings["energy_recovery_seconds"][0])
        self.assertEqual(self.ns["PROFILE_RENAME_GEM_COST"], game_settings["profile_rename_gem_cost"][0])
        self.assertEqual(tuple(tables.TABLES), self.ns["TABLE_IDS"])

    def test_published_values_are_what_the_game_charges_and_shows(self):
        hero = next(iter(self.ns["HERO_CATALOG"]))
        rank = self.ns["HERO_CATALOG"][hero]["rank"]
        self.publish("hero_upgrade", {f"hero_upgrade.{rank}.4": 4242}, request=1)
        self.publish("box_upgrade", {"box_upgrade.3": 3333}, request=2)
        self.publish("costs", {"profile_rename_gem_cost": 450, "stage_entry_energy_cost": 8}, request=3)
        self.publish("energy", {"energy_max": 45}, request=4)
        self.ns["TABLE_CACHE"]["value"] = None
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](hero, 4), 4242)
        self.assertEqual(self.ns["box_upgrade_gold_cost"](3), 3333)
        self.assertEqual((self.ns["profile_rename_gem_cost"](), self.ns["energy_max"]()), (450, 45))
        public = self.ns["public_balance"]()
        self.assertEqual(public["version"], 4)
        shown = {item["key"]: item["value"] for item in public["settings"]}
        self.assertEqual((shown["stage_entry_energy_cost"], shown["energy_max"]), (8, 45))
        hero_view = tables.TABLES["hero_upgrade"].effective(self.service._row("hero_upgrade"))
        for item in public["heroUpgradeGold"]:
            self.assertEqual(item["costs"], [hero_view[f"hero_upgrade.{item['rank']}.{l}"] for l in tables.TABLES["hero_upgrade"].levels])
        self.assertEqual(public["boxUpgradeGold"][2], 3333)

    def test_rune_fusion_table_defaults_validation_and_published_levels(self):
        table = tables.TABLES["rune_fusion"]
        self.assertEqual(list(table.levels), [1, 2, 3, 4, 5])
        self.assertEqual(table.defaults(), {f"rune_fusion.{level}": 0 for level in range(1, 6)})
        self.assertEqual(table.parse_csv(table.to_csv(table.defaults()))[1], [])
        bad = table.to_csv(table.defaults()).replace("rune_fusion,gold,1,0", "rune_fusion,gold,1,-1")
        self.assertTrue(table.parse_csv(bad)[1])
        self.publish("rune_fusion", {"rune_fusion.1": 100, "rune_fusion.3": 500, "rune_fusion.5": 1000})
        self.ns["TABLE_CACHE"]["value"] = None
        self.assertEqual(self.ns["public_balance"]()["runeFusionGold"], [100, 0, 500, 0, 1000])

    def test_dungeon_reward_defaults_match_the_exported_stage_catalog_and_publish_overrides_settlement(self):
        catalog = self.ns["STAGE_CATALOG"]
        for table_id, (stage_number, item_id, max_amount) in self.ns["DUNGEON_REWARD_TABLES"].items():
            table = tables.TABLES[table_id]
            self.assertEqual(max_amount, table.max_amount)
            self.assertEqual(table.currency, item_id)
            for level in table.levels:
                for kind, index in (("clear", 4), ("perfect", 3)):
                    self.assertEqual(catalog[f"{stage_number}-{level}"][index], [[item_id, table.defaults()[f"{table_id}.{kind}.{level}"]]])
        self.assertEqual(self.ns["DUNGEON_MAX_LEVEL"], tables.DUNGEON_MAX_LEVEL)

        self.publish("gold_dungeon", {"gold_dungeon.clear.2": 777, "gold_dungeon.perfect.2": 888}, request=5)
        self.publish("gem_dungeon", {"gem_dungeon.perfect.1": 99}, request=6)
        self.ns["TABLE_CACHE"]["value"] = None
        pairs = self.ns["stage_reward_pairs"]
        self.assertEqual(pairs("101-2", False), [["gold", 777]])
        self.assertEqual(pairs("101-2", True), [["gold", 888]])
        self.assertEqual(pairs("102-1", True), [["gem", 99]])
        self.assertEqual(pairs("102-1", False), catalog["102-1"][4])
        self.assertEqual(pairs("1-1", True), catalog["1-1"][3])
        shown = {entry["dungeon"]: entry for entry in self.ns["public_balance"]()["dungeonRewards"]}
        self.assertEqual((shown[101]["itemId"], shown[101]["clear"][1], shown[101]["perfect"][1]), ("gold", 777, 888))
        self.assertEqual((shown[102]["perfect"][0], shown[102]["clear"][0], len(shown[102]["clear"])), (99, 50, 9))

    def test_skill_upgrade_defaults_match_the_exported_content_and_publish_reaches_clients(self):
        import json
        content = json.loads((pathlib.Path(__file__).resolve().parents[2] / "Docs" / "BackendContent" / "content.v1.json").read_text("utf-8"))
        table = tables.TABLES["skill_upgrade"]
        self.assertEqual(self.ns["SKILL_UPGRADE_MAX_LEVEL"], tables.SKILL_MAX_LEVEL)
        for skill in content["skills"]:
            for upgrade in skill["upgrades"]:
                level = upgrade["currentLevel"]
                self.assertEqual(upgrade["goldCost"], table.defaults()[f"skill_upgrade.gold.{level}"])
                self.assertEqual(upgrade["requiredExp"], table.defaults()[f"skill_upgrade.exp.{level}"])
        self.publish("skill_upgrade", {"skill_upgrade.gold.3": 4321, "skill_upgrade.exp.3": 77}, request=7)
        self.ns["TABLE_CACHE"]["value"] = None
        self.assertEqual((self.ns["skill_upgrade_cost"]("gold", 3), self.ns["skill_upgrade_cost"]("exp", 3)), (4321, 77))
        public = self.ns["public_balance"]()
        self.assertEqual((public["skillUpgradeGold"][2], public["skillUpgradeExp"][2], len(public["skillUpgradeGold"])), (4321, 77, 9))
        self.assertEqual(public["skillUpgradeGold"][0], 1000)
        csv_text = table.to_csv(table.defaults())
        self.assertIn("skill_upgrade.exp,piece,1,100", csv_text)
        self.assertTrue(table.parse_csv(csv_text.replace("skill_upgrade.exp,piece,1,100", "skill_upgrade.exp,gold,1,100"))[1])

    def test_stage_box_defaults_items_and_publish_reach_claim_and_clients(self):
        table = tables.TABLES["stage_box"]
        catalog = self.ns["STAGE_REWARD_BOX_CATALOG"]
        self.assertEqual({box: [(item, count) for item, count in pairs] for box, pairs in catalog.items()}, table.default_boxes)
        game_items = {item: (tables.MAX_GOLD if meta[0] == "Gold" else 1_000_000)
                      for item, meta in self.ns["REWARD_ITEM_CATALOG"].items() if meta[0] in self.ns["STAGE_BOX_ITEM_TYPES"]}
        self.assertEqual(game_items, table.allowed_items)
        self.assertEqual(self.ns["STAGE_BOX_MAX_ITEMS"], tables.BOX_MAX_ITEMS)

        csv_text = table.to_csv(table.defaults()).replace("1-2,3,gold,1000", "1-2,3,gold,2500\n1-2,3,gem,30")
        values, errors = table.parse_csv(csv_text)
        self.assertEqual(errors, [])
        self.service.publish("stage_box", {"requestId": R % 8, "expectedVersion": 0, "csv": csv_text, "reason": "contract"}, ADMIN)
        self.ns["TABLE_CACHE"]["value"] = None
        pairs = self.ns["stage_box_reward_pairs"]
        self.assertEqual(pairs("1-2-3"), [["gold", 2500], ["gem", 30]])
        self.assertEqual(pairs("1-1-3"), [["gold", 1000], ["skill_0_piece", 50]])
        self.assertEqual(pairs("1-3-1"), [["gold", 1000]])
        self.assertIsNone(pairs("6-1-1"))
        shown = {(box["stageId"], box["box"]): box["items"] for box in self.ns["public_balance"]()["stageBoxRewards"]}
        self.assertEqual(shown[("1-2", 3)], [{"itemId": "gold", "count": 2500}, {"itemId": "gem", "count": 30}])
        self.assertEqual(len(shown), 135)
        self.assertTrue(table.parse_csv(csv_text.replace("1-2,3,gem,30", "1-2,3,rune_100101,1"))[1])
        self.assertTrue(table.parse_csv(csv_text.replace("1-2,3,gem,30", "1-2,3,gold,5"))[1])


if __name__ == "__main__":
    unittest.main()
