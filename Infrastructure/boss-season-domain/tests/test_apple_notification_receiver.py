import base64
import json
import sys
import unittest
from pathlib import Path
from types import SimpleNamespace
from uuid import uuid4

import boto3
from appstoreserverlibrary.signed_data_verifier import VerificationException, VerificationStatus
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_notification_receiver import handle_notification


@mock_aws
class AppleNotificationReceiverTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="apple", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.notification_id = str(uuid4())
        self.data = SimpleNamespace(bundleId=LIVE_BUNDLE, appAppleId=6842834484,
                                    environment="Production", signedTransactionInfo="nested")
        self.outer = SimpleNamespace(data=self.data, version="2.0", notificationUUID=self.notification_id,
                                     notificationType="REFUND", signedDate=1000)
        self.transaction = SimpleNamespace(bundleId=LIVE_BUNDLE, environment="Production", transactionId="123",
            productId="projects.ios.gems.handful", appAccountToken=self.player, signedDate=999,
            revocationDate=900, revocationPercentage=40_000, revocationType="REFUND_PRORATED")
        owner = self
        class Verifier:
            def verify_and_decode_notification(self, proof):
                if proof != "outer": raise VerificationException(VerificationStatus.VERIFICATION_FAILURE)
                return owner.outer
            def verify_and_decode_signed_transaction(self, proof):
                if proof != "nested": raise VerificationException(VerificationStatus.VERIFICATION_FAILURE)
                return owner.transaction
        self.verifier = Verifier()

    def receive(self, request=None, client=None, environment="Production"):
        if request is None: request = {"body": json.dumps({"signedPayload": "outer"})}
        return handle_notification(request, verifier=self.verifier, table=self.table, dynamodb=client or self.client,
                                   expected_environment=environment, now=1200)

    def test_valid_signature_is_acknowledged_only_after_atomic_enqueue(self):
        self.assertEqual(self.receive()["statusCode"], 200)
        self.assertEqual(self.receive()["statusCode"], 200)
        self.assertEqual(self.table.scan()["Count"], 2)

    def test_base64_api_gateway_body_is_supported(self):
        data = base64.b64encode(json.dumps({"signedPayload": "outer"}).encode()).decode()
        self.assertEqual(self.receive({"body": data, "isBase64Encoded": True})["statusCode"], 200)

    def test_forged_wrong_environment_and_malformed_payload_never_enqueue(self):
        invalid = [{"body": "{}"}, {"body": "not-json"}, {"body": "!", "isBase64Encoded": True},
                   {"body": json.dumps({"signedPayload": "invalid"})}, {"body": "x" * 200_000}]
        for request in invalid:
            with self.subTest(request=str(request)[:40]):
                self.assertEqual(self.receive(request)["statusCode"], 400)
        self.assertEqual(self.receive(environment="Sandbox")["statusCode"], 400)
        self.data.signedTransactionInfo = "forged"
        self.assertEqual(self.receive()["statusCode"], 400)
        self.assertEqual(self.table.scan()["Count"], 0)

    def test_storage_outage_does_not_acknowledge_or_leak_payload(self):
        class Offline:
            def transact_write_items(self, **kwargs): raise TimeoutError("private-marker")
        response = self.receive(client=Offline())
        self.assertEqual(response["statusCode"], 503)
        self.assertNotIn("private-marker", str(response))
        self.assertEqual(self.table.scan()["Count"], 0)

    def test_missing_queue_on_retry_is_a_retryable_server_error(self):
        self.receive()
        item = self.table.get_item(Key={"pk": "apple-notification#Production#" + self.notification_id,
                                        "sk": "event"})["Item"]
        self.table.delete_item(Key={"pk": item["queuePk"], "sk": item["queueSk"]})
        self.assertEqual(self.receive()["statusCode"], 503)

    def test_retryable_apple_certificate_verification_returns_retryable_error(self):
        class OfflineVerifier:
            def verify_and_decode_notification(self, proof):
                raise VerificationException(VerificationStatus.RETRYABLE_VERIFICATION_FAILURE)
        self.verifier = OfflineVerifier()
        self.assertEqual(self.receive()["statusCode"], 503)
        self.assertEqual(self.table.scan()["Count"], 0)


if __name__ == "__main__":
    unittest.main()
