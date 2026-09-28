#!/usr/bin/env python3

import ast
import pathlib
import unittest


ROOT = pathlib.Path(__file__).resolve().parents[2]
GAME_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"


def inline_lambda_source():
    template = GAME_TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = template.index(marker) + len(marker)
    end = template.index("\n  GuestCrudFunctionLogGroup:", start)
    lines = template[start:end].splitlines()
    return "\n".join(line[10:] if line.startswith("          ") else line for line in lines) + "\n"


def repair_function():
    tree = ast.parse(inline_lambda_source())
    node = next(
        candidate
        for candidate in tree.body
        if isinstance(candidate, ast.FunctionDef)
        and candidate.name == "ensure_server_aggregates"
    )
    namespace = {}
    exec(compile(ast.Module(body=[node], type_ignores=[]), str(GAME_TEMPLATE), "exec"), namespace)
    return namespace["ensure_server_aggregates"]


class FakeTable:
    def __init__(self, rows):
        self.rows = dict(rows)
        self.puts = []

    @staticmethod
    def tuple_key(key):
        return key["pk"], key["sk"]

    def get_item(self, Key, **_kwargs):
        item = self.rows.get(self.tuple_key(Key))
        return {"Item": item} if item is not None else {}

    def put_item(self, Item, **_kwargs):
        key = self.tuple_key(Item)
        if key in self.rows:
            raise AssertionError("repair attempted to overwrite an existing aggregate")
        self.rows[key] = dict(Item)
        self.puts.append(key)


class ServerAggregateRepairTests(unittest.TestCase):
    def setUp(self):
        self.repair = repair_function()
        self.repair_globals = self.repair.__globals__
        self.repair_globals.update({
            "SERVER_ONLY_STORAGE_MODE": "SERVER_ONLY_V1",
            "assert_new_player_baseline_contract": lambda: None,
            "time": type("Clock", (), {"time": staticmethod(lambda: 123)})(),
            "ClientError": type("ClientError", (Exception,), {}),
            "CommandError": RuntimeError,
        })

    @staticmethod
    def candidates(player_id, now):
        return [
            {"pk": f"player#{player_id}", "sk": name, "version": 1, "createdAt": now}
            for name in (
                "wallet", "resource-state", "hero-state", "skill-state",
                "stage-state", "box-state", "rune-state",
            )
        ]

    def test_repairs_every_missing_server_only_aggregate_without_overwrite(self):
        player_id = "player-one"
        existing_wallet = {
            "pk": f"player#{player_id}", "sk": "wallet", "version": 9, "gold": 777,
        }
        table = FakeTable({(existing_wallet["pk"], existing_wallet["sk"]): existing_wallet})
        calls = []
        self.repair_globals.update({
            "TABLE": table,
            "default_server_aggregate_items": self.candidates,
            "ensure_resource_state": lambda value: calls.append(("resource", value)),
            "ensure_box_state": lambda value: calls.append(("box", value)),
        })

        self.repair(player_id, {"storageMode": "SERVER_ONLY_V1"})

        self.assertEqual(table.rows[(existing_wallet["pk"], "wallet")]["gold"], 777)
        self.assertEqual(
            {key[1] for key in table.puts},
            {"hero-state", "skill-state", "stage-state", "rune-state"},
        )
        self.assertEqual(calls, [("resource", player_id), ("box", player_id)])

    def test_legacy_account_is_not_repaired(self):
        table = FakeTable({})
        self.repair_globals.update({
            "TABLE": table,
            "default_server_aggregate_items": self.candidates,
            "ensure_resource_state": lambda _value: self.fail("legacy resource repair"),
            "ensure_box_state": lambda _value: self.fail("legacy box repair"),
        })

        self.repair("legacy-player", {"storageMode": None})

        self.assertEqual(table.puts, [])


if __name__ == "__main__":
    unittest.main()
