#!/usr/bin/env python3

import ast
import pathlib
import unittest


TEMPLATE = pathlib.Path(__file__).resolve().parents[1] / "cloudformation/project-s-dev-guest-crud.yml"


def snapshot_save_function():
    template = TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = template.index(marker) + len(marker)
    end = template.index("\n  GuestCrudFunctionLogGroup:", start)
    source = "\n".join(
        line[10:] if line.startswith("          ") else line
        for line in template[start:end].splitlines()
    )
    node = next(
        item for item in ast.parse(source).body
        if isinstance(item, ast.FunctionDef) and item.name == "save_all_snapshot"
    )
    namespace = {}
    exec(compile(ast.Module(body=[node], type_ignores=[]), str(TEMPLATE), "exec"), namespace)
    return namespace["save_all_snapshot"]


class SnapshotWriteError(Exception):
    def __init__(self, code, status):
        self.code = code
        self.status = status


class SnapshotWritePolicyTests(unittest.TestCase):
    def setUp(self):
        self.save = snapshot_save_function()
        self.globals = self.save.__globals__
        self.globals["CommandError"] = SnapshotWriteError
        self.globals["AUTHORITATIVE_PREVIEW_STORAGE_MODE"] = "SERVER_AUTHORITATIVE_PREVIEW_V1"
        self.globals["google_play_test_server_owned_gem"] = lambda _player: False
        self.globals["dev_google_parity_marker"] = lambda _player: None
        self.globals["get_state"] = lambda _player: {"storageMode": "SERVER_ONLY_V1"}

    def test_live_rejects_client_snapshot_before_any_read_or_write(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.globals["request_id_from"] = lambda _payload: self.fail("request parsed")

        with self.assertRaises(SnapshotWriteError) as caught:
            self.save("player-a", {}, {"snapshot": {"wallet": {"gold": 999999}}})

        self.assertEqual(caught.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.assertEqual(caught.exception.status, 403)

    def test_unknown_environment_also_fails_closed(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "staging"
        self.globals["request_id_from"] = lambda _payload: self.fail("request parsed")

        with self.assertRaises(SnapshotWriteError):
            self.save("player-a", {}, {})

    def test_dev_parity_marker_requires_the_ledger_save_contract(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        self.globals["dev_google_parity_marker"] = lambda _player: {"mode": "PURCHASE_LEDGER_V1"}
        with self.assertRaises(SnapshotWriteError) as caught:
            self.save("player-a", {}, {}, _live_gem_mode=False)
        self.assertEqual(caught.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.globals["dev_google_parity_marker"] = lambda _player: None
        with self.assertRaises(SnapshotWriteError) as caught:
            self.save("player-a", {}, {}, _live_gem_mode=True)
        self.assertEqual(caught.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")

    def test_dev_reaches_existing_snapshot_contract(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        self.globals["request_id_from"] = lambda _payload: "parsed-request"
        def stop_after_request_lookup(player_id, request_id):
            self.assertEqual((player_id, request_id), ("player-a", "parsed-request"))
            raise StopHere()
        self.globals["get_operation"] = stop_after_request_lookup

        with self.assertRaises(StopHere):
            self.save("player-a", {}, {})

    def test_preview_mode_rejects_snapshot_before_existing_dev_path(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        self.globals["google_play_test_server_owned_gem"] = lambda _player: self.fail("wallet read")
        with self.assertRaises(SnapshotWriteError) as caught:
            self.save("player-a", {"storageMode": "SERVER_AUTHORITATIVE_PREVIEW_V1"}, {})
        self.assertEqual((caught.exception.code, caught.exception.status),
                         ("AUTHORITATIVE_SNAPSHOT_WRITE_DISABLED", 403))

    def test_dev_uses_current_mode_to_reject_stale_caller_state(self):
        self.globals["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        self.globals["get_state"] = lambda _player: {"storageMode": "SERVER_AUTHORITATIVE_PREVIEW_V1"}
        self.globals["google_play_test_server_owned_gem"] = lambda _player: self.fail("wallet read")
        with self.assertRaises(SnapshotWriteError) as caught:
            self.save("player-a", {"storageMode": "SERVER_ONLY_V1"}, {})
        self.assertEqual((caught.exception.code, caught.exception.status),
                         ("AUTHORITATIVE_SNAPSHOT_WRITE_DISABLED", 403))


class StopHere(Exception):
    pass


if __name__ == "__main__":
    unittest.main()
