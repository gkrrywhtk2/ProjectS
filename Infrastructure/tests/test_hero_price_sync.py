"""Exercise the saved asset -> content export -> server catalog path offline."""
import ast
import json
from pathlib import Path
import re
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts"))
import sync_hero_prices as sync


class HeroPriceSyncTests(unittest.TestCase):
    def setUp(self):
        self.prices = sync.read_prices(sync.ASSETS)
        self.content = sync.EXPORT.read_text()
        self.template = sync.GAME.read_text()

    def test_checked_in_outputs_are_current(self):
        self.assertEqual(sync.project(self.prices, self.content, self.template), (self.content, self.template))

    def test_price_change_updates_only_prices_and_versions(self):
        hero = next(hero for hero, price in self.prices.items() if price > 0)
        self.prices[hero] += 1
        updated, template = sync.project(self.prices, self.content, self.template)
        old, new = json.loads(self.content), json.loads(updated)
        catalog = ast.literal_eval(re.search(r"^          HERO_CATALOG = (\{.*?^          \})$", template, re.M | re.S)[1])
        self.assertEqual(catalog[hero]["purchaseGemPrice"], self.prices[hero])
        for key in ("heroContentVersion", "contentVersion"):
            self.assertNotEqual(old[key], new[key])
            self.assertIn(new[key], template)
        self.assertIn(old["heroContentVersion"], template)
        next(h for h in old["heroes"] if h["heroId"] == hero)["purchaseGemPrice"] += 1
        old.update({key: new[key] for key in ("contentVersion", "heroContentVersion")})
        self.assertEqual(old, new)
        self.assertEqual(sync.project(self.prices, updated, template), (updated, template))

    def test_missing_or_invalid_price_cannot_replace_the_catalog(self):
        hero = next(hero for hero, price in self.prices.items() if price > 0)
        for bad in (0, -1, 2**31, True):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                sync.project({**self.prices, hero: bad}, self.content, self.template)
        del self.prices[hero]
        with self.assertRaises(ValueError):
            sync.project(self.prices, self.content, self.template)

    def test_saved_price_change_is_detected_then_generated(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            export, template = root / "content.json", root / "game.yml"
            assets = root / "SO"
            shutil.copytree(sync.ASSETS, assets)
            asset = next(p for p in assets.rglob("*.asset")
                         if re.search(r"^  price: [1-9]\d*$", p.read_text(), re.M))
            asset.write_text(re.sub(r"^  price: (\d+)$", lambda m: f"  price: {int(m[1]) + 1}",
                                    asset.read_text(), flags=re.M))
            prices = sync.read_prices(assets)
            self.assertNotEqual(prices, self.prices)
            export.write_text(self.content)
            template.write_text(self.template)
            with patch.multiple(sync, ROOT=root, ASSETS=assets, EXPORT=export, GAME=template):
                with patch.object(sys, "argv", ["sync", "--check"]), self.assertRaisesRegex(SystemExit, "Stale hero prices"):
                    sync.main()
                self.assertEqual(export.read_text(), self.content)
                self.assertEqual(template.read_text(), self.template)
                with patch.object(sys, "argv", ["sync"]):
                    sync.main()
                self.assertEqual((export.read_text(), template.read_text()),
                                 sync.project(prices, self.content, self.template))
                with patch.object(sys, "argv", ["sync", "--check"]):
                    sync.main()
