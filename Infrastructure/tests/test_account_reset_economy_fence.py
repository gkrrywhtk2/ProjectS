"""Isolated Moto tests for the unconnected account reset fence seam."""
import sys
import unittest
import uuid
from pathlib import Path
from unittest.mock import Mock, patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(INFRA / 'boss-season-domain/python'), str(INFRA / 'prototypes')]
from project_s_account_reset import (AccountReset, EconomyFenceContext, _FencedPurgeDynamo, encoded,
                                     retired_identity_key, retired_player_key)
from project_s_boss.domain import BossError
from project_s_economy_fence import Fence, LEGACY, PREVIEW, writer_condition


@mock_aws
class AccountResetFenceTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource('dynamodb', region_name='ap-northeast-2')
        self.db = boto3.client('dynamodb', region_name='ap-northeast-2')
        def create(name, keys):
            return resource.create_table(TableName=name, BillingMode='PAY_PER_REQUEST',
                KeySchema=[{'AttributeName': k, 'KeyType': 'HASH' if i == 0 else 'RANGE'} for i, k in enumerate(keys)],
                AttributeDefinitions=[{'AttributeName': k, 'AttributeType': 'S'} for k in keys])
        self.players = create('players', ('pk', 'sk'))
        self.bosses = create('bosses', ('pk', 'sk'))
        self.directory = create('directory', ('playerId',))
        self.player, self.identity = str(uuid.uuid4()), 'guest-a'
        self.payload = {'playerId': self.player, 'requestId': str(uuid.uuid4())}
        self.players.put_item(Item={'pk': 'identity#' + self.identity, 'sk': 'mapping', 'playerId': self.player})
        self.players.put_item(Item={'pk': 'player#' + self.player, 'sk': 'wallet', 'gem': 600})
        self.context = EconomyFenceContext(self.player, Fence(LEGACY, 0), LEGACY, writer_condition)
        self.service = AccountReset(self.players, self.bosses, self.directory, self.db,
                                    fence_provider=lambda player: self.context)

    def read(self, key):
        return self.players.get_item(Key=key, ConsistentRead=True).get('Item') or {}

    def preview(self):
        self.players.put_item(Item={'pk': 'player#' + self.player, 'sk': 'economy-write-fence',
                                    'mode': PREVIEW, 'epoch': 1})

    def race(self, predicate, mutate, callback):
        actual = self.db.transact_write_items
        changed = []
        def interleave(**kwargs):
            if not changed and predicate(kwargs['TransactItems']):
                changed.append(True)
                mutate()
            return actual(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=interleave): callback()
        self.assertTrue(changed)

    def test_complete_replay_and_keep_fence(self):
        self.preview()
        self.context = EconomyFenceContext(self.player, Fence(PREVIEW, 1), PREVIEW, writer_condition)
        first = self.service.reset(self.identity, self.payload)
        self.assertFalse(first['completed'])
        self.assertTrue(self.service.reset(self.identity, self.payload)['completed'])
        self.assertTrue(self.service.reset(self.identity, self.payload)['completed'])
        self.assertEqual(self.read({'pk': 'player#' + self.player, 'sk': 'economy-write-fence'})['epoch'], 1)
        self.assertTrue(self.read(retired_identity_key(self.identity))['completed'])

    def test_missing_provider_context_fails_without_changes(self):
        self.service.fence_provider = lambda _: None
        with self.assertRaises(BossError): self.service.reset(self.identity, self.payload)
        self.assertTrue(self.read({'pk': 'identity#' + self.identity, 'sk': 'mapping'}))
        self.assertFalse(self.read(retired_identity_key(self.identity)))

    def test_initial_retirement_fence_race_preserves_mapping(self):
        def callback():
            with self.assertRaises(BossError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Put' in a and a['Put']['Item'].get('pk', {}).get('S') ==
                                      'retired-player#' + self.player for a in actions), self.preview, callback)
        self.assertTrue(self.read({'pk': 'identity#' + self.identity, 'sk': 'mapping'}))
        self.assertFalse(self.read(retired_identity_key(self.identity)))

    def test_batch_rejects_retirement_request_change(self):
        def mutate():
            self.players.put_item(Item={**retired_player_key(self.player), 'requestId': str(uuid.uuid4())})
        def callback():
            with self.assertRaises(ClientError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Delete' in a and a['Delete']['Key'].get('pk', {}).get('S') ==
                                      'player#' + self.player for a in actions), mutate, callback)
        self.assertEqual(self.read({'pk': 'player#' + self.player, 'sk': 'wallet'})['gem'], 600)
        self.assertFalse(self.read(retired_identity_key(self.identity))['completed'])

    def test_batch_rejects_changed_receipt(self):
        def mutate():
            self.players.update_item(Key=retired_identity_key(self.identity), UpdateExpression='SET completed = :yes',
                                     ExpressionAttributeValues={':yes': True})
        def callback():
            with self.assertRaises(ClientError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Delete' in a and a['Delete']['Key'].get('pk', {}).get('S') ==
                                      'player#' + self.player for a in actions), mutate, callback)
        self.assertEqual(self.read({'pk': 'player#' + self.player, 'sk': 'wallet'})['gem'], 600)

    def test_final_receipt_rejects_fence_change(self):
        self.assertFalse(self.service.reset(self.identity, self.payload)['completed'])
        def callback():
            with self.assertRaises(BossError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Update' in a and a['Update']['Key'].get('pk', {}).get('S') ==
                                      'retired-identity#' + self.identity for a in actions), self.preview, callback)
        self.assertFalse(self.read(retired_identity_key(self.identity))['completed'])

    def test_concurrent_completion_stops_stale_purge(self):
        def complete_other_worker():
            self.assertFalse(self.service.reset(self.identity, self.payload)['completed'])
            self.assertTrue(self.service.reset(self.identity, self.payload)['completed'])
            # A row created after completion must not be removed by the stale worker.
            self.players.put_item(Item={'pk': 'player#' + self.player, 'sk': 'wallet', 'gem': 777})
        def callback():
            with self.assertRaises(ClientError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Delete' in a and a['Delete']['Key'].get('pk', {}).get('S') ==
                                      'player#' + self.player for a in actions), complete_other_worker, callback)
        self.assertEqual(self.read({'pk': 'player#' + self.player, 'sk': 'wallet'})['gem'], 777)
        self.assertTrue(self.read(retired_identity_key(self.identity))['completed'])

    def test_directory_update_rejects_fence_change(self):
        self.directory.put_item(Item={'playerId': self.player})
        self.directory.put_item(Item={'playerId': '__META__', 'indexedPlayerCount': 1})
        self.assertFalse(self.service.reset(self.identity, self.payload)['completed'])
        def callback():
            with self.assertRaises(ClientError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Delete' in a and a['Delete']['Key'].get('playerId', {}).get('S') ==
                                      self.player for a in actions), self.preview, callback)
        self.assertTrue(self.directory.get_item(Key={'playerId': self.player}).get('Item'))
        self.assertFalse(self.read(retired_identity_key(self.identity))['completed'])

    def test_shared_index_fails_closed(self):
        self.players.put_item(Item={'pk': 'player#' + self.player, 'sk': 'mail#x'})
        self.players.put_item(Item={'pk': 'mail#admin', 'sk': 'mail#x', 'playerId': 'other'})
        with self.assertRaises(BossError) as caught: self.service.reset(self.identity, self.payload)
        self.assertEqual(caught.exception.code, 'ACCOUNT_RESET_FENCED_SHARED_INDEX_UNSUPPORTED')
        self.assertTrue(self.read({'pk': 'player#' + self.player, 'sk': 'wallet'}))
        self.assertEqual(self.read({'pk': 'mail#admin', 'sk': 'mail#x'})['playerId'], 'other')

    def test_rank_key_added_after_page_read_rejects_source_deletion(self):
        rank = {'pk': 'player#' + self.player, 'sk': 'boss-rank#season'}
        self.players.put_item(Item=rank)
        def mutate():
            self.players.update_item(Key=rank, UpdateExpression='SET rankKey = :rank',
                                     ExpressionAttributeValues={':rank': 'rank#entry'})
            self.players.put_item(Item={'pk': 'boss#season', 'sk': 'rank#entry', 'playerId': self.player})
        def callback():
            with self.assertRaises(ClientError): self.service.reset(self.identity, self.payload)
        self.race(lambda actions: any('Delete' in a and a['Delete']['Key'].get('sk', {}).get('S') ==
                                      'boss-rank#season' for a in actions), mutate, callback)
        self.assertEqual(self.read(rank)['rankKey'], 'rank#entry')
        self.assertEqual(self.read({'pk': 'boss#season', 'sk': 'rank#entry'})['playerId'], self.player)

    def test_purge_proxy_rejects_duplicate_keys_and_oversized_transactions(self):
        raw = Mock()
        key = encoded({'pk': 'player#' + self.player, 'sk': 'wallet'})
        action = {'Delete': {'TableName': 'players', 'Key': key}}
        guard = {'ConditionCheck': {'TableName': 'players', 'Key': key,
                                    'ConditionExpression': 'attribute_exists(pk)'}}
        proxy = _FencedPurgeDynamo(raw, 'players', self.player, self.context, [guard])
        with self.assertRaises(ClientError) as duplicate:
            proxy.transact_write_items(TransactItems=[action])
        self.assertEqual(duplicate.exception.response['Error']['Code'], 'ValidationException')
        unique = [{'Delete': {'TableName': 'players', 'Key': encoded(
            {'pk': 'player#' + self.player, 'sk': 'row#' + str(index)})}} for index in range(99)]
        with self.assertRaises(ClientError) as oversized:
            proxy.transact_write_items(TransactItems=unique)
        self.assertEqual(oversized.exception.response['Error']['Code'], 'ValidationException')
        raw.transact_write_items.assert_not_called()


if __name__ == '__main__': unittest.main()
