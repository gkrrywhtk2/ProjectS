"""Ad-free purchase validation; does not contact Google or grant entitlements."""
import copy
import sys
import unittest
from pathlib import Path
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
import project_s_google_live_iap as live
from project_s_google_no_ads import NO_ADS_PRODUCT_ID, UID_NO_ADS_PRODUCT_ID, fetch_and_validate_no_ads_purchase, validate_no_ads_purchase


class NoAdsValidationTests(unittest.TestCase):
    def setUp(self):
        self.player = str(uuid4())
        self.purchase = {
            "purchaseStateContext": {"purchaseState": "PURCHASED"},
            "obfuscatedExternalAccountId": live.account_id_for_live_player(self.player),
            "productLineItem": [{"productId": NO_ADS_PRODUCT_ID, "productOfferDetails": {
                "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}],
            "testPurchaseContext": {"fopType": "TEST"},
        }

    def verify(self, purchase=None, player=None):
        with live.live_package_scope(live.CURRENT_PACKAGE):
            return validate_no_ads_purchase(purchase or self.purchase, player or self.player)

    def test_accepts_verified_current_package_purchase(self):
        result = self.verify()
        self.assertEqual(result.player_id, self.player)
        self.assertEqual(result.product_id, NO_ADS_PRODUCT_ID)
        self.assertTrue(result.test_purchase)

    def test_accepts_repeatable_uid_product_with_the_same_owner_checks(self):
        self.purchase["productLineItem"][0]["productId"] = UID_NO_ADS_PRODUCT_ID
        self.assertEqual(self.verify().product_id, UID_NO_ADS_PRODUCT_ID)
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "ACCOUNT_MISMATCH"):
            self.verify(player=str(uuid4()))

    def test_rejects_other_package(self):
        with live.live_package_scope(live.LEGACY_PACKAGE):
            with self.assertRaisesRegex(live.LiveGooglePurchaseError, "GOOGLE_LIVE_PACKAGE_INVALID"):
                validate_no_ads_purchase(self.purchase, self.player)

    def test_rejects_wrong_owner_sku_and_consumed_purchase(self):
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "ACCOUNT_MISMATCH"):
            self.verify(player=str(uuid4()))
        wrong = copy.deepcopy(self.purchase)
        wrong["productLineItem"][0]["productId"] = "projects.gems.handful"
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "PRODUCT_NOT_SUPPORTED"):
            self.verify(wrong)
        consumed = copy.deepcopy(self.purchase)
        consumed["productLineItem"][0]["productOfferDetails"]["consumptionState"] = "CONSUMPTION_STATE_CONSUMED"
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "NON_CONSUMABLE_ALREADY_CONSUMED"):
            self.verify(consumed)

    def test_pending_cancelled_and_multiple_quantity_are_rejected(self):
        for state in ("PENDING", "CANCELLED"):
            purchase = copy.deepcopy(self.purchase)
            purchase["purchaseStateContext"]["purchaseState"] = state
            with self.subTest(state=state), self.assertRaises(live.LiveGooglePurchaseError):
                self.verify(purchase)
        purchase = copy.deepcopy(self.purchase)
        purchase["productLineItem"][0]["productOfferDetails"]["quantity"] = 2
        with self.assertRaisesRegex(live.LiveGooglePurchaseError, "QUANTITY_NOT_SUPPORTED"):
            self.verify(purchase)

    def test_fetch_uses_current_package_and_verifies_returned_purchase(self):
        purchase = self.purchase
        class Response:
            status_code = 200
            def json(self): return purchase
        class Session:
            url = None
            def get(self, url, timeout):
                self.url = url
                return Response()
        session = Session()
        with live.live_package_scope(live.CURRENT_PACKAGE):
            result = fetch_and_validate_no_ads_purchase("test-token-123", self.player,
                                                       {"type": "external_account"}, lambda _: session)
        self.assertEqual(result.product_id, NO_ADS_PRODUCT_ID)
        self.assertIn("/applications/" + live.CURRENT_PACKAGE + "/", session.url)


if __name__ == "__main__":
    unittest.main()
