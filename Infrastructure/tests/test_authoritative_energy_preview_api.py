"""Unactivated authoritative energy preview against the actual Lambda adapter."""
import json
import os
import unittest
from datetime import datetime, timezone
from unittest.mock import patch

from moto import mock_aws
import test_authoritative_preview_api as preview


@mock_aws
class AuthoritativeEnergyPreviewTests(unittest.TestCase):
    def setUp(self):
        preview.AuthoritativePreviewApiTests.setUp(self)

    def body(self, request='energy-1'):
        return {'command': 'PurchaseEnergyAuthoritative', 'requestId': request,
                'expectedSnapshotVersion': self.snapshot['snapshotVersion'],
                'expectedWalletVersion': self.snapshot['wallet']['version'],
                'expectedResourceVersion': self.snapshot['resources']['version']}

    def key(self, sk):
        return {'pk': 'player#' + self.player, 'sk': sk}

    def seed_resources(self, now, **updates):
        row = self.table.get_item(Key=self.key('resource-state'))['Item']
        row.update(updates)
        self.table.put_item(Item=row)
        saved = self.table.get_item(Key=self.key('player-snapshot'))['Item']
        saved['snapshot']['resources'] = self.ns['public_resource_state'](row, now)
        self.table.put_item(Item=saved)
        self.snapshot = json.loads(json.dumps(saved['snapshot'], default=int))

    def test_purchase_and_response_loss_replay_are_exactly_once(self):
        body = self.body()
        status, first = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, first)
        self.assertEqual((first['gemCost'], first['energyGranted'], first['snapshot']['wallet']['gem']), (100, 20, 500))
        self.assertEqual(first['snapshot']['resources']['energy'], self.snapshot['resources']['energy'] + 20)
        self.assertEqual(first['snapshot']['resources']['energyPurchasesToday'], 1)
        status, replay = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['snapshot']['wallet']['gem'], 500)
        self.assertEqual(self.request('/commands', 'preview-guest', dict(body, expectedWalletVersion=999)),
                         (409, {'error': 'REQUEST_ID_REUSED'}))
        self.assertNotIn('Item', self.table.get_item(Key=self.key('gem-authority')))

    def test_later_success_replay_returns_latest_snapshot(self):
        body = self.body()
        status, first = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, first)
        self.snapshot = first['snapshot']
        status, second = self.request('/commands', 'preview-guest', self.body('energy-2'))
        self.assertEqual(status, 200, second)
        status, replay = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, replay)
        self.assertEqual(replay['committedSnapshotVersion'], first['committedSnapshotVersion'])
        self.assertEqual(replay['snapshot']['snapshotVersion'], second['committedSnapshotVersion'])
        self.assertEqual(replay['snapshot']['wallet']['gem'], 400)

    def test_flag_and_payload_fail_closed(self):
        body = self.body()
        with patch.dict(os.environ, AUTHORITATIVE_ECONOMY_PREVIEW_ENABLED='false'):
            self.assertEqual(self.request('/commands', 'preview-guest', body), (503, {'error': 'AUTHORITATIVE_PREVIEW_UNAVAILABLE'}))
        self.assertEqual(self.request('/commands', 'preview-guest', dict(body, gemCost=1)), (400, {'error': 'COMMAND_INVALID'}))
        self.assertEqual(self.request('/commands', 'other-guest', body), (503, {'error': 'AUTHORITATIVE_PREVIEW_UNAVAILABLE'}))

    def test_natural_recovery_and_korea_day_boundary(self):
        now = int(datetime(2026, 11, 19, 14, 59, 59, tzinfo=timezone.utc).timestamp())
        self.seed_resources(now, energy=10, energyUpdatedAt=now-1500,
                            energyPurchaseDayKey='2026-11-19', energyPurchasesToday=4)
        with patch.object(self.ns['time'], 'time', return_value=now):
            status, first = self.request('/commands', 'preview-guest', self.body())
            self.assertEqual(status, 200, first)
            self.assertEqual((first['snapshot']['resources']['energy'], first['energyPurchasesToday']), (35, 5))
            self.snapshot = first['snapshot']
            body = self.body('after-limit')
            self.assertEqual(self.request('/commands', 'preview-guest', body), (409, {'error': 'ENERGY_FINAL_DAILY_LIMIT'}))
            self.assertEqual(self.ns['get_operation'](self.player, 'after-limit')['rejectionCode'], 'ENERGY_FINAL_DAILY_LIMIT')
        with patch.object(self.ns['time'], 'time', return_value=now+1):
            self.assertEqual(self.request('/commands', 'preview-guest', body), (409, {'error': 'ENERGY_FINAL_DAILY_LIMIT'}))
            status, second = self.request('/commands', 'preview-guest', self.body('next-day'))
            self.assertEqual(status, 200, second)
            self.assertEqual((second['energyPurchaseDayKey'], second['energyPurchasesToday']), ('2026-11-20', 1))
            self.assertEqual(second['snapshot']['wallet']['gem'], 400)

    def test_below_cap_preserves_natural_recovery_timer(self):
        now = int(datetime(2026, 11, 19, 14, 0, tzinfo=timezone.utc).timestamp())
        self.seed_resources(now, energy=2, energyUpdatedAt=now-350,
                            energyPurchaseDayKey='2026-11-19', energyPurchasesToday=0)
        with patch.object(self.ns['time'], 'time', return_value=now):
            status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual(status, 200, result)
        resources = result['snapshot']['resources']
        self.assertEqual(resources['energy'], 23)
        self.assertEqual(resources['nextEnergyRecoveryAt'], now + 250)

    def test_concurrent_same_version_resource_change_cannot_charge(self):
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def race(**kwargs):
            if not raced and any('Put' in item and item['Put']['Item'].get('sk', {}).get('S') == 'resource-state' for item in kwargs['TransactItems']):
                raced.append(True)
                row = self.table.raw.get_item(Key=self.key('resource-state'))['Item']
                row['energy'] = int(row['energy']) + 1
                self.table.raw.put_item(Item=row)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=race):
            self.assertEqual(self.request('/commands', 'preview-guest', self.body()), (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertTrue(raced)
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'energy-1'))

    def test_same_request_committing_after_lookup_before_validation_replays(self):
        body = self.body()
        original = self.ns['get_operation']
        interleaved = []
        def lookup(player, request):
            value = original(player, request)
            if not interleaved and request == body['requestId']:
                interleaved.append(None)
                interleaved[0] = self.request('/commands', 'preview-guest', body)
            return value
        with patch.dict(self.ns, get_operation=lookup):
            status, result = self.request('/commands', 'preview-guest', body)
        self.assertEqual(interleaved[0][0], 200, interleaved)
        self.assertEqual(status, 200, result)
        self.assertTrue(result['replayed'])
        self.assertEqual(result['snapshot']['wallet']['gem'], 500)

    def test_rejection_during_inflight_request_is_not_a_terminal_outcome(self):
        body = self.body()
        original_lookup = self.ns['get_operation']
        original_snapshot = self.ns['get_player_snapshot']
        lookups = []
        snapshots = []
        committed = []
        def snapshot(player):
            result = original_snapshot(player)
            if not snapshots:
                snapshots.append(True)
                result = dict(result, snapshotVersion=int(result['snapshotVersion']) + 1)
            return result
        def lookup(player, request):
            result = original_lookup(player, request)
            lookups.append(True)
            if len(lookups) == 2:
                committed.append(self.request('/commands', 'preview-guest', body))
            return result
        with patch.dict(self.ns, get_operation=lookup, get_player_snapshot=snapshot):
            self.assertEqual(self.request('/commands', 'preview-guest', body),
                             (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertEqual(committed[0][0], 200, committed)
        status, replay = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['snapshot']['wallet']['gem'], 500)

    def test_competing_same_request_commits_once(self):
        body = self.body()
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        racing_result = []
        def race(**kwargs):
            if not racing_result and any('Put' in item and item['Put']['Item'].get('sk', {}).get('S') == 'resource-state' for item in kwargs['TransactItems']):
                racing_result.append(None)
                racing_result[0] = self.request('/commands', 'preview-guest', body)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=race):
            status, result = self.request('/commands', 'preview-guest', body)
        self.assertEqual(racing_result[0][0], 200, racing_result)
        self.assertEqual(status, 200, result)
        self.assertTrue(result['replayed'])
        self.assertEqual(result['snapshot']['wallet']['gem'], 500)
        self.assertEqual(result['snapshot']['resources']['energyPurchasesToday'], 1)

    def test_distinct_concurrent_request_conflicts_without_second_charge(self):
        body = self.body()
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        racing_result = []
        def race(**kwargs):
            if not racing_result and any('Put' in item and item['Put']['Item'].get('sk', {}).get('S') == 'resource-state' for item in kwargs['TransactItems']):
                racing_result.append(None)
                racing_result[0] = self.request('/commands', 'preview-guest', self.body('other-energy'))
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=race):
            self.assertEqual(self.request('/commands', 'preview-guest', body), (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertEqual(racing_result[0][0], 200, racing_result)
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 500)
        self.assertIsNone(self.ns['get_operation'](self.player, 'energy-1'))

    def test_stale_revision_is_final_future_revision_remains_uncertain(self):
        original = self.body()
        status, first = self.request('/commands', 'preview-guest', self.body('first'))
        self.assertEqual(status, 200, first)
        self.assertEqual(self.request('/commands', 'preview-guest', original),
                         (409, {'error': 'ENERGY_FINAL_STATE_REVISION_CONFLICT'}))
        self.assertEqual(self.request('/commands', 'preview-guest', original),
                         (409, {'error': 'ENERGY_FINAL_STATE_REVISION_CONFLICT'}))
        self.assertEqual(self.request('/commands', 'preview-guest', dict(original, expectedResourceVersion=999)),
                         (409, {'error': 'REQUEST_ID_REUSED'}))
        self.snapshot = first['snapshot']
        future = dict(self.body('future'), expectedSnapshotVersion=self.snapshot['snapshotVersion'] + 1)
        self.assertEqual(self.request('/commands', 'preview-guest', future),
                         (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertIsNone(self.ns['get_operation'](self.player, 'future'))

    def test_rejection_and_purchase_race_have_one_durable_winner(self):
        now = int(datetime(2026, 11, 19, 14, 59, 59, tzinfo=timezone.utc).timestamp())
        self.seed_resources(now, energy=30, energyUpdatedAt=now,
                            energyPurchaseDayKey='2026-11-19', energyPurchasesToday=5)
        body = self.body()
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        clock = [now]
        def race(**kwargs):
            if not raced and any('Put' in item and 'rejectionCode' in item['Put']['Item'] for item in kwargs['TransactItems']):
                raced.append(None)
                clock[0] = now + 1
                raced[0] = self.request('/commands', 'preview-guest', body)
            return transact(**kwargs)
        with patch.object(self.ns['time'], 'time', side_effect=lambda: clock[0]), patch.object(raw, 'transact_write_items', side_effect=race):
            status, response = self.request('/commands', 'preview-guest', body)
        self.assertEqual(raced[0][0], 200, raced)
        self.assertEqual(status, 200, response)
        self.assertTrue(response['replayed'])
        self.assertEqual(response['snapshot']['wallet']['gem'], 500)
        self.assertNotIn('rejectionCode', self.ns['get_operation'](self.player, body['requestId']))

    def test_final_rejection_wins_against_inflight_purchase(self):
        now = int(datetime(2026, 11, 19, 14, 59, 59, tzinfo=timezone.utc).timestamp())
        self.seed_resources(now, energy=30, energyUpdatedAt=now,
                            energyPurchaseDayKey='2026-11-19', energyPurchasesToday=5)
        body = self.body()
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        clock = [now+1]
        def race(**kwargs):
            if not raced and any('Put' in item and item['Put']['Item'].get('sk', {}).get('S') == 'resource-state' for item in kwargs['TransactItems']):
                raced.append(None)
                clock[0] = now
                raced[0] = self.request('/commands', 'preview-guest', body)
            return transact(**kwargs)
        with patch.object(self.ns['time'], 'time', side_effect=lambda: clock[0]), patch.object(raw, 'transact_write_items', side_effect=race):
            result = self.request('/commands', 'preview-guest', body)
        self.assertEqual(raced[0], (409, {'error': 'ENERGY_FINAL_DAILY_LIMIT'}))
        self.assertEqual(result, (409, {'error': 'ENERGY_FINAL_DAILY_LIMIT'}))
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 600)
        self.assertEqual(self.ns['get_operation'](self.player, body['requestId'])['rejectionCode'], 'ENERGY_FINAL_DAILY_LIMIT')

    def test_negative_transaction_rejects_same_version_wallet_change(self):
        row = self.table.get_item(Key=self.key('wallet'))['Item']
        row['gem'] = 99
        self.table.put_item(Item=row)
        snap = self.table.get_item(Key=self.key('player-snapshot'))['Item']
        snap['snapshot']['wallet'] = self.ns['public_wallet'](row)
        self.table.put_item(Item=snap)
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def race(**kwargs):
            if not raced and any('Put' in item and 'rejectionCode' in item['Put']['Item'] for item in kwargs['TransactItems']):
                raced.append(True)
                current = self.table.raw.get_item(Key=self.key('wallet'))['Item']
                current['gem'] = 600
                self.table.raw.put_item(Item=current)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=race):
            self.assertEqual(self.request('/commands', 'preview-guest', self.body()),
                             (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertTrue(raced)
        self.assertIsNone(self.ns['get_operation'](self.player, 'energy-1'))

    def test_capacity_limit_and_future_day_fail_without_operation(self):
        now = int(datetime(2026, 11, 19, 14, 0, tzinfo=timezone.utc).timestamp())
        self.seed_resources(now, energy=self.ns['MAX_RESOURCE_COUNT'], energyUpdatedAt=now,
                            energyPurchaseDayKey='2026-11-19', energyPurchasesToday=0)
        with patch.object(self.ns['time'], 'time', return_value=now):
            self.assertEqual(self.request('/commands', 'preview-guest', self.body()), (409, {'error': 'RESOURCE_STORAGE_LIMIT'}))
        self.assertIsNone(self.ns['get_operation'](self.player, 'energy-1'))
        self.seed_resources(now, energy=30, energyUpdatedAt=now,
                            energyPurchaseDayKey='2026-11-20', energyPurchasesToday=0)
        with patch.object(self.ns['time'], 'time', return_value=now):
            self.assertEqual(self.request('/commands', 'preview-guest', self.body()), (409, {'error': 'STATE_REVISION_CONFLICT'}))
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 600)

    def test_existing_rune_capacity_guard_is_preserved(self):
        runes = [{'pk': self.key('r')['pk'], 'sk': 'rune#%03d' % i, 'ownedRuneId': '%03d' % i,
                  'runeDefinitionId': '1', 'location': 'inventory'} for i in range(76)]
        saved = self.table.get_item(Key=self.key('player-snapshot'))['Item']
        saved['snapshot']['runeInstances'] = [self.ns['public_rune'](r) for r in runes]
        self.table.put_item(Item=saved)
        with patch.dict(self.ns, get_runes=lambda _: runes):
            self.assertEqual(self.request('/commands', 'preview-guest', self.body()),
                             (503, {'error': 'AUTHORITATIVE_PREVIEW_CAPACITY_EXCEEDED'}))
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'energy-1'))

    def test_rejection_commit_response_loss_recovers_same_result(self):
        row = self.table.get_item(Key=self.key('wallet'))['Item']
        row['gem'] = 99
        self.table.put_item(Item=row)
        snap = self.table.get_item(Key=self.key('player-snapshot'))['Item']
        snap['snapshot']['wallet'] = self.ns['public_wallet'](row)
        self.table.put_item(Item=snap)
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        lost = []
        def lose_after_commit(**kwargs):
            result = transact(**kwargs)
            if not lost and any('Put' in item and 'rejectionCode' in item['Put']['Item'] for item in kwargs['TransactItems']):
                lost.append(True)
                raise RuntimeError('simulated lost response after commit')
            return result
        with patch.object(raw, 'transact_write_items', side_effect=lose_after_commit):
            status, _ = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual(status, 500)
        self.assertTrue(lost)
        self.assertEqual(self.request('/commands', 'preview-guest', self.body()),
                         (409, {'error': 'ENERGY_FINAL_INSUFFICIENT_CURRENCY'}))
        self.assertEqual(self.table.get_item(Key=self.key('wallet'))['Item']['gem'], 99)

    def test_insufficient_rejection_is_durable_and_request_bound(self):
        row = self.table.get_item(Key=self.key('wallet'))['Item']
        row['gem'] = 99
        self.table.put_item(Item=row)
        snap = self.table.get_item(Key=self.key('player-snapshot'))['Item']
        snap['snapshot']['wallet'] = self.ns['public_wallet'](row)
        self.table.put_item(Item=snap)
        self.assertEqual(self.request('/commands', 'preview-guest', self.body()), (409, {'error': 'ENERGY_FINAL_INSUFFICIENT_CURRENCY'}))
        self.assertEqual(self.ns['get_operation'](self.player, 'energy-1')['rejectionCode'], 'ENERGY_FINAL_INSUFFICIENT_CURRENCY')
        self.assertEqual(self.request('/commands', 'preview-guest', self.body()), (409, {'error': 'ENERGY_FINAL_INSUFFICIENT_CURRENCY'}))
        self.assertEqual(self.request('/commands', 'preview-guest', dict(self.body(), expectedWalletVersion=999)), (409, {'error': 'REQUEST_ID_REUSED'}))
