import sys
import unittest
from dataclasses import replace
from pathlib import Path
from types import SimpleNamespace
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE, make_live_sandbox_verifier
from project_s_apple_notification_inbox import (AppleNotificationRejected, enqueue_verified_notification,
                                                 verify_notification)


class StubVerifier:
    def __init__(self, outer, transaction):
        self.outer = outer
        self.transaction = transaction

    def verify_and_decode_notification(self, proof):
        if proof != "outer":
            raise ValueError("outer signature invalid")
        return self.outer

    def verify_and_decode_signed_transaction(self, proof):
        if proof != "nested":
            raise ValueError("transaction signature invalid")
        return self.transaction


class AppleNotificationVerificationTests(unittest.TestCase):
    def setUp(self):
        self.player = str(uuid4())
        self.data = SimpleNamespace(bundleId=LIVE_BUNDLE, appAppleId=6842834484,
                                    environment="Production", signedTransactionInfo="nested")
        self.outer = SimpleNamespace(data=self.data, version="2.0", notificationUUID=str(uuid4()),
                                     notificationType="REFUND", signedDate=1_797_000_000_000)
        self.transaction = SimpleNamespace(bundleId=LIVE_BUNDLE, environment="Production", transactionId="123",
                                           productId="projects.ios.gems.handful", appAccountToken=self.player,
                                           signedDate=1_796_999_999_000, revocationDate=1_796_999_998_000,
                                           revocationPercentage=40_000, revocationType="REFUND_PRORATED")
        self.verifier = StubVerifier(self.outer, self.transaction)

    def verify(self, proof="outer", environment="Production"):
        return verify_notification(proof, self.verifier, expected_environment=environment)

    def test_refund_retains_verified_facts_without_treating_partial_refund_as_full(self):
        result = self.verify()
        self.assertEqual((result.notification_type, result.transaction_id, result.player_token),
                         ("REFUND", "123", self.player))
        self.assertEqual((result.revocation_percentage, result.revocation_type), (40_000, "REFUND_PRORATED"))

    def test_missing_token_is_preserved_for_manual_receipt_matching(self):
        self.transaction.appAccountToken = None
        self.assertIsNone(self.verify().player_token)

    def test_invalid_outer_or_nested_signatures_fail(self):
        with self.assertRaisesRegex(ValueError, "outer signature invalid"):
            self.verify("bad")
        self.data.signedTransactionInfo = "bad"
        with self.assertRaisesRegex(ValueError, "transaction signature invalid"):
            self.verify()
        cert = Path(__file__).resolve().parents[2] / "apple-iap" / "certificates" / "AppleRootCA-G3.cer"
        with self.assertRaises(Exception):
            verify_notification("eyJhbGciOiJub25lIn0.e30.", make_live_sandbox_verifier(cert),
                                expected_environment="Sandbox")

    def test_environment_bundle_and_apple_id_must_match_both_signed_layers(self):
        for obj, field, bad in ((self.data, "bundleId", "other.app"),
                                (self.data, "environment", "Sandbox"),
                                (self.data, "appAppleId", 1),
                                (self.transaction, "bundleId", "other.app"),
                                (self.transaction, "environment", "Sandbox")):
            with self.subTest(field=field, obj=obj):
                original = getattr(obj, field)
                setattr(obj, field, bad)
                with self.assertRaisesRegex(AppleNotificationRejected, "APP_OR_ENVIRONMENT_MISMATCH"):
                    self.verify()
                setattr(obj, field, original)

    def test_malformed_verified_fields_are_rejected(self):
        for obj, field, bad in ((self.outer, "notificationUUID", "not-a-uuid"),
                                (self.outer, "version", "1.0"),
                                (self.outer, "signedDate", True),
                                (self.transaction, "transactionId", "bad/id"),
                                (self.transaction, "appAccountToken", "bad"),
                                (self.transaction, "revocationDate", -1),
                                (self.transaction, "revocationPercentage", 100_001),
                                (self.transaction, "revocationPercentage", True)):
            with self.subTest(field=field, bad=bad):
                original = getattr(obj, field)
                setattr(obj, field, bad)
                with self.assertRaises(AppleNotificationRejected):
                    self.verify()
                setattr(obj, field, original)

    def test_refund_requires_nested_proof_but_test_notification_does_not(self):
        self.data.signedTransactionInfo = None
        with self.assertRaisesRegex(AppleNotificationRejected, "TRANSACTION_MISSING"):
            self.verify()
        self.outer.notificationType = "TEST"
        self.assertIsNone(self.verify().transaction_id)

    def test_sandbox_cannot_be_misclassified_as_production(self):
        self.data.environment = self.transaction.environment = "Sandbox"
        self.data.appAppleId = None
        with self.assertRaises(AppleNotificationRejected):
            self.verify()
        result = self.verify(environment="Sandbox")
        self.assertEqual(result.environment, "Sandbox")

    def test_new_apple_enum_value_is_preserved_instead_of_silently_lost(self):
        self.outer.notificationType = None
        self.outer.rawNotificationType = "FUTURE_EVENT"
        self.transaction.revocationType = None
        self.transaction.rawRevocationType = "ASSIGNMENT_REVOKE"
        result = self.verify()
        self.assertEqual((result.notification_type, result.revocation_type),
                         ("FUTURE_EVENT", "ASSIGNMENT_REVOKE"))


