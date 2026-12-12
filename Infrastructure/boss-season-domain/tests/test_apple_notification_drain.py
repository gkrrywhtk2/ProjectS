import sys
import unittest
from pathlib import Path

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_notification_drain import AppleNotificationDrainError, drain_shard
from project_s_apple_notification_inbox import VerifiedAppleNotification, enqueue_verified_notification


@mock_aws
class AppleNotificationDrainTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="inbox", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")

    def event(self, n, signed_at):
        return VerifiedAppleNotification("Production", f"00000000-0000-0000-0000-{n:012x}", "TEST",
                                         signed_at, None, None, None, None, None, None, None)

    def enqueue(self, n, signed_at):
        event = self.event(n, signed_at)
        enqueue_verified_notification(self.table, self.client, event=event, now=100)
        return event

    def drain(self, **kwargs):
        return drain_shard(self.table, self.client, environment="Production", shard=0, now=200, **kwargs)

    def status(self, event):
        return self.table.get_item(Key={"pk": f"apple-notification#Production#{event.notification_id}",
                                        "sk": "event"}, ConsistentRead=True)["Item"]["status"]

    def test_failing_old_item_cannot_starve_newer_notification(self):
        first = self.enqueue(1, 1000)
        second = self.enqueue(2, 2000)
        third = self.enqueue(3, 3000)
        from project_s_apple_notification_worker import process_inbox_item
        def processor(table, dynamodb, **kwargs):
            if kwargs["event_key"]["pk"].endswith(first.notification_id):
                raise RuntimeError("private data must not appear in result")
            return process_inbox_item(table, dynamodb, **kwargs)
        first_result = self.drain(limit=1, processor=processor)
        self.assertEqual((first_result["visited"], first_result["failed"]), (1, 1))
        self.assertNotIn("private", str(first_result))
        self.assertEqual(self.drain(limit=1, processor=processor)["failed"], 0)
        self.assertEqual(self.drain(limit=1, processor=processor)["failed"], 0)
        self.assertEqual((self.status(first), self.status(second), self.status(third)),
                         ("PENDING", "PROCESSED", "PROCESSED"))
        # After reaching the end, the remaining old work is visited again.
        retried = False
        for _ in range(4):
            if self.drain(limit=1, processor=processor)["failed"]:
                retried = True
                break
        self.assertEqual(self.status(first), "PENDING")
        self.assertTrue(retried)

    def test_new_notification_inserted_behind_cursor_is_seen_after_wrap(self):
        self.enqueue(2, 2000)
        self.enqueue(3, 3000)
        self.drain(limit=1)
        older = self.enqueue(1, 1000)
        for _ in range(4):
            self.drain(limit=1)
            if self.status(older) == "PROCESSED": break
        self.assertEqual(self.status(older), "PROCESSED")

    def test_invalid_bounds_are_rejected(self):
        for kwargs in ({"shard": -1}, {"shard": 16}, {"limit": 0}, {"limit": 101}):
            args = {"environment": "Production", "shard": 0, "now": 200, **kwargs}
            with self.subTest(args=args), self.assertRaises(AppleNotificationDrainError):
                drain_shard(self.table, self.client, **args)


if __name__ == "__main__":
    unittest.main()
