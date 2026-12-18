import sys
import unittest
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import (AppleConsumableGrant, AppleNoAdsGrant, ApplePurchaseRejected,
                                 commit_consumable_grant, consumable_grant_status,
                                 commit_no_ads_grant, no_ads_status, commit_ledger_consumable_grant)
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

    def test_signed_consumable_status_observes_receipt_and_current_snapshot(self):
        self.assertFalse(consumable_grant_status(self.table, player_id=self.player, grant=self.grant)["granted"])
        self.commit()
        status = consumable_grant_status(self.table, player_id=self.player, grant=self.grant)
        self.assertEqual((status["granted"], status["productId"], status["gems"],
                          status["snapshot"]["wallet"]["gem"]), (True, "projects.gems.handful", 120, 220))

    def test_no_ads_grant_is_idempotent_and_account_scoped(self):
        grant = AppleNoAdsGrant("Sandbox", "com.example.dev", "555", "projects.noads.permanent", self.player)
        self.assertFalse(no_ads_status(self.table, player_id=self.player)["owned"])
        first = commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        again = commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=101)
        self.assertFalse(first["replayed"])
        self.assertTrue(again["replayed"])
        self.assertTrue(no_ads_status(self.table, player_id=self.player)["owned"])
        other = str(uuid4())
        other_grant = AppleNoAdsGrant("Sandbox", "com.example.dev", "555", "projects.noads.permanent", other)
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            commit_no_ads_grant(self.table, self.client, player_id=other, grant=other_grant, now=101)
        self.assertFalse(no_ads_status(self.table, player_id=other)["owned"])

    def test_uid_no_ads_replays_and_keeps_both_players_independent(self):
        other = str(uuid4())
        first = AppleNoAdsGrant("Sandbox", "com.example.dev", "555", "projects.noads.uid", self.player)
        second = AppleNoAdsGrant("Sandbox", "com.example.dev", "556", "projects.noads.uid", other)
        self.assertTrue(commit_no_ads_grant(self.table, self.client, player_id=self.player,
            grant=first, now=100)["owned"])
        self.assertTrue(commit_no_ads_grant(self.table, self.client, player_id=self.player,
            grant=first, now=101)["replayed"])
        self.assertFalse(no_ads_status(self.table, player_id=other)["owned"])
        self.assertTrue(commit_no_ads_grant(self.table, self.client, player_id=other,
            grant=second, now=102)["owned"])
        self.assertTrue(no_ads_status(self.table, player_id=self.player)["owned"])

    def test_no_ads_lost_response_and_retired_account_are_safe(self):
        grant = AppleNoAdsGrant("Sandbox", "com.example.dev", "556", "projects.noads.permanent", self.player)
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            commit_no_ads_grant(self.table, LostResponse(), player_id=self.player, grant=grant, now=100)
        self.assertTrue(commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=101)["replayed"])
        retired = str(uuid4())
        self.table.put_item(Item=retired_player_key(retired))
        PLAYER.set(retired)
        try:
            retired_grant = AppleNoAdsGrant("Sandbox", "com.example.dev", "557", "projects.noads.permanent", retired)
            with self.assertRaisesRegex(ApplePurchaseRejected, "STATE_CONFLICT"):
                commit_no_ads_grant(self.table, GuardedDynamo(self.client, self.table.name),
                                    player_id=retired, grant=retired_grant, now=100)
        finally:
            PLAYER.set(None)
        self.assertFalse(no_ads_status(self.table, player_id=retired)["owned"])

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

    def test_apple_and_google_share_the_purchase_ledger_without_touching_snapshot(self):
        bundle = "com.ninedragonsgames.shootshoothero.dev"
        grant = AppleConsumableGrant("Sandbox", bundle, "999", "projects.gems.handful", self.player, 120)
        key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**key, "gem": 330, "version": 2})
        first = commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        again = commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=101)
        self.assertEqual((first["gem"], first["gemVersion"], first["replayed"]), (450, 3, False))
        self.assertEqual((again["gem"], again["gemVersion"], again["replayed"]), (450, 3, True))
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertEqual(self.table.get_item(Key=self.snapshot_key)["Item"]["snapshotVersion"], 7)
        other = str(uuid4())
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            commit_ledger_consumable_grant(self.table, self.client, player_id=other,
                grant=AppleConsumableGrant("Sandbox", bundle, "999", grant.product_id, other, 120), now=102)

    def test_official_testflight_receipts_require_explicit_scope_and_are_idempotent(self):
        bundle = "com.komopirates.shootshoothero"
        product = "projects.ios.gems.pouch"
        grant = AppleConsumableGrant("Sandbox", bundle, "8001", product, self.player, 330)
        key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**key, "gem": 0, "version": 1})
        with self.assertRaises(ApplePurchaseRejected):
            commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        first = commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=100, live_sandbox=True)
        again = commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=101, live_sandbox=True)
        self.assertEqual((first["productId"], first["gem"], first["replayed"]), ("projects.gems.pouch", 330, False))
        self.assertEqual((again["gem"], again["replayed"]), (330, True))
        wrong = AppleConsumableGrant("Sandbox", bundle, "8002", product, self.player, 999)
        with self.assertRaisesRegex(ApplePurchaseRejected, "PRODUCT_NOT_SUPPORTED"):
            commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=wrong, now=102, live_sandbox=True)

    def test_official_testflight_no_ads_is_not_the_development_entitlement(self):
        grant = AppleNoAdsGrant("Sandbox", "com.komopirates.shootshoothero", "8003",
                                "projects.ios.noads.permanent", self.player)
        with self.assertRaises(ApplePurchaseRejected):
            commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        first = commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=100, live_sandbox=True)
        again = commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=101, live_sandbox=True)
        self.assertEqual((first["owned"], first["productId"], again["replayed"]),
                         (True, "projects.noads.permanent", True))
        self.assertTrue(no_ads_status(self.table, player_id=self.player, live_sandbox=True)["owned"])
        self.assertFalse(no_ads_status(self.table, player_id=self.player)["owned"])

    def test_ledger_does_not_regrant_a_snapshot_receipt_or_a_revoked_transaction(self):
        bundle = "com.ninedragonsgames.shootshoothero.dev"
        grant = AppleConsumableGrant("Sandbox", bundle, "1001", "projects.gems.handful", self.player, 120)
        key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**key, "gem": 0, "version": 1})
        receipt = {"pk": f"apple-iap#Sandbox#{bundle}#1001", "sk": "receipt", "playerId": self.player,
                   "productId": grant.product_id, "gems": 120}
        self.table.put_item(Item=receipt)
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        self.table.delete_item(Key={"pk": receipt["pk"], "sk": "receipt"})
        self.table.put_item(Item={"pk": receipt["pk"], "sk": "revocation"})
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REVOKED"):
            commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=100)
        self.assertEqual(self.table.get_item(Key=key)["Item"]["gem"], 0)

    def test_ledger_lost_response_replay_and_retirement_fence(self):
        bundle = "com.ninedragonsgames.shootshoothero.dev"
        grant = AppleConsumableGrant("Sandbox", bundle, "1002", "projects.gems.handful", self.player, 120)
        key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**key, "gem": 0, "version": 1})
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            commit_ledger_consumable_grant(self.table, LostResponse(), player_id=self.player, grant=grant, now=100)
        replay = commit_ledger_consumable_grant(self.table, self.client, player_id=self.player, grant=grant, now=101)
        self.assertEqual((replay["replayed"], replay["gem"]), (True, 120))
        self.table.put_item(Item=retired_player_key(self.player))
        PLAYER.set(self.player)
        try:
            other = AppleConsumableGrant("Sandbox", bundle, "1003", grant.product_id, self.player, 120)
            with self.assertRaisesRegex(ApplePurchaseRejected, "STATE_CONFLICT"):
                commit_ledger_consumable_grant(self.table, GuardedDynamo(self.client, self.table.name),
                                               player_id=self.player, grant=other, now=102)
        finally:
            PLAYER.set(None)
        self.assertEqual(self.table.get_item(Key=key)["Item"]["gem"], 120)


if __name__ == "__main__":
    unittest.main()
