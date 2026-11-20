"""Mock-only integration checks for the existing dev gem/snapshot boundary.

This is neither a production purchase service nor evidence that client-owned
non-gem progress is a trusted source for gem rewards.
"""
import copy
import unittest
from unittest.mock import patch

from moto import mock_aws
import test_google_play_iap_api as fixture
from project_s_google_iap import GooglePurchaseRejected, commit_google_test_voided_purchase


@mock_aws
class DevGemSnapshotBoundaryTests(unittest.TestCase):
    def setUp(self):
        fixture.GooglePlayIapApiTests.setUp(self)
        self.ns['progression_game']().ensure(self.player)
        _, bootstrap = self.request('/bootstrap', 'iap-test-guest')
        snapshot = bootstrap['economySnapshot']
        status, saved = self.save(snapshot, 'initial-save')
        self.assertEqual(status, 200, saved)
        self.snapshot = saved['snapshot']
        self.version = saved['snapshotVersion']

    def save(self, snapshot, request_id, *, allow_refund=False):
        return self.request('/save-all', 'iap-test-guest', {
            'requestId': request_id, 'expectedSnapshotVersion': snapshot['snapshotVersion'],
            'trigger': 'ExplicitlyConfigured', 'snapshot': snapshot,
            **({'allowRefundRebase': True} if allow_refund else {})})

    def purchase_grant(self, token='test-token'):
        with patch('project_s_google_iap.fetch_google_purchase', return_value=self.purchase):
            return self.request('/google-play-iap/claim', 'iap-test-guest', {
                'purchaseToken': token, 'expectedSnapshotVersion': self.version})

    def void(self, token='test-token'):
        return commit_google_test_voided_purchase(self.ns['TABLE'], self.ns['RAW_DYNAMODB'],
            voided_purchase={'purchaseToken': token, 'voidedTimeMillis': '1790000000000'},
            now=1790000000, guard_snapshot_aggregates=True)

    def wallet(self):
        return self.ns['TABLE'].get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'},
                                         ConsistentRead=True)['Item']

    def test_non_gem_gold_save_and_client_gem_edits(self):
        for delta in (-1, 120):
            invalid = copy.deepcopy(self.snapshot)
            invalid['wallet']['gem'] += delta
            status, result = self.save(invalid, 'gem-edit-' + str(delta))
            self.assertEqual((status, result['error']), (409, 'SERVER_OWNED_GEM_CONFLICT'))
        updated = copy.deepcopy(self.snapshot)
        updated['wallet']['gold'] += 37
        status, result = self.save(updated, 'gold-only')
        self.assertEqual(status, 200, result)
        self.assertEqual(result['snapshot']['wallet']['gold'], self.snapshot['wallet']['gold'] + 37)
        self.assertEqual(result['snapshot']['wallet']['gem'], self.snapshot['wallet']['gem'])
        self.assertEqual(self.wallet()['gold'], self.snapshot['wallet']['gold'] + 37)

    def test_purchase_wins_while_prepared_non_gem_save_commits(self):
        pending = copy.deepcopy(self.snapshot)
        pending['wallet']['gold'] += 37
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        raced = []
        def interleave(**kwargs):
            items = kwargs['TransactItems']
            if not raced and any(a.get('Put', {}).get('Item', {}).get('sk', {}).get('S') ==
                                 'player-snapshot' for a in items):
                raced.append(None)
                raced[0] = self.purchase_grant()
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=interleave):
            status, result = self.save(pending, 'race-with-iap')
        self.assertEqual(raced[0][0], 200, raced)
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.wallet()['gem'], 120)
        self.assertEqual(self.wallet()['gold'], self.snapshot['wallet']['gold'])
        latest = raced[0][1]['snapshot']
        latest['wallet']['gold'] += 37
        status, saved = self.save(latest, 'retry-non-gem-after-iap')
        self.assertEqual(status, 200, saved)
        self.assertEqual((saved['snapshot']['wallet']['gem'], saved['snapshot']['wallet']['gold']), (120, 37))
        with patch('project_s_google_iap.fetch_google_purchase', return_value=self.purchase):
            status, replay = self.request('/google-play-iap/claim', 'iap-test-guest', {
                'purchaseToken': 'test-token', 'expectedSnapshotVersion': self.version})
        self.assertEqual(status, 200, replay)
        self.assertEqual(self.wallet()['gem'], 120)

    def test_refund_wins_while_prepared_non_gem_save_commits_then_rebases(self):
        status, grant = self.purchase_grant()
        self.assertEqual(status, 200, grant)
        pending = copy.deepcopy(grant['snapshot'])
        pending['wallet']['gold'] += 37
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        raced = []
        def interleave(**kwargs):
            if not raced and any(a.get('Put', {}).get('Item', {}).get('sk', {}).get('S') ==
                                 'player-snapshot' for a in kwargs['TransactItems']):
                raced.append(self.void())
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=interleave):
            status, result = self.save(pending, 'race-with-refund', allow_refund=True)
        self.assertEqual(raced[0]['status'], 'revoked')
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (0, 0))
        status, saved = self.save(pending, 'refund-rebase', allow_refund=True)
        self.assertEqual(status, 200, saved)
        self.assertEqual(saved['refundGemAdjustment'], -120)
        self.assertEqual((saved['snapshot']['wallet']['gem'], saved['snapshot']['wallet']['gold']), (0, 37))
        status, replay = self.save(pending, 'refund-rebase', allow_refund=True)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual((replay['snapshot']['wallet']['gem'], replay['snapshot']['wallet']['gold']), (0, 37))
        self.assertEqual(self.void()['status'], 'replayed')
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (0, 37))

    def test_non_gem_save_wins_against_prepared_purchase(self):
        pending = copy.deepcopy(self.snapshot)
        pending['wallet']['gold'] += 37
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        raced = []
        def interleave(**kwargs):
            if not raced and any(a.get('Put', {}).get('Item', {}).get('pk', {}).get('S', '').startswith(
                    'google-iap#dev#') for a in kwargs['TransactItems']):
                raced.append(None)
                raced[0] = self.save(pending, 'save-before-iap')
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=interleave):
            status, result = self.purchase_grant()
        self.assertEqual(raced[0][0], 200)
        self.assertEqual((status, result['error']), (409, 'STATE_CONFLICT'))
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (0, 37))
        self.version = raced[0][1]['snapshotVersion']
        status, grant = self.purchase_grant()
        self.assertEqual(status, 200, grant)
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (120, 37))

    def test_non_gem_save_wins_against_prepared_refund(self):
        status, grant = self.purchase_grant()
        self.assertEqual(status, 200, grant)
        pending = copy.deepcopy(grant['snapshot'])
        pending['wallet']['gold'] += 37
        raw = self.ns['RAW_DYNAMODB']
        send = raw.transact_write_items
        raced = []
        def interleave(**kwargs):
            if not raced and any(a.get('Put', {}).get('Item', {}).get('sk', {}).get('S', '').startswith(
                    'google-iap-refund#') for a in kwargs['TransactItems']):
                raced.append(None)
                raced[0] = self.save(pending, 'save-before-refund')
            return send(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=interleave):
            with self.assertRaises(GooglePurchaseRejected) as failure:
                self.void()
        self.assertEqual(str(failure.exception), 'STATE_CONFLICT')
        self.assertEqual(raced[0][0], 200)
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (120, 37))
        self.assertEqual(self.void()['status'], 'revoked')
        self.assertEqual((self.wallet()['gem'], self.wallet()['gold']), (0, 37))


if __name__ == '__main__': unittest.main()
