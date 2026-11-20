import copy
import sys
import traceback
import unittest
from pathlib import Path
from uuid import uuid4

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_google_iap import (
    DEV_PACKAGE, DEV_PRODUCTS, GooglePurchaseRejected, GoogleVerificationUnavailable,
    account_id_for_player, commit_google_test_grant, commit_google_test_voided_purchase, fetch_google_purchase,
    fetch_google_test_voided_page, reconcile_google_test_voids,
    validate_google_test_consumable, finalize_google_test_cancelled_purchase, google_test_grant_status,
    finalize_google_test_recorded_void,
)
from project_s_account_reset import PLAYER, GuardedDynamo, retired_player_key


def test_purchase(player):
    return {
        "testPurchaseContext": {"fopType": "TEST"},
        "purchaseStateContext": {"purchaseState": "PURCHASED"},
        "obfuscatedExternalAccountId": account_id_for_player(player),
        "productLineItem": [{
            "productId": "projects.gems.handful",
            "productOfferDetails": {"quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"},
        }],
    }


class GoogleVerificationTests(unittest.TestCase):
    def setUp(self):
        self.player = str(uuid4())
        self.purchase = test_purchase(self.player)

    def grant(self, purchase=None, token="test-token"):
        return validate_google_test_consumable(purchase or self.purchase, token, player_id=self.player)

    def test_server_catalog_and_account_id_are_used(self):
        grant = self.grant()
        self.assertEqual((grant.package_name, grant.product_id, grant.gems),
                         (DEV_PACKAGE, "projects.gems.handful", 120))
        self.assertEqual(len(grant.account_id), 64)
        self.assertNotIn(self.player, grant.account_id)
        self.assertEqual(DEV_PRODUCTS, {"projects.gems.handful": 120})

    def test_rejects_real_payment_pending_cancelled_or_wrong_account(self):
        for change, expected in (
            ({"testPurchaseContext": None}, "TEST_CARD_REQUIRED"),
            ({"testPurchaseContext": {"fopType": "FOP_TYPE_UNSPECIFIED"}}, "TEST_CARD_REQUIRED"),
            ({"purchaseStateContext": {"purchaseState": "PENDING"}}, "PAYMENT_PENDING"),
            ({"purchaseStateContext": {"purchaseState": "CANCELLED"}}, "PURCHASE_NOT_COMPLETED"),
            ({"obfuscatedExternalAccountId": account_id_for_player(str(uuid4()))}, "ACCOUNT_MISMATCH"),
            ({"obfuscatedExternalAccountId": None}, "ACCOUNT_MISMATCH"),
        ):
            purchase = copy.deepcopy(self.purchase)
            purchase.update(change)
            with self.subTest(change=change), self.assertRaisesRegex(GooglePurchaseRejected, expected):
                self.grant(purchase)

    def test_rejects_unsupported_product_or_quantity(self):
        for field, value, expected in (
            ("productId", "projects.gems.pouch", "PRODUCT_NOT_SUPPORTED"),
            ("quantity", 2, "QUANTITY_NOT_SUPPORTED"),
            ("quantity", True, "QUANTITY_NOT_SUPPORTED"),
            ("consumptionState", "CONSUMPTION_STATE_UNSPECIFIED", "CONSUMPTION_STATE_INVALID"),
        ):
            purchase = copy.deepcopy(self.purchase)
            line = purchase["productLineItem"][0]
            (line if field == "productId" else line["productOfferDetails"])[field] = value
            with self.subTest(field=field, value=value), self.assertRaisesRegex(GooglePurchaseRejected, expected):
                self.grant(purchase)

    def test_rejects_malformed_or_multiple_line_items_and_invalid_token(self):
        for lines in ([], [self.purchase["productLineItem"][0]] * 2, [None]):
            purchase = {**self.purchase, "productLineItem": lines}
            with self.subTest(lines=lines), self.assertRaises(GooglePurchaseRejected):
                self.grant(purchase)
        for token in ("", "white space", "x" * 4097, "\n"):
            with self.subTest(token_length=len(token)), self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_TOKEN_INVALID"):
                self.grant(token=token)

    def test_google_api_uses_fixed_package_and_classifies_errors_without_leaking_token(self):
        class Response:
            def __init__(self, code): self.status_code = code
            def json(self): return {"ok": True}
        class Session:
            def __init__(self, code): self.code, self.url = code, None
            def get(self, url, timeout):
                self.url = url
                self.timeout = timeout
                return Response(self.code)
        session = Session(200)
        config = {"type": "external_account"}
        self.assertEqual(fetch_google_purchase("secret-token", config, session_factory=lambda _: session), {"ok": True})
        self.assertIn("/applications/" + DEV_PACKAGE + "/", session.url)
        self.assertEqual(session.timeout, (3, 8))
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_NOT_FOUND"):
            fetch_google_purchase("secret-token", config, session_factory=lambda _: Session(404))
        with self.assertRaisesRegex(GoogleVerificationUnavailable, "GOOGLE_VERIFICATION_UNAVAILABLE") as error:
            fetch_google_purchase("secret-token", config, session_factory=lambda _: Session(403))
        self.assertNotIn("secret-token", str(error.exception))
        with self.assertRaisesRegex(GoogleVerificationUnavailable, "GOOGLE_CREDENTIALS_UNAVAILABLE"):
            fetch_google_purchase("secret-token", {"type": "service_account"})

    def test_voided_page_uses_google_session_and_validates_pagination(self):
        class Response:
            status_code = 200
            def json(self): return {"voidedPurchases": [{"purchaseToken": "private"}], "tokenPagination": {"nextPageToken": "next"}}
        class Session:
            def get(self, url, params, timeout):
                self.url, self.params, self.timeout = url, params, timeout
                return Response()
        session = Session()
        entries, next_token = fetch_google_test_voided_page({"type": "external_account"}, page_token="prev", session_factory=lambda _: session)
        self.assertEqual((len(entries), next_token), (1, "next"))
        self.assertIn("/applications/" + DEV_PACKAGE + "/purchases/voidedpurchases", session.url)
        self.assertEqual(session.params["token"], "prev")
        self.assertEqual(session.params["maxResults"], 1000)
        self.assertNotIn("pageSelection.token", session.params)
        self.assertEqual(session.params["includeQuantityBasedPartialRefund"], "true")
        self.assertEqual(session.timeout, (3, 8))
        with self.assertRaisesRegex(GoogleVerificationUnavailable, "GOOGLE_PAGE_TOKEN_INVALID"):
            fetch_google_test_voided_page({"type": "external_account"}, page_token="")

    def test_google_failure_traceback_does_not_leak_purchase_or_page_token(self):
        purchase_secret = "sensitive-purchase-token"
        page_secret = "sensitive-page-token"
        class Session:
            def get(self, url, **kwargs):
                raise ConnectionError(purchase_secret + " " + page_secret + " " + url)
        config = {"type": "external_account"}
        for call in (lambda: fetch_google_purchase(purchase_secret, config, session_factory=lambda _: Session()),
                     lambda: fetch_google_test_voided_page(config, page_token=page_secret, session_factory=lambda _: Session())):
            try:
                call()
            except GoogleVerificationUnavailable as error:
                rendered = "".join(traceback.format_exception(type(error), error, error.__traceback__))
                self.assertNotIn(purchase_secret, rendered)
                self.assertNotIn(page_secret, rendered)
            else:
                self.fail("Expected a sanitized verification error")


