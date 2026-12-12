import sys
import unittest
from pathlib import Path
from unittest.mock import patch

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_notification_history import AppleNotificationHistoryError
from project_s_apple_notification_runner import (AppleNotificationRunnerError, drain_all, recover_next_window,
                                                  _acquire_lease, _release_lease)


@mock_aws
class AppleNotificationRunnerTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = resource.create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="us-east-1")
        self.now = 20_000_000
        self.start = self.now * 1000 - 7_200_000
        self.key = {"pk": "apple-notification-history#Sandbox", "sk": "watermark"}

    def run_history(self, recover, **kwargs):
        return recover_next_window(self.table, self.db, verifier=object(), api_client=object(),
                                   environment="Sandbox", now=self.now, initial_start_ms=self.start,
                                   recover=recover, **kwargs)

    def test_history_advances_only_after_success_and_is_idempotent_across_runs(self):
        calls = []
        def recover(*args, **kw):
            calls.append((kw["start_ms"], kw["end_ms"]))
            return {"seen": 3}
        first = self.run_history(recover)
        second = self.run_history(recover)
        self.assertEqual(first["endMillis"], second["startMillis"])
        self.assertEqual(calls[0][0], self.start)
        self.assertEqual(int(self.table.get_item(Key=self.key)["Item"]["version"]), 2)

    def test_failed_history_does_not_move_the_watermark(self):
        def fail(*args, **kwargs): raise AppleNotificationHistoryError("HISTORY_LOOKUP_UNAVAILABLE")
        with self.assertRaises(AppleNotificationHistoryError):
            self.run_history(fail)
        self.assertNotIn("Item", self.table.get_item(Key=self.key))
        self.run_history(lambda *a, **k: {"seen": 0})
        before = self.table.get_item(Key=self.key)["Item"]
        with self.assertRaises(AppleNotificationHistoryError):
            self.run_history(fail)
        self.assertEqual(self.table.get_item(Key=self.key)["Item"], before)

    def test_overfull_history_window_is_narrowed_before_advancing(self):
        spans = []
        def recover(*args, **kwargs):
            span = kwargs["end_ms"] - kwargs["start_ms"]
            spans.append(span)
            if span > 900_000: raise AppleNotificationHistoryError("HISTORY_PAGE_LIMIT")
            return {"seen": 200}
        result = self.run_history(recover)
        self.assertEqual(spans, [3_600_000, 1_800_000, 900_000])
        self.assertEqual(result["endMillis"] - result["startMillis"], 900_000)

    def test_retention_gap_and_future_watermark_do_not_get_silently_skipped(self):
        for value, code in ((self.now * 1000 - 31 * 86_400_000, "HISTORY_RETENTION_EXCEEDED"),
                            (self.now * 1000 + 1, "HISTORY_WATERMARK_IN_FUTURE")):
            self.table.put_item(Item={**self.key, "nextStartMillis": value, "version": 1})
            with self.assertRaisesRegex(AppleNotificationRunnerError, code):
                self.run_history(lambda *a, **k: {"seen": 0})

    def test_drain_visits_every_shard_and_reports_failed_work(self):
        with patch("project_s_apple_notification_runner.drain_shard") as drain:
            drain.side_effect = lambda *a, **kw: {"visited": 1, "failed": int(kw["shard"] == 4)}
            result = drain_all(self.table, self.db, environment="Production", now=self.now)
        self.assertEqual(result, {"visited": 16, "failed": 1, "shards": 16})

    def test_worker_lease_is_isolated_expires_and_old_owner_cannot_release_new_lease(self):
        first = _acquire_lease(self.table, environment="Production", job="drain", now=self.now)
        self.assertIsNotNone(first)
        self.assertIsNone(_acquire_lease(self.table, environment="Production", job="drain", now=self.now + 1))
        other = _acquire_lease(self.table, environment="Sandbox", job="drain", now=self.now + 1)
        self.assertIsNotNone(other)
        second = _acquire_lease(self.table, environment="Production", job="drain", now=self.now + 331)
        self.assertIsNotNone(second)
        _release_lease(self.table, first)
        self.assertIsNone(_acquire_lease(self.table, environment="Production", job="drain", now=self.now + 332))
        _release_lease(self.table, second)
        self.assertIsNotNone(_acquire_lease(self.table, environment="Production", job="drain", now=self.now + 333))


if __name__ == "__main__":
    unittest.main()
