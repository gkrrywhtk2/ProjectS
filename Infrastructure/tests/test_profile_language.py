#!/usr/bin/env python3

import ast
import pathlib
import time
import unittest
import sys
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "boss-season-domain/python"))


TEMPLATE = pathlib.Path(__file__).resolve().parents[1] / "cloudformation/project-s-dev-guest-crud.yml"


class CommandError(Exception):
    pass


def profile_namespace():
    source = TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = source.index(marker) + len(marker)
    end = source.index("\n  GuestCrudFunctionLogGroup:", start)
    code = "\n".join(
        line[10:] if line.startswith("          ") else line
        for line in source[start:end].splitlines()
    )
    names = {
        "sanitized_profile_projection", "profile_with_projection",
        "public_state", "user_directory_item",
    }
    nodes = [
        node for node in ast.parse(code).body
        if isinstance(node, ast.FunctionDef) and node.name in names
    ]
    namespace = {
        "CommandError": CommandError,
        "DEFAULT_PROFILE": {"displayName": "Player", "equippedProfileIconId": ""},
        "NEW_PLAYER_DEFAULT_DISPLAY_NAME": "Player",
        "time": time,
    }
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), "exec"), namespace)
    return namespace


class ProfileLanguageTests(unittest.TestCase):
    def setUp(self):
        self.ns = profile_namespace()
        self.state = {"playerId": "player-1", "profile": {
            "displayName": "Player", "equippedProfileIconId": "",
        }}

    def test_selected_language_reaches_state_bootstrap_and_directory(self):
        projection = self.ns["sanitized_profile_projection"]({"profile": {
            "displayName": "Player", "equippedProfileIconId": "", "languageCode": "ja",
        }})
        self.state["profile"] = self.ns["profile_with_projection"](self.state, projection)

        self.assertEqual(self.state["profile"]["languageCode"], "ja")
        self.assertEqual(self.ns["public_state"](self.state)["profile"]["languageCode"], "ja")
        self.assertEqual(self.ns["user_directory_item"](self.state)["languageCode"], "ja")

    def test_portuguese_region_preferences_survive_storage_and_older_client_updates(self):
        for code in ("pt-PT", "pt-BR"):
            with self.subTest(code=code):
                projection = self.ns["sanitized_profile_projection"]({"profile": {
                    "displayName": "Player", "equippedProfileIconId": "", "languageCode": code,
                }})
                self.state["profile"] = self.ns["profile_with_projection"](self.state, projection)
                self.assertEqual(self.ns["public_state"](self.state)["profile"]["languageCode"], code)
                self.assertEqual(self.ns["user_directory_item"](self.state)["languageCode"], code)
                old = self.ns["sanitized_profile_projection"]({"profile": {"displayName": "Old client"}})
                self.state["profile"] = self.ns["profile_with_projection"](self.state, old)
                self.assertEqual(self.state["profile"]["languageCode"], code)

    def test_older_profile_update_preserves_saved_language(self):
        self.state["profile"]["languageCode"] = "ko"
        projection = self.ns["sanitized_profile_projection"]({"profile": {
            "displayName": "Player", "equippedProfileIconId": "", "languageCode": None,
        }})
        self.state["profile"] = self.ns["profile_with_projection"](self.state, projection)
        self.assertEqual(self.state["profile"]["languageCode"], "ko")

    def test_unsupported_language_is_rejected(self):
        for code in ("fr", "EN", 1):
            with self.subTest(code=code), self.assertRaises(CommandError):
                self.ns["sanitized_profile_projection"]({"profile": {
                    "displayName": "Player", "equippedProfileIconId": "",
                    "languageCode": code,
                }})


if __name__ == "__main__":
    unittest.main()
