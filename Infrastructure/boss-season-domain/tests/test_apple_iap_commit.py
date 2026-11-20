import sys
import unittest
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import AppleConsumableGrant, ApplePurchaseRejected, commit_consumable_grant
from project_s_account_reset import PLAYER, GuardedDynamo, retired_player_key


@mock_aws
class ApplePurchaseCommitTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="purchases", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.wallet_key = {"pk": "player#" + self.player, "sk": "wallet"}
        self.snapshot_key = {"pk": "player#" + self.player, "sk": "player-snapshot"}
        self.wallet = {**self.wallet_key, "version": 3, "gold": 42, "gem": 100, "createdAt": 1, "updatedAt": 1}
        self.snapshot = {"snapshotVersion": 7, "wallet": {k: self.wallet[k] for k in ("version", "gold", "gem", "createdAt", "updatedAt")}}
        self.table.put_item(Item=self.wallet)
        self.table.put_item(Item={**self.snapshot_key, "snapshotVersion": 7, "snapshot": self.snapshot})
        self.grant = AppleConsumableGrant("Sandbox", "com.example.dev", "123", "projects.gems.handful", self.player, 120)

    def commit(self, grant=None, version=7):
        return commit_consumable_grant(self.table, self.client, player_id=self.player,
            grant=grant or self.grant, expected_snapshot_version=version, now=100)

    def test_commits_wallet_snapshot_and_ledger_once(self):
        self.assertFalse(self.commit()["replayed"])
        wallet = self.table.get_item(Key=self.wallet_key)["Item"]
        snapshot = self.table.get_item(Key=self.snapshot_key)["Item"]
        self.assertEqual((wallet["gem"], wallet["version"]), (220, 4))
        self.assertEqual((snapshot["snapshot"]["wallet"]["gem"], snapshot["snapshotVersion"]), (220, 8))
        self.assertTrue(self.commit()["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_new_purchase_offsets_existing_negative_balance(self):
        self.wallet["gem"] = -80
        self.snapshot["wallet"]["gem"] = -80
        self.table.put_item(Item=self.wallet)
        self.table.put_item(Item={**self.snapshot_key, "snapshotVersion": 7, "snapshot": self.snapshot})
        self.commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 40)

    def test_other_account_cannot_replay_transaction(self):
        self.commit()
        other = str(uuid4())
        grant = AppleConsumableGrant("Sandbox", "com.example.dev", "123", "projects.gems.handful", other, 120)
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            commit_consumable_grant(self.table, self.client, player_id=other, grant=grant, expected_snapshot_version=7, now=100)

    def test_snapshot_conflict_has_no_grant(self):
        with self.assertRaisesRegex(ApplePurchaseRejected, "SNAPSHOT_CONFLICT"):
            self.commit(version=6)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertFalse(self.commit()["replayed"])

    def test_distinct_transactions_retry_after_snapshot_conflict(self):
        second = AppleConsumableGrant("Sandbox", "com.example.dev", "124", "projects.gems.handful", self.player, 120)
        self.commit()
        with self.assertRaisesRegex(ApplePurchaseRejected, "SNAPSHOT_CONFLICT"):
            self.commit(second, version=7)
        self.assertFalse(self.commit(second, version=8)["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 340)

    def test_mismatched_wallet_does_not_grant(self):
        self.table.update_item(Key=self.wallet_key, UpdateExpression="SET gem = :v", ExpressionAttributeValues={":v": 101})
        with self.assertRaisesRegex(ApplePurchaseRejected, "WALLET_SNAPSHOT_MISMATCH"):
            self.commit()

    def test_response_lost_after_commit_recovers_without_second_grant(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            commit_consumable_grant(self.table, LostResponse(), player_id=self.player,
                grant=self.grant, expected_snapshot_version=7, now=100)
        self.assertTrue(self.commit()["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_retired_account_cannot_receive_grant(self):
        self.table.put_item(Item=retired_player_key(self.player))
        PLAYER.set(self.player)
        try:
            with self.assertRaisesRegex(ApplePurchaseRejected, "STATE_CONFLICT"):
                commit_consumable_grant(self.table, GuardedDynamo(self.client, self.table.name),
                    player_id=self.player, grant=self.grant, expected_snapshot_version=7, now=100)
        finally:
            PLAYER.set(None)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)


if __name__ == "__main__":
    unittest.main()
