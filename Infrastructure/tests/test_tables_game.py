"""Operator-editable tables: defaults, overrides, hardening and client exposure."""
import time
import unittest

from moto import mock_aws
import test_account_reset_api as fixture


@mock_aws
class TablesGameTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        self.table = self.ns["TABLE"]
        self.hero = next(iter(self.ns["HERO_CATALOG"]))
        self.rank = self.ns["HERO_CATALOG"][self.hero]["rank"]

    def publish(self, table_id, values, version=3):
        self.table.put_item(Item={"pk": "system#table#" + table_id, "sk": "CURRENT", "version": version, "values": values})
        self.ns["TABLE_CACHE"]["value"] = None  # simulate cache expiry

    # --- hero --------------------------------------------------------------------------
    def test_without_rows_compiled_defaults_apply(self):
        defaults = self.ns["HERO_RANK_UPGRADE_COSTS"][self.rank]
        expected = defaults["baseGoldCost"] + defaults["increaseGoldCostPerLevel"] * 2
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 3), expected)
        public = self.ns["public_balance"]()
        self.assertEqual(public["version"], 0)
        self.assertEqual(self.ns["energy_max"](), 30)
        self.assertEqual(self.ns["profile_rename_gem_cost"](), 300)

    def test_published_hero_level_overrides_default_and_others_keep_default(self):
        self.publish("hero_upgrade", {f"hero_upgrade.{self.rank}.2": 777})
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 2), 777)
        defaults = self.ns["HERO_RANK_UPGRADE_COSTS"][self.rank]
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 1), defaults["baseGoldCost"])
        public = self.ns["public_balance"]()
        self.assertEqual(public["version"], 3)
        entry = next(item for item in public["heroUpgradeGold"] if item["rank"] == self.rank)
        self.assertEqual(entry["costs"][1], 777)  # costs[i] = cost to upgrade from level i + 1
        self.assertEqual(len(entry["costs"]), self.ns["HERO_MAX_LEVEL"] - 1)

    def test_malformed_entries_are_ignored_not_trusted(self):
        rank = self.rank
        self.publish("hero_upgrade", {
            f"hero_upgrade.{rank}.1": -5, f"hero_upgrade.{rank}.2": "abc", f"hero_upgrade.{rank}.3": True,
            f"hero_upgrade.{rank}.4": 10**12, f"hero_upgrade.{rank}.0": 5, f"hero_upgrade.{rank}.99": 5,
            f"hero_upgrade.{rank}.5": 55, "hero_upgrade.Unknown.1": 1, "other.key": 1})
        self.assertEqual(self.ns["read_tables"]()["hero_upgrade"]["values"], {f"hero_upgrade.{rank}.5": 55})
        self.publish("costs", {"profile_rename_gem_cost": -1, "energy_max": 5, "stage_entry_energy_cost": 9})
        self.assertEqual(self.ns["read_tables"]()["costs"]["values"], {"stage_entry_energy_cost": 9})

    # --- box ---------------------------------------------------------------------------
    def test_box_cost_override_but_max_level_stays_unupgradeable(self):
        catalog = self.ns["BOX_LEVEL_CATALOG"]
        max_level = max(int(level) for level in catalog)
        self.publish("box_upgrade", {"box_upgrade.5": 4321, f"box_upgrade.{max_level}": 99})
        self.assertEqual(self.ns["box_upgrade_gold_cost"](5), 4321)
        self.assertEqual(self.ns["box_upgrade_gold_cost"](6), int(catalog["6"]))
        self.assertEqual(self.ns["box_upgrade_gold_cost"](max_level), 0)
        public = self.ns["public_balance"]()
        self.assertEqual(len(public["boxUpgradeGold"]), max_level - 1)
        self.assertEqual(public["boxUpgradeGold"][4], 4321)

    # --- settings ----------------------------------------------------------------------
    def test_settings_are_applied_and_exposed(self):
        self.publish("energy", {"energy_max": 40, "energy_recovery_seconds": 120})
        self.publish_costs = self.table.put_item(Item={
            "pk": "system#table#costs", "sk": "CURRENT", "version": 2,
            "values": {"profile_rename_gem_cost": 500, "stage_entry_energy_cost": 7}})
        self.ns["TABLE_CACHE"]["value"] = None
        self.assertEqual((self.ns["energy_max"](), self.ns["energy_recovery_seconds"](), self.ns["profile_rename_gem_cost"]()),
                         (40, 120, 500))
        settings = {item["key"]: item["value"] for item in self.ns["public_balance"]()["settings"]}
        self.assertEqual(settings["stage_entry_energy_cost"], 7)
        self.assertEqual(settings["daily_dungeon_key_cost"], 1)
        self.assertEqual(settings["energy_max"], 40)
        self.assertEqual(self.ns["public_balance"]()["version"], 5)

    def test_energy_recovery_uses_the_published_settings(self):
        self.publish("energy", {"energy_max": 40, "energy_recovery_seconds": 100})
        values = self.ns["materialized_resource_values"](
            {"migrationVersion": self.ns["RESOURCE_STATE_MIGRATION_VERSION"], "version": 1,
             "normalKey": 0, "epicKey": 0, "dungeonKey": 0, "energy": 10, "energyUpdatedAt": 1000}, 1250)
        self.assertEqual((values["energy"], values["nextEnergyRecoveryAt"]), (12, 1250 - 50 + 100))

    # --- caching / failures ------------------------------------------------------------
    def test_values_are_cached_briefly_then_refreshed(self):
        self.publish("hero_upgrade", {f"hero_upgrade.{self.rank}.1": 11})
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 1), 11)
        self.table.put_item(Item={"pk": "system#table#hero_upgrade", "sk": "CURRENT", "version": 4,
                                  "values": {f"hero_upgrade.{self.rank}.1": 22}})
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 1), 11)  # still cached
        self.ns["TABLE_CACHE"]["expiresAt"] = time.time() - 1
        self.assertEqual(self.ns["hero_upgrade_gold_cost"](self.hero, 1), 22)

    def test_bootstrap_exposes_effective_values_to_the_client(self):
        self.publish("hero_upgrade", {f"hero_upgrade.{self.rank}.1": 123})
        status, boot = self.request("/bootstrap", "balance-guest")
        self.assertEqual(status, 200, boot)
        balance = boot["economySnapshot"]["balance"]
        entry = next(item for item in balance["heroUpgradeGold"] if item["rank"] == self.rank)
        self.assertEqual(entry["costs"][0], 123)
        self.assertIn("boxUpgradeGold", balance)
        self.assertTrue(balance["settings"])

    def test_read_failure_with_no_cache_blocks_charges_instead_of_guessing(self):
        from botocore.exceptions import ClientError

        class Broken:
            def get_item(self, **_):
                raise ClientError({"Error": {"Code": "InternalServerError"}}, "GetItem")

        self.ns["TABLE_CACHE"]["value"] = None
        self.ns["TABLE"] = Broken()
        with self.assertRaises(self.ns["CommandError"]) as raised:
            self.ns["hero_upgrade_gold_cost"](self.hero, 1)
        self.assertEqual(raised.exception.args[0], "BALANCE_UNAVAILABLE")
        self.assertIsNone(self.ns["public_balance"]())


if __name__ == "__main__":
    unittest.main()
