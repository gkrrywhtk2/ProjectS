import sys
import unittest
from dataclasses import replace
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_account_reset import retired_player_key
from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_notification_inbox import VerifiedAppleNotification
from project_s_apple_refund_ledger import apply_consumable_refund
from project_s_apple_refund_plan import AppleRefundPlanRejected


@mock_aws
class AppleRefundLedgerTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="ledger", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.event = VerifiedAppleNotification(
            "Production", str(uuid4()), "REFUND", 1000, "123", "projects.ios.gems.handful",
            self.player, 999, 900, 40_000, "REFUND_PRORATED")
        self.receipt_key = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#123", "sk": "receipt"}
        self.wallet_key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**self.receipt_key, "mode": "PURCHASE_LEDGER_V1", "transactionId": "123",
                                  "productId": self.event.product_id, "playerId": self.player, "gems": 120})
        self.table.put_item(Item={**self.wallet_key, "gem": 20, "version": 2})

    def apply(self, event=None, client=None):
        return apply_consumable_refund(self.table, client or self.client, event=event or self.event,
                                       expected_environment="Production", now=3000)

    def wallet(self):
        return self.table.get_item(Key=self.wallet_key, ConsistentRead=True)["Item"]

    def state(self):
        return self.table.get_item(Key={**self.receipt_key, "sk": "refund-state"}, ConsistentRead=True).get("Item")

    def reversal(self):
        return replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                       signed_at=2000, revocation_at=None, revocation_percentage=None, revocation_type=None)

    def test_partial_refund_and_reversal_are_each_applied_once(self):
        first = self.apply()
        self.assertEqual((first["walletDelta"], first["gem"]), (-48, -28))
        self.assertEqual(self.apply()["outcome"], "DUPLICATE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (-28, 3))
        reversal = self.reversal()
        self.assertEqual(self.apply(reversal)["walletDelta"], 48)
        self.assertEqual(self.apply(reversal)["outcome"], "DUPLICATE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (20, 4))
        self.assertEqual(self.apply()["outcome"], "STALE")

    def test_newer_reversal_before_old_refund_never_debits_wallet(self):
        result = self.apply(self.reversal())
        self.assertEqual(result["walletDelta"], 0)
        self.assertEqual(self.apply()["outcome"], "STALE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (20, 2))

    def test_lost_transaction_response_can_retry_without_double_debit(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError()
        with self.assertRaises(TimeoutError):
            self.apply(client=LostResponse())
        self.assertEqual(self.apply()["outcome"], "DUPLICATE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (-28, 3))

    def test_retired_or_withdrawing_account_cannot_be_mutated(self):
        self.table.put_item(Item=retired_player_key(self.player))
        with self.assertRaisesRegex(AppleRefundPlanRejected, "STATE_CONFLICT"):
            self.apply()
        self.assertEqual(self.wallet()["gem"], 20)
        self.assertIsNone(self.state())
        self.table.delete_item(Key=retired_player_key(self.player))
        self.table.put_item(Item={"pk": "account-withdrawal#" + self.player, "sk": "state",
                                  "withdrawalStatus": "PENDING"})
        with self.assertRaisesRegex(AppleRefundPlanRejected, "STATE_CONFLICT"):
            self.apply()
        self.assertEqual(self.wallet()["gem"], 20)

    def test_concurrent_wallet_change_forces_retry_without_lost_update(self):
        client, table, wallet_key = self.client, self.table, self.wallet_key
        class RacingWallet:
            def transact_write_items(self, **kwargs):
                table.update_item(Key=wallet_key, UpdateExpression="SET gem = :g, #v = :v",
                                  ExpressionAttributeNames={"#v": "version"},
                                  ExpressionAttributeValues={":g": 100, ":v": 3})
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(AppleRefundPlanRejected, "STATE_CONFLICT"):
            self.apply(client=RacingWallet())
        self.assertIsNone(self.state())
        self.assertEqual(self.apply()["gem"], 52)
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (52, 4))

    def test_invalid_or_unmatched_notification_does_not_write_anything(self):
        for event in (replace(self.event, player_token=str(uuid4())),
                      replace(self.event, revocation_type="ASSIGNMENT_REVOKE"),
                      replace(self.event, transaction_id="999")):
            with self.subTest(event=event), self.assertRaises(AppleRefundPlanRejected):
                self.apply(event)
        self.assertEqual(self.wallet()["gem"], 20)
        self.assertIsNone(self.state())


if __name__ == "__main__":
    unittest.main()
