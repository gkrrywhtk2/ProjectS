"""Inline game routing contract; domain integration is in boss-season-domain/tests."""
import ast
import pathlib
import sys
from types import SimpleNamespace
import unittest
from unittest.mock import Mock, patch

ROOT = pathlib.Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "admin-api/src"))
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
from boss_ranking import _score_key as admin_score_key
from project_s_boss.domain import score_key

TEMPLATE = ROOT / "cloudformation/project-s-dev-guest-crud.yml"


def inline_source():
    source = TEMPLATE.read_text()
    marker = "      Code:\n        ZipFile: |\n"
    start = source.index(marker) + len(marker)
    end = source.index("\n  GuestCrudFunctionLogGroup:", start)
    return "\n".join(line[10:] if line.startswith("          ") else line for line in source[start:end].splitlines())


class BossGameRoutingTests(unittest.TestCase):
    def test_rank_and_score_handlers_use_shared_domain(self):
        tree = ast.parse(inline_source())
        names = {"boss_ranking", "submit_boss_score"}
        nodes = [node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name in names]
        game = Mock()
        game.ranking.return_value = {"seasonId": "season-02"}
        game.submit.return_value = {"bestScore": 99}
        namespace = {"boss_game": lambda: game}
        exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), namespace)
        self.assertEqual(namespace["boss_ranking"]("player"), {"seasonId": "season-02"})
        payload = {"seasonId": "season-02", "runId": "run", "score": 99}
        namespace["submit_boss_score"]("player", {"profile": {}}, payload)
        game.submit.assert_called_once_with("player", {"profile": {}}, payload)
        with_record = {**payload, "recordLoadout": {
            "schemaVersion": 1, "heroId": "hero_shuri", "heroLevel": 7,
            "skills": [{"skillId": 0, "level": 0}]}}
        namespace["submit_boss_score"]("player", {"profile": {}}, with_record)
        game.submit.assert_called_with("player", {"profile": {}}, with_record)

    def test_game_and_admin_sort_keys_match_for_every_season(self):
        for season in ("season-01", "season-02", "season-100"):
            self.assertEqual(score_key(season, "player", 1727), admin_score_key(season, "player", 1727))

    def test_http_adapter_supplies_the_existing_hero_and_integer_skill_catalogues(self):
        tree = ast.parse(inline_source())
        nodes = [node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name == "boss_game"]
        namespace = {
            "boto3": Mock(), "os": SimpleNamespace(environ={"BOSS_SEASON_TABLE_NAME": "seasons"}),
            "TABLE": object(), "DYNAMODB": object(), "EXPECTED_CLIENT_ENVIRONMENT": "dev",
            "HERO_CATALOG": {"hero_future": {"rank": "Normal"}}, "SKILL_CATALOG": {"43": [1, True]},
        }
        exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), namespace)
        seasons = SimpleNamespace(players=object(), table=object(), db=object())
        with patch("project_s_boss.seasons.Seasons", return_value=seasons):
            game = namespace["boss_game"]()
        record = {"schemaVersion": 1, "heroId": "hero_future", "heroLevel": 1,
                  "skills": [{"skillId": 43, "level": 0}]}
        self.assertEqual(game.record_loadout(record), record)

    def test_new_routes_and_deployment_dependencies_exist(self):
        text = TEMPLATE.read_text()
        for name in ("BossSeasonGetMethod", "BossRunsPostMethod"):
            self.assertIn("  " + name + ":", text)
            self.assertIn("      - " + name, text)
        self.assertIn('resource == "/boss-season" and method == "GET"', text)
        self.assertIn('boss_game().start(player_id, payload, client_metadata["build"])', text)
        self.assertNotIn('BOSS_SEASON_ID =', text)

    def test_season_domain_errors_are_serialized(self):
        self.assertIn("except (CommandError, BossError) as error:", inline_source())


if __name__ == "__main__":
    unittest.main()
