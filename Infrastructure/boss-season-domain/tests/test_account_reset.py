import os
import unittest
import uuid
from unittest.mock import patch

import boto3
from moto import mock_aws
from botocore.exceptions import ClientError

from project_s_account_reset import (AccountReset, GuardedDynamo, GuardedTable, PLAYER,
                                     encoded, retired_player_key)
from project_s_boss.domain import BossError


@mock_aws
class AccountResetTests(unittest.TestCase):
    def setUp(self):
        PLAYER.set(None)
        self.resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.db = boto3.client("dynamodb", region_name="us-east-1")
        self.players, self.bosses = [self.table(name, ["pk", "sk"]) for name in ("players", "bosses")]
        self.directory = self.table("directory", ["playerId"])
        self.service = AccountReset(self.players, self.bosses, self.directory, self.db)
        self.player, self.other = str(uuid.uuid4()), str(uuid.uuid4())
        self.identity = "test:guest"
        self.payload = {"requestId": str(uuid.uuid4()), "playerId": self.player}
        self.players.put_item(Item={"pk": "identity#" + self.identity, "sk": "mapping", "playerId": self.player})
        for player in (self.player, self.other):
            for sk in ("state", "wallet", "player-snapshot", "rune#1", "mail#x", "operation#1", "daily-login", "player-progression"):
                self.players.put_item(Item={"pk": "player#" + player, "sk": sk})
        self.players.put_item(Item={"pk": "player#" + self.player, "sk": "boss-rank#season-01", "rankKey": "score#1#" + self.player})
        self.players.put_item(Item={"pk": "boss#season-01", "sk": "score#1#" + self.player})
        self.players.put_item(Item={"pk": "mail#admin", "sk": "mail#x"})
        self.bosses.put_item(Item={"pk": "PLAYER#" + self.player, "sk": "RUN#1"})
        self.directory.put_item(Item={"playerId": self.player})
        self.directory.put_item(Item={"playerId": "__META__", "indexedPlayerCount": 1})

    def tearDown(self):
        PLAYER.set(None)

    def table(self, name, keys):
        return self.resource.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": key, "KeyType": "HASH" if i == 0 else "RANGE"} for i, key in enumerate(keys)],
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in keys])

    def complete(self):
        for _ in range(50):
            result = self.service.reset(self.identity, self.payload)
            if result["completed"]:
                return result
        self.fail("reset did not complete")

    def test_removes_account_and_indexes_without_touching_other_players(self):
        result = self.complete()
        self.assertEqual(result["playerId"], self.player)
        self.assertFalse(self.service.page(self.players, "player#" + self.player))
        self.assertFalse(self.service.page(self.bosses, "PLAYER#" + self.player))
        self.assertFalse(self.service.page(self.players, "identity#" + self.identity))
        self.assertFalse(self.service.page(self.players, "boss#season-01"))
        self.assertFalse(self.service.page(self.players, "mail#admin"))
        self.assertEqual(len(self.service.page(self.players, "player#" + self.other)), 8)
        self.assertEqual(self.directory.get_item(Key={"playerId": "__META__"})["Item"]["indexedPlayerCount"], 0)
        self.assertEqual(self.complete(), result)

    def test_pagination_and_interrupted_delete_resume_with_same_request(self):
        for i in range(55):
            self.players.put_item(Item={"pk": "player#" + self.player, "sk": f"rune#{i}"})
        with patch.object(self.service, "delete_rows", side_effect=RuntimeError("connection lost")):
            with self.assertRaises(RuntimeError): self.service.reset(self.identity, self.payload)
        self.assertIsNotNone(self.service.receipt(self.identity))
        self.assertFalse(self.service.reset(self.identity, self.payload)["completed"])
        self.assertTrue(self.complete()["completed"])

    def test_cannot_reset_someone_else_or_reuse_receipt(self):
        with self.assertRaises(BossError): self.service.reset(self.identity, {**self.payload, "playerId": self.other})
        self.assertIsNone(self.service.receipt(self.identity))
        self.complete()
        with self.assertRaises(BossError): self.service.reset(self.identity, {**self.payload, "requestId": str(uuid.uuid4())})

    def test_pre_reset_transaction_and_direct_writes_cannot_resurrect_deleted_account(self):
        db = GuardedDynamo(self.db, self.players.name)
        table = GuardedTable(self.players, db)
        self.complete()
        PLAYER.set(self.player)
        row = {"pk": "player#" + self.player, "sk": "wallet", "gold": 999}
        with self.assertRaises(ClientError): db.transact_write_items(TransactItems=[{"Put": {"TableName": self.players.name, "Item": encoded(row)}}])
        with self.assertRaises(ClientError): table.put_item(Item=row)
        with self.assertRaises(ClientError): table.update_item(Key={"pk": row["pk"], "sk": row["sk"]}, UpdateExpression="SET gold = :g", ExpressionAttributeValues={":g": 999})
        self.assertFalse(self.service.page(self.players, "player#" + self.player))

    def test_guard_keeps_conditional_table_failures_compatible(self):
        PLAYER.set(self.player)
        table = GuardedTable(self.players, GuardedDynamo(self.db, self.players.name))
        with self.assertRaises(ClientError) as caught:
            table.put_item(Item={"pk": "player#" + self.player, "sk": "state"}, ConditionExpression="attribute_not_exists(pk)")
        self.assertEqual(caught.exception.response["Error"]["Code"], "ConditionalCheckFailedException")

    def test_guard_preserves_normal_metadata_update_response(self):
        PLAYER.set(self.player)
        table = GuardedTable(self.players, GuardedDynamo(self.db, self.players.name))
        result = table.update_item(Key={"pk": "player#" + self.player, "sk": "state"},
            UpdateExpression="SET version = :v", ExpressionAttributeValues={":v": 2}, ReturnValues="ALL_NEW")
        self.assertEqual(result["Attributes"]["version"], 2)
