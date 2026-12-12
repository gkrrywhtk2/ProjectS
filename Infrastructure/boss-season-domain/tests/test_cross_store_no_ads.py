import sys
import unittest
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import ApplePurchaseRejected
from project_s_cross_store_no_ads import live_cross_store_no_ads
from project_s_google_live_iap import LiveGooglePurchaseError


@mock_aws
class CrossStoreNoAdsTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.partition = "player#" + self.player
        self.table.put_item(Item={"pk": self.partition, "sk": "state"})

    def status(self):
        return live_cross_store_no_ads(self.table, self.db, player_id=self.player)

    def apple(self, ids):
        item = {"pk": self.partition, "sk": "apple-live-no-ads", "playerId": self.player,
                "mode": "NO_ADS_ENTITLEMENT_V1", "version": 1}
        if ids:
            item["activeTransactionIds"] = set(ids)
        self.table.put_item(Item=item)

    def google(self, owned):
        item = {"pk": self.partition, "sk": "google-no-ads", "version": 1, "owned": owned}
        if owned:
            item["tokenHashes"] = {"a" * 64}
        self.table.put_item(Item=item)

    def test_either_store_and_refund_do_not_erase_the_other(self):
        self.assertFalse(self.status()["owned"])
        self.apple({"123"})
        self.assertTrue(self.status()["owned"])
        self.google(True)
        self.apple(set())
        self.assertTrue(self.status()["owned"])
        self.google(False)
        self.assertFalse(self.status()["owned"])
        self.assertIsNone(self.status()["productId"])

    def test_sandbox_entitlement_is_not_production_ownership(self):
        self.table.put_item(Item={"pk": self.partition, "sk": "apple-testflight-no-ads", "owned": True})
        self.assertFalse(self.status()["owned"])

    def test_invalid_or_foreign_records_fail_closed(self):
        self.apple({"123"})
        self.table.update_item(Key={"pk": self.partition, "sk": "apple-live-no-ads"},
            UpdateExpression="SET playerId = :other", ExpressionAttributeValues={":other": str(uuid4())})
        with self.assertRaises(ApplePurchaseRejected):
            self.status()
        self.table.delete_item(Key={"pk": self.partition, "sk": "apple-live-no-ads"})
        self.table.put_item(Item={"pk": self.partition, "sk": "google-no-ads", "owned": True})
        with self.assertRaises(LiveGooglePurchaseError):
            self.status()

    def test_missing_player_never_returns_an_entitlement(self):
        self.table.delete_item(Key={"pk": self.partition, "sk": "state"})
        with self.assertRaisesRegex(LiveGooglePurchaseError, "PLAYER_STATE_INCOMPLETE"):
            self.status()


if __name__ == "__main__":
    unittest.main()
