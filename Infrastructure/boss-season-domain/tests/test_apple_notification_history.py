import io
import json
import sys
import traceback
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch
from uuid import uuid4

import boto3
from appstoreserverlibrary.api_client import APIException
from moto import mock_aws
from requests import exceptions as request_errors

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_notification_history import AppleNotificationHistoryError, recover_window


@mock_aws
class AppleNotificationHistoryTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="history", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.now = 1_797_000_000
        self.ids = {"one": str(uuid4()), "two": str(uuid4())}
        owner = self
        class Verifier:
            def verify_and_decode_notification(self, proof):
                if proof not in owner.ids: raise ValueError("invalid signed notification")
                data = SimpleNamespace(bundleId=LIVE_BUNDLE, environment="Production", appAppleId=6842834484,
                                       signedTransactionInfo=None)
                return SimpleNamespace(data=data, version="2.0", notificationUUID=owner.ids[proof],
                                       notificationType="TEST", signedDate=owner.now * 1000 - 10)
        self.verifier = Verifier()

    def recover(self, api, **kwargs):
        options = {"verifier": self.verifier, "api_client": api, "environment": "Production",
                   "start_ms": self.now * 1000 - 100_000, "end_ms": self.now * 1000 - 1, "now": self.now}
        options.update(kwargs)
        return recover_window(self.table, self.client, **options)

    def test_pagination_recovers_all_notifications_and_retries_are_idempotent(self):
        class Apple:
            def get_notification_history(self, token, request):
                assert request.startDate < request.endDate
                if token is None:
                    return SimpleNamespace(hasMore=True, paginationToken="next",
                                           notificationHistory=[SimpleNamespace(signedPayload="one")])
                assert token == "next"
                return SimpleNamespace(hasMore=False, paginationToken=None,
                                       notificationHistory=[SimpleNamespace(signedPayload="two")])
        first = self.recover(Apple())
        again = self.recover(Apple())
        self.assertEqual((first["pages"], first["inserted"], first["replayed"]), (2, 2, 0))
        self.assertEqual((again["inserted"], again["replayed"], self.table.scan()["Count"]), (0, 2, 4))

    def test_failed_later_page_never_claims_window_complete(self):
        class OfflineAfterPage:
            def get_notification_history(self, token, request):
                if token is None:
                    return SimpleNamespace(hasMore=True, paginationToken="private-token",
                                           notificationHistory=[SimpleNamespace(signedPayload="one")])
                raise TimeoutError("secret transaction details")
        output = io.StringIO()
        with redirect_stdout(output), self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_LOOKUP_UNAVAILABLE") as error:
            self.recover(OfflineAfterPage())
        logged = json.loads(output.getvalue())
        self.assertEqual((logged["page"], logged["reason"]), (2, "TIMEOUT"))
        self.assertNotIn("private-token", output.getvalue())
        self.assertNotIn("secret", output.getvalue() + "".join(traceback.format_exception(error.exception)))
        self.assertEqual(self.table.scan()["Count"], 2)

    def test_failed_lookup_logs_only_safe_fields_and_still_raises(self):
        cases = [
            (request_errors.ConnectTimeout("secret"), "CONNECT_TIMEOUT", {}),
            (request_errors.ReadTimeout("secret"), "READ_TIMEOUT", {}),
            (request_errors.SSLError("secret"), "TLS", {}),
            (request_errors.ConnectionError("secret"), "CONNECTION", {}),
            (json.JSONDecodeError("secret", "secret", 0), "INVALID_JSON", {}),
            (APIException(500, 5000001, "secret"), "APPLE_HTTP", {"httpStatus": 500, "appleErrorCode": 5000001}),
            (APIException(401, 99999999, "secret"), "APPLE_HTTP", {"httpStatus": 401}),
            (APIException(429), "APPLE_HTTP", {"httpStatus": 429}),
            (RuntimeError("secret"), "OTHER", {}),
        ]
        for failure, reason, details in cases:
            with self.subTest(reason=reason, details=details):
                api = Mock()
                api.get_notification_history.side_effect = failure
                output = io.StringIO()
                with redirect_stdout(output), patch("project_s_apple_notification_history.time.monotonic_ns",
                                                   side_effect=[1_000_000, 8_001_000_000]):
                    with self.assertRaisesRegex(AppleNotificationHistoryError, "^HISTORY_LOOKUP_UNAVAILABLE$") as error:
                        self.recover(api, environment="Sandbox")
                self.assertTrue(error.exception.__suppress_context__)
                self.assertEqual(json.loads(output.getvalue()), {
                    "appleNotificationHistoryLookupFailed": "Sandbox", "page": 1, "elapsedMs": 8000,
                    "startMillis": self.now * 1000 - 100_000, "endMillis": self.now * 1000 - 1,
                    "reason": reason, **details,
                })
                api.get_notification_history.assert_called_once()
        self.assertEqual(self.table.scan()["Count"], 0)

    def test_bad_pagination_and_page_limit_do_not_claim_window_complete(self):
        class Loops:
            def get_notification_history(self, token, request):
                return SimpleNamespace(hasMore=True, paginationToken="same", notificationHistory=[])
        with self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_PAGINATION_INVALID"):
            self.recover(Loops())
        with self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_PAGE_LIMIT"):
            self.recover(Loops(), page_limit=1)

    def test_retention_is_enforced_for_each_environment(self):
        class Unused:
            def get_notification_history(self, token, request):
                raise AssertionError("must reject before network")
        with self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_RETENTION_EXCEEDED"):
            self.recover(Unused(), start_ms=self.now * 1000 - 181 * 86_400_000)
        with self.assertRaisesRegex(AppleNotificationHistoryError, "HISTORY_RETENTION_EXCEEDED"):
            self.recover(Unused(), environment="Sandbox", start_ms=self.now * 1000 - 31 * 86_400_000)

    def test_invalid_signature_does_not_insert_bad_history(self):
        class Apple:
            def get_notification_history(self, token, request):
                return SimpleNamespace(hasMore=False, notificationHistory=[SimpleNamespace(signedPayload="forged")])
        with self.assertRaisesRegex(ValueError, "invalid signed notification"):
            self.recover(Apple())
        self.assertEqual(self.table.scan()["Count"], 0)


if __name__ == "__main__":
    unittest.main()
