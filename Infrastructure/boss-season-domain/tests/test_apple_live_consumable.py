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
from project_s_apple_iap import ApplePurchaseRejected, LIVE_BUNDLE
from project_s_apple_live_consumable import claim_live_consumable
from project_s_apple_notification_inbox import VerifiedAppleNotification, enqueue_verified_notification
from project_s_apple_notification_worker import process_inbox_item


@mock_aws
class AppleLiveConsumableTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="purchase", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.presented = SimpleNamespace(environment="Production", bundleId=LIVE_BUNDLE,
            appAccountToken=self.player, productId="projects.ios.gems.handful", type="Consumable",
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
        self.wallet_key = {"pk": "player#" + self.player, "sk": "gem-wallet"}
        self.table.put_item(Item={**self.wallet_key, "gem": 5, "version": 2})

    def claim(self, player=None, client=None):
        return claim_live_consumable(self.table, client or self.client, player_id=player or self.player,
            signed_transaction="client", verifier=self.verifier, api_client=self.apple, now=1000)

    def wallet(self):
        return self.table.get_item(Key=self.wallet_key, ConsistentRead=True)["Item"]

    def test_verified_purchase_credits_server_catalog_once(self):
        first, again = self.claim(), self.claim()
        self.assertEqual((first["gems"], first["gem"], first["productId"], first["replayed"]),
                         (120, 125, "projects.gems.handful", False))
        self.assertEqual((again["gem"], again["replayed"], self.wallet()["version"]), (125, True, 3))

    def test_purchase_then_notification_partial_refund_and_reversal(self):
        self.claim()
        def process(event):
            enqueue_verified_notification(self.table, self.client, event=event, now=1500)
            key = {"pk": f"apple-notification#Production#{event.notification_id}", "sk": "event"}
            return process_inbox_item(self.table, self.client, event_key=key,
                                      expected_environment="Production", now=2500)
        refund = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "123",
            self.presented.productId, self.player, 1999, 1900, 40_000, "REFUND_PRORATED")
        self.assertEqual(process(refund)["outcome"], "APPLIED")
        self.assertEqual(self.wallet()["gem"], 77)
        self.current.revocationDate = 1900
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REVOKED"):
            self.claim()
        self.current.revocationDate = None
        reverse = VerifiedAppleNotification("Production", str(uuid4()), "REFUND_REVERSED", 4000, "123",
            self.presented.productId, self.player, 3999, None, None, None)
        self.assertEqual(process(reverse)["outcome"], "APPLIED")
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (125, 5))
        self.assertTrue(self.claim()["replayed"])

    def test_sandbox_wrong_account_or_wrong_current_transaction_are_rejected(self):
        self.current.environment = "Sandbox"
        with self.assertRaises(ApplePurchaseRejected):
            self.claim()
        self.current.environment = "Production"
        self.current.transactionId = "456"
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_CHANGED"):
            self.claim()
        self.current.transactionId = "123"
        with self.assertRaisesRegex(ApplePurchaseRejected, "ACCOUNT_MISMATCH"):
            self.claim(player=str(uuid4()))
        self.assertEqual(self.wallet()["gem"], 5)

    def test_global_receipt_and_revocation_fence_prevent_duplicate_or_late_grant(self):
        fence = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#123", "sk": "revocation"}
        self.table.put_item(Item=fence)
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REQUIRES_RECONCILIATION"):
            self.claim()
        self.table.delete_item(Key=fence)
        self.claim()
        other = str(uuid4())
        self.presented.appAccountToken = self.current.appAccountToken = other
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            self.claim(player=other)
        self.assertEqual(self.wallet()["gem"], 125)

    def test_lost_response_and_retired_account_do_not_duplicate_purchase(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError()
        with self.assertRaises(TimeoutError):
            self.claim(client=LostResponse())
        self.assertTrue(self.claim()["replayed"])
        self.presented.transactionId = self.current.transactionId = "124"
        self.table.put_item(Item=retired_player_key(self.player))
        PLAYER.set(self.player)
        try:
            with self.assertRaisesRegex(ApplePurchaseRejected, "STATE_CONFLICT"):
                self.claim(client=GuardedDynamo(self.client, self.table.name))
        finally:
            PLAYER.set(None)
        self.assertEqual((self.wallet()["gem"], self.wallet()["version"]), (125, 3))

    def test_apple_outage_never_creates_purchase_receipt(self):
        class Offline:
            def get_transaction_info(self, transaction_id): raise TimeoutError()
        self.apple = Offline()
        with self.assertRaises(RuntimeError):
            self.claim()
        self.assertEqual(self.wallet()["gem"], 5)
        self.assertEqual(self.table.scan()["Count"], 1)

    def test_refund_before_claim_and_out_of_order_reversal(self):
        def process(event):
            enqueue_verified_notification(self.table, self.client, event=event, now=1500)
            return process_inbox_item(self.table, self.client,
                event_key={"pk": f"apple-notification#Production#{event.notification_id}", "sk": "event"},
                expected_environment="Production", now=2500)["outcome"]
        refund = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "123",
            self.presented.productId, self.player, 1999, 1900, 100_000, "REFUND_FULL")
        self.assertEqual(process(refund), "UNMATCHED_REVOKED")
        with self.assertRaisesRegex(ApplePurchaseRejected, "TRANSACTION_REQUIRES_RECONCILIATION"):
            self.claim()
        reverse = VerifiedAppleNotification("Production", str(uuid4()), "REFUND_REVERSED", 4000, "123",
            self.presented.productId, self.player, 3999, None, None, None)
        self.assertEqual(process(reverse), "UNMATCHED_ACTIVE")
        self.assertEqual(self.claim()["gem"], 125)
        stale = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 3000, "123",
            self.presented.productId, self.player, 2999, 2900, 100_000, "REFUND_FULL")
        self.assertEqual(process(stale), "STALE")
        self.assertEqual(self.wallet()["gem"], 125)

    def test_claim_winning_race_makes_refund_retry_against_receipt(self):
        event = VerifiedAppleNotification("Production", str(uuid4()), "REFUND", 2000, "123",
            self.presented.productId, self.player, 1999, 1900, 100_000, "REFUND_FULL")
        enqueue_verified_notification(self.table, self.client, event=event, now=1500)
        real_client, owner = self.client, self
        class ClaimBeforeFence:
            def transact_write_items(self, **kwargs):
                owner.claim()
                return real_client.transact_write_items(**kwargs)
        key = {"pk": f"apple-notification#Production#{event.notification_id}", "sk": "event"}
        with self.assertRaisesRegex(ApplePurchaseRejected, "UNMATCHED_REFUND_STATE_CONFLICT"):
            process_inbox_item(self.table, ClaimBeforeFence(), event_key=key,
                               expected_environment="Production", now=2500)
        self.assertEqual(process_inbox_item(self.table, self.client, event_key=key,
            expected_environment="Production", now=2500)["outcome"], "APPLIED")
        self.assertEqual(self.wallet()["gem"], 5)


if __name__ == "__main__":
    unittest.main()
