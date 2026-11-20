"""Atomic snapshot/fence transition on isolated mock DynamoDB tables only."""
import json
import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[2]
sys.path[:0] = [str(INFRA / 'prototypes'), str(INFRA / 'tests'), str(INFRA / 'boss-season-domain/python')]
from project_s_economy_fence import Fence, FenceError, LEGACY, PREVIEW, read_fence
from project_s_economy_transition import transition_isolated
from project_s_account_reset import PLAYER, AUTH_GUARD, WITHDRAWAL_GUARD
from test_player_progression import inline_source


@mock_aws
class IsolatedEconomyTransitionTests(unittest.TestCase):
    def setUp(self):
        for guard in (PLAYER, AUTH_GUARD, WITHDRAWAL_GUARD):
            token = guard.set(None)
            self.addCleanup(guard.reset, token)
        self.table_name = 'project-s-isolated-economy-test-main'
        env = patch.dict(os.environ, AWS_DEFAULT_REGION='ap-northeast-2', TABLE_NAME=self.table_name,
            BOSS_SEASON_TABLE_NAME='project-s-isolated-economy-test-boss', SERVICE_CONTROL_TABLE_NAME='control',
            USER_DIRECTORY_TABLE_NAME='project-s-isolated-economy-test-directory', EXPECTED_CLIENT_ENVIRONMENT='dev',
            AUTHORITATIVE_ECONOMY_PREVIEW_ENABLED='true', GOOGLE_PLAY_IAP_TEST_ENABLED='false')
        env.start()
        self.addCleanup(env.stop)
        resource = boto3.resource('dynamodb', region_name='ap-northeast-2')
        for name, keys in ((self.table_name, ('pk', 'sk')),
                           ('project-s-isolated-economy-test-boss', ('pk', 'sk')),
                           ('project-s-isolated-economy-test-directory', ('playerId',))):
            resource.create_table(TableName=name, BillingMode='PAY_PER_REQUEST',
                KeySchema=[{'AttributeName': key, 'KeyType': 'HASH' if i == 0 else 'RANGE'} for i, key in enumerate(keys)],
                AttributeDefinitions=[{'AttributeName': key, 'AttributeType': 'S'} for key in keys])
        self.table, self.db = resource.Table(self.table_name), boto3.client('dynamodb', region_name='ap-northeast-2')
        self.ns = {}
        exec(compile(inline_source(), 'guest-api', 'exec'), self.ns)
        self.ns['read_service_control'] = lambda: {'mode': 'OPEN'}
        self.ns['public_service_control'] = lambda *_: {'access': 'ALLOWED'}
        self.ns['client_metadata_from_event'] = lambda _: dict(platform='EDITOR', version='1.0.0', build=1,
            environment='dev', deviceModel='test', region='ap-northeast-2')
        self.ns['emit_api_metrics'] = lambda *_: None
        _, boot = self.request('/bootstrap')
        self.player = boot['state']['playerId']
        self.ns['progression_game']().ensure(self.player)
        _, boot = self.request('/bootstrap')
        status, saved = self.request('/save-all', {
            'requestId': 'isolated-seed', 'expectedSnapshotVersion': 0,
            'trigger': 'ExplicitlyConfigured', 'snapshot': boot['economySnapshot']})
        self.assertEqual(status, 200, saved)
        self.state_version = saved['snapshot']['profileState']['version']
        self.snapshot_version = saved['snapshotVersion']

    def request(self, path, body=None):
        event = {'resource': path, 'httpMethod': 'GET' if body is None else 'POST',
                 'requestContext': {'identity': {'cognitoIdentityId': 'isolated-guest'}}}
        if body is not None: event['body'] = json.dumps(body)
        r = self.ns['lambda_handler'](event, None)
        return r['statusCode'], json.loads(r['body'])

    def row(self, pk, sk):
        return self.table.get_item(Key={'pk': pk, 'sk': sk}, ConsistentRead=True).get('Item')

    def commit(self, request='transition-1', **kwargs):
        args = dict(player_id=self.player, identity_id='isolated-guest', request_id=request,
            expected_fence=Fence(LEGACY, 0), expected_state_version=self.state_version,
            expected_snapshot_version=self.snapshot_version, state_projector=self.ns['public_state'],
            wallet_projector=self.ns['public_wallet'], aggregate_projectors={
                'resources': lambda row, section: self.ns['public_resource_state'](row, int(section['serverNow'])),
                'heroes': lambda row, _: self.ns['public_hero_state'](row),
                'skills': lambda row, _: self.ns['public_skill_state'](row),
                'stages': lambda row, _: self.ns['public_stage_state'](row),
                'box': lambda row, _: self.ns['public_box_state'](row),
                'runes': lambda row, _: self.ns['public_rune_state'](row),
            }, aggregate_guard_factory=self.ns['preview_snapshot_guards'])
        args.update(kwargs)
        return transition_isolated(self.table, self.db, **args)

    def test_atomic_transition_preserves_data_and_bootstraps_preview(self):
        original_state = self.row('player#' + self.player, 'state')
        original_snapshot = self.row('player#' + self.player, 'player-snapshot')['snapshot']
        result = self.commit()
        self.assertEqual(result['committedStateVersion'], self.state_version + 1)
        self.assertEqual(result['committedSnapshotVersion'], self.snapshot_version + 1)
        state = self.row('player#' + self.player, 'state')
        snapshot = self.row('player#' + self.player, 'player-snapshot')['snapshot']
        self.assertEqual(state['profile'], original_state['profile'])
        self.assertEqual(snapshot['profileState'], self.ns['public_state'](state))
        self.assertEqual(snapshot['wallet'], original_snapshot['wallet'])
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 1))
        self.assertTrue(self.commit()['replayed'])
        status, boot = self.request('/bootstrap')
        self.assertEqual(status, 200, boot)
        self.assertTrue(boot['capabilities']['authoritativeEconomyRename'])
        self.assertEqual(boot['economySnapshot']['snapshotVersion'], self.snapshot_version + 1)

    def test_wrong_mapping_or_existing_withdrawal_refuses_transition(self):
        mapping_key = {'pk': 'identity#isolated-guest', 'sk': 'mapping'}
        original = self.table.get_item(Key=mapping_key)['Item']
        self.table.put_item(Item={**original, 'playerId': 'other'})
        with self.assertRaisesRegex(FenceError, 'ACCOUNT_NOT_ELIGIBLE'): self.commit()
        self.table.put_item(Item=original)
        self.table.put_item(Item={'pk': 'account-withdrawal#' + self.player, 'sk': 'state', 'withdrawalStatus': 'ACTIVE'})
        with self.assertRaisesRegex(FenceError, 'ACCOUNT_NOT_ELIGIBLE'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_stale_snapshot_or_aggregate_refuses_transition(self):
        with self.assertRaisesRegex(FenceError, 'STATE_INCONSISTENT'):
            self.commit(expected_snapshot_version=self.snapshot_version + 1)
        key = {'pk': 'player#' + self.player, 'sk': 'hero-state'}
        row = self.table.get_item(Key=key)['Item']
        row['heroes'][0]['level'] += 1
        self.table.put_item(Item=row)
        with self.assertRaisesRegex(FenceError, 'AGGREGATE_INCONSISTENT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_identity_change_during_transition_is_atomically_fenced(self):
        send = self.db.transact_write_items
        changed = []
        def change_mapping(**kwargs):
            if not changed:
                changed.append(True)
                key = {'pk': 'identity#isolated-guest', 'sk': 'mapping'}
                row = self.table.get_item(Key=key)['Item']
                self.table.put_item(Item={**row, 'playerId': 'other'})
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=change_mapping):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertEqual(self.row('player#' + self.player, 'state')['storageMode'], 'SERVER_ONLY_V1')

    def test_real_table_name_and_missing_guards_are_refused(self):
        with self.assertRaisesRegex(FenceError, 'ISOLATED_TABLE_REQUIRED'):
            transition_isolated(boto3.resource('dynamodb', region_name='ap-northeast-2').Table('players'), self.db,
                player_id=self.player, identity_id='isolated-guest', request_id='x', expected_fence=Fence(LEGACY, 0),
                expected_state_version=1, expected_snapshot_version=1, state_projector=self.ns['public_state'],
                wallet_projector=self.ns['public_wallet'], aggregate_projectors={},
                aggregate_guard_factory=self.ns['preview_snapshot_guards'])
        with self.assertRaisesRegex(FenceError, 'AGGREGATE_GUARDS_INVALID'):
            self.commit(aggregate_guard_factory=lambda *_: [])

    def test_deletion_or_test_authority_marker_makes_account_ineligible(self):
        for key in ({'pk': 'retired-player#' + self.player, 'sk': 'reset'},
                    {'pk': 'retired-identity#isolated-guest', 'sk': 'reset'},
                    {'pk': 'player#' + self.player, 'sk': 'gem-authority'}):
            with self.subTest(key=key):
                self.table.put_item(Item=key)
                with self.assertRaisesRegex(FenceError, 'ACCOUNT_NOT_ELIGIBLE'): self.commit()
                self.table.delete_item(Key=key)
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_withdrawal_racing_transition_fails_without_partial_writes(self):
        send = self.db.transact_write_items
        changed = []
        def start_withdrawal(**kwargs):
            if not changed:
                changed.append(True)
                self.table.put_item(Item={'pk': 'account-withdrawal#' + self.player, 'sk': 'state',
                                         'withdrawalStatus': 'PENDING_DELETION'})
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=start_withdrawal):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertEqual(self.row('player#' + self.player, 'state')['storageMode'], 'SERVER_ONLY_V1')
        self.assertIsNone(self.row('player#' + self.player, 'economy-fence-transition#transition-1'))

    def test_same_revision_aggregate_change_during_transaction_is_fenced(self):
        send = self.db.transact_write_items
        changed = []
        def alter_hero(**kwargs):
            if not changed:
                changed.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'hero-state'}
                hero = self.table.get_item(Key=key)['Item']
                hero['heroes'][0]['level'] += 1
                self.table.put_item(Item=hero)
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=alter_hero):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertEqual(self.row('player#' + self.player, 'state')['storageMode'], 'SERVER_ONLY_V1')

    def test_snapshot_change_during_transaction_is_fenced_even_without_revision(self):
        send = self.db.transact_write_items
        changed = []
        def alter_snapshot(**kwargs):
            if not changed:
                changed.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
                row = self.table.get_item(Key=key)['Item']
                row['snapshot']['wallet']['gem'] += 1
                self.table.put_item(Item=row)
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=alter_snapshot):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertEqual(self.row('player#' + self.player, 'state')['storageMode'], 'SERVER_ONLY_V1')

    def test_lost_response_and_duplicate_returns_committed_receipt(self):
        send = self.db.transact_write_items
        lost = []
        def commit_then_lose(**kwargs):
            result = send(**kwargs)
            if not lost:
                lost.append(True)
                raise ClientError({'Error': {'Code': 'TransactionCanceledException', 'Message': 'race'}}, 'TransactWriteItems')
            return result
        with patch.object(self.db, 'transact_write_items', side_effect=commit_then_lose):
            result = self.commit()
        self.assertTrue(result['replayed'])
        self.assertEqual(result['committedSnapshotVersion'], self.snapshot_version + 1)
        self.assertEqual(self.row('player#' + self.player, 'state')['version'], self.state_version + 1)
        self.assertTrue(self.commit()['replayed'])

    def test_inactive_or_linked_identity_and_missing_snapshot_fail_closed(self):
        key = {'pk': 'identity#isolated-guest', 'sk': 'mapping'}
        original = self.table.get_item(Key=key)['Item']
        self.table.put_item(Item={**original, 'googleLinked': True})
        with self.assertRaisesRegex(FenceError, 'ACCOUNT_NOT_ELIGIBLE'): self.commit()
        self.table.put_item(Item=original)
        self.table.delete_item(Key={'pk': 'player#' + self.player, 'sk': 'player-snapshot'})
        with self.assertRaisesRegex(FenceError, 'STATE_INCOMPLETE'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_subject_only_identity_is_ineligible_and_subject_race_is_fenced(self):
        key = {'pk': 'identity#isolated-guest', 'sk': 'mapping'}
        original = self.table.get_item(Key=key)['Item']
        for name in ('appleSubject', 'googleSubject'):
            self.table.put_item(Item={**original, name: 'linked-subject'})
            with self.assertRaisesRegex(FenceError, 'ACCOUNT_NOT_ELIGIBLE'): self.commit()
            self.table.put_item(Item=original)
        send = self.db.transact_write_items
        changed = []
        def link_concurrently(**kwargs):
            if not changed:
                changed.append(True)
                self.table.put_item(Item={**original, 'appleSubject': 'linked-subject'})
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=link_concurrently):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_previously_absent_wallet_public_field_added_during_commit_is_fenced(self):
        wallet_key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
        snapshot_key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        wallet = self.table.get_item(Key=wallet_key)['Item']
        wallet.pop('migrationVersion', None)
        self.table.put_item(Item=wallet)
        snapshot = self.table.get_item(Key=snapshot_key)['Item']
        snapshot['snapshot']['wallet'] = self.ns['public_wallet'](wallet)
        self.table.put_item(Item=snapshot)
        send = self.db.transact_write_items
        changed = []
        def add_wallet_field(**kwargs):
            if not changed:
                changed.append(True)
                self.table.put_item(Item={**wallet, 'migrationVersion': 'unexpected'})
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=add_wallet_field):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_entire_resource_public_projection_is_checked(self):
        key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        snapshot = self.table.get_item(Key=key)['Item']
        snapshot['snapshot']['resources']['maxEnergy'] += 1
        self.table.put_item(Item=snapshot)
        with self.assertRaisesRegex(FenceError, 'AGGREGATE_INCONSISTENT'): self.commit()
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))

    def test_transition_then_preview_rename_preserves_atomic_snapshot(self):
        wallet_key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
        snapshot_key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        wallet = self.table.get_item(Key=wallet_key)['Item']
        wallet['gem'] = 600
        self.table.put_item(Item=wallet)
        snapshot = self.table.get_item(Key=snapshot_key)['Item']
        snapshot['snapshot']['wallet'] = self.ns['public_wallet'](wallet)
        self.table.put_item(Item=snapshot)
        self.commit()
        status, boot = self.request('/bootstrap')
        self.assertEqual(status, 200, boot)
        current = boot['economySnapshot']
        status, renamed = self.request('/commands', {
            'command': 'RenameProfileAuthoritative', 'requestId': 'rename-after-transition',
            'displayName': 'PreviewName', 'expectedSnapshotVersion': current['snapshotVersion'],
            'expectedProfileVersion': current['profileState']['version'],
            'expectedWalletVersion': current['wallet']['version']})
        self.assertEqual(status, 200, renamed)
        self.assertEqual(renamed['snapshot']['wallet']['gem'], 300)
        self.assertEqual(renamed['snapshot']['profileState']['profile']['displayName'], 'PreviewName')

    def test_replayed_receipt_after_rotation_is_not_current_fence(self):
        self.commit()
        second = self.commit(request='rotation', expected_fence=Fence(PREVIEW, 1),
                             expected_state_version=self.state_version + 1,
                             expected_snapshot_version=self.snapshot_version + 1)
        self.assertEqual(second['committedEpoch'], 2)
        first = self.commit()
        self.assertTrue(first['replayed'])
        self.assertEqual(first['committedEpoch'], 1)
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 2))

    def test_aggregate_change_between_projection_read_and_factory_read_is_fenced(self):
        original_factory = self.ns['preview_snapshot_guards']
        changed = []
        def mutate_then_guard(player_id, snapshot):
            if not changed:
                changed.append(True)
                key = {'pk': 'player#' + self.player, 'sk': 'resource-state'}
                row = self.table.get_item(Key=key)['Item']
                row['createdAt'] += 1
                self.table.put_item(Item=row)
            return original_factory(player_id, snapshot)
        with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'):
            self.commit(aggregate_guard_factory=mutate_then_guard)
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertEqual(self.row('player#' + self.player, 'state')['storageMode'], 'SERVER_ONLY_V1')
        self.assertIsNone(self.row('player#' + self.player, 'economy-fence-transition#transition-1'))


class IsolatedEnvironmentGuardTests(unittest.TestCase):
    def test_non_moto_execution_rejected_before_access(self):
        class FakeTable:
            name = 'project-s-isolated-economy-test-main'
            def get_item(self, **kwargs):
                raise AssertionError('must not contact database')
        with self.assertRaisesRegex(FenceError, 'MOCK_CONTEXT_REQUIRED'):
            transition_isolated(FakeTable(), None, player_id='p', identity_id='i', request_id='r',
                expected_fence=Fence(LEGACY, 0), expected_state_version=1, expected_snapshot_version=1,
                state_projector=None, wallet_projector=None, aggregate_projectors=None, aggregate_guard_factory=None)

