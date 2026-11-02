import copy
import importlib.util
import json
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("mail_sync", ROOT / "Infrastructure/scripts/sync_mail_reward_catalog.py")
sync = importlib.util.module_from_spec(spec); spec.loader.exec_module(sync)


class FullMailCatalogTests(unittest.TestCase):
    def setUp(self):
        self.document = json.loads(sync.SOURCE.read_text())
        self.content = json.loads(sync.CONTENT.read_text())

    def test_all_rewards_and_all_rune_grades_have_explicit_targets_and_names(self):
        items, names = sync.build_catalog(self.document, self.content)
        self.assertEqual(len(items), 49)
        self.assertEqual({identity for identity in items}, {r["itemId"] for r in self.content["rewardItems"]})
        self.assertEqual(len([v for v in items.values() if v[0] == "Rune"]), 24)
        self.assertEqual(names["hero_enerzen_exp"]["ko"], "펑키 조각")
        self.assertEqual(names["epic_key"]["ko"], "고급 상자 열쇠")
        self.assertEqual(names["player_exp"]["ko"], "플레이어 경험치")
        self.assertEqual(sync.projections(self.document, self.content, sync.GAME.read_text(), sync.ADMIN.read_text()),
                         (sync.GAME.read_text(), sync.ADMIN.read_text()))

    def test_missing_reward_target_translation_or_handler_cannot_silently_disappear(self):
        mutations = [lambda doc: doc["items"].pop(),
                     lambda doc: doc["items"][0]["names"].pop("ja"),
                     lambda doc: doc["items"][0].update(itemType="Unsupported"),
                     lambda doc: doc["items"].append(copy.deepcopy(doc["items"][0]))]
        for mutate in mutations:
            document = copy.deepcopy(self.document); mutate(document)
            with self.assertRaises(ValueError): sync.build_catalog(document, self.content)

    def test_admin_response_uses_every_actual_game_name_and_quantity_limit(self):
        spec = importlib.util.spec_from_file_location("generated_admin_mail_catalog", sync.ADMIN)
        module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
        response = {item["itemId"]: item for item in module.public_catalog()}
        self.assertEqual(len(response), len(self.document["items"]))
        for expected in self.document["items"]:
            actual = response[expected["itemId"]]
            self.assertEqual(actual["names"], expected["names"])
            self.assertEqual(actual["displayName"], expected["names"]["ko"])
            self.assertEqual(actual["maxQuantity"], expected["maxQuantity"])
