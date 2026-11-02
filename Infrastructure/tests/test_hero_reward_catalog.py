"""Validate the real exported targets and their deploy projections."""
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("hero_catalog", ROOT / "Infrastructure/scripts/sync_hero_reward_catalog.py")
catalog = importlib.util.module_from_spec(spec)
spec.loader.exec_module(catalog)


class HeroRewardCatalogTests(unittest.TestCase):
    def setUp(self):
        self.content = json.loads(catalog.CONTENT.read_text())
        self.game, self.admin = catalog.GAME.read_text(), catalog.ADMIN.read_text()

    def test_exported_targets_cover_all_heroes_and_deploy_projections_are_current(self):
        rewards = [r for r in self.content["rewardItems"] if r["itemType"] == "HeroExp"]
        self.assertEqual(len(rewards), 8)
        self.assertEqual({r["heroId"] for r in rewards}, {h["heroId"] for h in self.content["heroes"]})
        self.assertEqual(catalog.projections(self.content, self.game, self.admin), [self.game, self.admin])

    def test_declared_target_is_used_instead_of_guessing_from_item_name(self):
        reward = next(r for r in self.content["rewardItems"] if r["itemId"] == "hero_hook_exp")
        reward["itemId"] = "event_fragment_without_hero_name"
        game, admin = catalog.projections(self.content, self.game, self.admin)
        self.assertIn('"event_fragment_without_hero_name":["HeroExp","hero_hook"]', game)
        self.assertIn('"event_fragment_without_hero_name": ("HeroExp", "hero_hook")', admin)
        self.assertNotIn('"hero_hook_exp"', game)

    def test_unknown_target_and_duplicate_id_are_rejected(self):
        reward = next(r for r in self.content["rewardItems"] if r["itemId"] == "hero_hook_exp")
        reward["heroId"] = "missing"
        with self.assertRaises(ValueError):
            catalog.projections(self.content, self.game, self.admin)
        reward["heroId"] = "hero_hook"
        self.content["rewardItems"].append(dict(reward))
        with self.assertRaises(ValueError):
            catalog.projections(self.content, self.game, self.admin)
