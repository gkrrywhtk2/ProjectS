#!/usr/bin/env python3

import ast
import pathlib
import time
import unittest
from decimal import Decimal


ROOT = pathlib.Path(__file__).resolve().parents[2]
GAME_TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"


def inline_lambda_source():
    template = GAME_TEMPLATE.read_text(encoding="utf-8")
    marker = "      Code:\n        ZipFile: |\n"
    start = template.index(marker) + len(marker)
    end = template.index("\n  GuestCrudFunctionLogGroup:", start)
    lines = template[start:end].splitlines()
    return "\n".join(line[10:] if line.startswith("          ") else line for line in lines) + "\n"


def policy_namespace():
    source = inline_lambda_source()
    tree = ast.parse(source)
    selected_names = {
        "CommandError",
        "parse_semantic_version",
        "header_from_event",
        "client_metadata_from_event",
        "minimum_policy_is_active",
        "client_is_below_minimum",
        "service_access",
        "public_service_control",
        "enforce_service_access",
        "read_service_control",
        "user_directory_item",
    }
    selected_constants = {
        "SERVICE_CONTROL_MODES",
        "SOFT_MAINTENANCE_SETTLEMENT_COMMANDS",
        "SERVICE_CONTROL_CACHE_SECONDS",
        "SERVICE_CONTROL_CACHE",
        "CLIENT_PLATFORM_HEADER_NAME",
        "CLIENT_VERSION_HEADER_NAME",
        "CLIENT_BUILD_HEADER_NAME",
        "CLIENT_ENVIRONMENT_HEADER_NAME",
        "CLIENT_DEVICE_MODEL_HEADER_NAME",
        "CLIENT_REGION_HEADER_NAME",
        "CLIENT_TEXT_PROTOCOL_HEADER_NAME",
    }
    nodes = []
    for node in tree.body:
        if isinstance(node, (ast.FunctionDef, ast.ClassDef)) and node.name in selected_names:
            nodes.append(node)
        elif isinstance(node, ast.Assign):
            targets = {target.id for target in node.targets if isinstance(target, ast.Name)}
            if targets & selected_constants:
                nodes.append(node)
    namespace = {
        "ClientError": Exception,
        "Decimal": Decimal,
        "re": __import__("re"),
        "json": __import__("json"),
        "time": time,
        "EXPECTED_CLIENT_ENVIRONMENT": "dev",
        "NEW_PLAYER_DEFAULT_DISPLAY_NAME": "Player",
        "DEFAULT_PROFILE": {"displayName": "Player"},
    }
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(GAME_TEMPLATE), "exec"), namespace)
    return namespace


class ServiceControlPolicyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = inline_lambda_source()
        cls.policy = policy_namespace()

    def control(self, mode="OPEN", grace=None):
        return {
            "mode": mode,
            "message": {"ko": "점검 안내", "en": "Maintenance"},
            "retryAfterSeconds": 300,
            "minimumClientBuilds": {
                "iOS": {
                    "minimumVersion": "1.2.0",
                    "minimumBuild": 100,
                    "storeUrl": "https://example.invalid/ios",
                }
            },
            "settlementGraceEndsAt": grace,
            "updatedBy": "must-not-leak",
            "reason": "must-not-leak",
        }

    @staticmethod
    def client(version="1.2.0", build=100, platform="iOS", complete=True):
        return {
            "platform": platform,
            "version": version,
            "build": build,
            "environment": "dev",
            "environmentMatches": True,
            "isComplete": complete,
        }

    def test_inline_lambda_is_valid_python(self):
        compile(self.source, str(GAME_TEMPLATE), "exec")

    def test_service_control_read_is_cached_for_five_seconds(self):
        class FakeTable:
            def __init__(self, item):
                self.item = item
                self.calls = 0

            def get_item(self, **_kwargs):
                self.calls += 1
                return {"Item": self.item}

        table = FakeTable(self.control())
        self.policy["SERVICE_CONTROL_TABLE"] = table
        self.policy["SERVICE_CONTROL_CACHE"] = {"value": None, "expiresAt": 0.0}
        read = self.policy["read_service_control"]

        self.assertIs(read(), read())
        self.assertEqual(table.calls, 1)
        self.assertEqual(self.policy["SERVICE_CONTROL_CACHE_SECONDS"], 5)

    def test_version_then_build_comparison(self):
        below = self.policy["client_is_below_minimum"]
        policies = self.control()["minimumClientBuilds"]
        self.assertTrue(below(self.client(version="1.1.9", build=999), policies))
        self.assertTrue(below(self.client(version="1.2.0", build=99), policies))
        self.assertFalse(below(self.client(version="1.2.0", build=100), policies))
        self.assertFalse(below(self.client(version="1.3.0", build=1), policies))

    def test_missing_or_unknown_metadata_fails_closed_when_policy_is_active(self):
        below = self.policy["client_is_below_minimum"]
        self.assertTrue(
            below(
                self.client(version="Unknown", build=0, platform="Unknown", complete=False),
                self.control()["minimumClientBuilds"],
            )
        )

    def test_future_platform_is_not_rejected_by_an_unrelated_platform_policy(self):
        metadata = self.policy["client_metadata_from_event"]({"headers": {
            "X-ProjectS-Client-Platform": "Windows",
            "X-ProjectS-Client-Version": "1.0.0",
            "X-ProjectS-Client-Build": "1",
            "X-ProjectS-Environment": "dev",
        }})
        self.assertEqual(metadata["platform"], "Windows")
        self.assertTrue(metadata["isComplete"])
        below = self.policy["client_is_below_minimum"]
        self.assertFalse(below(metadata, self.control()["minimumClientBuilds"]))
        self.assertFalse(below(metadata, {}))
        policies = {**self.control()["minimumClientBuilds"], "Windows": {
            "minimumVersion": "2.0.0", "minimumBuild": 1, "storeUrl": ""}}
        self.assertTrue(below(metadata, policies))
        self.assertEqual(self.policy["client_metadata_from_event"]({"headers": {
            "X-ProjectS-Client-Platform": "../invalid"}})["platform"], "Unknown")

    def test_android_and_ios_case_variants_share_minimum_policy(self):
        policies = {"Android": {"minimumVersion": "1.0.0", "minimumBuild": 1},
                    "iOS": {"minimumVersion": "2.0.0", "minimumBuild": 1}}
        for raw, expected in (("Android", "Android"), ("ANDROID", "Android"), ("android", "Android"),
                              ("iOS", "iOS"), ("IOS", "iOS"), ("ios", "iOS")):
            with self.subTest(platform=raw):
                metadata = self.policy["client_metadata_from_event"]({"headers": {
                    "X-ProjectS-Client-Platform": raw, "X-ProjectS-Client-Version": "0.1.0",
                    "X-ProjectS-Client-Build": "1", "X-ProjectS-Environment": "dev"}})
                self.assertEqual(metadata["platform"], expected)
                self.assertTrue(self.policy["client_is_below_minimum"](metadata, policies))

    def test_mode_priority_precedes_minimum_build(self):
        access = self.policy["service_access"]
        old_client = self.client(version="1.0.0", build=1)
        self.assertEqual(access(self.control("HARD_MAINTENANCE"), old_client), "MAINTENANCE")
        self.assertEqual(access(self.control("READ_ONLY"), old_client), "READ_ONLY")
        self.assertEqual(access(self.control("SOFT_MAINTENANCE"), old_client), "MAINTENANCE")
        self.assertEqual(access(self.control("OPEN"), old_client), "UPDATE_REQUIRED")

    def test_soft_maintenance_allows_only_settlement_during_grace(self):
        enforce = self.policy["enforce_service_access"]
        control = self.control("SOFT_MAINTENANCE", int(time.time()) + 60)
        enforce(control, self.client(), "/commands", "POST", "CompleteStage")
        with self.assertRaises(self.policy["CommandError"]) as raised:
            enforce(control, self.client(), "/commands", "POST", "StartStageRun")
        self.assertEqual(raised.exception.code, "SERVICE_MAINTENANCE")

        control["settlementGraceEndsAt"] = int(time.time()) - 1
        with self.assertRaises(self.policy["CommandError"]):
            enforce(control, self.client(), "/commands", "POST", "CompleteStage")

    def test_read_only_allows_display_read_and_rejects_mutation(self):
        enforce = self.policy["enforce_service_access"]
        control = self.control("READ_ONLY")
        enforce(control, self.client(), "/economy", "GET")
        enforce(control, self.client(), "/boss-ranking", "GET")
        with self.assertRaises(self.policy["CommandError"]) as ranking_write:
            enforce(control, self.client(), "/boss-ranking", "POST")
        self.assertEqual(ranking_write.exception.code, "SERVICE_READ_ONLY")
        with self.assertRaises(self.policy["CommandError"]) as raised:
            enforce(control, self.client(), "/commands", "POST", "RenameProfile")
        self.assertEqual(raised.exception.code, "SERVICE_READ_ONLY")

    def test_public_projection_excludes_operator_metadata(self):
        projection = self.policy["public_service_control"](self.control(), self.client())
        self.assertNotIn("updatedBy", projection)
        self.assertNotIn("reason", projection)
        self.assertEqual(projection["storeUrl"], "https://example.invalid/ios")

    def test_new_protocol_uses_local_service_codes_and_keeps_custom_legacy_content(self):
        client = {**self.client(), "textProtocol": "keys-v1"}
        control = self.control("HARD_MAINTENANCE")
        control["message"] = {"ko": "", "en": ""}
        projection = self.policy["public_service_control"](control, client)
        self.assertEqual(projection["message"], {"code": "SERVICE_MAINTENANCE"})
        control["message"] = {"ko": "기존 공지", "fr": "Ancienne annonce"}
        legacy = self.policy["public_service_control"](control, client)["message"]
        self.assertEqual(legacy["ko"], "기존 공지")
        self.assertEqual(next(entry["text"] for entry in legacy["entries"] if entry["locale"] == "fr"), "Ancienne annonce")

    def test_only_explicitly_capable_client_gets_code_protocol(self):
        metadata = self.policy["client_metadata_from_event"]({"headers": {"X-ProjectS-Text-Protocol": "keys-v1"}})
        self.assertEqual(metadata["textProtocol"], "keys-v1")
        self.assertEqual(self.policy["client_metadata_from_event"]({"headers": {}})["textProtocol"], "legacy")
        self.assertEqual(self.policy["client_metadata_from_event"]({"headers": {"X-ProjectS-Text-Protocol": "unexpected"}})["textProtocol"], "legacy")

    def test_client_metadata_accepts_device_model_and_region(self):
        metadata = self.policy["client_metadata_from_event"]({"headers": {
            "X-ProjectS-Client-Platform": "iOS",
            "X-ProjectS-Client-Version": "1.2.3",
            "X-ProjectS-Client-Build": "45",
            "X-ProjectS-Environment": "dev",
            "X-ProjectS-Device-Model": "iPhone17,1",
            "X-ProjectS-Region": "kr",
        }})

        self.assertEqual(metadata["deviceModel"], "iPhone17,1")
        self.assertEqual(metadata["region"], "KR")
        self.assertEqual(metadata["environment"], "dev")
        self.assertTrue(metadata["environmentMatches"])
        self.assertTrue(metadata["isComplete"])

    def test_client_metadata_sanitizes_untrusted_diagnostic_headers(self):
        metadata = self.policy["client_metadata_from_event"]({"headers": {
            "X-ProjectS-Device-Model": "\r\n" + ("x" * 200),
            "X-ProjectS-Region": "KOREA",
        }})

        self.assertEqual(metadata["deviceModel"], "x" * 128)
        self.assertEqual(metadata["region"], "Unknown")

    def test_wrong_environment_fails_closed(self):
        metadata = self.policy["client_metadata_from_event"]({"headers": {
            "X-ProjectS-Client-Platform": "iOS",
            "X-ProjectS-Client-Version": "1.2.3",
            "X-ProjectS-Client-Build": "45",
            "X-ProjectS-Environment": "production",
        }})

        self.assertFalse(metadata["environmentMatches"])
        self.assertEqual(
            self.policy["service_access"](self.control(), metadata),
            "UPDATE_REQUIRED",
        )

    def test_user_directory_projection_has_stable_recent_index_and_no_raw_keys(self):
        item = self.policy["user_directory_item"]({
            "pk": "player#player-one",
            "sk": "state",
            "playerId": "player-one",
            "profile": {"displayName": "TeSt User"},
            "storageMode": "SERVER_ONLY_V1",
            "createdAt": 10,
            "firstLoginAt": 11,
            "firstLoginPlatform": "iOS",
            "lastLoginAt": 123,
            "lastLoginPlatform": "Android",
            "lastClientVersion": "1.2.3",
            "lastClientBuild": 45,
            "lastClientEnvironment": "dev",
            "lastDeviceModel": "Pixel 10 Pro",
            "lastRegion": "KR",
        })

        self.assertEqual(item["recentSort"], "00000000000000000123#player-one")
        self.assertEqual(item["displayNameNormalized"], "test user")
        self.assertEqual(item["lastDeviceModel"], "Pixel 10 Pro")
        self.assertEqual(item["lastRegion"], "KR")
        self.assertNotIn("pk", item)
        self.assertNotIn("sk", item)


if __name__ == "__main__":
    unittest.main()
