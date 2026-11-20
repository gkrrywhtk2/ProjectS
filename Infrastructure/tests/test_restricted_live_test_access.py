"""Mock API checks for a single-identity internal live test; no AWS deployment."""
import json
import os
import unittest
from unittest.mock import patch

from moto import mock_aws

import test_account_reset_api as fixture


@mock_aws
class RestrictedLiveTestAccessTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.control = {"mode": "HARD_MAINTENANCE", "minimumClientBuilds": {}}
        self.ns["read_service_control"] = lambda: self.control
        self.ns["public_service_control"] = lambda control, metadata: {
            "mode": control["mode"], "access": "ALLOWED" if control["mode"] == "OPEN" else "MAINTENANCE"}
        self.ns["client_metadata_from_event"] = lambda _: {
            "platform": "ANDROID", "version": "1.0.0", "build": 1,
            "environment": "live", "environmentMatches": True, "isComplete": True, "region": "KR",
            "deviceModel": "test"}
        self.flags = patch.dict(os.environ, RESTRICTED_LIVE_TEST_ENABLED="true",
                                RESTRICTED_LIVE_TEST_IDENTITY_ID="approved-guest")
        self.flags.start()
        self.addCleanup(self.flags.stop)

    def test_unknown_identity_cannot_create_or_read_a_live_player(self):
        status, body = self.request("/bootstrap", "other-guest")
        self.assertEqual((status, body["error"]), (403, "RESTRICTED_LIVE_IDENTITY_REQUIRED"))
        self.assertNotIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "identity#other-guest", "sk": "mapping"}))
        self.assertNotIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "identity#approved-guest", "sk": "mapping"}))

    def test_only_approved_identity_gets_restricted_bootstrap_without_opening_service(self):
        status, result = self.request("/bootstrap", "approved-guest")
        self.assertEqual(status, 200, result)
        self.assertEqual(result["serviceControl"], {"mode": "HARD_MAINTENANCE", "access": "ALLOWED", "internalTest": True})
        self.assertEqual((result["economySnapshot"]["wallet"]["gem"], result["liveGemVersion"]), (0, 1))
        self.assertEqual(result["state"]["tutorialEligibleVersion"], 0)
        self.assertEqual(self.control["mode"], "HARD_MAINTENANCE")
        status, economy = self.request("/economy", "approved-guest")
        self.assertEqual(status, 200, economy)
        self.assertEqual(economy["wallet"]["gem"], 0)
        player = result["state"]["playerId"]
        status, progress = self.request("/player-progression", "approved-guest")
        self.assertEqual(status, 200, progress)
        self.assertEqual(progress["snapshot"]["wallet"]["gem"], 0)
        self.assertEqual(self.request("/economy", "approved-guest")[1]["wallet"]["gem"], 0)
        status, failure = self.request("/account-reset", "approved-guest", {"requestId": "x", "playerId": player})
        self.assertEqual((status, failure["error"]), (403, "RESTRICTED_LIVE_ROUTE_UNAVAILABLE"))
        self.assertIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "player#" + player, "sk": "state"}))

    def test_other_routes_remain_closed_even_to_approved_identity(self):
        for route, body in (("/profile", None), ("/mail", None), ("/commands", {}), ("/save-all", {}),
                            ("/battle-runs", {}), ("/account-withdrawal", {})):
            with self.subTest(route=route):
                status, result = self.request(route, "approved-guest", body)
                self.assertEqual((status, result["error"]), (403, "RESTRICTED_LIVE_ROUTE_UNAVAILABLE"))
        self.assertNotIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "identity#approved-guest", "sk": "mapping"}))

    def test_existing_mapping_does_not_receive_tutorial_exemption(self):
        self.ns["TABLE"].raw.put_item(Item={"pk": "identity#approved-guest", "sk": "mapping", "playerId": "existing-player"})
        status, result = self.request("/bootstrap", "approved-guest")
        self.assertEqual(status, 200, result)
        self.assertEqual(result["state"]["tutorialEligibleVersion"], self.ns["TUTORIAL_CONTENT_VERSION"])

    def test_remapping_during_initial_creation_cannot_create_exempt_account(self):
        raw = self.ns["DYNAMODB"].raw
        original = raw.transact_write_items
        table = self.ns["TABLE"].raw
        remapped = []
        def race(**kwargs):
            if not remapped and any("Update" in item and item["Update"]["Key"].get("pk", {}).get("S") == "system#profile-name" for item in kwargs["TransactItems"]):
                mapping = table.get_item(Key={"pk": "identity#approved-guest", "sk": "mapping"})["Item"]
                remapped.append(mapping["playerId"])
                table.update_item(Key={"pk": "identity#approved-guest", "sk": "mapping"}, UpdateExpression="SET playerId = :replacement", ExpressionAttributeValues={":replacement": "replacement-player"})
            return original(**kwargs)
        with patch.object(raw, "transact_write_items", side_effect=race):
            status, result = self.request("/bootstrap", "approved-guest")
        self.assertTrue(remapped)
        self.assertNotEqual(status, 200, result)
        self.assertNotIn("Item", table.get_item(Key={"pk": "player#" + remapped[0], "sk": "state"}))

    def test_missing_identity_and_nonmaintenance_fail_closed(self):
        with patch.dict(os.environ, RESTRICTED_LIVE_TEST_IDENTITY_ID=""):
            self.assertEqual(self.request("/bootstrap", "approved-guest"),
                (403, {"error": "RESTRICTED_LIVE_IDENTITY_REQUIRED"}))
        self.control["mode"] = "OPEN"
        self.assertEqual(self.request("/bootstrap", "approved-guest"),
            (503, {"error": "RESTRICTED_LIVE_MAINTENANCE_REQUIRED"}))
        self.assertNotIn("Item", self.ns["TABLE"].raw.get_item(Key={"pk": "identity#approved-guest", "sk": "mapping"}))



if __name__ == "__main__": unittest.main()
