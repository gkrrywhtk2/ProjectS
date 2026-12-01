"""Exercise unrestricted live consume and void workers against Moto only."""
import json
import os
from pathlib import Path
import sys
import unittest
from uuid import uuid4
from unittest.mock import patch

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "boss-season-domain/python"))
import project_s_google_live_iap as live
import project_s_google_live_consume_worker as consume_worker
import project_s_google_live_void_worker as void_worker
from project_s_google_live_consume import claim_and_consume_live_purchase
from project_s_google_live_iap import account_id_for_live_player

LIVE_TABLE = "project-s-live-player-state"


class Response:
    status_code = 200
    def __init__(self, body=None): self.body = body or {}
    def json(self): return self.body


class FakePlay:
    def __init__(self):
        self.orders = {}
        self.voids = {}
        self.posts = {}

    @staticmethod
    def _token(url):
        return url.rsplit("/tokens/", 1)[-1].split(":", 1)[0]

    def get(self, url, timeout=None, params=None):
        if "/voidedpurchases" in url:
            package = url.split("/applications/", 1)[1].split("/", 1)[0]
            return Response({"voidedPurchases": self.voids.get(package, [])})
        token = self._token(url)
        order = self.orders[token]
        return Response({"purchaseStateContext": {"purchaseState": "PURCHASED"}, "orderId": "GPA.123",
            "obfuscatedExternalAccountId": account_id_for_live_player(order["player"]),
            "productLineItem": [{"productId": order["product"], "productOfferDetails": {
                "quantity": 1, "consumptionState": "CONSUMPTION_STATE_CONSUMED" if token in self.consumed else
                "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]})

    @property
    def consumed(self):
        return {token for token, attempts in self.posts.items() if attempts >= 2}

    def post(self, url, timeout=None):
        token = self._token(url)
        self.posts[token] = self.posts.get(token, 0) + 1
        if self.posts[token] == 1:
            raise OSError("simulated consume outage")
        return Response()


@mock_aws
class LiveGoogleWorkerScopeTests(unittest.TestCase):
    def setUp(self):
        self.env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2")
        self.env.start()
        self.addCleanup(self.env.stop)
        self.dynamodb = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.dynamodb.create_table(TableName=LIVE_TABLE, BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"},
                       {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").Table(LIVE_TABLE)
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.kms_key = self.kms.create_key()["KeyMetadata"]["KeyId"]
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(
            Name="live-play-worker-config", SecretString=json.dumps({"type": "external_account"}))
        self.play = FakePlay()

    def seed_purchase(self, package, player, token):
        self.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "gem": 0, "version": 1})
        self.play.orders[token] = {"player": player, "product": "projects.gems.handful"}
        with live.live_package_scope(package):
            result = claim_and_consume_live_purchase(self.table, self.dynamodb, player_id=player,
                purchase_token=token, credentials_config={"type": "external_account"}, kms=self.kms,
                kms_key_id=self.kms_key, now=1_795_700_000, session_factory=lambda _: self.play,
                allowed_new_products=frozenset(live.LIVE_PRODUCTS))
        self.assertEqual((result["gem"], result["consumeState"]), (120, "PENDING"))
        self.play.voids[package] = [{"purchaseToken": token, "voidedTimeMillis": "1795700000000"}]

    def test_global_workers_retry_and_reconcile_both_packages_for_all_players(self):
        legacy_player, current_player = str(uuid4()), str(uuid4())
        self.seed_purchase(live.LEGACY_PACKAGE, legacy_player, "legacy-pending-token")
        self.seed_purchase(live.CURRENT_PACKAGE, current_player, "current-pending-token")

        consume_env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": LIVE_TABLE,
            "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "live-play-worker-config",
            "GOOGLE_CONSUME_KMS_KEY_ARN": self.kms_key,
            "GOOGLE_CONSUME_RETRY_ENABLED": "true",
            "GOOGLE_CONSUME_INCLUDE_CURRENT_PACKAGE": "true",
            "GOOGLE_CONSUME_INTERNAL_TEST": "false",
            "GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS": ""}
        with patch.dict(os.environ, consume_env), \
                patch("project_s_google_live_consume._google_session", side_effect=lambda *_: self.play):
            consumed = consume_worker.lambda_handler({}, None)
        self.assertEqual((consumed.get("status"), consumed.get("consumed")), ("complete", 2), consumed)
        self.assertEqual(self.play.posts, {"legacy-pending-token": 2, "current-pending-token": 2})
        self.assertTrue(consume_worker.LIVE_CONSUME_WORKER_READY)
        self.assertTrue(void_worker.LIVE_WORKER_READY)

        void_env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": LIVE_TABLE,
            "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "live-play-worker-config",
            "GOOGLE_VOID_RECONCILIATION_ENABLED": "true",
            "GOOGLE_VOID_INCLUDE_CURRENT_PACKAGE": "true",
            "GOOGLE_VOID_INTERNAL_TEST": "false",
            "GOOGLE_VOID_TEST_RECOVERY_PLAYER_IDS": ""}
        with patch.dict(os.environ, void_env), \
                patch("project_s_google_live_iap._google_session", side_effect=lambda *_: self.play):
            reconciled = void_worker.lambda_handler({}, None)
        self.assertEqual((reconciled["status"], reconciled["packages"]), ("complete", 2))
        for player in (legacy_player, current_player):
            wallet = self.table.get_item(Key={"pk": "player#" + player, "sk": "gem-wallet"})["Item"]
            self.assertEqual((wallet["gem"], wallet["version"]), (0, 3))


if __name__ == "__main__": unittest.main()
