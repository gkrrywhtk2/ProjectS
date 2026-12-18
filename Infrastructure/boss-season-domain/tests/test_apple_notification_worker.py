import sys
import unittest
from dataclasses import replace
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT
from project_s_apple_notification_inbox import VerifiedAppleNotification, enqueue_verified_notification
from project_s_apple_notification_worker import AppleNotificationProcessingError, process_inbox_item
from project_s_apple_refund_plan import AppleRefundPlanRejected


@mock_aws
class AppleNotificationWorkerTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="apple", BillingMode="PAY_PER_REQUEST",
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

    def event_key(self, event):
        return {"pk": f"apple-notification#{event.environment}#{event.notification_id}", "sk": "event"}

    def enqueue(self, event=None):
        event = event or self.event
        enqueue_verified_notification(self.table, self.client, event=event, now=1100)
        return self.event_key(event)

    def process(self, event=None, client=None):
        event = event or self.event
        return process_inbox_item(self.table, client or self.client, event_key=self.event_key(event),
                                  expected_environment=event.environment, now=2000)

    def wallet(self):
        return self.table.get_item(Key=self.wallet_key, ConsistentRead=True)["Item"]

    def pending(self, event=None):
        event = event or self.event
        item = self.table.get_item(Key=self.event_key(event), ConsistentRead=True)["Item"]
        queue = self.table.get_item(Key={"pk": item["queuePk"], "sk": item["queueSk"]},
                                    ConsistentRead=True).get("Item")
        return item, queue

    def test_full_inbox_to_wallet_and_duplicate_delivery(self):
        self.enqueue()
        self.assertEqual(self.process()["outcome"], "APPLIED")
        self.assertEqual(self.process()["outcome"], "REPLAYED")
        item, queue = self.pending()
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"], item["status"], queue),
                         (-28, 3, "PROCESSED", None))
        self.assertTrue(enqueue_verified_notification(self.table, self.client, event=self.event, now=2500)["replayed"])

    def test_failed_queue_ack_retries_without_second_wallet_debit(self):
        self.enqueue()
        client = self.client
        class LoseBeforeAck:
            def __init__(self): self.calls = 0
            def transact_write_items(self, **kwargs):
                self.calls += 1
                if self.calls == 2: raise TimeoutError()
                return client.transact_write_items(**kwargs)
        with self.assertRaises(TimeoutError):
            self.process(client=LoseBeforeAck())
        self.assertEqual(self.pending()[0]["status"], "PENDING")
        self.assertEqual(self.process()["outcome"], "DUPLICATE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (-28, 3))

    def test_newer_reversal_before_refund_keeps_wallet_and_acknowledges_both(self):
        reverse = replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                          signed_at=2000, revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue()
        self.enqueue(reverse)
        self.assertEqual(self.process(reverse)["outcome"], "APPLIED")
        self.assertEqual(self.process()["outcome"], "STALE")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (20, 2))

    def test_unmatched_and_unsupported_events_remain_in_queue(self):
        self.table.delete_item(Key=self.receipt_key)
        self.enqueue()
        self.assertEqual(self.process()["outcome"], "UNMATCHED_REVOKED")
        self.assertEqual(self.pending()[0]["status"], "PROCESSED")
        unknown = replace(self.event, notification_id=str(uuid4()), notification_type="FUTURE_EVENT")
        self.enqueue(unknown)
        with self.assertRaisesRegex(AppleNotificationProcessingError, "NOTIFICATION_TYPE_NOT_IMPLEMENTED"):
            self.process(unknown)
        self.assertIsNotNone(self.pending(unknown)[1])
        no_ads = replace(self.event, notification_id=str(uuid4()), product_id=LIVE_NO_ADS_PRODUCT,
                         environment="Sandbox")
        self.enqueue(no_ads)
        with self.assertRaisesRegex(ValueError, "RECEIPT_MISSING"):
            self.process(no_ads)
        self.assertIsNotNone(self.pending(no_ads)[1])
        self.assertEqual(self.wallet()["gem"], 20)

    def test_unclaimed_refund_fences_late_claim_and_later_reversal(self):
        self.table.delete_item(Key=self.receipt_key)
        self.enqueue()
        self.assertEqual(self.process()["outcome"], "UNMATCHED_REVOKED")
        charge = replace(self.event, notification_id=str(uuid4()), notification_type="ONE_TIME_CHARGE",
                         signed_at=800, revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue(charge)
        self.assertEqual(self.process(charge)["outcome"], "PURCHASE_REFUNDED_BEFORE_CLAIM")
        reverse = replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                          signed_at=2000, revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue(reverse)
        self.assertEqual(self.process(reverse)["outcome"], "UNMATCHED_ACTIVE")
        older = replace(self.event, notification_id=str(uuid4()), signed_at=1500)
        self.enqueue(older)
        self.assertEqual(self.process(older)["outcome"], "STALE")
        self.assertEqual(self.wallet()["gem"], 20)

    def test_tampered_inbox_fails_without_wallet_change(self):
        self.enqueue()
        self.table.update_item(Key=self.event_key(self.event), UpdateExpression="SET revocationPercentage = :p",
                               ExpressionAttributeValues={":p": 100_000})
        with self.assertRaisesRegex(AppleNotificationProcessingError, "INBOX_RECORD_INVALID"):
            self.process()
        self.assertEqual(self.wallet()["gem"], 20)

    def test_production_no_ads_refund_preserves_other_purchase_sources(self):
        event = replace(self.event, notification_id=str(uuid4()), transaction_id="700",
                        product_id=LIVE_NO_ADS_PRODUCT, revocation_type="REFUND_FULL",
                        revocation_percentage=100_000)
        receipt = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#700", "sk": "receipt",
                   "mode": "NO_ADS_ENTITLEMENT_V1", "playerId": self.player,
                   "transactionId": "700", "productId": LIVE_NO_ADS_PRODUCT}
        entitlement = {"pk": "player#" + self.player, "sk": "apple-live-no-ads",
                       "mode": "NO_ADS_ENTITLEMENT_V1", "playerId": self.player, "version": 1,
                       "activeTransactionIds": {"700", "701"}}
        self.table.put_item(Item=receipt)
        self.table.put_item(Item=entitlement)
        self.enqueue(event)
        self.assertEqual(self.process(event)["outcome"], "APPLIED")
        current = self.table.get_item(Key={"pk": entitlement["pk"], "sk": entitlement["sk"]})["Item"]
        self.assertEqual(current["activeTransactionIds"], {"701"})
        self.assertEqual(self.pending(event)[0]["status"], "PROCESSED")

    def test_testflight_no_ads_refund_and_reversal_preserve_other_stores(self):
        from project_s_apple_iap import ApplePurchaseRejected, AppleNoAdsGrant, commit_no_ads_grant
        event = replace(self.event, environment="Sandbox", notification_id=str(uuid4()), transaction_id="700",
                        product_id=LIVE_NO_ADS_PRODUCT, revocation_type="REFUND_FULL", revocation_percentage=100_000)
        grant = AppleNoAdsGrant("Sandbox", LIVE_BUNDLE, "700", LIVE_NO_ADS_PRODUCT, self.player)
        commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=100, live_sandbox=True)
        google = {"pk": "player#" + self.player, "sk": "google-no-ads", "owned": True, "tokenHashes": {"a" * 64}}
        production = {"pk": "player#" + self.player, "sk": "apple-live-no-ads", "mode": "NO_ADS_ENTITLEMENT_V1",
                      "playerId": self.player, "version": 1, "activeTransactionIds": {"701"}}
        self.table.put_item(Item=google)
        self.table.put_item(Item=production)
        self.enqueue(event)
        self.assertEqual(self.process(event)["outcome"], "APPLIED")
        key = {"pk": "player#" + self.player, "sk": "apple-testflight-no-ads"}
        self.assertNotIn("Item", self.table.get_item(Key=key))
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REVOKED"):
            commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=200, live_sandbox=True)
        self.assertTrue(self.table.get_item(Key={"pk": google["pk"], "sk": google["sk"]})["Item"]["owned"])
        self.assertEqual(self.table.get_item(Key={"pk": production["pk"], "sk": production["sk"]})["Item"]["activeTransactionIds"], {"701"})
        reverse = replace(event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED", signed_at=2000,
                          revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue(reverse)
        self.assertEqual(self.process(reverse)["outcome"], "APPLIED")
        self.assertTrue(self.table.get_item(Key=key)["Item"]["owned"])
        self.assertTrue(commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant,
                                           now=3000, live_sandbox=True)["replayed"])

    def test_testflight_uid_no_ads_refund_and_reversal_use_its_actual_product(self):
        from project_s_apple_iap import AppleNoAdsGrant, commit_no_ads_grant
        event = replace(self.event, environment="Sandbox", notification_id=str(uuid4()), transaction_id="702",
                        product_id=LIVE_UID_NO_ADS_PRODUCT, revocation_type="REFUND_FULL", revocation_percentage=100_000)
        grant = AppleNoAdsGrant("Sandbox", LIVE_BUNDLE, "702", LIVE_UID_NO_ADS_PRODUCT, self.player)
        commit_no_ads_grant(self.table, self.client, player_id=self.player, grant=grant, now=100,
                            live_sandbox=True)
        self.enqueue(event)
        self.assertEqual(self.process(event)["outcome"], "APPLIED")
        key = {"pk": "player#" + self.player, "sk": "apple-testflight-no-ads"}
        self.assertNotIn("Item", self.table.get_item(Key=key))
        reverse = replace(event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED", signed_at=2000,
                          revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue(reverse)
        self.assertEqual(self.process(reverse)["outcome"], "APPLIED")
        self.assertEqual(self.table.get_item(Key=key)["Item"]["productId"], LIVE_UID_NO_ADS_PRODUCT)

    def test_apple_test_notification_is_acknowledged_without_purchase(self):
        event = replace(self.event, notification_id=str(uuid4()), notification_type="TEST", transaction_id=None,
                        product_id=None, player_token=None, transaction_signed_at=None, revocation_at=None,
                        revocation_percentage=None, revocation_type=None)
        self.enqueue(event)
        self.assertEqual(self.process(event)["outcome"], "TEST")
        self.assertEqual(self.wallet()["gem"], 20)
        self.assertIsNone(self.pending(event)[1])

    def test_purchase_notification_waits_for_the_matching_receipt(self):
        event = replace(self.event, notification_id=str(uuid4()), notification_type="ONE_TIME_CHARGE",
                        revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.table.delete_item(Key=self.receipt_key)
        self.enqueue(event)
        with self.assertRaisesRegex(AppleNotificationProcessingError, "PURCHASE_RECEIPT_NOT_YET_BOUND"):
            self.process(event)
        self.assertIsNotNone(self.pending(event)[1])
        self.table.put_item(Item={**self.receipt_key, "transactionId": "123", "productId": event.product_id,
                                  "playerId": self.player, "mode": "PURCHASE_LEDGER_V1", "gems": 120})
        self.assertEqual(self.process(event)["outcome"], "PURCHASE_RECORDED")
        self.assertIsNone(self.pending(event)[1])
        self.assertEqual(self.wallet()["gem"], 20)

    def test_purchase_notification_rejects_different_player_or_product(self):
        event = replace(self.event, notification_id=str(uuid4()), notification_type="ONE_TIME_CHARGE",
                        player_token=str(uuid4()), revocation_at=None, revocation_percentage=None, revocation_type=None)
        self.enqueue(event)
        with self.assertRaisesRegex(AppleNotificationProcessingError, "PURCHASE_RECEIPT_MISMATCH"):
            self.process(event)
        self.assertIsNotNone(self.pending(event)[1])

    def test_informational_refund_events_do_not_change_the_wallet(self):
        for kind, outcome in (("REFUND_DECLINED", "REFUND_DECLINED"),
                              ("CONSUMPTION_REQUEST", "CONSUMPTION_NOT_SENT_NO_CONSENT")):
            event = replace(self.event, notification_id=str(uuid4()), notification_type=kind)
            self.enqueue(event)
            self.assertEqual(self.process(event)["outcome"], outcome)
            self.assertIsNone(self.pending(event)[1])
        self.assertEqual(self.wallet()["gem"], 20)


if __name__ == "__main__":
    unittest.main()
