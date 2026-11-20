"""Mock-only tests of the optional per-player withdrawal fence seam."""
import sys
import unittest
from pathlib import Path
from unittest.mock import Mock, patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
sys.path[:0] = [str(INFRA / 'boss-season-domain/python'), str(INFRA / 'prototypes')]
from project_s_account_reset import AccountReset, EconomyFenceContext
from project_s_account_withdrawal import Withdrawal, GRACE, key, queue_key, check
from project_s_boss.domain import BossError
from project_s_economy_fence import Fence, LEGACY, PREVIEW, writer_condition


@mock_aws
class WithdrawalEconomyFenceTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource('dynamodb', region_name='ap-northeast-2')
        self.db = boto3.client('dynamodb', region_name='ap-northeast-2')
        def create(name, keys):
            return resource.create_table(TableName=name, BillingMode='PAY_PER_REQUEST',
                KeySchema=[{'AttributeName': k, 'KeyType': 'HASH' if i == 0 else 'RANGE'} for i, k in enumerate(keys)],
                AttributeDefinitions=[{'AttributeName': k, 'AttributeType': 'S'} for k in keys])
        self.table, self.bosses = create('players', ('pk', 'sk')), create('bosses', ('pk', 'sk'))
        self.directory = create('directory', ('playerId',))
        self.now = 2_000_000_000
        self.player = 'player-a'
        self.identity = 'guest-a'
        self.table.put_item(Item={'pk': 'identity#' + self.identity, 'sk': 'mapping', 'playerId': self.player})
        for sk in ('state', 'wallet'):
            self.table.put_item(Item={'pk': 'player#' + self.player, 'sk': sk, 'version': 1})
        self.contexts = {self.player: EconomyFenceContext(self.player, Fence(LEGACY, 0), LEGACY, writer_condition)}
        self.service = Withdrawal(self.table, self.db, now=lambda: self.now, fence_provider=self.contexts.get)
        self.reset = AccountReset(self.table, self.bosses, self.directory, self.db)

    def auth(self, player=None, identity=None):
        return check(self.table.name, {'pk': 'identity#' + (identity or self.identity), 'sk': 'mapping'},
                     'playerId = :p', {':p': player or self.player})

    def challenge(self, player=None, identity=None):
        player, identity = player or self.player, identity or self.identity
        response = self.service.challenge(player, identity, None, 'guest', self.auth(player, identity))
        return self.service.request(response, identity)

    def submit(self, request, player=None, identity=None):
        return self.service.submit(request, player or self.player, None, 'guest', self.auth(player, identity))

    def set_preview_fence(self, player=None):
        self.table.put_item(Item={'pk': 'player#' + (player or self.player), 'sk': 'economy-write-fence',
                                  'mode': PREVIEW, 'epoch': 1})

    def race_before(self, predicate, mutate, callback):
        send = self.db.transact_write_items
        changed = []
        def interleave(**kwargs):
            if not changed and predicate(kwargs['TransactItems']):
                changed.append(True)
                mutate()
            return send(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=interleave):
            callback()
        self.assertTrue(changed)

    def test_challenge_submit_cancel_and_fence_duplicate_avoidance(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.assertEqual(receipt['deletionDueAt'], self.now + GRACE)
        mapping = self.table.get_item(Key={'pk': 'identity#' + self.identity, 'sk': 'mapping'})['Item']
        result = self.service.guest_sign_in(self.identity, mapping, None)
        self.assertIn('guestSession', result)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'ACTIVE')
        self.assertFalse(self.service.read(queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1])))

    def test_provider_failure_and_wrong_player_fail_closed(self):
        self.contexts.clear()
        with self.assertRaises(BossError) as caught: self.challenge()
        self.assertEqual(caught.exception.code, 'WITHDRAWAL_FENCE_UNAVAILABLE')
        self.contexts[self.player] = EconomyFenceContext('other', Fence(LEGACY, 0), LEGACY, writer_condition)
        with self.assertRaises(BossError): self.challenge()
        self.assertFalse(self.service.read(key(self.player)))

    def test_submit_is_fenced_when_epoch_changes_after_read(self):
        request = self.challenge()
        def callback():
            with self.assertRaises(BossError) as caught: self.submit(request)
            self.assertEqual(caught.exception.code, 'WITHDRAWAL_ACCOUNT_CHANGED')
        self.race_before(lambda items: any('Put' in x and x['Put']['Item'].get('pk', {}).get('S') ==
                                           'account-withdrawal#' + self.player for x in items),
                         self.set_preview_fence, callback)
        self.assertFalse(self.service.read(key(self.player)))
        self.assertFalse(self.service.read(queue_key(self.now + GRACE, request['pk'].split('#', 1)[1])))

    def test_cancel_is_fenced_after_pending_request(self):
        request = self.challenge()
        self.submit(request)
        mapping = self.table.get_item(Key={'pk': 'identity#' + self.identity, 'sk': 'mapping'})['Item']
        def callback():
            with self.assertRaises(BossError) as caught: self.service.guest_sign_in(self.identity, mapping, None)
            self.assertEqual(caught.exception.code, 'WITHDRAWAL_ACCOUNT_CHANGED')
        self.race_before(lambda items: any('Delete' in x and x['Delete']['Key'].get('pk', {}).get('S') ==
                                           'account-withdrawal-queue' for x in items), self.set_preview_fence, callback)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'PENDING_DELETION')

    def test_queue_collision_does_not_replace_another_player(self):
        request = self.challenge()
        qkey = queue_key(self.now + GRACE, request['pk'].split('#', 1)[1])
        self.table.put_item(Item={**qkey, 'playerId': 'other', 'requestId': 'other-request'})
        with self.assertRaises(BossError): self.submit(request)
        self.assertEqual(self.service.read(qkey)['playerId'], 'other')
        self.assertFalse(self.service.read(key(self.player)))

    def test_cancel_does_not_delete_another_players_queue_row(self):
        request = self.challenge()
        receipt = self.submit(request)
        qkey = queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1])
        self.table.put_item(Item={**qkey, 'playerId': 'other', 'requestId': 'other-request'})
        mapping = self.service.read({'pk': 'identity#' + self.identity, 'sk': 'mapping'})
        with self.assertRaises(BossError): self.service.guest_sign_in(self.identity, mapping, None)
        self.assertEqual(self.service.read(qkey)['playerId'], 'other')
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'PENDING_DELETION')

    def test_sign_in_fragment_contains_fence(self):
        request = self.challenge()
        self.submit(request)
        _, changes = self.service.sign_in(self.player, new_epoch='epoch')
        self.assertTrue(any(x.get('ConditionCheck', {}).get('Key', {}).get('sk', {}).get('S') ==
                            'economy-write-fence' for x in changes))
        self.set_preview_fence()
        with self.assertRaises(ClientError): self.db.transact_write_items(TransactItems=changes)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'PENDING_DELETION')

    def test_deleting_purge_batch_is_fenced_when_epoch_changes(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        queued = self.service.read(queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1]))
        self.service.purge_step(queued, self.reset)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'DELETING')
        # Restore a remaining player row to model a later bounded purge page.
        self.table.put_item(Item={'pk': 'player#' + self.player, 'sk': 'wallet', 'gem': 600})
        def callback():
            with self.assertRaises(ClientError): self.service.purge_step(queued, self.reset)
        self.race_before(lambda items: any('Delete' in x and x['Delete']['Key'].get('pk', {}).get('S') ==
                                           'player#' + self.player for x in items), self.set_preview_fence, callback)
        self.assertEqual(self.table.get_item(Key={'pk': 'player#' + self.player, 'sk': 'wallet'})['Item']['gem'], 600)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'DELETING')

    def test_deleting_purge_batch_rejects_changed_request(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        queued = self.service.read(queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1]))
        self.service.purge_step(queued, self.reset)
        self.table.put_item(Item={'pk': 'player#' + self.player, 'sk': 'wallet', 'gem': 600})
        def mutate():
            self.table.update_item(Key=key(self.player), UpdateExpression='SET requestId = :r',
                                   ExpressionAttributeValues={':r': 'different-request'})
        def callback():
            with self.assertRaises(ClientError): self.service.purge_step(queued, self.reset)
        self.race_before(lambda items: any('Delete' in x and x['Delete']['Key'].get('pk', {}).get('S') ==
                                           'player#' + self.player for x in items), mutate, callback)
        self.assertEqual(self.service.read({'pk': 'player#' + self.player, 'sk': 'wallet'})['gem'], 600)

    def test_fence_tombstone_survives_purge(self):
        self.set_preview_fence()
        self.contexts[self.player] = EconomyFenceContext(self.player, Fence(PREVIEW, 1), PREVIEW, writer_condition)
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        qkey = queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1])
        queued = self.service.read(qkey)
        for _ in range(10):
            self.service.purge_step(queued, self.reset)
            if not self.service.read(qkey): break
        self.assertFalse(self.service.read(qkey))
        self.assertEqual(self.service.read({'pk': 'player#' + self.player, 'sk': 'economy-write-fence'})['epoch'], 1)
        self.assertTrue(self.service.read({'pk': 'retired-player#' + self.player, 'sk': 'reset'}))

    def test_apple_revocation_is_not_called_without_durable_fence(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        queued = self.service.read(queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1]))
        self.table.put_item(Item={'pk': 'apple-player#' + self.player, 'sk': 'auth', 'subject': 'apple-subject'})
        self.table.put_item(Item={'pk': 'apple-subject#apple-subject', 'sk': 'auth', 'playerId': self.player,
                                 'identityId': self.identity, 'revocationCiphertext': 'encrypted'})
        revoked = Mock()
        for _ in range(5):
            try: self.service.purge_step(queued, self.reset, revoked)
            except RuntimeError: break
        else: self.fail('revocation guard did not stop the purge')
        revoked.assert_not_called()
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'PENDING_DELETION')
        self.assertTrue(self.service.read({'pk': 'player#' + self.player, 'sk': 'state'}))
        self.assertTrue(self.service.read({'pk': 'apple-subject#apple-subject', 'sk': 'auth'}))

    def test_final_cleanup_epoch_change_preserves_queue_and_identity(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        qkey = queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1])
        queued = self.service.read(qkey)
        self.service.purge_step(queued, self.reset)
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'DELETING')
        def callback():
            with self.assertRaises(BossError) as caught: self.service.purge_step(queued, self.reset)
            self.assertEqual(caught.exception.code, 'WITHDRAWAL_ACCOUNT_CHANGED')
        self.race_before(lambda items: any('Delete' in x and x['Delete']['Key'].get('pk', {}).get('S') ==
                                           'account-withdrawal-queue' for x in items), self.set_preview_fence, callback)
        self.assertTrue(self.service.read(qkey))
        self.assertTrue(self.service.read({'pk': 'identity#' + self.identity, 'sk': 'mapping'}))
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'DELETING')

    def test_final_cleanup_does_not_delete_replaced_queue_row(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        qkey = queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1])
        queued = self.service.read(qkey)
        self.service.purge_step(queued, self.reset)
        self.table.put_item(Item={**qkey, 'playerId': 'other', 'requestId': 'other-request'})
        with self.assertRaises(BossError): self.service.purge_step(queued, self.reset)
        self.assertEqual(self.service.read(qkey)['playerId'], 'other')
        self.assertTrue(self.service.read({'pk': 'identity#' + self.identity, 'sk': 'mapping'}))
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'DELETING')

    def test_shared_index_cleanup_fails_before_deleting_batch(self):
        request = self.challenge()
        receipt = self.submit(request)
        self.now += GRACE
        queued = self.service.read(queue_key(receipt['deletionDueAt'], request['pk'].split('#', 1)[1]))
        self.table.put_item(Item={'pk': 'player#' + self.player, 'sk': 'mail#other'})
        self.table.put_item(Item={'pk': 'mail#admin', 'sk': 'mail#other'})
        with self.assertRaises(BossError) as caught: self.service.purge_step(queued, self.reset)
        self.assertEqual(caught.exception.code, 'WITHDRAWAL_FENCED_SHARED_INDEX_UNSUPPORTED')
        for sk in ('state', 'wallet', 'mail#other'):
            self.assertTrue(self.service.read({'pk': 'player#' + self.player, 'sk': sk}))
        self.assertTrue(self.service.read({'pk': 'mail#admin', 'sk': 'mail#other'}))

    def test_sweep_cursor_and_per_player_context_prevent_starvation_and_leakage(self):
        other = 'player-b'
        self.contexts[other] = EconomyFenceContext(other, Fence(LEGACY, 0), LEGACY, writer_condition)
        for player, identity, request in ((self.player, self.identity, 'A'), (other, 'guest-b', 'B')):
            self.table.put_item(Item={'pk': 'identity#' + identity, 'sk': 'mapping', 'playerId': player})
            self.table.put_item(Item={'pk': 'player#' + player, 'sk': 'state', 'version': 1})
            self.table.put_item(Item={**key(player), 'requestId': request, 'withdrawalStatus': 'PENDING_DELETION',
                                     'deletionDueAt': self.now, 'identity': identity})
            self.table.put_item(Item={**queue_key(self.now, request), 'playerId': player, 'requestId': request})
        self.set_preview_fence(self.player)
        with self.assertLogs(level='ERROR'):
            first = self.service.sweep(self.bosses, self.directory, budget=1)
        self.assertEqual(first['nextCursor'], queue_key(self.now, 'A'))
        self.assertEqual(self.service.read(key(self.player))['withdrawalStatus'], 'PENDING_DELETION')
        second = self.service.sweep(self.bosses, self.directory, budget=1, cursor=first['nextCursor'])
        self.assertIsNone(second['nextCursor'])
        self.assertEqual(self.service.read(key(other))['withdrawalStatus'], 'DELETING')
        self.assertTrue(self.service.read({'pk': 'player#' + self.player, 'sk': 'state'}))
        self.assertFalse(self.service.read({'pk': 'player#' + other, 'sk': 'state'}))

    def test_sweep_interruption_returns_last_processed_cursor(self):
        for player, identity, request in ((self.player, self.identity, 'A'), ('player-b', 'guest-b', 'B')):
            self.contexts[player] = EconomyFenceContext(player, Fence(LEGACY, 0), LEGACY, writer_condition)
            self.table.put_item(Item={**key(player), 'requestId': request, 'withdrawalStatus': 'PENDING_DELETION',
                                     'deletionDueAt': self.now, 'identity': identity})
            self.table.put_item(Item={**queue_key(self.now, request), 'playerId': player, 'requestId': request})
        with patch('project_s_account_withdrawal.time.monotonic', side_effect=[0, 1, 19]):
            result = self.service.sweep(self.bosses, self.directory, budget=2)
        self.assertEqual(result['nextCursor'], queue_key(self.now, 'A'))
        self.assertEqual(self.service.read(key('player-b'))['withdrawalStatus'], 'PENDING_DELETION')


