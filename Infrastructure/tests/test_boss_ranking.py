"""Inline game routing contract; domain integration is in boss-season-domain/tests."""
import ast
import pathlib
import sys
import unittest
from unittest.mock import Mock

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

    def test_game_and_admin_sort_keys_match_for_every_season(self):
        for season in ("season-01", "season-02", "season-100"):
            self.assertEqual(score_key(season, "player", 1727), admin_score_key(season, "player", 1727))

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
