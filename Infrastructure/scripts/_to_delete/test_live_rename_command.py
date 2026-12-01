"""RenameProfileLive uses the dedicated live gem wallet; Moto only."""
import unittest
import uuid

import boto3
from moto import mock_aws

import test_account_reset_api as fixture


@mock_aws
class LiveRenameCommandTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").Table("players")
        status, bootstrap = self.request("/bootstrap", "guest-one")
        self.assertEqual(status, 200, bootstrap)
        self.player = bootstrap["state"]["playerId"]
        self.profile_version = bootstrap["state"]["version"]
        self.set_gems(500, 2)

    def set_gems(self, gem, version):
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
                               UpdateExpression="SET gem = :g, #v = :v",
                               ExpressionAttributeNames={"#v": "version"},
                               ExpressionAttributeValues={":g": gem, ":v": version})

    def wallet(self):
        item = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
                                   ConsistentRead=True)["Item"]
        return int(item["gem"]), int(item["version"])

    def rename(self, name="NewName", request_id=None, version=None):
        body = {"command": "RenameProfileLive", "requestId": request_id or str(uuid.uuid4()),
                "displayName": name, "expectedProfileVersion": version or self.profile_version}
        return self.request("/commands", "guest-one", body), body

    def current_name(self):
        return self.table.get_item(Key={"pk": "player#" + self.player, "sk": "state"},
                                   ConsistentRead=True)["Item"]["profile"]["displayName"]

    def test_rename_charges_server_price_and_changes_profile_once(self):
        (status, reply), body = self.rename()
        self.assertEqual(status, 200, reply)
        self.assertEqual((reply["gemCost"], reply["gem"], reply["gemVersion"], reply["replayed"]),
                         (300, 200, 3, False))
        self.assertEqual(self.wallet(), (200, 3))
        self.assertEqual(self.current_name(), "NewName")
        status, again = self.request("/commands", "guest-one", body)
        self.assertEqual(status, 200, again)
        self.assertTrue(again["replayed"])
        self.assertEqual(self.wallet(), (200, 3))

    def test_insufficient_gems_changes_nothing(self):
        self.set_gems(299, 2)
        (status, reply), _ = self.rename()
        self.assertEqual((status, reply["error"]), (409, "INSUFFICIENT_CURRENCY"))
        self.assertEqual(self.wallet(), (299, 2))
        self.assertNotEqual(self.current_name(), "NewName")

    def test_stale_profile_version_is_a_conflict_and_does_not_charge(self):
        (status, reply), _ = self.rename(version=self.profile_version + 5)
        self.assertEqual((status, reply["error"]), (409, "STATE_REVISION_CONFLICT"))
        self.assertEqual(self.wallet(), (500, 2))

    def test_same_name_is_rejected_without_charge(self):
        (_, first), _ = self.rename("SameName")
        self.assertEqual(first["gem"], 200)
        (status, reply), _ = self.rename("SameName", version=self.profile_version + 1)
        self.assertEqual((status, reply["error"]), (409, "DISPLAY_NAME_UNCHANGED"))
        self.assertEqual(self.wallet(), (200, 3))

    def test_same_request_id_with_other_name_is_rejected(self):
        request_id = str(uuid.uuid4())
        (status, _), _ = self.rename("FirstName", request_id)
        self.assertEqual(status, 200)
        (status, reply), _ = self.rename("OtherName", request_id)
        self.assertEqual((status, reply["error"]), (409, "REQUEST_ID_REUSED"))
        self.assertEqual(self.current_name(), "FirstName")

    def test_client_cannot_choose_price_or_extra_fields(self):
        body = {"command": "RenameProfileLive", "requestId": str(uuid.uuid4()), "displayName": "Cheap",
                "expectedProfileVersion": self.profile_version, "gemCost": 0}
        status, reply = self.request("/commands", "guest-one", body)
        self.assertEqual((status, reply["error"]), (400, "COMMAND_INVALID"))
        self.assertEqual(self.wallet(), (500, 2))

    def test_legacy_gem_commands_are_blocked_in_live(self):
        for command in ("RenameProfile", "PurchaseHeroTest", "PurchaseEnergyTest", "PurchaseHero"):
            status, reply = self.request("/commands", "guest-one",
                                         {"command": command, "requestId": str(uuid.uuid4())})
            self.assertEqual((status, reply["error"]), (403, "LIVE_COMMAND_UNAVAILABLE"), command)
        self.assertEqual(self.wallet(), (500, 2))

    def test_command_is_unavailable_outside_live(self):
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        (status, reply), _ = self.rename()
        self.assertEqual((status, reply["error"]), (403, "LIVE_COMMAND_UNAVAILABLE"))


if __name__ == "__main__":
    unittest.main()
