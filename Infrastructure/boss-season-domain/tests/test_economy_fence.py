"""Mock DynamoDB integration of the isolated, not-yet-wired fence prototype."""
import unittest
from unittest.mock import patch
from pathlib import Path
import sys

import boto3
from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / 'prototypes'))
from project_s_economy_fence import Fence, FenceError, LEGACY, PREVIEW, read_fence, transition, writer_condition


@mock_aws
class EconomyFenceTests(unittest.TestCase):
    def setUp(self):
        self.client = boto3.client('dynamodb', region_name='ap-northeast-2')
        self.table = boto3.resource('dynamodb', region_name='ap-northeast-2').create_table(
            TableName='project-s-isolated-economy-test-fence', BillingMode='PAY_PER_REQUEST',
            KeySchema=[{'AttributeName': 'pk', 'KeyType': 'HASH'}, {'AttributeName': 'sk', 'KeyType': 'RANGE'}],
            AttributeDefinitions=[{'AttributeName': 'pk', 'AttributeType': 'S'}, {'AttributeName': 'sk', 'AttributeType': 'S'}])
        self.player = 'player-a'
        self.table.put_item(Item={'pk': 'player#player-a', 'sk': 'state', 'version': 1,
                                  'storageMode': 'SERVER_ONLY_V1', 'profile': {'level': 7, 'exp': 42}})
        self.table.put_item(Item={'pk': 'player#player-a', 'sk': 'wallet', 'version': 1, 'gem': 600})
        self.ser = TypeSerializer()

    def enc(self, value):
        return {k: self.ser.serialize(v) for k, v in value.items()}

    def commit(self, request='transition-1', fence=None, state_version=1):
        return transition(self.table, self.client, player_id=self.player, request_id=request,
                          expected_fence=fence or Fence(LEGACY, 0),
                          expected_state_version=state_version, target_mode=PREVIEW)

    def write_gems(self, expected_fence, value):
        self.client.transact_write_items(TransactItems=[
            writer_condition(self.table.name, self.player, expected_fence, allowed_mode=expected_fence.mode),
            {'Update': {'TableName': self.table.name,
                'Key': self.enc({'pk': 'player#player-a', 'sk': 'wallet'}),
                'UpdateExpression': 'SET #gem = :g', 'ExpressionAttributeNames': {'#gem': 'gem'},
                'ExpressionAttributeValues': self.enc({':g': value})}}])

    def row(self, sk):
        return self.table.get_item(Key={'pk': 'player#player-a', 'sk': sk}, ConsistentRead=True).get('Item')

    def test_legacy_absence_and_participating_writer(self):
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.write_gems(Fence(LEGACY, 0), 500)
        self.assertEqual(self.row('wallet')['gem'], 500)
        self.assertIsNone(self.row('economy-write-fence'))

    def test_atomic_transition_preserves_profile_and_replays_once(self):
        first = self.commit()
        self.assertEqual(first, {'committedMode': PREVIEW, 'committedEpoch': 1, 'committedStateVersion': 2, 'replayed': False})
        self.assertEqual(self.row('state')['profile'], {'level': 7, 'exp': 42})
        self.assertEqual(self.row('state')['storageMode'], 'SERVER_AUTHORITATIVE_PREVIEW_V1')
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 1))
        self.assertTrue(self.commit()['replayed'])
        self.assertEqual(self.row('state')['version'], 2)
        with self.assertRaisesRegex(FenceError, 'REQUEST_ID_REUSED'):
            self.commit(state_version=2)

    def test_legacy_write_in_flight_fails_after_transition(self):
        stale = read_fence(self.table, self.player)
        self.commit()
        with self.assertRaises(ClientError) as caught:
            self.write_gems(stale, 700)
        self.assertEqual(caught.exception.response['Error']['Code'], 'TransactionCanceledException')
        self.assertEqual(self.row('wallet')['gem'], 600)
        self.write_gems(Fence(PREVIEW, 1), 500)
        self.assertEqual(self.row('wallet')['gem'], 500)

    def test_preview_epoch_rotation_fences_existing_writers(self):
        self.commit()
        old = read_fence(self.table, self.player)
        self.assertEqual(self.commit('transition-2', old, 2)['committedEpoch'], 2)
        with self.assertRaises(ClientError):
            self.write_gems(old, 700)
        self.assertEqual(self.row('wallet')['gem'], 600)
        self.write_gems(Fence(PREVIEW, 2), 300)
        self.assertEqual(self.row('wallet')['gem'], 300)

    def test_competing_transitions_cannot_both_commit(self):
        self.commit('winner')
        with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'):
            self.commit('loser')
        self.assertIsNone(self.row('economy-fence-transition#loser'))
        self.assertEqual(self.row('state')['version'], 2)

    def test_competitors_both_start_before_first_commit(self):
        send = self.client.transact_write_items
        winner = []
        def interleave(**kwargs):
            if not winner:
                winner.append('started')
                winner.append(self.commit('racing-winner'))
            return send(**kwargs)
        with patch.object(self.client, 'transact_write_items', side_effect=interleave):
            with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'):
                self.commit('racing-loser')
        self.assertFalse(winner[1]['replayed'])
        self.assertEqual(self.row('state')['version'], 2)
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 1))
        self.assertIsNone(self.row('economy-fence-transition#racing-loser'))

    def test_simultaneous_identical_transition_returns_one_commit(self):
        send = self.client.transact_write_items
        first = []
        def interleave(**kwargs):
            if not first:
                first.append('started')
                first.append(self.commit('same-request'))
            return send(**kwargs)
        with patch.object(self.client, 'transact_write_items', side_effect=interleave):
            second = self.commit('same-request')
        self.assertFalse(first[1]['replayed'])
        self.assertTrue(second['replayed'])
        self.assertEqual((first[1]['committedEpoch'], second['committedEpoch']), (1, 1))
        self.assertEqual(self.row('state')['version'], 2)

    def test_state_conflict_leaves_no_fence_or_receipt(self):
        with self.assertRaisesRegex(FenceError, 'FENCE_CONFLICT'):
            self.commit(state_version=2)
        self.assertEqual(read_fence(self.table, self.player), Fence(LEGACY, 0))
        self.assertIsNone(self.row('economy-fence-transition#transition-1'))
        self.assertEqual(self.row('state')['storageMode'], 'SERVER_ONLY_V1')

    def test_lost_commit_response_uses_same_receipt(self):
        send = self.client.transact_write_items
        lost = []
        def commit_then_lose(**kwargs):
            result = send(**kwargs)
            if not lost:
                lost.append(True)
                raise ClientError({'Error': {'Code': 'TransactionCanceledException', 'Message': 'simulated race'}}, 'TransactWriteItems')
            return result
        with patch.object(self.client, 'transact_write_items', side_effect=commit_then_lose):
            result = self.commit()
        self.assertTrue(result['replayed'])
        self.assertEqual(self.row('state')['version'], 2)
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 1))

    def test_fence_invariants_and_downgrade_fail_closed(self):
        with self.assertRaisesRegex(FenceError, 'FENCE_INVALID'):
            Fence(PREVIEW, 0)
        with self.assertRaisesRegex(FenceError, 'FENCE_INVALID'):
            Fence(LEGACY, True)
        with self.assertRaisesRegex(FenceError, 'FENCE_INVALID'):
            Fence(LEGACY, 1)
        with self.assertRaisesRegex(FenceError, 'FENCE_INVALID'):
            Fence([], 1)
        self.commit()
        with self.assertRaisesRegex(FenceError, 'TRANSITION_INVALID'):
            transition(self.table, self.client, player_id=self.player, request_id='downgrade',
                       expected_fence=Fence(PREVIEW, 1), expected_state_version=2, target_mode=LEGACY)
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 1))

    def test_legacy_writer_cannot_adopt_current_preview_fence(self):
        self.commit()
        current = read_fence(self.table, self.player)
        with self.assertRaisesRegex(FenceError, 'WRITER_MODE_NOT_ALLOWED'):
            writer_condition(self.table.name, self.player, current, allowed_mode=LEGACY)
        self.assertEqual(self.row('wallet')['gem'], 600)

    def test_old_receipt_is_never_labeled_current_after_rotation(self):
        self.commit('first')
        self.commit('second', Fence(PREVIEW, 1), 2)
        replay = self.commit('first')
        self.assertEqual(replay['committedEpoch'], 1)
        self.assertNotIn('epoch', replay)
        self.assertEqual(read_fence(self.table, self.player), Fence(PREVIEW, 2))

