"""Transactional live purchase primitives against Moto, with a fake Play API.

No live route, real credentials, Google Play call, or refund is performed.
"""
import copy
from decimal import Decimal
import json
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

import boto3
from boto3.dynamodb.conditions import Key
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
import project_s_google_live_iap as live
from project_s_google_live_session import live_google_purchase_status


class Response:
    status_code = 200
    def __init__(self, body): self.body = body
    def json(self): return copy.deepcopy(self.body)


class Session:
    def __init__(self, body): self.body, self.urls = body, []
    def get(self, url, timeout):
        self.urls.append(url)
        return Response(self.body)


@mock_aws
class LiveGoogleIapTests(unittest.TestCase):
    def setUp(self):
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="live-ledger-test", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.kms_key_id = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet",
                                  "version": 1, "gem": 0, "createdAt": 1, "updatedAt": 1})
        self.credentials = {"type": "external_account"}

    def purchase(self, product="projects.gems.handful", *, player=None, test=True):
        data = {"purchaseStateContext": {"purchaseState": "PURCHASED"},
                "orderId": "GPA.1234-5678-9012-34567",
                "obfuscatedExternalAccountId": live.account_id_for_live_player(player or self.player),
                "productLineItem": [{"productId": product, "productOfferDetails": {
                    "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        if test: data["testPurchaseContext"] = {"fopType": "TEST"}
        return data

    def claim(self, token, purchase=None, player=None):
        session = Session(purchase or self.purchase())
        result = live.claim_live_google_purchase(self.table, self.db, player_id=player or self.player,
            purchase_token=token, credentials_config=self.credentials, now=1790000000,
            kms=self.kms, kms_key_id=self.kms_key_id,
            session_factory=lambda _: session)
        return result, session

    def void(self, token):
        return live.revoke_live_google_purchase(self.table, self.db,
            voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1790000000000"}, now=1790000001)

    def wallet(self, player=None):
        return self.table.get_item(Key={"pk": "player#" + (player or self.player), "sk": "gem-wallet"},
                                   ConsistentRead=True)["Item"]

    def test_dev_package_reuses_live_ledger_only_for_verified_test_purchases(self):
        with patch.dict(live.os.environ, {"EXPECTED_CLIENT_ENVIRONMENT": "dev",
                                         "GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": "true"}):
            with live.live_package_scope(live.DEV_TEST_PACKAGE):
                result, session = self.claim("dev-parity-test-token")
                self.assertEqual(result["gem"], 120)
                self.assertEqual(self.wallet()["gem"], 120)
                self.assertTrue(any(live.DEV_TEST_PACKAGE in url for url in session.urls))
                replay, _ = self.claim("dev-parity-test-token")
                self.assertTrue(replay["replayed"])
                self.assertEqual(self.wallet()["gem"], 120)
                with self.assertRaisesRegex(live.LiveGooglePurchaseError, "TEST_PURCHASE_REQUIRED"):
                    self.claim("dev-parity-real-token", self.purchase(test=False))
                self.assertEqual(self.wallet()["gem"], 120)

    def test_dev_package_cannot_be_selected_in_live_or_without_explicit_dev_gate(self):
        for environment, enabled in (("live", "true"), ("dev", "false"), ("live", "false")):
            with self.subTest(environment=environment, enabled=enabled):
                with patch.dict(live.os.environ, {"EXPECTED_CLIENT_ENVIRONMENT": environment,
                                                 "GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED": enabled}):
                    with self.assertRaisesRegex(live.LiveGooglePurchaseError, "GOOGLE_LIVE_PACKAGE_INVALID"):
                        with live.live_package_scope(live.DEV_TEST_PACKAGE):
                            self.fail("DEV package scope must be denied")

    def test_no_ads_void_passes_normalized_test_scope_and_keeps_other_players_out(self):
        token = "scope-normalization-no-ads-token"
        with live.live_package_scope(live.CURRENT_PACKAGE):
            digest = live._digest(token)
            self.table.put_item(Item={**live._purchase_key(digest, "receipt"),
                                      "productType": "NON_CONSUMABLE_NO_ADS", "playerId": self.player})
            voided = {"purchaseToken": token, "voidedTimeMillis": "1790000000000"}

            def scoped_revoke(_table, _db, *, allowed_player_ids, **_kwargs):
                return {"status": "in_scope" if self.player in allowed_player_ids else "out_of_scope"}

            with patch("project_s_google_no_ads.revoke_live_no_ads_purchase", side_effect=scoped_revoke):
                own = live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided,
                    now=1790000001, allowed_player_ids=[self.player.upper()])
                other = live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided,
                    now=1790000001, allowed_player_ids=[str(uuid4())])
            self.assertEqual(own["status"], "in_scope")
            self.assertEqual(other["status"], "out_of_scope")

    def test_no_ads_void_retries_and_scope_preserve_entitlement_consistently(self):
        from project_s_google_no_ads import no_ads_entitlement_key
        token = "no-ads-durable-void-token"
        with live.live_package_scope(live.CURRENT_PACKAGE):
            digest = live._digest(token)
            receipt_key = live._purchase_key(digest, "receipt")
            entitlement_key = no_ads_entitlement_key(self.player)
            self.table.put_item(Item={**receipt_key, "productType": "NON_CONSUMABLE_NO_ADS",
                                      "playerId": self.player, "tokenHash": digest, "status": "GRANTED"})
            self.table.put_item(Item={**entitlement_key, "version": 1, "owned": True, "tokenHashes": {digest}})
            voided = {"purchaseToken": token, "voidedTimeMillis": "1790000000000"}
            other = live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided,
                now=1790000001, allowed_player_ids=[str(uuid4())])
            self.assertEqual(other["status"], "out_of_scope")
            self.assertTrue(self.table.get_item(Key=entitlement_key)["Item"]["owned"])
            first = live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided,
                now=1790000001, allowed_player_ids=[self.player.upper()])
            replay = live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided,
                now=1790000002, allowed_player_ids=[self.player])
            self.assertEqual(first["status"], "revoked")
            self.assertEqual(replay["status"], "replayed")
            self.assertFalse(self.table.get_item(Key=entitlement_key)["Item"]["owned"])
            self.assertEqual(self.table.get_item(Key=receipt_key)["Item"]["status"], "REVOKED")

    def test_no_ads_purchase_replay_remains_available_when_checkout_is_closed(self):
        from project_s_google_no_ads import claim_live_no_ads_purchase, NO_ADS_PRODUCT_ID
        token = "verified-no-ads-test-token"
        session = Session(self.purchase(NO_ADS_PRODUCT_ID))
        with live.live_package_scope(live.CURRENT_PACKAGE):
            def claim(candidate, checkout):
                return claim_live_no_ads_purchase(self.table, self.db, player_id=self.player,
                    purchase_token=candidate, credentials_config=self.credentials, now=1790000000,
                    session_factory=lambda _: session, checkout_enabled=checkout)
            first = claim(token, True)
            self.assertTrue(first["owned"])
            self.assertFalse(first["replayed"])
            self.assertTrue(claim(token, False)["replayed"])
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PRODUCT_NOT_ENABLED"):
                claim("unrecorded-no-ads-test-token", False)

    def test_no_ads_restore_never_transfers_another_players_purchase(self):
        from project_s_google_no_ads import claim_live_no_ads_purchase, NO_ADS_PRODUCT_ID, _entitlement
        original = self.player
        friend = str(uuid4())
        session = Session(self.purchase(NO_ADS_PRODUCT_ID, player=original))
        def claim(player, token, restore):
            return claim_live_no_ads_purchase(self.table, self.db, player_id=player,
                purchase_token=token, credentials_config=self.credentials, now=1790000000,
                session_factory=lambda _: session, restore=restore)
        with live.live_package_scope(live.CURRENT_PACKAGE):
            self.assertTrue(claim(original, "original-no-ads-token", False)["owned"])
            self.assertTrue(claim(original, "original-no-ads-token", True)["replayed"])
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "TRANSACTION_ALREADY_BOUND"):
                claim(friend, "original-no-ads-token", True)
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "ACCOUNT_MISMATCH"):
                claim(friend, "unrecorded-no-ads-token", True)
            self.assertTrue(_entitlement(self.table, original)["tokens"])
            self.assertFalse(_entitlement(self.table, friend)["tokens"])

    def test_repeatable_no_ads_purchases_are_scoped_to_each_player(self):
        from project_s_google_no_ads import claim_live_no_ads_purchase, UID_NO_ADS_PRODUCT_ID, _entitlement
        original, friend = self.player, str(uuid4())
        def claim(player, token):
            session = Session(self.purchase(UID_NO_ADS_PRODUCT_ID, player=player))
            return claim_live_no_ads_purchase(self.table, self.db, player_id=player,
                purchase_token=token, credentials_config=self.credentials, now=1790000000,
                session_factory=lambda _: session)
        with live.live_package_scope(live.CURRENT_PACKAGE):
            session = Session(self.purchase(UID_NO_ADS_PRODUCT_ID, player=original))
            self.assertTrue(claim_live_no_ads_purchase(self.table, self.db, player_id=original,
                purchase_token="uid-no-ads-first", credentials_config=self.credentials, now=1790000000,
                session_factory=lambda _: session, checkout_enabled=False)["owned"])
            self.assertTrue(claim_live_no_ads_purchase(self.table, self.db, player_id=original,
                purchase_token="uid-no-ads-first", credentials_config=self.credentials, now=1790000000,
                session_factory=lambda _: session)["replayed"])
            session.body["productLineItem"][0]["productOfferDetails"]["consumptionState"] = "CONSUMPTION_STATE_CONSUMED"
            self.assertTrue(claim_live_no_ads_purchase(self.table, self.db, player_id=original,
                purchase_token="uid-no-ads-first", credentials_config=self.credentials, now=1790000000,
                session_factory=lambda _: session)["replayed"])
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "NON_CONSUMABLE_ALREADY_CONSUMED"):
                claim_live_no_ads_purchase(self.table, self.db, player_id=original,
                    purchase_token="unrecorded-consumed", credentials_config=self.credentials, now=1790000000,
                    session_factory=lambda _: session)
            self.assertFalse(_entitlement(self.table, friend)["tokens"])
            self.assertTrue(claim(friend, "uid-no-ads-second")["owned"])
            self.assertTrue(_entitlement(self.table, original)["tokens"])
            self.assertTrue(_entitlement(self.table, friend)["tokens"])
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "TRANSACTION_ALREADY_BOUND"):
                claim(friend, "uid-no-ads-first")
            from project_s_google_no_ads import revoke_live_no_ads_purchase
            revoke_live_no_ads_purchase(self.table, self.db,
                voided_purchase={"purchaseToken": "uid-no-ads-second", "voidedTimeMillis": "1790000001000"},
                now=1790000002)
            self.assertTrue(_entitlement(self.table, original)["tokens"])
            self.assertFalse(_entitlement(self.table, friend)["tokens"])

    def test_no_ads_fractional_version_is_rejected(self):
        from project_s_google_no_ads import _entitlement, no_ads_entitlement_key
        self.table.put_item(Item={**no_ads_entitlement_key(self.player), "version": Decimal("1.5"), "owned": False})
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "NO_ADS_ENTITLEMENT_INVALID"):
            _entitlement(self.table, self.player)

    def test_two_packages_keep_grant_replay_and_refund_independent(self):
        token = "same-token-for-package-isolation-test"
        with live.live_package_scope(live.LEGACY_PACKAGE):
            old, old_play = self.claim(token)
            self.assertEqual(old["gem"], 120)
            self.assertIn("/applications/" + live.LEGACY_PACKAGE + "/", old_play.urls[0])
        with live.live_package_scope(live.CURRENT_PACKAGE):
            new, new_play = self.claim(token)
            self.assertEqual(new["gem"], 240)
            self.assertIn("/applications/" + live.CURRENT_PACKAGE + "/", new_play.urls[0])
            self.assertEqual(self.claim(token)[0]["gem"], 240)
            self.assertEqual(self.void(token)["gem"], 120)
        with live.live_package_scope(live.LEGACY_PACKAGE):
            self.assertEqual(self.claim(token)[0]["gem"], 120)
            self.assertEqual(self.void(token)["gem"], 0)
        self.assertEqual(len(self.table.query(KeyConditionExpression=Key("pk").eq("player#" + self.player)
            & Key("sk").begins_with("google-purchase#"))["Items"]), 2)

    def test_package_scope_restores_after_failure_and_rejects_unknown(self):
        original = live.selected_live_package()
        with self.assertRaises(RuntimeError):
            with live.live_package_scope(live.CURRENT_PACKAGE):
                raise RuntimeError("simulated error")
        self.assertEqual(live.selected_live_package(), original)
        for package in (None, [], "com.example.unknown"):
            with self.subTest(package=package), self.assertRaises(live.LiveGooglePurchaseError):
                with live.live_package_scope(package):
                    self.fail("unknown package accepted")

    def test_all_five_products_grant_once_and_refund_original_amount(self):
        balance = 0
        tokens = []
        for index, (product, gems) in enumerate(live.LIVE_PRODUCTS.items()):
            token = "live-token-" + str(index)
            result, session = self.claim(token, self.purchase(product, test=index % 2 == 0))
            balance += gems
            self.assertEqual((result["productId"], result["gems"], result["gem"]), (product, gems, balance))
            self.assertIn("/applications/" + live.LIVE_PACKAGE + "/purchases/productsv2/", session.urls[0])
            replay, session = self.claim(token)
            self.assertTrue(replay["replayed"])
            self.assertEqual(replay["gem"], balance)
            self.assertEqual(session.urls, [])  # The ledger proves a retry; no extra Play call.
            tokens.append((token, gems))
        rows = self.table.scan()["Items"]
        self.assertFalse(any(token in repr(rows) for token, _ in tokens))
        history = self.table.query(KeyConditionExpression=Key("pk").eq("player#" + self.player)
            & Key("sk").begins_with("google-purchase#"), ConsistentRead=True)["Items"]
        self.assertEqual(len(history), 5)
        self.assertTrue(all(item["status"] == "GRANTED" and item["orderId"] == "GPA.1234-5678-9012-34567"
                            for item in history))
        for token, gems in reversed(tokens):
            result = self.void(token)
            balance -= gems
            self.assertEqual((result["status"], result["gem"]), ("revoked", balance))
            self.assertEqual(self.void(token)["status"], "replayed")
        self.assertEqual(self.wallet()["gem"], 0)
        history = self.table.query(KeyConditionExpression=Key("pk").eq("player#" + self.player)
            & Key("sk").begins_with("google-purchase#"), ConsistentRead=True)["Items"]
        self.assertTrue(all(item["status"] == "REVOKED" for item in history))

    def test_only_verified_complete_single_item_for_bound_account_can_grant(self):
        variations = []
        def change(function, expected):
            value = self.purchase()
            function(value)
            variations.append((value, expected))
        change(lambda p: p["purchaseStateContext"].update(purchaseState="PENDING"), "PAYMENT_PENDING")
        change(lambda p: p["purchaseStateContext"].update(purchaseState="CANCELLED"), "PURCHASE_NOT_COMPLETED")
        change(lambda p: p.update(obfuscatedExternalAccountId="other"), "ACCOUNT_MISMATCH")
        change(lambda p: p.update(testPurchaseContext={"fopType": "FOP_TYPE_UNSPECIFIED"}), "TEST_PURCHASE_INVALID")
        change(lambda p: p.update(orderId="GPA.123\ninvalid"), "ORDER_ID_INVALID")
        change(lambda p: p["productLineItem"][0].update(productId="unknown"), "PRODUCT_NOT_SUPPORTED")
        change(lambda p: p["productLineItem"][0]["productOfferDetails"].update(quantity=2), "QUANTITY_NOT_SUPPORTED")
        change(lambda p: p["productLineItem"][0]["productOfferDetails"].update(quantity=True), "QUANTITY_NOT_SUPPORTED")
        change(lambda p: p["productLineItem"][0]["productOfferDetails"].update(refundableQuantity=0), "PURCHASE_REFUNDED")
        change(lambda p: p["productLineItem"][0]["productOfferDetails"].update(
            consumptionState="CONSUMPTION_STATE_CONSUMED"), "CONSUMED_WITHOUT_LEDGER")
        change(lambda p: p["productLineItem"].append(copy.deepcopy(p["productLineItem"][0])), "PRODUCT_NOT_SUPPORTED")
        for index, (purchase, expected) in enumerate(variations):
            with self.subTest(expected=expected), self.assertRaises(live.LiveGooglePurchaseError) as caught:
                self.claim("invalid-" + str(index), purchase)
            self.assertEqual(str(caught.exception), expected)
        self.assertEqual(self.wallet()["gem"], 0)

    def test_cross_account_token_cannot_be_claimed(self):
        self.claim("already-bound")
        other = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + other, "sk": "gem-wallet", "version": 1, "gem": 0})
        with self.assertRaises(live.LiveGooglePurchaseError) as caught:
            self.claim("already-bound", player=other)
        self.assertEqual(str(caught.exception), "TRANSACTION_ALREADY_BOUND")
        self.assertEqual((self.wallet()["gem"], self.wallet(other)["gem"]), (120, 0))

    def test_lost_reply_replays_committed_receipt_without_google_or_double_grant(self):
        send = self.db.transact_write_items
        def lost(**kwargs):
            send(**kwargs)
            raise ConnectionError("simulated reply loss")
        with patch.object(self.db, "transact_write_items", side_effect=lost):
            with self.assertRaises(ConnectionError):
                self.claim("lost-reply")
        replayed, session = self.claim("lost-reply")
        self.assertTrue(replayed["replayed"])
        self.assertEqual((replayed["gem"], self.wallet()["gem"]), (120, 120))
        self.assertEqual(session.urls, [])

    def test_void_after_spend_can_create_debt_and_replays(self):
        self.claim("spent-purchase")
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
            UpdateExpression="SET gem = :gem, #v = :version", ExpressionAttributeNames={"#v": "version"},
            ExpressionAttributeValues={":gem": 20, ":version": 3})
        with patch.dict(live.LIVE_PRODUCTS, {"projects.gems.handful": 999}):
            revoked = self.void("spent-purchase")
        self.assertEqual((revoked["gems"], revoked["gem"]), (120, -100))
        self.assertEqual(self.void("spent-purchase")["status"], "replayed")
        replay, _ = self.claim("spent-purchase")
        self.assertTrue(replay["revoked"])
        self.assertEqual(replay["gem"], -100)

    def test_discontinued_product_receipt_can_still_be_refunded_and_replayed(self):
        self.claim("discontinued")
        with patch.dict(live.LIVE_PRODUCTS, {}, clear=True):
            self.assertEqual(self.void("discontinued")["gem"], 0)
            replay, session = self.claim("discontinued")
            self.assertEqual((replay["revoked"], replay["gems"], session.urls), (True, 120, []))

    def test_void_before_grant_and_racing_void_block_a_stale_purchase(self):
        send = self.db.transact_write_items
        raced = []
        def commit(**kwargs):
            items = kwargs["TransactItems"]
            if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "receipt" for item in items):
                raced.append(None)
                raced[0] = self.void("racing")
            return send(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=commit):
            with self.assertRaises(live.LiveGooglePurchaseError) as caught:
                self.claim("racing")
        self.assertEqual(str(caught.exception), "PURCHASE_VOIDED")
        self.assertEqual(raced[0]["status"], "pending_match")
        self.assertEqual(self.void("racing")["status"], "pending_match")
        self.assertEqual(self.wallet()["gem"], 0)

    def test_grant_wins_void_race_and_refund_is_applied_once(self):
        send = self.db.transact_write_items
        raced = []
        def commit(**kwargs):
            items = kwargs["TransactItems"]
            if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "void" for item in items):
                raced.append(None)
                raced[0], _ = self.claim("grant-wins")
            return send(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=commit):
            revoked = self.void("grant-wins")
        self.assertEqual(raced[0]["gem"], 120)
        self.assertEqual((revoked["status"], revoked["gem"]), ("revoked", 0))
        self.assertEqual(self.void("grant-wins")["status"], "replayed")

    def test_invalid_void_and_missing_wallet_fail_without_changing_receipt(self):
        self.claim("bad-void")
        for voided in ({"purchaseToken": "bad-void", "voidedTimeMillis": "1", "voidedQuantity": 2},
                       {"purchaseToken": "bad-void", "voidedTimeMillis": "invalid"}):
            with self.assertRaises(live.LiveGooglePurchaseError):
                live.revoke_live_google_purchase(self.table, self.db, voided_purchase=voided, now=1790000001)
        self.assertEqual(self.wallet()["gem"], 120)
        self.table.delete_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})
        with self.assertRaises(live.LiveGooglePurchaseError):
            self.void("bad-void")
        receipt = self.table.get_item(Key=live._purchase_key(live._digest("bad-void"), "receipt"))["Item"]
        self.assertEqual(receipt["status"], "GRANTED")

    def test_claim_cannot_race_account_retirement_or_withdrawal(self):
        for kind in ("retired", "withdrawal"):
            with self.subTest(kind=kind):
                token = "lifecycle-claim-" + kind
                blocker = ({"pk": "retired-player#" + self.player, "sk": "reset"} if kind == "retired" else
                           {"pk": "account-withdrawal#" + self.player, "sk": "state", "withdrawalStatus": "PENDING_DELETION"})
                send = self.db.transact_write_items
                inserted = []
                def race(**kwargs):
                    if not inserted:
                        self.table.put_item(Item=blocker)
                        inserted.append(True)
                    return send(**kwargs)
                with patch.object(self.db, "transact_write_items", side_effect=race):
                    with self.assertRaises(live.LiveGooglePurchaseError) as caught:
                        self.claim(token)
                self.assertEqual(str(caught.exception), "ACCOUNT_INACTIVE")
                self.assertEqual(self.wallet()["gem"], 0)
                self.assertNotIn("Item", self.table.get_item(Key=live._purchase_key(live._digest(token), "receipt")))
                self.table.delete_item(Key={"pk": blocker["pk"], "sk": blocker["sk"]})
                self.assertEqual(self.claim(token)[0]["gem"], 120)
                self.void(token)

    def test_refund_waits_if_account_becomes_inactive_before_commit(self):
        self.claim("lifecycle-refund")
        send = self.db.transact_write_items
        inserted = []
        def race(**kwargs):
            if not inserted:
                self.table.put_item(Item={"pk": "account-withdrawal#" + self.player, "sk": "state",
                                          "withdrawalStatus": "PENDING_DELETION"})
                inserted.append(True)
            return send(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=race):
            with self.assertRaises(live.LiveGooglePurchaseError) as caught:
                self.void("lifecycle-refund")
        self.assertEqual(str(caught.exception), "ACCOUNT_INACTIVE")
        self.assertEqual(self.wallet()["gem"], 120)
        receipt_key = live._purchase_key(live._digest("lifecycle-refund"), "receipt")
        self.assertEqual(self.table.get_item(Key=receipt_key)["Item"]["status"], "GRANTED")
        self.table.update_item(Key={"pk": "account-withdrawal#" + self.player, "sk": "state"},
            UpdateExpression="SET withdrawalStatus = :active", ExpressionAttributeValues={":active": "ACTIVE"})
        self.assertEqual(self.void("lifecycle-refund")["gem"], 0)

    def test_google_approved_voids_are_paginated_reconciled_and_replayed(self):
        self.claim("void-page-1")
        self.claim("void-page-2")
        first = {"purchaseToken": "void-page-1", "voidedTimeMillis": "1790000000000"}
        second = {"purchaseToken": "void-page-2", "voidedTimeMillis": "1790000000100"}
        class VoidSession:
            def __init__(self): self.requests = []
            def get(self, url, params, timeout):
                self.requests.append((url, copy.deepcopy(params)))
                return Response({"voidedPurchases": [second]} if params.get("token") else {
                    "voidedPurchases": [first], "tokenPagination": {"nextPageToken": "page-2"}})
        session = VoidSession()
        for attempt in range(2):
            result = live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1790000002,
                enabled=True, session_factory=lambda _: session)
            self.assertEqual((result["status"], result["pages"], result["revoked"], result["replayed"]),
                             ("complete", 2, 2 if attempt == 0 else 0, 0 if attempt == 0 else 2))
        self.assertEqual(self.wallet()["gem"], 0)
        self.assertTrue(all(live.LIVE_PACKAGE + "/purchases/voidedpurchases" in url for url, _ in session.requests))
        self.assertEqual(session.requests[1][1]["token"], "page-2")
        self.assertEqual(session.requests[0][1]["maxResults"], 1000)
        self.assertNotIn("pageSelection.token", session.requests[1][1])

    def test_unmatched_void_fences_late_grant_and_reports_incomplete(self):
        class VoidSession:
            def get(self, url, params, timeout):
                return Response({"voidedPurchases": [{"purchaseToken": "unknown-void",
                                                      "voidedTimeMillis": "1790000000000"}]})
        result = live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1790000002,
            enabled=True, session_factory=lambda _: VoidSession())
        self.assertEqual((result["status"], result["unmatched"]), ("incomplete", 1))
        with self.assertRaises(live.LiveGooglePurchaseError) as caught:
            self.claim("unknown-void")
        self.assertEqual(str(caught.exception), "PURCHASE_VOIDED")
        self.assertEqual(self.wallet()["gem"], 0)

    def test_scoped_void_reverses_only_allowed_player_and_reports_other(self):
        self.claim("scoped-one")
        outside = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + outside, "sk": "gem-wallet", "version": 1, "gem": 0})
        self.claim("outside-one", self.purchase(player=outside), player=outside)
        entries = [{"purchaseToken": "scoped-one", "voidedTimeMillis": "1790000000000"},
                   {"purchaseToken": "outside-one", "voidedTimeMillis": "1790000000000"}]
        class Voids:
            def get(_, url, params, timeout): return Response({"voidedPurchases": entries})
        result = live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1790000002,
            enabled=True, allowed_player_ids={self.player}, session_factory=lambda _: Voids())
        self.assertEqual((result["status"], result["revoked"], result["out_of_scope"]), ("incomplete", 1, 1))
        self.assertEqual((self.wallet()["gem"], self.wallet(outside)["gem"]), (0, 120))
        self.assertEqual(self.table.get_item(Key=live._purchase_key(live._digest("outside-one"), "receipt"))["Item"]["status"], "GRANTED")

    def test_unmatched_scoped_void_blocks_only_test_claim_and_can_be_resolved(self):
        token = "unknown-scoped-token"
        entry = {"purchaseToken": token, "voidedTimeMillis": "1790000000000"}
        for _ in range(2):
            self.assertEqual(live.revoke_live_google_purchase(self.table, self.db, voided_purchase=entry,
                now=1790000001, allowed_player_ids={self.player})["status"], "pending_match")
        scoped_key = live._test_void_key(live._digest(token))
        pending = self.table.get_item(Key=scoped_key)["Item"]
        self.assertEqual(pending["status"], "PENDING_MATCH")
        self.assertNotIn(token, repr(pending))
        self.assertEqual(live_google_purchase_status(self.table, self.db, player_id=self.player,
            purchase_token=token, include_test_void=True), {"granted": False, "revoked": True})
        self.assertNotIn("Item", self.table.get_item(Key=live._purchase_key(live._digest(token), "void")))
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
            live.claim_live_google_purchase(self.table, self.db, player_id=self.player, purchase_token=token,
                credentials_config=self.credentials, now=1790000000, kms=self.kms, kms_key_id=self.kms_key_id,
                session_factory=lambda _: Session(self.purchase()), guard_test_void=True)
        self.assertEqual(self.wallet()["gem"], 0)
        # An older, non-test flow is not changed by the test-only tombstone.
        self.claim(token)
        self.assertEqual(live.revoke_live_google_purchase(self.table, self.db, voided_purchase=entry,
            now=1790000002, allowed_player_ids={self.player})["status"], "revoked")
        self.assertEqual(self.table.get_item(Key=scoped_key)["Item"]["status"], "RESOLVED")
        self.assertEqual(self.wallet()["gem"], 0)
        self.assertTrue(live_google_purchase_status(self.table, self.db, player_id=self.player,
            purchase_token=token, include_test_void=True)["revoked"])
        self.assertEqual(live.revoke_live_google_purchase(self.table, self.db, voided_purchase=entry,
            now=1790000003, allowed_player_ids={self.player})["status"], "replayed")

    def test_scoped_void_and_test_grant_race_never_double_credit(self):
        token = "scoped-race-token"
        entry = {"purchaseToken": token, "voidedTimeMillis": "1790000000000"}
        original, changed = self.db.transact_write_items, []
        def void_before_grant(**kwargs):
            if not changed and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "receipt"
                                   for item in kwargs["TransactItems"]):
                changed.append(True)
                live.revoke_live_google_purchase(self.table, self.db, voided_purchase=entry, now=1790000001,
                                                 allowed_player_ids={self.player})
            return original(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=void_before_grant):
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
                live.claim_live_google_purchase(self.table, self.db, player_id=self.player, purchase_token=token,
                    credentials_config=self.credentials, now=1790000000, kms=self.kms, kms_key_id=self.kms_key_id,
                    session_factory=lambda _: Session(self.purchase()), guard_test_void=True)
        self.assertTrue(changed)
        self.assertEqual(self.wallet()["gem"], 0)

    def test_scoped_replay_never_ignores_pending_void_from_legacy_claim_race(self):
        token = "mixed-scope-race"
        entry = {"purchaseToken": token, "voidedTimeMillis": "1790000000000"}
        original, changed = self.db.transact_write_items, []
        def race(**kwargs):
            if not changed and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "receipt"
                                   for item in kwargs["TransactItems"]):
                changed.append(True)
                live.revoke_live_google_purchase(self.table, self.db, voided_purchase=entry, now=1790000001,
                                                 allowed_player_ids={self.player})
                self.claim(token)
            return original(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=race):
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PURCHASE_VOIDED"):
                live.claim_live_google_purchase(self.table, self.db, player_id=self.player, purchase_token=token,
                    credentials_config=self.credentials, now=1790000000, kms=self.kms, kms_key_id=self.kms_key_id,
                    session_factory=lambda _: Session(self.purchase()), guard_test_void=True)
        self.assertTrue(changed)
        self.assertEqual(self.wallet()["gem"], 120)
        self.assertEqual(self.table.get_item(Key=live._test_void_key(live._digest(token)))["Item"]["status"], "PENDING_MATCH")

    def test_disabled_or_broken_pagination_never_claims_a_complete_scan(self):
        self.assertEqual(live.reconcile_live_google_voids(self.table, self.db, {}, now=1), {"status": "disabled"})
        class LoopSession:
            def get(self, url, params, timeout):
                return Response({"voidedPurchases": [], "tokenPagination": {"nextPageToken": "same"}})
        with self.assertRaises(live.LiveGoogleVerificationUnavailable) as caught:
            live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1,
                enabled=True, session_factory=lambda _: LoopSession())
        self.assertEqual(str(caught.exception), "GOOGLE_PAGINATION_LOOP")

    def test_incomplete_page_without_continuation_is_not_marked_complete(self):
        class IncompleteSession:
            def get(self, url, params, timeout):
                return Response({"voidedPurchases": [], "pageInfo": {"startIndex": 0, "totalResults": 2}})
        with self.assertRaises(live.LiveGoogleVerificationUnavailable) as caught:
            live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1,
                enabled=True, session_factory=lambda _: IncompleteSession())
        self.assertEqual(str(caught.exception), "GOOGLE_PAGINATION_INCOMPLETE")

    def test_page_requests_are_paced_below_google_short_window_quota(self):
        from project_s_google_iap import _GoogleVoidPagePacer
        now, seen = [0.0], []
        def sleep(seconds): now[0] += seconds
        class Pages:
            def get(self, url, params, timeout):
                seen.append(now[0])
                count = len(seen)
                return Response({"voidedPurchases": [], **({"tokenPagination": {"nextPageToken": str(count)}}
                                  if count < 3 else {})})
        result = live.reconcile_live_google_voids(self.table, self.db, self.credentials, now=1,
            enabled=True, session_factory=lambda _: Pages(),
            page_pacer=_GoogleVoidPagePacer(clock=lambda: now[0], sleeper=sleep))
        self.assertEqual(result["pages"], 3)
        self.assertGreaterEqual(seen[1] - seen[0], 1.1)
        self.assertGreaterEqual(seen[2] - seen[1], 1.1)


if __name__ == "__main__":
    unittest.main()
