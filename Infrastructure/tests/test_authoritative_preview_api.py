"""Exercise the isolated preview mode through the actual Lambda adapter."""
import json
import os
import unittest
from unittest.mock import patch

from moto import mock_aws
from botocore.exceptions import ClientError
import test_account_reset_api as fixture


@mock_aws
class AuthoritativePreviewApiTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.request = fixture.AccountResetApiTests.request.__get__(self)
        status, initial = self.request('/bootstrap', 'preview-guest')
        self.assertEqual(status, 200, initial)
        self.player = initial['state']['playerId']
        self.table = self.ns['TABLE']
        self.ns['progression_game']().ensure(self.player)
        wallet_key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
        wallet = self.table.get_item(Key=wallet_key)['Item']
        wallet['gem'] = 600
        self.table.put_item(Item=wallet)
        _, boot = self.request('/bootstrap', 'preview-guest')
        status, saved = self.request('/save-all', 'preview-guest', {
            'requestId': 'preview-seed', 'expectedSnapshotVersion': 0,
            'trigger': 'ExplicitlyConfigured', 'snapshot': boot['economySnapshot']})
        self.assertEqual(status, 200, saved)
        state_key = {'pk': 'player#' + self.player, 'sk': 'state'}
        self.state = self.table.get_item(Key=state_key)['Item']
        self.state['storageMode'] = 'SERVER_AUTHORITATIVE_PREVIEW_V1'
        self.state['profile']['level'] = 7
        self.state['profile']['exp'] = 34
        self.state['profile']['futureField'] = 'keep'
        self.table.put_item(Item=self.state)
        snapshot_key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        saved_row = self.table.get_item(Key=snapshot_key)['Item']
        saved_row['snapshot']['profileState'] = self.ns['public_state'](self.state)
        self.table.put_item(Item=saved_row)
        self.snapshot = json.loads(json.dumps(saved_row['snapshot'], default=int))
        self.flags = patch.dict(os.environ, AUTHORITATIVE_ECONOMY_PREVIEW_ENABLED='true')
        self.flags.start()
        self.addCleanup(self.flags.stop)

    def body(self, name='New Name', request='rename-1'):
        return {'command': 'RenameProfileAuthoritative', 'requestId': request, 'displayName': name,
                'expectedSnapshotVersion': self.snapshot['snapshotVersion'],
                'expectedProfileVersion': self.snapshot['profileState']['version'],
                'expectedWalletVersion': self.snapshot['wallet']['version']}

    def test_atomic_charge_profile_and_snapshot_replay(self):
        status, bootstrap = self.request('/bootstrap', 'preview-guest')
        self.assertEqual(status, 200, bootstrap)
        self.assertTrue(bootstrap['capabilities']['authoritativeEconomyRename'])
        body = self.body()
        status, first = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, first)
        self.assertEqual((first['gemCost'], first['snapshot']['wallet']['gem']), (300, 300))
        self.assertEqual(first['committedSnapshotVersion'], self.snapshot['snapshotVersion'] + 1)
        profile = first['snapshot']['profileState']['profile']
        self.assertEqual((profile['displayName'], profile['level'], profile['exp']), ('New Name', 7, 34))
        state = self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'state'})['Item']
        self.assertEqual(state['profile']['futureField'], 'keep')
        status, replay = self.request('/commands', 'preview-guest', body)
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['snapshot']['wallet']['gem'], 300)
        conflict = dict(body, displayName='Other Name')
        self.assertEqual(self.request('/commands', 'preview-guest', conflict), (409, {'error': 'REQUEST_ID_REUSED'}))

    def test_preview_is_fail_closed_when_flag_off_and_old_writes_are_blocked(self):
        body = self.body()
        with patch.dict(os.environ, AUTHORITATIVE_ECONOMY_PREVIEW_ENABLED='false'):
            self.assertEqual(self.request('/commands', 'preview-guest', body), (503, {'error': 'AUTHORITATIVE_PREVIEW_UNAVAILABLE'}))
            self.assertEqual(self.request('/save-all', 'preview-guest', {'requestId': 'old'}),
                             (403, {'error': 'AUTHORITATIVE_SNAPSHOT_WRITE_DISABLED'}))
            self.assertEqual(self.request('/daily-login/claim', 'preview-guest', {'requestId': 'old'}),
                             (503, {'error': 'AUTHORITATIVE_PREVIEW_WRITE_UNAVAILABLE'}))
        self.assertEqual(self.request('/commands', 'preview-guest', dict(body, command='PurchaseEnergyTest')),
                         (400, {'error': 'COMMAND_INVALID'}))
        for path in ('/account-reset', '/account-withdrawal', '/auth/apple', '/auth/apple/link',
                     '/auth/google', '/auth/google/link'):
            self.assertEqual(self.request(path, 'preview-guest', {'action': 'link'}),
                             (503, {'error': 'AUTHORITATIVE_PREVIEW_WRITE_UNAVAILABLE'}), path)

    def test_preview_bootstrap_does_not_enable_test_wallet_or_apple(self):
        with patch.dict(os.environ, GOOGLE_PLAY_IAP_TEST_ENABLED='true',
                        GOOGLE_PLAY_IAP_ALL_DEV_PLAYERS='true',
                        GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED='true', APPLE_IAP_SANDBOX_ENABLED='true'):
            status, boot = self.request('/bootstrap', 'preview-guest')
            self.assertEqual(status, 200, boot)
            for name in ('appleIapSandbox', 'googlePlayIapTest', 'googlePlayTestServerOwnedGem',
                         'googlePlayTestHeroPurchase', 'googlePlayTestEnergyPurchase', 'accountWithdrawal',
                         'accountReset', 'googleLink'):
                self.assertFalse(boot['capabilities'][name], name)
            self.assertNotIn('Item', self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'gem-authority'}))

    def test_missing_resource_is_not_recreated_and_mutating_reads_are_closed(self):
        key = {'pk': 'player#' + self.player, 'sk': 'resource-state'}
        self.table.delete_item(Key=key)
        status, result = self.request('/bootstrap', 'preview-guest')
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertNotIn('Item', self.table.get_item(Key=key))
        self.assertEqual(self.request('/player-progression', 'preview-guest'),
                         (503, {'error': 'AUTHORITATIVE_PREVIEW_READ_UNAVAILABLE'}))

    def test_same_version_different_resource_is_rejected(self):
        key = {'pk': 'player#' + self.player, 'sk': 'resource-state'}
        row = self.table.get_item(Key=key)['Item']
        row['energy'] = int(row['energy']) + 10
        self.table.put_item(Item=row)
        status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)

    def test_same_version_inconsistent_aggregate_projections_are_rejected(self):
        def mutate_hero(row): row['heroes'][0]['level'] = int(row['heroes'][0].get('level', 1)) + 1
        def mutate_skill(row): row['skills'][0]['level'] = int(row['skills'][0].get('level', 1)) + 1
        def mutate_stage(row): row['stages'].append({'stageNumber': 1, 'stageLevel': 1})
        def mutate_box(row): row['level'] = int(row['level']) + 1
        def mutate_rune(row): row['totalCount'] = int(row['totalCount']) + 1
        for sk, mutate in (('hero-state', mutate_hero), ('skill-state', mutate_skill),
                           ('stage-state', mutate_stage), ('box-state', mutate_box), ('rune-state', mutate_rune)):
            with self.subTest(aggregate=sk):
                key = {'pk': 'player#' + self.player, 'sk': sk}
                original = self.table.get_item(Key=key)['Item']
                altered = json.loads(json.dumps(original, default=int))
                mutate(altered)
                self.table.put_item(Item=altered)
                status, result = self.request('/commands', 'preview-guest', self.body(request='mismatch-' + sk))
                self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
                self.table.put_item(Item=original)
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)

    def test_same_version_mutation_during_transaction_is_fenced(self):
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def change_hero(**kwargs):
            if not raced and any('Update' in item for item in kwargs['TransactItems']):
                raced.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'hero-state'}
                row = self.table.raw.get_item(Key=key)['Item']
                row['heroes'][0]['level'] = int(row['heroes'][0].get('level', 1)) + 1
                self.table.raw.put_item(Item=row)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=change_hero):
            status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'rename-1'))

    def test_same_version_wallet_metadata_mutation_during_transaction_is_fenced(self):
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def change_wallet(**kwargs):
            if not raced and any('Update' in item for item in kwargs['TransactItems']):
                raced.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
                row = self.table.raw.get_item(Key=key)['Item']
                row['migrationVersion'] = 'new-other-version'
                self.table.raw.put_item(Item=row)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=change_wallet):
            status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'rename-1'))

    def test_replay_rejects_invalid_snapshot_without_internal_error(self):
        self.assertEqual(self.request('/commands', 'preview-guest', self.body())[0], 200)
        key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        row = self.table.get_item(Key=key)['Item']
        row['snapshot'] = None
        self.table.put_item(Item=row)
        self.assertEqual(self.request('/commands', 'preview-guest', self.body()),
                         (409, {'error': 'STATE_REVISION_CONFLICT'}))

    def test_unchanged_name_and_inconsistent_projection_do_not_charge(self):
        status, result = self.request('/commands', 'preview-guest', self.body(self.state['profile']['displayName']))
        self.assertEqual((status, result['error']), (409, 'DISPLAY_NAME_UNCHANGED'))
        key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        row = self.table.get_item(Key=key)['Item']
        row['snapshot']['profileState']['profile']['exp'] += 1
        self.table.put_item(Item=row)
        status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)

    def test_stale_snapshot_and_concurrent_profile_change_never_charge(self):
        body = self.body()
        first = self.request('/commands', 'preview-guest', body)
        self.assertEqual(first[0], 200, first)
        status, conflict = self.request('/commands', 'preview-guest', self.body('Next Name', 'rename-2'))
        self.assertEqual((status, conflict['error']), (409, 'STATE_REVISION_CONFLICT'))
        wallet = self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']
        self.assertEqual(wallet['gem'], 300)

    def test_existing_account_does_not_gain_capability(self):
        _, other = self.request('/bootstrap', 'normal-guest')
        self.assertFalse(other['capabilities']['authoritativeEconomyRename'])
        self.assertEqual(self.request('/commands', 'normal-guest', self.body())[0], 503)

    def test_mode_change_during_transaction_does_not_charge(self):
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def change_mode(**kwargs):
            if not raced and any('Update' in item for item in kwargs['TransactItems']):
                raced.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'state'}
                row = self.table.raw.get_item(Key=key)['Item']
                row['storageMode'] = 'SERVER_ONLY_V1'
                self.table.raw.put_item(Item=row)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=change_mode):
            status, result = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual((status, result['error']), (409, 'STATE_REVISION_CONFLICT'))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'rename-1'))

    def test_old_snapshot_caller_state_does_not_override_current_preview_mode(self):
        stale = dict(self.state, storageMode='SERVER_ONLY_V1')
        body = {'requestId': 'old-client-save', 'expectedSnapshotVersion': self.snapshot['snapshotVersion'],
                'trigger': 'ExplicitlyConfigured', 'snapshot': self.snapshot}
        with self.assertRaises(self.ns['CommandError']) as caught:
            self.ns['save_all_snapshot'](self.player, stale, body)
        self.assertEqual((caught.exception.code, caught.exception.status_code),
                         ('AUTHORITATIVE_SNAPSHOT_WRITE_DISABLED', 403))
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)

    def test_save_transaction_fences_mode_change_after_preflight(self):
        state_key = {'pk': 'player#' + self.player, 'sk': 'state'}
        snapshot_key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        state = self.table.get_item(Key=state_key)['Item']
        state['storageMode'] = 'SERVER_ONLY_V1'
        state['profile']['level'], state['profile']['exp'] = 1, 0
        self.table.put_item(Item=state)
        snaprow = self.table.get_item(Key=snapshot_key)['Item']
        snaprow['snapshot']['profileState'] = self.ns['public_state'](state)
        self.table.put_item(Item=snaprow)
        body = {'requestId': 'old-racing-save', 'expectedSnapshotVersion': int(snaprow['snapshotVersion']),
                'trigger': 'ExplicitlyConfigured', 'snapshot': json.loads(json.dumps(snaprow['snapshot'], default=int))}
        body['snapshot']['wallet']['gem'] = 700
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        raced = []
        def switch_mode(**kwargs):
            if not raced and any(item.get('Put', {}).get('Item', {}).get('sk', {}).get('S') == 'player-snapshot'
                                 for item in kwargs['TransactItems']):
                raced.append(True)
                current = self.table.raw.get_item(Key=state_key)['Item']
                current['storageMode'] = 'SERVER_AUTHORITATIVE_PREVIEW_V1'
                self.table.raw.put_item(Item=current)
            return transact(**kwargs)
        with patch.object(raw, 'transact_write_items', side_effect=switch_mode):
            status, result = self.request('/save-all', 'preview-guest', body)
        self.assertTrue(raced, result)
        self.assertNotEqual(status, 200, result)
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)
        self.assertIsNone(self.ns['get_operation'](self.player, 'old-racing-save'))

    def test_commit_response_loss_replays_without_second_charge(self):
        raw = self.ns['DYNAMODB'].raw
        transact = raw.transact_write_items
        lost = []
        def commit_then_lose(**kwargs):
            result = transact(**kwargs)
            if not lost and any('Update' in item for item in kwargs['TransactItems']):
                lost.append(True)
                raise ClientError({'Error': {'Code': 'TransactionCanceledException', 'Message': 'simulated race'}}, 'TransactWriteItems')
            return result
        with patch.object(raw, 'transact_write_items', side_effect=commit_then_lose):
            status, replay = self.request('/commands', 'preview-guest', self.body())
        self.assertEqual(status, 200, replay)
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['snapshot']['wallet']['gem'], 300)
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 300)

