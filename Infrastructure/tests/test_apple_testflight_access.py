import importlib.util
from pathlib import Path
import unittest
from uuid import uuid4

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

spec = importlib.util.spec_from_file_location("apple_testflight_access",
    Path(__file__).resolve().parents[1] / "scripts/manage_apple_testflight_access.py")
access = importlib.util.module_from_spec(spec)
spec.loader.exec_module(access)


@mock_aws
class AppleTestFlightAccessTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name=access.REGION)
        self.table = resource.create_table(TableName=access.TABLE, BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name=access.REGION)
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "state"})

    def test_grant_expires_and_revoke_removes_access(self):
        expiry = access.execute(self.db, player_id=self.player, action="grant", reason="test", hours=4, now=100)
        key = {"pk": "apple-testflight-player#" + self.player, "sk": "approval"}
        item = self.table.get_item(Key=key)["Item"]
        self.assertEqual((expiry, item["status"], item["expiresAt"]), (14500, "ACTIVE", 14500))
        access.execute(self.db, player_id=self.player, action="revoke", reason="done", now=101)
        self.assertEqual(self.table.get_item(Key=key)["Item"]["status"], "REVOKED")

    def test_unknown_retired_and_withdrawing_players_are_not_approved(self):
        for key in (None, {"pk": "retired-player#" + self.player, "sk": "reset"},
                    {"pk": "account-withdrawal#" + self.player, "sk": "state", "withdrawalStatus": "DELETING"}):
            with self.subTest(key=key):
                if key is None:
                    player = str(uuid4())
                else:
                    player = self.player
                    self.table.put_item(Item=key)
                with self.assertRaises(ClientError):
                    access.execute(self.db, player_id=player, action="grant", reason="test", now=100)
                if key is not None:
                    self.table.delete_item(Key={"pk": key["pk"], "sk": key["sk"]})

    def test_invalid_player_reason_and_duration_are_rejected(self):
        for player, reason, hours in (("bad", "test", 1), (self.player, "  ", 1),
                                      (self.player, "test", 169)):
            with self.subTest(player=player, hours=hours), self.assertRaises(ValueError):
                access.execute(self.db, player_id=player, action="grant", reason=reason, hours=hours, now=100)

    def test_all_players_policy_is_explicit_expiring_and_revocable(self):
        expiry = access.execute_all(self.db, action="grant-all", reason="TestFlight", hours=4, now=100)
        key = {"pk": "apple-testflight-policy#all", "sk": "approval"}
        item = self.table.get_item(Key=key)["Item"]
        self.assertEqual((expiry, item["scope"], item["status"], item["expiresAt"]), (14500, "ALL", "ACTIVE", 14500))
        access.execute_all(self.db, action="revoke-all", reason="done", now=101)
        self.assertEqual(self.table.get_item(Key=key)["Item"]["status"], "REVOKED")

    def test_all_players_policy_requires_reason_and_bounded_expiry(self):
        for action, reason, hours in (("grant-all", "  ", 1), ("grant-all", "test", 169),
                                      ("grant-all", "test", 0), ("wrong", "test", 1)):
            with self.subTest(action=action, reason=reason, hours=hours), self.assertRaises(ValueError):
                access.execute_all(self.db, action=action, reason=reason, hours=hours, now=100)