@mock_aws
class AppleNotificationInboxTests(AppleNotificationVerificationTests):
    def setUp(self):
        super().setUp()
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="inbox", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.event = self.verify()

    def enqueue(self, event=None, client=None):
        return enqueue_verified_notification(self.table, client or self.client, event=event or self.event, now=1234)

    def records(self):
        return self.table.scan()["Items"]

    def test_notification_and_queue_are_written_once_without_raw_proofs(self):
        self.assertFalse(self.enqueue()["replayed"])
        self.assertTrue(self.enqueue()["replayed"])
        rows = self.records()
        self.assertEqual(len(rows), 2)
        inbox = next(row for row in rows if row["sk"] == "event")
        queue = next(row for row in rows if row["sk"] != "event")
        self.assertEqual((inbox["status"], inbox["revocationPercentage"]), ("PENDING", 40_000))
        self.assertEqual(queue["eventPk"], inbox["pk"])
        self.assertNotIn("outer", str(rows))
        self.assertNotIn("nested", str(rows))

    def test_conflicting_uuid_does_not_change_existing_record(self):
        self.enqueue()
        with self.assertRaisesRegex(AppleNotificationRejected, "NOTIFICATION_ID_CONFLICT"):
            self.enqueue(replace(self.event, transaction_id="456"))
        self.assertEqual(len(self.records()), 2)

    def test_lost_response_retries_without_duplicate_work(self):
        real = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                real.transact_write_items(**kwargs)
                raise TimeoutError()
        with self.assertRaises(TimeoutError):
            self.enqueue(client=LostResponse())
        self.assertTrue(self.enqueue()["replayed"])
        self.assertEqual(len(self.records()), 2)

    def test_missing_pending_queue_is_reported_not_acknowledged(self):
        self.enqueue()
        queue = next(row for row in self.records() if row["sk"] != "event")
        self.table.delete_item(Key={"pk": queue["pk"], "sk": queue["sk"]})
        with self.assertRaisesRegex(AppleNotificationRejected, "INBOX_QUEUE_INCONSISTENT"):
            self.enqueue()

    def test_processed_notification_replay_does_not_requeue(self):
        self.enqueue()
        rows = self.records()
        inbox = next(row for row in rows if row["sk"] == "event")
        queue = next(row for row in rows if row["sk"] != "event")
        self.table.update_item(Key={"pk": inbox["pk"], "sk": inbox["sk"]},
                               UpdateExpression="SET #s = :v", ExpressionAttributeNames={"#s": "status"},
                               ExpressionAttributeValues={":v": "PROCESSED"})
        self.table.delete_item(Key={"pk": queue["pk"], "sk": queue["sk"]})
        self.assertTrue(self.enqueue()["replayed"])
        self.assertEqual(len(self.records()), 1)

    def test_same_uuid_in_distinct_apple_environments_is_separate(self):
        self.enqueue()
        sandbox = replace(self.event, environment="Sandbox")
        self.assertFalse(self.enqueue(sandbox)["replayed"])
        self.assertEqual(len(self.records()), 4)


if __name__ == "__main__":
    unittest.main()
