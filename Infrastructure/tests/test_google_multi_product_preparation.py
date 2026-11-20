"""Local mock verification of reviewed test products and durable recovery.

Checkout exposure is off by default; server recovery accepts verified pending
test purchases from all five SKUs. No real Google or AWS calls are made.
"""
import copy
import os
import re
import unittest
from dataclasses import replace
from pathlib import Path
from unittest.mock import patch

from moto import mock_aws

import test_dev_gem_snapshot_boundary as boundary
from project_s_google_iap import (DEV_PRODUCTS, PREPARED_DEV_PRODUCTS, GooglePurchaseRejected,
    commit_google_test_grant, finalize_google_test_cancelled_purchase, finalize_google_test_recorded_void,
    validate_google_test_consumable)


@mock_aws
class PreparedGoogleCatalogTests(unittest.TestCase):
    def setUp(self):
        boundary.DevGemSnapshotBoundaryTests.setUp(self)

    save = boundary.DevGemSnapshotBoundaryTests.save
    void = boundary.DevGemSnapshotBoundaryTests.void
    wallet = boundary.DevGemSnapshotBoundaryTests.wallet

    def claim(self, product, token, version=None, *, purchase=None):
        source = copy.deepcopy(purchase or self.purchase)
        source['productLineItem'][0]['productId'] = product
        payload = {'purchaseToken': token, 'expectedSnapshotVersion': self.version if version is None else version}
        with patch('project_s_google_iap.fetch_google_purchase', return_value=source):
            return self.request('/google-play-iap/claim', 'iap-test-guest', payload)

    def test_catalog_matches_game_assets_and_checkout_exposure_defaults_off(self):
        root = Path(__file__).resolve().parents[2] / 'Assets/Data/Shop/CurrencyProducts'
        from_assets = {}
        for name in ('handful', 'pouch', 'basket', 'chest', 'vault'):
            text = (root / ('gems_' + name + '.asset')).read_text()
            product = re.search(r'^  storeProductId: (\S+)$', text, re.M).group(1)
            base = int(re.search(r'^  baseAmount: (\d+)$', text, re.M).group(1))
            bonus = int(re.search(r'^  bonusAmount: (\d+)$', text, re.M).group(1))
            from_assets[product] = base + bonus
        self.assertEqual(PREPARED_DEV_PRODUCTS, from_assets)
        self.assertEqual(DEV_PRODUCTS, {'projects.gems.handful': 120})
        status, bootstrap = self.request('/bootstrap', 'iap-test-guest')
        self.assertEqual(status, 200, bootstrap)
        self.assertFalse(bootstrap['capabilities']['googlePlayIapTestAllProducts'])
        # A purchase already started before the flag was disabled must remain
        # recoverable; the flag controls client checkout, not server claims.
        status, result = self.claim('projects.gems.pouch', 'inactive-product')
        self.assertEqual(status, 200, result)
        self.assertEqual((result['productId'], result['gems'], self.wallet()['gem']),
                         ('projects.gems.pouch', 330, 330))

    def test_all_five_grant_once_and_refund_their_recorded_amounts(self):
        balance = 0
        tokens = []
        for index, (product, gems) in enumerate(PREPARED_DEV_PRODUCTS.items()):
            token = 'prepared-product-' + str(index)
            starting_version = self.version
            status, first = self.claim(product, token)
            self.assertEqual(status, 200, first)
            balance += gems
            self.assertEqual(first['snapshot']['wallet']['gem'], balance)
            self.assertEqual((first['productId'], first['gems']), (product, gems))
            self.version = first['snapshot']['snapshotVersion']
            status, replay = self.claim(product, token, version=starting_version)
            self.assertEqual(status, 200, replay)
            self.assertTrue(replay['replayed'])
            self.assertEqual((replay['productId'], replay['gems']), (product, gems))
            self.assertEqual(replay['snapshot']['wallet']['gem'], balance)
            status, checked = self.request('/google-play-iap/status', 'iap-test-guest', {'purchaseToken': token})
            self.assertEqual(status, 200, checked)
            self.assertTrue(checked['granted'])
            self.assertEqual((checked['productId'], checked['gems']), (product, gems))
            tokens.append((token, gems))
        self.assertEqual(balance, 6930)
        for token, gems in reversed(tokens):
            self.assertEqual(self.void(token)['status'], 'revoked')
            balance -= gems
            self.assertEqual(self.wallet()['gem'], balance)
            self.assertEqual(self.void(token)['status'], 'replayed')
            self.assertEqual(self.wallet()['gem'], balance)
        self.assertEqual(balance, 0)

    def test_checkout_capability_is_development_only_and_independent_of_recovery(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_PRODUCTS_TEST_ENABLED='true'):
            status, bootstrap = self.request('/bootstrap', 'iap-test-guest')
            self.assertEqual(status, 200, bootstrap)
            self.assertTrue(bootstrap['capabilities']['googlePlayIapTestAllProducts'])
            with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT='live'):
                self.assertFalse(self.ns['google_play_test_player_enabled'](self.player))
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_ALL_PRODUCTS_TEST_ENABLED='false'):
            status, bootstrap = self.request('/bootstrap', 'iap-test-guest')
            self.assertEqual(status, 200, bootstrap)
            self.assertFalse(bootstrap['capabilities']['googlePlayIapTestAllProducts'])
            status, recovered = self.claim('projects.gems.basket', 'pending-after-disable')
            self.assertEqual(status, 200, recovered)
            self.assertEqual((recovered['productId'], recovered['gems']), ('projects.gems.basket', 720))

    def test_hero_catalog_exposure_is_off_by_default_and_dev_only(self):
        status, bootstrap = self.request('/bootstrap', 'iap-test-guest')
        self.assertEqual(status, 200, bootstrap)
        self.assertFalse(bootstrap['capabilities']['googlePlayTestHeroPurchaseAllHeroes'])
        with patch.dict(os.environ, GOOGLE_PLAY_ALL_HERO_PURCHASES_TEST_ENABLED='true'):
            status, bootstrap = self.request('/bootstrap', 'iap-test-guest')
            self.assertEqual(status, 200, bootstrap)
            self.assertTrue(bootstrap['capabilities']['googlePlayTestHeroPurchaseAllHeroes'])
            with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT='live'):
                self.assertFalse(self.ns['google_play_test_player_enabled'](self.player))

    def test_server_rejects_forged_catalog_amounts_and_real_payment(self):
        purchase = copy.deepcopy(self.purchase)
        purchase['productLineItem'][0]['productId'] = 'projects.gems.pouch'
        with self.assertRaisesRegex(GooglePurchaseRejected, 'CATALOG_INVALID'):
            validate_google_test_consumable(purchase, 'forged', player_id=self.player,
                                           catalog={'projects.gems.pouch': 99999})
        grant = validate_google_test_consumable(purchase, 'valid', player_id=self.player,
                                               catalog=PREPARED_DEV_PRODUCTS)
        for forged in (replace(grant, gems=99999), replace(grant, product_id='unknown'),
                       replace(grant, token_hash='bad'), replace(grant, already_consumed=1)):
            with self.subTest(forged=forged), self.assertRaisesRegex(GooglePurchaseRejected, 'GRANT_INVALID'):
                commit_google_test_grant(self.ns['TABLE'], self.ns['DYNAMODB'], player_id=self.player,
                    grant=forged, expected_snapshot_version=self.version, now=1790000000,
                    guard_snapshot_aggregates=True)
        purchase.pop('testPurchaseContext')
        status, result = self.claim('projects.gems.pouch', 'real-payment', purchase=purchase)
        self.assertEqual((status, result['error']), (400, 'TEST_CARD_REQUIRED'))
        self.assertEqual(self.wallet()['gem'], 0)

    def test_cancelled_prepared_product_fences_a_late_grant(self):
        purchase = copy.deepcopy(self.purchase)
        purchase['productLineItem'][0]['productId'] = 'projects.gems.basket'
        cancelled = copy.deepcopy(purchase)
        cancelled['purchaseStateContext']['purchaseState'] = 'CANCELLED'
        token = 'cancelled-basket'
        self.assertEqual(finalize_google_test_cancelled_purchase(self.ns['TABLE'], self.ns['DYNAMODB'],
            player_id=self.player, purchase_token=token, purchase=cancelled, now=1790000000),
            {'status': 'cancelled'})
        grant = validate_google_test_consumable(purchase, token, player_id=self.player,
                                               catalog=PREPARED_DEV_PRODUCTS)
        with self.assertRaisesRegex(GooglePurchaseRejected, 'PURCHASE_VOIDED'):
            commit_google_test_grant(self.ns['TABLE'], self.ns['DYNAMODB'], player_id=self.player,
                grant=grant, expected_snapshot_version=self.version, now=1790000001,
                guard_snapshot_aggregates=True)
        self.assertEqual(finalize_google_test_recorded_void(self.ns['TABLE'], self.ns['DYNAMODB'],
            player_id=self.player, grant=grant), {'status': 'cancelled'})
        self.assertEqual(self.wallet()['gem'], 0)

    def test_mixed_refunds_rebase_save_and_guard_evidence_during_commit(self):
        for product, token in (('projects.gems.handful', 'small'), ('projects.gems.pouch', 'medium')):
            status, result = self.claim(product, token)
            self.assertEqual(status, 200, result)
            self.version = result['snapshot']['snapshotVersion']
        pending = copy.deepcopy(result['snapshot'])
        pending['wallet']['gold'] += 37
        self.assertEqual(self.void('small')['status'], 'revoked')
        self.assertEqual(self.void('medium')['status'], 'revoked')
        self.assertEqual(self.wallet()['gem'], 0)
        table = self.ns['TABLE'].raw
        event_key = {'pk': 'player#' + self.player,
                     'sk': 'google-iap-refund#snapshot#%020d' % (self.version + 1)}
        event = table.get_item(Key=event_key, ConsistentRead=True)['Item']
        receipt_key = {'pk': 'google-iap#dev#com.ninedragonsgames.shootshoothero.dev#' + event['purchaseTokenHash'],
                       'sk': 'receipt'}
        receipt = table.get_item(Key=receipt_key, ConsistentRead=True)['Item']
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        for key, original, field, value in ((event_key, event, 'productId', 'corrupt'),
                                            (receipt_key, receipt, 'gems', 999)):
            attacked = []
            def change_during_commit(**kwargs):
                if not attacked:
                    attacked.append(True)
                    table.update_item(Key=key, UpdateExpression='SET #field = :value',
                                      ExpressionAttributeNames={'#field': field},
                                      ExpressionAttributeValues={':value': value})
                return send(**kwargs)
            with patch.object(db, 'transact_write_items', side_effect=change_during_commit):
                status, failure = self.save(pending, 'changed-evidence-' + field, allow_refund=True)
            self.assertTrue(attacked)
            self.assertEqual((status, failure['error']), (409, 'STATE_REVISION_CONFLICT'))
            self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (0, 0))
            table.put_item(Item=original)
        status, saved = self.save(pending, 'mixed-refunds', allow_refund=True)
        self.assertEqual(status, 200, saved)
        self.assertEqual(saved['refundGemAdjustment'], -450)
        self.assertEqual((saved['snapshot']['wallet']['gem'], saved['snapshot']['wallet']['gold']), (0, 37))
        status, replay = self.save(pending, 'mixed-refunds', allow_refund=True)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['refundGemAdjustment'], -450)

    def test_refund_rejects_a_receipt_changed_during_the_transaction(self):
        status, grant = self.claim('projects.gems.pouch', 'receipt-race')
        self.assertEqual(status, 200, grant)
        table = self.ns['TABLE'].raw
        rows = table.scan()['Items']
        receipt = next(item for item in rows if item.get('sk') == 'receipt')
        key = {'pk': receipt['pk'], 'sk': receipt['sk']}
        db = self.ns['RAW_DYNAMODB']
        send = db.transact_write_items
        changed = []
        def change_during_commit(**kwargs):
            if not changed:
                changed.append(True)
                table.update_item(Key=key, UpdateExpression='SET gems = :amount',
                                  ExpressionAttributeValues={':amount': 1})
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=change_during_commit):
            with self.assertRaisesRegex(GooglePurchaseRejected, 'STATE_CONFLICT'):
                self.void('receipt-race')
        self.assertTrue(changed)
        self.assertEqual(self.wallet()['gem'], 330)
        self.assertNotIn('revokedAt', table.get_item(Key=key)['Item'])
        table.put_item(Item=receipt)
        self.assertEqual(self.void('receipt-race')['status'], 'revoked')
        self.assertEqual(self.wallet()['gem'], 0)

    def test_purchase_status_does_not_acknowledge_a_changed_receipt(self):
        status, grant = self.claim('projects.gems.pouch', 'status-race')
        self.assertEqual(status, 200, grant)
        table = self.ns['TABLE'].raw
        receipt = next(item for item in table.scan()['Items'] if item.get('sk') == 'receipt')
        key = {'pk': receipt['pk'], 'sk': receipt['sk']}
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        changed = []
        def change_during_check(**kwargs):
            if not changed:
                changed.append(True)
                table.update_item(Key=key, UpdateExpression='SET gems = :amount',
                                  ExpressionAttributeValues={':amount': 1})
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=change_during_check):
            status, failure = self.request('/google-play-iap/status', 'iap-test-guest',
                                           {'purchaseToken': 'status-race'})
        self.assertTrue(changed)
        self.assertEqual((status, failure['error']), (409, 'STATE_CONFLICT'))
        table.put_item(Item=receipt)
        status, checked = self.request('/google-play-iap/status', 'iap-test-guest',
                                       {'purchaseToken': 'status-race'})
        self.assertEqual(status, 200, checked)
        self.assertTrue(checked['granted'])
        self.assertEqual(self.wallet()['gem'], 330)


if __name__ == '__main__':
    unittest.main()
