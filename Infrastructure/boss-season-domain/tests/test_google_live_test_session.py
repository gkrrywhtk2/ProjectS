"""Google tester purchase fencing against session and approval races."""
import time
import unittest
from unittest.mock import patch
from uuid import uuid4

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

from project_s_google_live_iap import LiveGooglePurchaseError, _encoded
from project_s_google_live_session import LiveGoogleTestPurchaseDynamo, live_google_purchase_status


@mock_aws
class LiveGoogleTestSessionTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.raw = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.player = str(uuid4())
        self.subject, self.approval, self.token, self.identity = "a" * 64, "b" * 64, "t" * 40, "google-identity"
        self.guard = LiveGoogleTestPurchaseDynamo(self.raw, self.table.name, self.identity, self.player,
                                                  self.subject, self.token, self.approval)
        for row in (
            {**self.guard.mapping_key, "playerId": self.player, "googleSubject": self.subject},
            {**self.guard.session_key, "playerId": self.player, "identityId": self.identity,
             "subject": self.subject, "expiresAt": int(time.time()) + 300},
            {**self.guard.subject_key, "playerId": self.player, "identityId": self.identity,
             "approvedEmailHash": self.approval},
            {**self.guard.approval_key, "status": "ACTIVE"},
            {"pk": "player#" + self.player, "sk": "gem-wallet", "version": 1, "gem": 0},
        ):
            self.table.put_item(Item=row)

    def status(self):
        return live_google_purchase_status(self.table, self.guard, player_id=self.player, purchase_token="test-token")

    def test_valid_google_tester_can_read_and_write_with_fence(self):
        self.assertEqual(self.status(), {"granted": False})
        self.guard.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
            "Item": _encoded({"pk": "test", "sk": "row"})}}])
        self.assertIn("Item", self.table.get_item(Key={"pk": "test", "sk": "row"}))

    def test_rotated_session_rejected_on_atomic_read_and_write(self):
        self.table.update_item(Key=self.guard.session_key, UpdateExpression="SET rotatedTo = :value",
                               ExpressionAttributeValues={":value": "new-session"})
        with self.assertRaises(LiveGooglePurchaseError): self.status()
        with self.assertRaises(ClientError):
            self.guard.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
                "Item": _encoded({"pk": "test", "sk": "row"})}}])
        self.assertNotIn("Item", self.table.get_item(Key={"pk": "test", "sk": "row"}))

    def test_revocation_and_wrong_mapping_fail_closed(self):
        self.table.update_item(Key=self.guard.approval_key, UpdateExpression="SET #s = :v",
                               ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
        with self.assertRaises(LiveGooglePurchaseError): self.status()
        with self.assertRaises(ClientError):
            self.guard.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
                "Item": _encoded({"pk": "test", "sk": "row"})}}])
        self.assertNotIn("Item", self.table.get_item(Key={"pk": "test", "sk": "row"}))

    def test_revocation_between_precheck_and_commit_blocks_write(self):
        original, changed = self.raw.transact_write_items, []
        def revoke_before_commit(**kwargs):
            if not changed:
                changed.append(True)
                self.table.update_item(Key=self.guard.approval_key, UpdateExpression="SET #s = :v",
                    ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":v": "REVOKED"})
            return original(**kwargs)
        with patch.object(self.raw, "transact_write_items", side_effect=revoke_before_commit):
            with self.assertRaises(ClientError):
                self.guard.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
                    "Item": _encoded({"pk": "test", "sk": "row"})}}])
        self.assertTrue(changed)
        self.assertNotIn("Item", self.table.get_item(Key={"pk": "test", "sk": "row"}))

    def test_identity_alone_cannot_substitute_for_session_secret(self):
        impostor = LiveGoogleTestPurchaseDynamo(self.raw, self.table.name, self.identity, self.player,
                                               self.subject, "z" * 40, self.approval)
        with self.assertRaises(LiveGooglePurchaseError):
            live_google_purchase_status(self.table, impostor, player_id=self.player, purchase_token="test-token")
        with self.assertRaises(ClientError):
            impostor.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
                "Item": _encoded({"pk": "test", "sk": "row"})}}])

    def test_changed_withdrawal_epoch_invalidates_existing_session_atomically(self):
        self.table.put_item(Item={**self.guard.withdrawal_key, "withdrawalStatus": "ACTIVE", "sessionEpoch": "new-epoch"})
        with self.assertRaises(LiveGooglePurchaseError): self.status()
        with self.assertRaises(ClientError):
            self.guard.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name,
                "Item": _encoded({"pk": "test", "sk": "row"})}}])
        self.assertNotIn("Item", self.table.get_item(Key={"pk": "test", "sk": "row"}))


if __name__ == "__main__": unittest.main()
