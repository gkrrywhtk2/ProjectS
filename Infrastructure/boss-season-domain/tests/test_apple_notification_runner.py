import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE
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

    def test_late_sandbox_event_is_recovered_without_requeuing_a_processed_event(self):
        initial = self.now * 1000 - 1_200_000
        signed = initial + 600_000
        ids = {"first": str(uuid4()), "late": str(uuid4())}

        class Apple:
            visible = ["first"]

            def get_notification_history(self, token, request):
                proofs = self.visible if request.startDate <= signed < request.endDate else []
                return SimpleNamespace(hasMore=False, notificationHistory=[
                    SimpleNamespace(signedPayload=proof) for proof in proofs])

            def verify_and_decode_notification(self, proof):
                data = SimpleNamespace(bundleId=LIVE_BUNDLE, environment="Sandbox", signedTransactionInfo=None)
                return SimpleNamespace(data=data, notificationUUID=ids[proof], notificationType="TEST",
                                       signedDate=signed, version="2.0")

        apple = Apple()
        def run(offset):
            return recover_next_window(self.table, self.db, verifier=apple, api_client=apple,
                                       environment="Sandbox", now=self.now + offset, initial_start_ms=initial)

        first = run(0)
        self.assertEqual(first["inserted"], 1)
        self.assertEqual(drain_all(self.table, self.db, environment="Sandbox", now=self.now)["visited"], 1)
        apple.visible.append("late")
        second = run(900)
        self.assertEqual((second["lookupStartMillis"], second["startMillis"]), (initial, first["endMillis"]))
        self.assertEqual((second["inserted"], second["replayed"]), (1, 1))
        third = run(1800)
        self.assertEqual(third["lookupStartMillis"], third["startMillis"] - 1_800_000)
        self.assertEqual((third["inserted"], third["replayed"]), (0, 2))
        self.assertEqual(drain_all(self.table, self.db, environment="Sandbox", now=self.now + 1800),
                         {"visited": 1, "failed": 0, "shards": 16})
        self.assertEqual(self.table.get_item(Key=self.key)["Item"]["nextStartMillis"], third["endMillis"])

    def test_overlap_overflow_retries_new_range_then_narrows_without_skipping_forward(self):
        start = self.now * 1000 - 1_200_000
        self.table.put_item(Item={**self.key, "nextStartMillis": start, "version": 1})
        calls = []
        def recover(*args, **kw):
            calls.append((kw["start_ms"], kw["end_ms"]))
            if len(calls) < 3:
                raise AppleNotificationHistoryError("HISTORY_PAGE_LIMIT")
            return {"seen": 1}
        result = self.run_history(recover)
        self.assertEqual(calls, [(start - 1_800_000, start + 900_000), (start, start + 900_000),
                                 (start, start + 450_000)])
        self.assertTrue(result["overlapReduced"])
        self.assertEqual(self.table.get_item(Key=self.key)["Item"]["nextStartMillis"], start + 450_000)

    def test_overlap_failure_keeps_watermark_and_production_uses_original_range(self):
        start = self.now * 1000 - 1_200_000
        def fail(*args, **kw):
            self.assertEqual(kw["start_ms"], start - 1_800_000 if kw["environment"] == "Sandbox" else start)
            raise AppleNotificationHistoryError("HISTORY_LOOKUP_UNAVAILABLE")
        for env in ("Sandbox", "Production"):
            key = {"pk": f"apple-notification-history#{env}", "sk": "watermark"}
            item = {**key, "nextStartMillis": start, "version": 4}
            self.table.put_item(Item=item)
            with self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_LOOKUP_UNAVAILABLE"):
                recover_next_window(self.table, self.db, verifier=None, api_client=None, environment=env,
                                    now=self.now, initial_start_ms=self.start, recover=fail)
            self.assertEqual(self.table.get_item(Key=key)["Item"], item)

    def test_catch_up_limits_total_query_to_one_hour_and_exposes_only_counts(self):
        start = self.now * 1000 - 3_300_000
        self.table.put_item(Item={**self.key, "nextStartMillis": start, "version": 1})
        def recover(*args, **kw):
            self.assertEqual(kw["start_ms"], start - 600_000)
            self.assertEqual(kw["end_ms"] - kw["start_ms"], 3_600_000)
            return {"pages": 1, "seen": 0, "inserted": 0, "replayed": 0, "signedPayload": "private"}
        summary = self.run_history(recover)
        self.assertNotIn("signedPayload", summary)
        self.assertEqual(summary["startMillis"], start)
        self.assertEqual(summary["endMillis"], self.now * 1000 - 300_000)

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