@mock_aws
class GoogleCommitTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource("dynamodb", region_name="us-east-1")
        self.table = db.create_table(TableName="purchases", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.player = str(uuid4())
        self.wallet_key = {"pk": "player#" + self.player, "sk": "wallet"}
        self.snapshot_key = {"pk": "player#" + self.player, "sk": "player-snapshot"}
        self.wallet = {**self.wallet_key, "version": 3, "gold": 42, "gem": 100, "createdAt": 1, "updatedAt": 1}
        self.snapshot = {"snapshotVersion": 7, "wallet": {k: self.wallet[k] for k in ("version", "gold", "gem", "createdAt", "updatedAt")},
                         "otherProgress": {"stage": 3}}
        self.table.put_item(Item=self.wallet)
        self.table.put_item(Item={**self.snapshot_key, "snapshotVersion": 7, "snapshot": self.snapshot})
        self.grant = validate_google_test_consumable(test_purchase(self.player), "test-token", player_id=self.player)

    def commit(self, grant=None, version=7, dynamodb=None):
        return commit_google_test_grant(self.table, dynamodb or self.client, player_id=self.player,
            grant=grant or self.grant, expected_snapshot_version=version, now=100)

    def install_guarded_snapshot(self):
        saved = self.table.get_item(Key=self.snapshot_key)["Item"]
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-authority", "mode": "SERVER_OWNED_GEM_TEST_V1"})
        sections = (("profileState", "state"), ("resources", "resource-state"),
                    ("heroes", "hero-state"), ("skills", "skill-state"),
                    ("stages", "stage-state"), ("box", "box-state"), ("runes", "rune-state"))
        for name, sk in sections:
            saved["snapshot"][name] = {"version": 1}
            self.table.put_item(Item={"pk": "player#" + self.player, "sk": sk, "version": 1})
        saved["snapshot"]["profileState"]["profile"] = {"progressionVersion": 1}
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "player-progression", "version": 1})
        self.table.put_item(Item=saved)

    def guarded_commit(self, version=7, client=None):
        return commit_google_test_grant(self.table, client or self.client, player_id=self.player,
            grant=self.grant, expected_snapshot_version=version, now=100, guard_snapshot_aggregates=True)

    def test_guarded_grant_rejects_every_stale_aggregate_without_credit(self):
        self.install_guarded_snapshot()
        for sk in ("state", "resource-state", "hero-state", "skill-state", "stage-state", "box-state", "rune-state", "player-progression"):
            key = {"pk": "player#" + self.player, "sk": sk}
            with self.subTest(aggregate=sk):
                self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
                with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_AGGREGATE_CONFLICT"):
                    self.guarded_commit()
                self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
                self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 1})
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "stage-run", "runId": "separate-run"})
        with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_AGGREGATE_CONFLICT"):
            self.guarded_commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_guarded_grant_and_refund_require_server_authority_marker(self):
        self.install_guarded_snapshot()
        key = {"pk": "player#" + self.player, "sk": "gem-authority"}
        self.table.delete_item(Key=key)
        with self.assertRaisesRegex(GooglePurchaseRejected, "GEM_AUTHORITY_REQUIRED"):
            self.guarded_commit()
        self.table.put_item(Item={**key, "mode": "SERVER_OWNED_GEM_TEST_V1"})
        self.guarded_commit()
        self.table.delete_item(Key=key)
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        with self.assertRaisesRegex(GooglePurchaseRejected, "GEM_AUTHORITY_REQUIRED"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201, guard_snapshot_aggregates=True)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_guarded_grant_fails_closed_if_profile_changes_during_transaction(self):
        self.install_guarded_snapshot()
        table, client = self.table, self.client
        profile_key = {"pk": "player#" + self.player, "sk": "state"}
        class ConcurrentProfile:
            def transact_write_items(self, **kwargs):
                table.update_item(Key=profile_key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            self.guarded_commit(client=ConcurrentProfile())
        self.assertEqual(table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertFalse(any(item.get("sk") == "receipt" for item in table.scan()["Items"]))

    def test_guarded_grant_replay_rejects_stale_or_racing_profile(self):
        self.install_guarded_snapshot()
        self.guarded_commit()
        key = {"pk": "player#" + self.player, "sk": "state"}
        self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
        with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_AGGREGATE_CONFLICT"):
            self.guarded_commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_grant_status_returns_only_authoritatively_validated_snapshot(self):
        self.install_guarded_snapshot()
        self.assertEqual(google_test_grant_status(self.table, self.client, player_id=self.player, purchase_token="test-token"), {"granted": False})
        self.guarded_commit()
        status = google_test_grant_status(self.table, self.client, player_id=self.player, purchase_token="test-token")
        self.assertTrue(status["granted"])
        self.assertFalse(status["revoked"])
        self.assertEqual((status["snapshot"]["snapshotVersion"], status["snapshot"]["wallet"]["gem"]), (8, 220))
        key = {"pk": "player#" + self.player, "sk": "state"}
        self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
        with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_AGGREGATE_CONFLICT"):
            google_test_grant_status(self.table, self.client, player_id=self.player, purchase_token="test-token")

    def test_grant_status_fails_if_profile_changes_during_validation_transaction(self):
        self.install_guarded_snapshot()
        self.guarded_commit()
        table, client = self.table, self.client
        profile_key = {"pk": "player#" + self.player, "sk": "state"}
        class ConcurrentProfile:
            def transact_write_items(self, **kwargs):
                table.update_item(Key=profile_key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            google_test_grant_status(table, ConcurrentProfile(), player_id=self.player, purchase_token="test-token")

    def test_guarded_refund_checks_profile_and_transaction_race(self):
        self.install_guarded_snapshot()
        self.guarded_commit()
        key = {"pk": "player#" + self.player, "sk": "state"}
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
        with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_AGGREGATE_CONFLICT"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201, guard_snapshot_aggregates=True)
        self.table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 1})
        table, client = self.table, self.client
        class ConcurrentProfile:
            def transact_write_items(self, **kwargs):
                table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 2})
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            commit_google_test_voided_purchase(table, ConcurrentProfile(), voided_purchase=voided, now=202, guard_snapshot_aggregates=True)
        self.assertEqual(table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)
        self.assertFalse(any(item.get("revokedAt") for item in table.scan()["Items"]))
        table.update_item(Key=key, UpdateExpression="SET #v = :v", ExpressionAttributeNames={"#v": "version"}, ExpressionAttributeValues={":v": 1})
        self.assertEqual(commit_google_test_voided_purchase(table, client, voided_purchase=voided, now=203, guard_snapshot_aggregates=True)["status"], "revoked")
        self.assertEqual(table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_two_distinct_purchases_and_duplicate_callbacks(self):
        first = self.commit()
        self.assertFalse(first["replayed"])
        self.assertTrue(self.commit()["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)
        self.assertEqual(first["snapshot"]["otherProgress"], {"stage": 3})
        second = validate_google_test_consumable(test_purchase(self.player), "second-token", player_id=self.player)
        self.assertFalse(self.commit(second, version=8)["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 340)

    def test_lost_commit_response_replays_without_duplicate_grant(self):
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError): self.commit(dynamodb=LostResponse())
        self.assertTrue(self.commit()["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_revision_conflict_and_mismatched_wallet_do_not_grant(self):
        with self.assertRaisesRegex(GooglePurchaseRejected, "SNAPSHOT_CONFLICT"):
            self.commit(version=6)
        self.table.update_item(Key=self.wallet_key, UpdateExpression="SET gem = :v", ExpressionAttributeValues={":v": 101})
        with self.assertRaisesRegex(GooglePurchaseRejected, "WALLET_SNAPSHOT_MISMATCH"):
            self.commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 101)

    def test_consumed_without_ledger_is_rejected_but_existing_receipt_replays(self):
        purchase = test_purchase(self.player)
        purchase["productLineItem"][0]["productOfferDetails"]["consumptionState"] = "CONSUMPTION_STATE_CONSUMED"
        consumed = validate_google_test_consumable(purchase, "test-token", player_id=self.player)
        with self.assertRaisesRegex(GooglePurchaseRejected, "CONSUMED_WITHOUT_LEDGER"):
            self.commit(consumed)
        self.commit()
        self.assertTrue(self.commit(consumed)["replayed"])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_same_token_cannot_bind_to_another_game_account(self):
        self.commit()
        other = str(uuid4())
        other_grant = validate_google_test_consumable(test_purchase(other), "test-token", player_id=other)
        with self.assertRaisesRegex(GooglePurchaseRejected, "TRANSACTION_ALREADY_BOUND"):
            commit_google_test_grant(self.table, self.client, player_id=other, grant=other_grant,
                                     expected_snapshot_version=7, now=100)

    def test_retired_account_is_guarded(self):
        self.table.put_item(Item=retired_player_key(self.player))
        PLAYER.set(self.player)
        try:
            with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
                self.commit(dynamodb=GuardedDynamo(self.client, self.table.name))
        finally:
            PLAYER.set(None)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_google_void_debits_once_and_allows_a_negative_balance(self):
        self.commit()
        wallet = self.table.get_item(Key=self.wallet_key)["Item"]
        snapshot_item = self.table.get_item(Key=self.snapshot_key)["Item"]
        wallet["gem"] = snapshot_item["snapshot"]["wallet"]["gem"] = 40
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=snapshot_item)
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        result = commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)
        self.assertEqual(result["status"], "revoked")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], -80)
        saved = self.table.get_item(Key=self.snapshot_key)["Item"]
        self.assertEqual(saved["snapshot"]["wallet"]["gem"], -80)
        self.assertEqual(saved["snapshotVersion"], 9)
        event = self.table.get_item(Key={"pk": "player#" + self.player,
            "sk": "google-iap-refund#snapshot#00000000000000000009"}, ConsistentRead=True)["Item"]
        self.assertEqual((event["fromSnapshotVersion"], event["toSnapshotVersion"],
                          event["fromGem"], event["toGem"], event["gemAdjustment"]), (8, 9, 40, -80, -120))
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=202)["status"], "replayed")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], -80)
        second = validate_google_test_consumable(test_purchase(self.player), "second-token", player_id=self.player)
        self.commit(second, version=9)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 40)

    def test_void_before_grant_remains_unmatched_and_blocks_late_grant(self):
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)["status"], "unmatched")
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=202)["status"], "unmatched")
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertNotIn("test-token", str(self.table.scan()["Items"]))

    def test_void_and_grant_races_choose_one_atomic_outcome(self):
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        table, client = self.table, self.client
        class RefundWins:
            def transact_write_items(self, **kwargs):
                self_result = commit_google_test_voided_purchase(table, client, voided_purchase=voided, now=201)
                assert self_result["status"] == "unmatched"
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit(dynamodb=RefundWins())
        self.assertEqual(table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_unknown_void_lost_response_replays_and_still_blocks_grant(self):
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            commit_google_test_voided_purchase(self.table, LostResponse(), voided_purchase=voided, now=201)
        self.assertEqual(commit_google_test_voided_purchase(self.table, client, voided_purchase=voided, now=202)["status"], "unmatched")
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_final_cancel_fences_grant_and_retries_idempotently(self):
        purchase = test_purchase(self.player)
        purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
        args = dict(player_id=self.player, purchase_token="test-token", purchase=purchase, now=201)
        self.assertEqual(finalize_google_test_cancelled_purchase(self.table, self.client, **args), {"status": "cancelled"})
        self.assertEqual(finalize_google_test_cancelled_purchase(self.table, self.client, **args), {"status": "cancelled"})
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit()
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertNotIn("test-token", str(self.table.scan()["Items"]))

    def test_final_cancel_never_discards_a_grant_that_won_the_race(self):
        purchase = test_purchase(self.player)
        purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
        client, commit = self.client, self.commit
        class GrantWins:
            def transact_write_items(self, **kwargs):
                commit()
                return client.transact_write_items(**kwargs)
        result = finalize_google_test_cancelled_purchase(self.table, GrantWins(), player_id=self.player,
            purchase_token="test-token", purchase=purchase, now=201)
        self.assertEqual(result, {"status": "already_granted"})
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_final_cancel_rejects_pending_or_other_account_without_marker(self):
        for mutation, expected in ((lambda x: x["purchaseStateContext"].update(purchaseState="PENDING"), "PURCHASE_NOT_CANCELLED"),
                                   (lambda x: x.update(obfuscatedExternalAccountId="other"), "ACCOUNT_MISMATCH"),
                                   (lambda x: x.pop("testPurchaseContext"), "TEST_CARD_REQUIRED")):
            purchase = test_purchase(self.player)
            purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
            mutation(purchase)
            with self.subTest(expected=expected), self.assertRaisesRegex(GooglePurchaseRejected, expected):
                finalize_google_test_cancelled_purchase(self.table, self.client, player_id=self.player,
                    purchase_token="test-token", purchase=purchase, now=201)
        self.assertFalse(any(item.get("sk") == "void-before-grant" for item in self.table.scan()["Items"]))

    def test_final_cancel_lost_response_retries_without_enabling_grant(self):
        purchase = test_purchase(self.player)
        purchase["purchaseStateContext"]["purchaseState"] = "CANCELLED"
        args = dict(player_id=self.player, purchase_token="test-token", purchase=purchase, now=201)
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            finalize_google_test_cancelled_purchase(self.table, LostResponse(), **args)
        self.assertEqual(finalize_google_test_cancelled_purchase(self.table, client, **args), {"status": "cancelled"})
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit()

    def test_recorded_void_is_final_only_with_atomic_no_grant_proof(self):
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            finalize_google_test_recorded_void(self.table, self.client, player_id=self.player, grant=self.grant)
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)["status"], "unmatched")
        self.assertEqual(finalize_google_test_recorded_void(self.table, self.client, player_id=self.player, grant=self.grant), {"status": "cancelled"})
        with self.assertRaisesRegex(GooglePurchaseRejected, "PURCHASE_VOIDED"):
            self.commit()

    def test_recorded_void_never_overrides_existing_receipt(self):
        self.commit()
        self.assertEqual(finalize_google_test_recorded_void(self.table, self.client, player_id=self.player, grant=self.grant), {"status": "already_granted"})

    def test_grant_wins_void_marker_race_then_refund_debits_once(self):
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        client, commit = self.client, self.commit
        class GrantWins:
            def transact_write_items(self, **kwargs):
                commit()
                return client.transact_write_items(**kwargs)
        self.assertEqual(commit_google_test_voided_purchase(self.table, GrantWins(), voided_purchase=voided, now=201)["status"], "revoked")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=202)["status"], "replayed")

    def test_refund_uses_original_granted_amount_from_receipt(self):
        self.commit()
        receipts = [item for item in self.table.scan()["Items"] if item.get("sk") == "receipt"]
        receipt = receipts[0]
        receipt["gems"] = 77  # Historical grant amount, independent of today's catalog.
        self.table.put_item(Item=receipt)
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)["status"], "revoked")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 143)
        self.assertEqual(self.table.get_item(Key={"pk": receipt["pk"], "sk": "receipt"})["Item"]["revokedGems"], 77)

    def test_void_rejects_partial_and_mismatched_snapshot(self):
        self.commit()
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        with self.assertRaisesRegex(GooglePurchaseRejected, "PARTIAL_VOID_UNSUPPORTED"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase={**voided, "voidedQuantity": 1}, now=201)
        self.table.update_item(Key=self.wallet_key, UpdateExpression="SET gem = :v", ExpressionAttributeValues={":v": 42})
        with self.assertRaisesRegex(GooglePurchaseRejected, "WALLET_SNAPSHOT_MISMATCH"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 42)

    def test_lost_void_response_replays_without_double_debit(self):
        self.commit()
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        client = self.client
        class LostResponse:
            def transact_write_items(self, **kwargs):
                client.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        with self.assertRaises(TimeoutError):
            commit_google_test_voided_purchase(self.table, LostResponse(), voided_purchase=voided, now=201)
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=202)["status"], "replayed")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_void_refuses_retired_or_withdrawing_account(self):
        self.commit()
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        self.table.put_item(Item=retired_player_key(self.player))
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)
        self.table.delete_item(Key=retired_player_key(self.player))
        self.table.put_item(Item={"pk": "account-withdrawal#" + self.player, "sk": "state", "withdrawalStatus": "PENDING_DELETION"})
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=201)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 220)

    def test_void_retries_when_a_snapshot_save_wins_the_race(self):
        self.commit()
        voided = {"purchaseToken": "test-token", "voidedTimeMillis": "200000"}
        table, client, wallet_key, snapshot_key = self.table, self.client, self.wallet_key, self.snapshot_key
        class ConcurrentSave:
            def transact_write_items(self, **kwargs):
                wallet = table.get_item(Key=wallet_key)["Item"]
                saved = table.get_item(Key=snapshot_key)["Item"]
                wallet["gem"], wallet["version"] = 40, wallet["version"] + 1
                saved["snapshotVersion"] += 1
                saved["snapshot"]["snapshotVersion"] += 1
                saved["snapshot"]["wallet"]["gem"] = 40
                saved["snapshot"]["wallet"]["version"] = wallet["version"]
                table.put_item(Item=wallet)
                table.put_item(Item=saved)
                return client.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, "STATE_CONFLICT"):
            commit_google_test_voided_purchase(self.table, ConcurrentSave(), voided_purchase=voided, now=201)
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 40)
        self.assertEqual(commit_google_test_voided_purchase(self.table, self.client, voided_purchase=voided, now=202)["status"], "revoked")
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], -80)

    def test_reconciliation_fetches_all_pages_and_reports_unknown_receipts(self):
        self.commit()
        class Response:
            status_code = 200
            def __init__(self, body): self.body = body
            def json(self): return self.body
        class Session:
            def get(self, url, params, timeout):
                if "token" not in params:
                    return Response({"voidedPurchases": [{"purchaseToken": "unknown", "voidedTimeMillis": "10"}], "tokenPagination": {"nextPageToken": "next"}})
                return Response({"voidedPurchases": [{"purchaseToken": "test-token", "voidedTimeMillis": "20"}]})
        args = dict(table=self.table, dynamodb=self.client, credentials_config={"type": "external_account"}, now=100, enabled=True, session_factory=lambda _: Session())
        self.assertEqual(reconcile_google_test_voids(**args), {"revoked": 1, "replayed": 0, "unmatched": 1, "pages": 2, "status": "incomplete"})
        self.assertEqual(reconcile_google_test_voids(**args), {"revoked": 0, "replayed": 1, "unmatched": 1, "pages": 2, "status": "incomplete"})
        self.assertEqual(self.table.get_item(Key=self.wallet_key)["Item"]["gem"], 100)

    def test_reconciliation_detects_pagination_loop_without_exposing_token(self):
        class Response:
            status_code = 200
            def json(self): return {"tokenPagination": {"nextPageToken": "sensitive-page-token"}}
        class Session:
            def get(self, url, params, timeout): return Response()
        with self.assertRaisesRegex(GoogleVerificationUnavailable, "GOOGLE_PAGINATION_LOOP") as error:
            reconcile_google_test_voids(self.table, self.client, {"type": "external_account"}, now=100, enabled=True, session_factory=lambda _: Session())
        self.assertNotIn("sensitive-page-token", str(error.exception))

    def test_reconciliation_is_disabled_by_default(self):
        def fail_if_called(_):
            raise AssertionError("Disabled reconciliation must not contact Google")
        self.assertEqual(reconcile_google_test_voids(self.table, self.client, {}, now=100,
                                                    session_factory=fail_if_called), {"status": "disabled"})


if __name__ == "__main__":
    unittest.main()
