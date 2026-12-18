import sys
import unittest
from copy import deepcopy
from pathlib import Path
from types import SimpleNamespace
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_account_reset import PLAYER, GuardedDynamo, retired_player_key
from project_s_apple_iap import ApplePurchaseRejected, LIVE_BUNDLE, LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT
from project_s_apple_live_no_ads import claim_live_no_ads, live_apple_no_ads_status
from project_s_apple_no_ads_refund import apply_no_ads_refund
from project_s_apple_notification_inbox import VerifiedAppleNotification


@mock_aws
class AppleLiveNoAdsTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="purchase", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.presented = SimpleNamespace(environment="Production", bundleId=LIVE_BUNDLE,
            appAccountToken=self.player, productId=LIVE_NO_ADS_PRODUCT, type="Non-Consumable",
            transactionId="123", quantity=1, revocationDate=None)
        self.current = deepcopy(self.presented)
        owner = self
        class Verifier:
            def verify_and_decode_signed_transaction(self, proof):
                if proof == "client": return owner.presented
                if proof == "server": return owner.current
                raise ValueError("signature invalid")
        class Apple:
            def get_transaction_info(self, transaction_id):
                assert transaction_id == owner.presented.transactionId
                return SimpleNamespace(signedTransactionInfo="server")
        self.verifier, self.apple = Verifier(), Apple()

    def claim(self, player=None, client=None):
        return claim_live_no_ads(self.table, client or self.client, player_id=player or self.player,
            signed_transaction="client", verifier=self.verifier, api_client=self.apple, now=1000)

    def status(self, player=None):
        return live_apple_no_ads_status(self.table, player_id=player or self.player)

    def test_verified_purchase_grants_once_and_status_is_player_scoped(self):
        self.assertFalse(self.status()["owned"])
        self.assertEqual((self.claim()["owned"], self.claim()["replayed"]), (True, True))
        self.assertTrue(self.status()["owned"])
        self.assertFalse(self.status(str(uuid4()))["owned"])

    def test_repeatable_no_ads_purchases_grant_only_their_respective_players(self):
        first, second = self.player, str(uuid4())
        self.presented.productId = self.current.productId = LIVE_UID_NO_ADS_PRODUCT
        self.presented.type = self.current.type = "Consumable"
        self.assertTrue(self.claim()["owned"])
        self.assertTrue(self.claim()["replayed"])
        self.assertFalse(self.status(second)["owned"])
        self.presented.appAccountToken = self.current.appAccountToken = second
        self.presented.transactionId = self.current.transactionId = "124"
        self.assertTrue(self.claim(player=second)["owned"])
        self.assertTrue(self.status(first)["owned"])
        self.assertTrue(self.status(second)["owned"])
        self.presented.transactionId = self.current.transactionId = "123"
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            self.claim(player=second)
        refund = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "124",
            LIVE_UID_NO_ADS_PRODUCT, second, 1999, 1900, 100_000, "REFUND_FULL")
        apply_no_ads_refund(self.table, self.client, event=refund, now=3000)
        self.assertTrue(self.status(first)["owned"])
        self.assertFalse(self.status(second)["owned"])

    def test_refund_then_reversal_changes_only_this_entitlement(self):
        self.claim()
        event = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "123",
            LIVE_NO_ADS_PRODUCT, self.player, 1999, 1900, 100_000, "REFUND_FULL")
        apply_no_ads_refund(self.table, self.client, event=event, now=3000)
        self.assertFalse(self.status()["owned"])
        # An old client proof cannot re-grant a revoked App Store transaction.
        self.current.revocationDate = 1900
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REVOKED"):
            self.claim()
        self.current.revocationDate = None
        reverse = VerifiedAppleNotification("Production", str(uuid4()), "REFUND_REVERSED", 4000, "123",
            LIVE_NO_ADS_PRODUCT, self.player, 3999, None, None, None)
        apply_no_ads_refund(self.table, self.client, event=reverse, now=5000)
        self.assertTrue(self.status()["owned"])
        self.assertTrue(self.claim()["replayed"])

    def test_sandbox_and_different_account_never_grant_production(self):
        self.current.environment = "Sandbox"
        with self.assertRaises(ApplePurchaseRejected):
            self.claim()
        self.current.environment = "Production"
        other = str(uuid4())
        with self.assertRaisesRegex(ApplePurchaseRejected, "ACCOUNT_MISMATCH"):
            self.claim(player=other)
        self.assertFalse(self.status()["owned"])

    def test_refund_fence_and_existing_transaction_cannot_be_overridden(self):
        key = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#123", "sk": "revocation"}
        self.table.put_item(Item=key)
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REQUIRES_RECONCILIATION"):
            self.claim()
        self.table.delete_item(Key=key)
        self.claim()
        other = str(uuid4())
        self.presented.appAccountToken = self.current.appAccountToken = other
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            self.claim(player=other)
        self.assertFalse(self.status(other)["owned"])

    def test_lost_response_and_retired_account_are_safe(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError()
        with self.assertRaises(TimeoutError):
            self.claim(client=LostResponse())
        self.assertTrue(self.claim()["replayed"])
        self.assertTrue(self.status()["owned"])
        self.presented.transactionId = self.current.transactionId = "124"
        self.table.put_item(Item=retired_player_key(self.player))
        PLAYER.set(self.player)
        try:
            with self.assertRaisesRegex(ApplePurchaseRejected, "STATE_CONFLICT"):
                self.claim(client=GuardedDynamo(self.client, self.table.name))
        finally:
            PLAYER.set(None)

    def test_apple_lookup_is_required_before_any_record_is_written(self):
        class Offline:
            def get_transaction_info(self, transaction_id): raise TimeoutError()
        self.apple = Offline()
        with self.assertRaises(RuntimeError):
            self.claim()
        self.assertFalse(self.status()["owned"])
        self.assertEqual(self.table.scan()["Count"], 0)

    def test_unmatched_refund_and_reversal_preserve_order_before_claim(self):
        from project_s_apple_unmatched_refund import record_unmatched_refund
        refund = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "123",
            LIVE_NO_ADS_PRODUCT, self.player, 1999, 1900, 100_000, "REFUND_FULL")
        self.assertEqual(record_unmatched_refund(self.table, self.client, event=refund, now=3000)["outcome"],
                         "UNMATCHED_REVOKED")
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REQUIRES_RECONCILIATION"):
            self.claim()
        reverse = VerifiedAppleNotification("Production", str(uuid4()), "REFUND_REVERSED", 4000, "123",
            LIVE_NO_ADS_PRODUCT, self.player, 3999, None, None, None)
        self.assertEqual(record_unmatched_refund(self.table, self.client, event=reverse, now=5000)["outcome"],
                         "UNMATCHED_ACTIVE")
        self.assertTrue(self.claim()["owned"])
        self.assertEqual(apply_no_ads_refund(self.table, self.client, event=refund, now=6000)["outcome"], "STALE")
        self.assertTrue(self.status()["owned"])


if __name__ == "__main__":
    unittest.main()
