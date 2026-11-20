"""Exercise dev daily-login gem grants with verified test IAP and refunds.

The DynamoDB and Google responses are mocked; this does not verify the Unity UI
or make the legacy daily-login protocol safe for production activation.
"""
import copy
import unittest
from unittest.mock import patch

from moto import mock_aws

import test_dev_gem_snapshot_boundary as boundary


@mock_aws
class DevGemDailyLoginBoundaryTests(unittest.TestCase):
    def setUp(self):
        boundary.DevGemSnapshotBoundaryTests.setUp(self)
        key = {'pk': 'player#' + self.player, 'sk': 'daily-login'}
        self.ns['TABLE'].put_item(Item={**key, 'version': 1, 'nextDay': 2,
            'lastClaimDayKey': '2000-01-01', 'createdAt': 1, 'updatedAt': 1})

    save = boundary.DevGemSnapshotBoundaryTests.save
    void = boundary.DevGemSnapshotBoundaryTests.void
    wallet = boundary.DevGemSnapshotBoundaryTests.wallet
    purchase_grant = boundary.DevGemSnapshotBoundaryTests.purchase_grant

    def claim(self, request_id, version=None):
        return self.request('/daily-login/claim', 'iap-test-guest', {
            'requestId': request_id,
            'expectedSnapshotVersion': self.version if version is None else version})

    def test_daily_gem_claim_and_repeat_are_server_owned(self):
        original = copy.deepcopy(self.snapshot)
        status, grant = self.claim('daily-2')
        self.assertEqual(status, 200, grant)
        self.assertEqual((grant['claimedDay'], grant['rewardItemId'], grant['rewardCount']), (2, 'gem', 100))
        self.assertEqual(self.wallet()['gem'], 100)
        status, replay = self.claim('daily-2')
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(self.wallet()['gem'], 100)
        status, duplicate = self.claim('another-request', grant['snapshot']['snapshotVersion'])
        self.assertEqual((status, duplicate['error']), (409, 'DAILY_LOGIN_ALREADY_CLAIMED'))
        self.assertEqual(self.wallet()['gem'], 100)
        original['wallet']['gem'] = 100
        status, stale = self.save(original, 'stale-after-daily')
        self.assertEqual((status, stale['error']), (409, 'STATE_REVISION_CONFLICT'))

    def test_iap_winning_race_leaves_daily_reward_claimable(self):
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        winner = []
        def concurrent_purchase(**kwargs):
            if not winner and any(item.get('Put', {}).get('Item', {}).get('sk', {}).get('S') == 'daily-login'
                                  for item in kwargs['TransactItems']):
                winner.append(None)
                winner[0] = self.purchase_grant()
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=concurrent_purchase):
            status, failure = self.claim('daily-after-iap')
        self.assertEqual(winner[0][0], 200, winner)
        self.assertEqual((status, failure['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.wallet()['gem'], 120)
        version = winner[0][1]['snapshot']['snapshotVersion']
        status, grant = self.claim('daily-retry', version)
        self.assertEqual(status, 200, grant)
        self.assertEqual(self.wallet()['gem'], 220)
        status, replay = self.claim('daily-retry', version)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(self.wallet()['gem'], 220)

    def test_daily_winning_race_requires_iap_retry_at_new_version(self):
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        winner = []
        def concurrent_daily(**kwargs):
            if not winner and any(item.get('Put', {}).get('Item', {}).get('pk', {}).get('S', '').startswith(
                    'google-iap#dev#') for item in kwargs['TransactItems']):
                winner.append(None)
                winner[0] = self.claim('daily-before-iap')
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=concurrent_daily):
            status, failure = self.purchase_grant()
        self.assertEqual(winner[0][0], 200, winner)
        self.assertEqual((status, failure['error']), (409, 'STATE_CONFLICT'))
        self.assertEqual(self.wallet()['gem'], 100)
        self.version = winner[0][1]['snapshot']['snapshotVersion']
        status, purchase = self.purchase_grant()
        self.assertEqual(status, 200, purchase)
        self.assertEqual(self.wallet()['gem'], 220)
        status, replay = self.claim('daily-before-iap')
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(self.wallet()['gem'], 220)

    def test_refund_winning_race_leaves_daily_reward_claimable(self):
        status, purchase = self.purchase_grant()
        self.assertEqual(status, 200, purchase)
        self.version = purchase['snapshot']['snapshotVersion']
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        winner = []
        def concurrent_refund(**kwargs):
            if not winner and any(item.get('Put', {}).get('Item', {}).get('sk', {}).get('S') == 'daily-login'
                                  for item in kwargs['TransactItems']):
                winner.append(self.void())
            return send(**kwargs)
        with patch.object(db, 'transact_write_items', side_effect=concurrent_refund):
            status, failure = self.claim('daily-after-refund')
        self.assertEqual(winner[0]['status'], 'revoked')
        self.assertEqual((status, failure['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.wallet()['gem'], 0)
        latest = self.ns['TABLE'].get_item(Key={'pk': 'player#' + self.player, 'sk': 'player-snapshot'})['Item']
        status, grant = self.claim('daily-after-refund-retry', int(latest['snapshotVersion']))
        self.assertEqual(status, 200, grant)
        self.assertEqual(self.wallet()['gem'], 100)
        self.assertEqual(self.void()['status'], 'replayed')
        self.assertEqual(self.wallet()['gem'], 100)

    def test_sixth_day_grant_offsets_refunded_spent_gems_once(self):
        key = {'pk': 'player#' + self.player, 'sk': 'daily-login'}
        self.ns['TABLE'].update_item(Key=key, UpdateExpression='SET nextDay = :day',
                                     ExpressionAttributeValues={':day': 6})
        status, purchase = self.purchase_grant()
        self.assertEqual(status, 200, purchase)
        snapshot = purchase['snapshot']
        request = {'command': 'PurchaseEnergyTest', 'requestId': 'spend-before-refund',
                   'expectedSnapshotVersion': snapshot['snapshotVersion'],
                   'expectedWalletVersion': snapshot['wallet']['version'],
                   'expectedResourceVersion': snapshot['resources']['version']}
        status, energy = self.request('/commands', 'iap-test-guest', request)
        self.assertEqual(status, 200, energy)
        self.assertEqual((energy['gemCost'], energy['energyGranted'], self.wallet()['gem']), (100, 20, 20))
        self.assertEqual(self.void()['status'], 'revoked')
        self.assertEqual(self.wallet()['gem'], -100)
        latest = self.ns['TABLE'].get_item(Key={'pk': 'player#' + self.player, 'sk': 'player-snapshot'})['Item']
        version = int(latest['snapshotVersion'])
        status, grant = self.claim('sixth-day', version)
        self.assertEqual(status, 200, grant)
        self.assertEqual((grant['claimedDay'], grant['rewardItemId'], grant['rewardCount']), (6, 'gem', 300))
        self.assertEqual(self.wallet()['gem'], 200)
        status, replay = self.claim('sixth-day', version)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(self.wallet()['gem'], 200)


if __name__ == '__main__':
    unittest.main()
