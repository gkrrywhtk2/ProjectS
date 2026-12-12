import sys
import unittest
from dataclasses import replace
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_account_reset import retired_player_key
from project_s_apple_iap import LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT
from project_s_apple_no_ads_refund import AppleNoAdsRefundRejected, apply_no_ads_refund
from project_s_apple_notification_inbox import VerifiedAppleNotification


@mock_aws
class AppleNoAdsRefundTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="no-ads", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.event = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 1000, "123",
            LIVE_NO_ADS_PRODUCT, self.player, 999, 900, 100_000, "REFUND_FULL")
        self.receipt_key = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#123", "sk": "receipt"}
        self.entitlement_key = {"pk": "player#" + self.player, "sk": "apple-live-no-ads"}
        self.android_key = {"pk": "player#" + self.player, "sk": "google-live-no-ads"}
        self.table.put_item(Item={**self.receipt_key, "mode": "NO_ADS_ENTITLEMENT_V1", "transactionId": "123",
                                  "productId": LIVE_NO_ADS_PRODUCT, "playerId": self.player})
        self.table.put_item(Item={**self.entitlement_key, "mode": "NO_ADS_ENTITLEMENT_V1", "playerId": self.player,
                                  "version": 3, "activeTransactionIds": {"123", "456"}})
        self.table.put_item(Item={**self.android_key, "owned": True})

    def apply(self, event=None, client=None):
        return apply_no_ads_refund(self.table, client or self.client, event=event or self.event, now=3000)

    def entitlement(self):
        return self.table.get_item(Key=self.entitlement_key, ConsistentRead=True)["Item"]

    def state(self):
        return self.table.get_item(Key={**self.receipt_key, "sk": "refund-state"}, ConsistentRead=True).get("Item")

    def reversal(self):
        return replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                       signed_at=2000, revocation_at=None, revocation_percentage=None, revocation_type=None)

    def test_refund_only_removes_this_apple_purchase_and_reversal_restores_it(self):
        self.assertTrue(self.apply()["owned"])
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"456"})
        self.assertEqual(self.apply()["outcome"], "DUPLICATE")
        self.assertTrue(self.table.get_item(Key=self.android_key)["Item"]["owned"])
        self.assertTrue(self.apply(self.reversal())["owned"])
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"123", "456"})
        self.assertEqual(self.apply()["outcome"], "STALE")

    def test_last_apple_purchase_removed_does_not_remove_android_ownership(self):
        self.table.update_item(Key=self.entitlement_key, UpdateExpression="SET activeTransactionIds = :ids",
                               ExpressionAttributeValues={":ids": {"123"}})
        self.assertFalse(self.apply()["owned"])
        self.assertNotIn("activeTransactionIds", self.entitlement())
        self.assertTrue(self.table.get_item(Key=self.android_key)["Item"]["owned"])

    def test_partial_refund_or_inconsistent_reversal_stays_pending(self):
        for event in (replace(self.event, revocation_type="REFUND_PRORATED", revocation_percentage=50_000),
                      replace(self.event, revocation_type=None),
                      replace(self.event, notification_type="REFUND_REVERSED")):
            with self.subTest(event=event), self.assertRaises(AppleNoAdsRefundRejected):
                self.apply(event)
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"123", "456"})
        self.assertIsNone(self.state())

    def test_reversal_delivered_first_prevents_older_refund(self):
        self.assertEqual(self.apply(self.reversal())["outcome"], "APPLIED")
        self.assertEqual(self.apply()["outcome"], "STALE")
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"123", "456"})
        self.assertEqual(self.entitlement()["version"], 3)

    def test_lost_response_retries_without_second_mutation(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError()
        with self.assertRaises(TimeoutError):
            self.apply(client=LostResponse())
        self.assertEqual(self.apply()["outcome"], "DUPLICATE")
        self.assertEqual((self.entitlement()["version"], self.entitlement()["activeTransactionIds"]), (4, {"456"}))

    def test_retired_account_and_foreign_token_cannot_change_entitlement(self):
        with self.assertRaisesRegex(AppleNoAdsRefundRejected, "RECEIPT_MISMATCH"):
            self.apply(replace(self.event, player_token=str(uuid4())))
        self.table.put_item(Item=retired_player_key(self.player))
        with self.assertRaisesRegex(AppleNoAdsRefundRejected, "STATE_CONFLICT"):
            self.apply()
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"123", "456"})
        self.assertIsNone(self.state())

    def test_concurrent_entitlement_change_requires_retry(self):
        client, table, key = self.client, self.table, self.entitlement_key
        class ConcurrentPurchase:
            def transact_write_items(self, **kwargs):
                table.update_item(Key=key, UpdateExpression="SET activeTransactionIds = :ids, #v = :version",
                                  ExpressionAttributeNames={"#v": "version"},
                                  ExpressionAttributeValues={":ids": {"123", "456", "789"}, ":version": 4})
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(AppleNoAdsRefundRejected, "STATE_CONFLICT"):
            self.apply(client=ConcurrentPurchase())
        self.assertIsNone(self.state())
        self.apply()
        self.assertEqual(self.entitlement()["activeTransactionIds"], {"456", "789"})


if __name__ == "__main__":
    unittest.main()
