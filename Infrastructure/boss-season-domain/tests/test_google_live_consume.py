"""Mocked Play + Moto tests for durable consume and crash recovery."""
import copy
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from urllib.parse import unquote
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
import project_s_google_live_consume as consume
import project_s_google_live_iap as live
from project_s_google_live_consume_worker import STATUS_KEY, lambda_handler, run_live_consume_worker
from project_s_google_live_void_worker import run_live_reconciliation


class Response:
    def __init__(self, body=None, status=200): self.body, self.status_code = body, status
    def json(self): return copy.deepcopy(self.body)


class Play:
    def __init__(self, player):
        self.player, self.consumed, self.post_count, self.mode = player, set(), {}, {}
        self.override = {}
    def get(self, url, timeout):
        token = unquote(url.rsplit("/", 1)[1])
        purchase = {"purchaseStateContext": {"purchaseState": "PURCHASED"},
            "obfuscatedExternalAccountId": live.account_id_for_live_player(self.player),
            "productLineItem": [{"productId": "projects.gems.handful", "productOfferDetails": {
                "quantity": 1, "consumptionState": "CONSUMPTION_STATE_CONSUMED" if token in self.consumed
                    else "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        purchase.update(self.override.get(token, {}))
        return Response(purchase)
    def post(self, url, timeout):
        token = unquote(url.rsplit("/", 1)[1].removesuffix(":consume"))
        self.post_count[token] = self.post_count.get(token, 0) + 1
        mode = self.mode.get(token, "ok")
        if mode == "unavailable": return Response(status=503)
        self.consumed.add(token)
        if mode == "lost": raise ConnectionError("simulated lost reply")
        return Response()


@mock_aws
class LiveConsumeTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="consume-test", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.key_id = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "version": 1, "gem": 0})
        self.play = Play(self.player)
        self.credentials = {"type": "external_account"}

    def claim(self, token, now=1000):
        return live.claim_live_google_purchase(self.table, self.db, player_id=self.player, purchase_token=token,
            credentials_config=self.credentials, now=now, kms=self.kms, kms_key_id=self.key_id,
            session_factory=lambda _: self.play)

    def queue(self, token, now=1000):
        key = live._consume_queue_key(live._digest(token), now)
        return self.table.get_item(Key=key, ConsistentRead=True).get("Item")

    def receipt(self, token):
        return self.table.get_item(Key=live._purchase_key(live._digest(token), "receipt"),
                                   ConsistentRead=True).get("Item")

    def process(self, item):
        return consume.consume_queued_purchase(self.table, self.db, queue_item=item, kms=self.kms,
            kms_key_id=self.key_id, credentials_config=self.credentials, now=1001, session_factory=lambda _: self.play)

    def void(self, token, allowed_player_ids=None):
        return live.revoke_live_google_purchase(self.table, self.db,
            voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1000000"}, now=1001,
            allowed_player_ids=allowed_player_ids)

    def test_grant_and_encrypted_outbox_commit_together(self):
        token = "sensitive-purchase-token"
        self.assertEqual(self.claim(token)["gem"], 120)
        item = self.queue(token)
        self.assertNotIn(token.encode(), bytes(item["encryptedToken"]))
        self.assertNotIn(token, repr(self.table.scan()["Items"]))
        self.assertEqual(self.kms.decrypt(KeyId=self.key_id, CiphertextBlob=bytes(item["encryptedToken"]),
            EncryptionContext=live._token_encryption_context(live._digest(token)))["Plaintext"], token.encode())
        with self.assertRaises(Exception):
            self.kms.decrypt(KeyId=self.key_id, CiphertextBlob=bytes(item["encryptedToken"]),
                EncryptionContext=live._token_encryption_context("0" * 64))

    def test_encryption_failure_never_grants_or_persists_token(self):
        with patch.object(self.kms, "encrypt", side_effect=RuntimeError("sensitive-token")):
            with self.assertRaisesRegex(live.LiveGoogleVerificationUnavailable, "^CONSUME_TOKEN_ENCRYPTION_UNAVAILABLE$"):
                self.claim("sensitive-token")
        self.assertIsNone(self.receipt("sensitive-token"))
        self.assertIsNone(self.queue("sensitive-token"))
        wallet = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)

    def test_lost_google_response_is_resolved_without_repeat_post(self):
        self.claim("lost-response")
        item = self.queue("lost-response")
        self.play.mode["lost-response"] = "lost"
        self.assertEqual(self.process(item), "consumed")
        self.assertIsNone(self.queue("lost-response"))
        self.assertEqual(self.receipt("lost-response")["consumeStatus"], "CONSUMED")
        self.assertEqual(self.process(item), "replayed")
        self.assertEqual(self.play.post_count["lost-response"], 1)

    def test_google_failure_retries_and_never_double_grants(self):
        self.claim("retry")
        item = self.queue("retry")
        self.play.mode["retry"] = "unavailable"
        with self.assertRaisesRegex(live.LiveGoogleVerificationUnavailable, "^GOOGLE_CONSUME_UNAVAILABLE$"):
            self.process(item)
        self.assertEqual(self.queue("retry"), item)
        self.play.mode["retry"] = "ok"
        self.assertEqual(self.process(item), "consumed")
        self.assertEqual(self.claim("retry")["gem"], 120)
        self.assertEqual(self.play.post_count["retry"], 2)

    def test_immediate_consume_leaves_durable_retry_and_replay_when_unavailable(self):
        token = "immediate-retry"
        self.play.mode[token] = "unavailable"
        def run():
            return consume.claim_and_consume_live_purchase(self.table, self.db, player_id=self.player,
                purchase_token=token, credentials_config=self.credentials, now=1000, kms=self.kms,
                kms_key_id=self.key_id, session_factory=lambda _: self.play)
        first = run()
        self.assertEqual((first["gem"], first["consumePending"], first["replayed"]), (120, True, False))
        self.assertIsNotNone(self.queue(token))
        self.play.mode[token] = "ok"
        retry = run()
        self.assertEqual((retry["gem"], retry["consumePending"], retry["replayed"]), (120, False, True))
        self.assertIsNone(self.queue(token))
        self.assertEqual(self.receipt(token)["consumeStatus"], "CONSUMED")

    def test_crash_after_google_consume_and_before_db_commit_recovers(self):
        self.claim("crash")
        item = self.queue("crash")
        with patch.object(self.db, "transact_write_items", side_effect=ConnectionError("simulated crash")):
            with self.assertRaises(ConnectionError): self.process(item)
        self.assertIsNotNone(self.queue("crash"))
        self.assertEqual(self.process(item), "consumed")
        self.assertEqual(self.play.post_count["crash"], 1)

    def test_retry_consumes_a_product_removed_from_the_current_catalog(self):
        self.claim("retired-product")
        item = self.queue("retired-product")
        with patch.dict(live.LIVE_PRODUCTS, {}, clear=True):
            self.assertEqual(self.process(item), "consumed")
        self.assertIsNone(self.queue("retired-product"))

    def test_revoked_before_or_during_consume_clears_queue_without_regrant(self):
        self.claim("revoked-before")
        item = self.queue("revoked-before")
        self.void("revoked-before")
        self.assertEqual(self.process(item), "cancelled")
        self.assertNotIn("revoked-before", self.play.post_count)
        self.claim("revoked-race")
        item = self.queue("revoked-race")
        send = self.db.transact_write_items
        raced = []
        def commit(**kwargs):
            if not raced:
                raced.append(True)
                self.void("revoked-race")
            return send(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=commit):
            self.assertEqual(self.process(item), "cancelled")
        self.assertIsNone(self.queue("revoked-race"))
        self.assertEqual(self.receipt("revoked-race")["consumeStatus"], "CANCELLED")
        wallet = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        self.assertEqual(wallet["gem"], 0)

    def test_scoped_void_during_consume_is_cancelled_and_replayed_once(self):
        self.claim("scoped-void-race")
        item = self.queue("scoped-void-race")
        send, raced = self.db.transact_write_items, []
        def commit(**kwargs):
            if not raced:
                raced.append(True)
                self.void("scoped-void-race", allowed_player_ids={self.player})
            return send(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=commit):
            self.assertEqual(self.process(item), "cancelled")
        self.assertEqual(self.void("scoped-void-race", allowed_player_ids={self.player})["status"], "replayed")
        self.assertIsNone(self.queue("scoped-void-race"))
        self.assertEqual(self.receipt("scoped-void-race")["consumeStatus"], "CANCELLED")
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 0)

    def test_account_mismatch_and_swapped_ciphertext_fail_closed(self):
        self.claim("mismatch")
        item = self.queue("mismatch")
        self.play.override["mismatch"] = {"obfuscatedExternalAccountId": "different"}
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "^ACCOUNT_MISMATCH$"): self.process(item)
        del self.play.override["mismatch"]
        # Moto does not enforce KMS KeyId on decrypt. Swap in a ciphertext
        # protected for a different token instead and verify context binding.
        other = "another-token"
        wrong_ciphertext = self.kms.encrypt(KeyId=self.key_id, Plaintext=other.encode(),
            EncryptionContext=live._token_encryption_context(live._digest(other)))["CiphertextBlob"]
        self.table.update_item(Key={"pk": item["pk"], "sk": item["sk"]},
            UpdateExpression="SET encryptedToken = :ciphertext", ExpressionAttributeValues={":ciphertext": wrong_ciphertext})
        item = self.queue("mismatch")
        with self.assertRaisesRegex(live.LiveGoogleVerificationUnavailable, "^CONSUME_TOKEN_DECRYPTION_UNAVAILABLE$"):
            consume.consume_queued_purchase(self.table, self.db, queue_item=item, kms=self.kms,
                kms_key_id=self.key_id, credentials_config=self.credentials, now=1001, session_factory=lambda _: self.play)
        self.assertEqual(self.queue("mismatch"), item)

    def test_batch_continues_after_failure_and_reports_only_counts(self):
        self.claim("good-token")
        self.claim("bad-token")
        self.play.mode["bad-token"] = "unavailable"
        result = consume.process_live_consume_queue(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
            credentials_config=self.credentials, now=1001, session_factory=lambda _: self.play)
        self.assertEqual((result["consumed"], result["failed"]), (1, 1))
        self.assertNotIn("bad-token", repr(result))
        self.assertIsNotNone(self.queue("bad-token"))
        self.assertIsNone(self.queue("good-token"))

    def test_one_worker_recovers_both_package_queues_without_losing_legacy(self):
        with live.live_package_scope(live.LEGACY_PACKAGE):
            self.claim("legacy-package-token")
        with live.live_package_scope(live.CURRENT_PACKAGE):
            self.claim("current-package-token")
        self.assertEqual(self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]["gem"], 240)
        result = run_live_consume_worker(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
            credentials_config=self.credentials, now=1001, session_factory=lambda _: self.play,
            allowed_player_id=self.player, include_current_package=True)
        self.assertEqual(result["consumed"], 2)
        for package, token in ((live.LEGACY_PACKAGE, "legacy-package-token"),
                               (live.CURRENT_PACKAGE, "current-package-token")):
            with live.live_package_scope(package):
                self.assertIsNone(self.queue(token))
                self.assertEqual(self.receipt(token)["consumeStatus"], "CONSUMED")
                self.assertTrue(self.claim(token)["replayed"])

    def test_unready_worker_fails_before_making_external_calls(self):
        env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": "project-s-live-player-state",
               "GOOGLE_CONSUME_RETRY_ENABLED": "true"}
        with patch.dict(os.environ, env, clear=True), \
             patch("project_s_google_live_consume_worker.LIVE_CONSUME_WORKER_READY", False), \
             patch("boto3.client") as client, patch("boto3.resource") as resource:
            with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_CONSUME_WORKER_NOT_READY$"):
                lambda_handler({}, None)
            client.assert_not_called()
            resource.assert_not_called()
        with patch.dict(os.environ, {}, clear=True):
            self.assertEqual(lambda_handler({}, None), {"status": "disabled"})
        with patch.dict(os.environ, {**env, "GOOGLE_CONSUME_INTERNAL_TEST": "true",
                                    "GOOGLE_CONSUME_TEST_PLAYER_ID": self.player}, clear=True), \
             patch("project_s_google_live_consume_worker.LIVE_CONSUME_INTERNAL_TEST_READY", False):
            with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_CONSUME_WORKER_NOT_READY$"):
                lambda_handler({}, None)

    def test_internal_worker_rejects_other_players_without_decryption_or_google_call(self):
        self.claim("unapproved-player-token")
        other = str(uuid4())
        with patch.object(self.kms, "decrypt", side_effect=AssertionError("must not decrypt")):
            with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_CONSUME_WORKER_FAILED$"):
                run_live_consume_worker(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
                    credentials_config=self.credentials, now=1001, allowed_player_id=other,
                    session_factory=lambda _: self.fail("must not call Google"))
        self.assertIsNotNone(self.queue("unapproved-player-token"))
        status = self.table.get_item(Key=STATUS_KEY)["Item"]
        self.assertEqual((status["status"], status["failedCount"]), ("failed", 1))
        result = run_live_consume_worker(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
            credentials_config=self.credentials, now=1002, allowed_player_id=self.player,
            session_factory=lambda _: self.play)
        self.assertEqual(result["consumed"], 1)
        self.assertIsNone(self.queue("unapproved-player-token"))

    def test_two_recovery_players_survive_admission_revocation_but_exclude_third(self):
        self.claim("first-token")
        second, third = str(uuid4()), str(uuid4())
        players = {"first-token": self.play, "second-token": Play(second), "third-token": Play(third)}
        for token, player in (("second-token", second), ("third-token", third)):
            self.table.put_item(Item={"pk": "player#" + player, "sk": "gem-wallet", "version": 1, "gem": 0})
            live.claim_live_google_purchase(self.table, self.db, player_id=player, purchase_token=token,
                credentials_config=self.credentials, now=1000, kms=self.kms, kms_key_id=self.key_id,
                session_factory=lambda _, t=token: players[t])
        # Admission was revoked after the durable grant. Recovery is scoped by
        # the separately maintained player UUID set, not the current approval.
        self.table.put_item(Item={"pk": "google-live-test-approval#" + "b" * 64, "sk": "auth", "status": "REVOKED"})
        class MultiplexPlay:
            def get(_, url, timeout):
                token = unquote(url.rsplit("/", 1)[1])
                return players[token].get(url, timeout)
            def post(_, url, timeout):
                token = unquote(url.rsplit("/", 1)[1].removesuffix(":consume"))
                return players[token].post(url, timeout)
        result = consume.process_live_consume_queue(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
            credentials_config=self.credentials, now=1001, allowed_player_ids={self.player, second},
            session_factory=lambda _: MultiplexPlay())
        self.assertEqual((result["consumed"], result["failed"]), (2, 1))
        self.assertIsNone(self.queue("first-token"))
        self.assertIsNone(self.queue("second-token"))
        self.assertIsNotNone(self.queue("third-token"))
        self.assertEqual(players["third-token"].post_count, {})

    def test_internal_recovery_scope_rejects_empty_duplicates_and_more_than_fifty(self):
        kwargs = dict(kms=self.kms, kms_key_id=self.key_id, credentials_config=self.credentials, now=1001)
        for scope in ([], [self.player, self.player], [str(uuid4()) for _ in range(51)]):
            with self.subTest(scope=scope), self.assertRaises(ValueError):
                consume.process_live_consume_queue(self.table, self.db, allowed_player_ids=scope, **kwargs)

    def test_internal_worker_parses_exact_recovery_set_before_loading_secret(self):
        second = str(uuid4())
        boto3.client("secretsmanager", region_name="ap-northeast-2").create_secret(Name="probe-config", SecretString='{"type":"external_account"}')
        env = {"PROJECT_S_ENVIRONMENT": "live", "TABLE_NAME": "project-s-live-player-state",
               "GOOGLE_CONSUME_RETRY_ENABLED": "true", "GOOGLE_CONSUME_INTERNAL_TEST": "true",
               "GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS": self.player + "," + second,
               "GOOGLE_PLAY_IAP_CONFIG_SECRET_ARN": "probe-config", "GOOGLE_CONSUME_KMS_KEY_ARN": self.key_id,
               "AWS_DEFAULT_REGION": "ap-northeast-2"}
        with patch.dict(os.environ, env, clear=True), \
             patch("project_s_google_live_consume_worker.LIVE_CONSUME_INTERNAL_TEST_READY", True), \
             patch("project_s_google_live_consume_worker.run_live_consume_worker", return_value={"status": "complete"}) as run:
            self.assertEqual(lambda_handler({}, None), {"status": "complete"})
            self.assertEqual(run.call_args.kwargs["allowed_player_ids"], frozenset((self.player, second)))
            max_scope = [self.player] + [str(uuid4()) for _ in range(49)]
            with patch.dict(os.environ, GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS=",".join(max_scope)):
                self.assertEqual(lambda_handler({}, None), {"status": "complete"})
                self.assertEqual(run.call_args.kwargs["allowed_player_ids"], frozenset(max_scope))
            with patch.dict(os.environ, GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS=",".join(max_scope + [str(uuid4())])):
                with self.assertRaisesRegex(RuntimeError, "SCOPE_INVALID"):
                    lambda_handler({}, None)
            with patch.dict(os.environ, GOOGLE_CONSUME_TEST_PLAYER_ID=self.player):
                with self.assertRaisesRegex(RuntimeError, "NOT_READY"):
                    lambda_handler({}, None)
            with patch.dict(os.environ, GOOGLE_CONSUME_TEST_RECOVERY_PLAYER_IDS=self.player + "," + self.player):
                with self.assertRaisesRegex(RuntimeError, "SCOPE_INVALID"):
                    lambda_handler({}, None)

    def test_worker_retries_failures_without_recording_tokens(self):
        self.claim("worker-token")
        self.play.mode["worker-token"] = "unavailable"
        def run(now):
            return run_live_consume_worker(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
                credentials_config=self.credentials, now=now, session_factory=lambda _: self.play)
        with self.assertRaisesRegex(RuntimeError, "^GOOGLE_LIVE_CONSUME_WORKER_FAILED$"):
            run(1001)
        status = self.table.get_item(Key=STATUS_KEY)["Item"]
        self.assertEqual((status["status"], status["failedCount"]), ("failed", 1))
        self.assertNotIn("worker-token", repr(status))
        self.play.mode["worker-token"] = "ok"
        self.assertEqual(run(1002), {"status": "complete", "consumed": 1, "cancelled": 0})
        self.assertIsNone(self.queue("worker-token"))
        self.assertEqual(run(1003)["consumed"], 0)

    def test_worker_lease_blocks_concurrent_invocations(self):
        self.table.put_item(Item={**STATUS_KEY, "leaseOwner": "previous", "leaseUntil": 1100})
        result = run_live_consume_worker(self.table, self.db, kms=self.kms, kms_key_id=self.key_id,
            credentials_config=self.credentials, now=1000, session_factory=lambda _: self.play)
        self.assertEqual(result, {"status": "busy"})

    def test_consumed_purchase_is_reclaimed_once_by_google_void_worker(self):
        token = "end-to-end-void"
        granted = consume.claim_and_consume_live_purchase(self.table, self.db, player_id=self.player,
            purchase_token=token, credentials_config=self.credentials, now=1000, kms=self.kms,
            kms_key_id=self.key_id, session_factory=lambda _: self.play)
        self.assertEqual((granted["gem"], granted["consumePending"]), (120, False))
        class Voids:
            def get(self, url, params, timeout):
                return Response({"voidedPurchases": [{"purchaseToken": token, "voidedTimeMillis": "1000001"}]})
        for now in (1002, 1003):
            result = run_live_reconciliation(self.table, self.db, self.credentials, now=now,
                session_factory=lambda _: Voids())
            self.assertEqual(result["status"], "complete")
        wallet = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})["Item"]
        receipt = self.receipt(token)
        self.assertEqual((wallet["gem"], receipt["status"], receipt["consumeStatus"]), (0, "REVOKED", "CONSUMED"))


if __name__ == "__main__": unittest.main()
