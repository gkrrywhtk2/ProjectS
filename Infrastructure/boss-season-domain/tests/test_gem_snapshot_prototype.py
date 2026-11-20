"""Isolated tests: no routes, AWS, payment, or blob service are contacted."""
import hashlib
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

import boto3
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(INFRA / 'prototypes'))
from project_s_gem_snapshot import GemSnapshotPrototype, GemSnapshotError


def h(value):
    return hashlib.sha256(value.encode()).hexdigest()


@mock_aws
class GemSnapshotPrototypeTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource('dynamodb', region_name='ap-northeast-2')
        self.db = boto3.client('dynamodb', region_name='ap-northeast-2')
        self.table = resource.create_table(TableName='project-s-isolated-economy-test-gem-snapshot',
            BillingMode='PAY_PER_REQUEST', KeySchema=[{'AttributeName': 'pk', 'KeyType': 'HASH'},
            {'AttributeName': 'sk', 'KeyType': 'RANGE'}], AttributeDefinitions=[
            {'AttributeName': 'pk', 'AttributeType': 'S'}, {'AttributeName': 'sk', 'AttributeType': 'S'}])
        self.now = 1000
        self.api = GemSnapshotPrototype(self.table, self.db, clock=lambda: self.now)
        self.api.create_player('a')
        self.ref = {'id': h('ref-a'), 'sha256': h('canonical-content')}
        self.api.issue_reference('a', 1, self.ref['id'], self.ref['sha256'], 2000)
        self.payload = {'gold': 11, 'runeRef': self.ref}
        self.api.save('a', 1, 'initial', 0, self.payload)

    def row(self, pk, sk):
        return self.table.get_item(Key={'pk': pk, 'sk': sk}, ConsistentRead=True).get('Item')

    def interleave(self, predicate, inner, outer):
        actual = self.db.transact_write_items
        calls = []
        def send(**kwargs):
            if not calls and predicate(kwargs['TransactItems']):
                calls.append(None)
                calls[0] = inner()
            return actual(**kwargs)
        with patch.object(self.db, 'transact_write_items', side_effect=send):
            result = outer()
        self.assertEqual(len(calls), 1)
        return result, calls[0]

    @staticmethod
    def has_put(items, sk):
        return any(x.get('Put', {}).get('Item', {}).get('sk', {}).get('S') == sk for x in items)

    def test_forged_gem_never_enters_snapshot_or_projection(self):
        for index, forged in enumerate((999999, -500, {'gem': 999}, [1, 2])):
            payload = {**self.payload, 'gem': forged}
            self.api.save('a', 1, 'save-' + str(index), 1 + index, payload)
        snap = self.row('player#a', 'non-gem-snapshot')
        self.assertNotIn('gem', snap)
        self.assertEqual(self.api.read('a', 1)['gem'], 0)
        for bad in ({**self.payload, 'bonusGem': 10}, {'gold': {'gem': 10}, 'runeRef': self.ref},
                    {'gold': 10, 'runeRef': {**self.ref, 'gem': 10}}):
            with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'invalid', 5, bad)

    def test_non_gem_save_and_grant_both_interleavings(self):
        snapshot, grant = self.interleave(lambda items: self.has_put(items, 'non-gem-snapshot'),
            lambda: self.api.grant('a', 1, 'buy-1', h('purchase-1'), 120),
            lambda: self.api.save('a', 1, 'save-1', 1, {**self.payload, 'gold': 37}))
        self.assertFalse(snapshot['replayed'])
        self.assertEqual(grant['committedBalance'], 120)
        self.assertEqual((self.api.read('a', 1)['gold'], self.api.read('a', 1)['gem']), (37, 120))
        grant, snapshot = self.interleave(lambda items: self.has_put(items, 'gem-wallet'),
            lambda: self.api.save('a', 1, 'save-2', 2, {**self.payload, 'gold': 45}),
            lambda: self.api.grant('a', 1, 'buy-2', h('purchase-2'), 120))
        self.assertEqual(grant['committedBalance'], 240)
        self.assertEqual(snapshot['committedSnapshotVersion'], 3)
        self.assertEqual((self.api.read('a', 1)['gold'], self.api.read('a', 1)['gem']), (45, 240))

    def test_non_gem_save_and_refund_both_interleavings(self):
        self.api.grant('a', 1, 'buy-1', h('purchase-1'), 120)
        self.api.grant('a', 1, 'buy-2', h('purchase-2'), 120)
        saved, refunded = self.interleave(lambda items: self.has_put(items, 'non-gem-snapshot'),
            lambda: self.api.refund('a', 1, 'refund-1', h('purchase-1')),
            lambda: self.api.save('a', 1, 'save-1', 1, {**self.payload, 'gold': 37, 'gem': 240}))
        self.assertEqual(refunded['committedBalance'], 120)
        self.assertEqual(saved['committedSnapshotVersion'], 2)
        refunded, saved = self.interleave(lambda items: self.has_put(items, 'gem-wallet'),
            lambda: self.api.save('a', 1, 'save-2', 2, {**self.payload, 'gold': 45, 'gem': 240}),
            lambda: self.api.refund('a', 1, 'refund-2', h('purchase-2')))
        self.assertEqual(refunded['committedBalance'], 0)
        self.assertEqual(saved['committedSnapshotVersion'], 3)
        self.assertEqual((self.api.read('a', 1)['gold'], self.api.read('a', 1)['gem']), (45, 0))

    def test_lost_response_replays_committed_result_and_token_cannot_be_reused(self):
        first = self.api.grant('a', 1, 'buy', h('purchase'), 120)
        replay = self.api.grant('a', 1, 'buy', h('purchase'), 120)
        self.assertFalse(first['replayed'])
        self.assertTrue(replay['replayed'])
        self.assertEqual(replay['committedGemVersion'], first['committedGemVersion'])
        with self.assertRaises(GemSnapshotError): self.api.grant('a', 1, 'another', h('purchase'), 120)
        with self.assertRaises(GemSnapshotError): self.api.grant('a', 1, 'buy', h('other'), 120)
        refund = self.api.refund('a', 1, 'refund', h('purchase'))
        replay = self.api.refund('a', 1, 'refund', h('purchase'))
        self.assertTrue(replay['replayed'])
        self.assertEqual(refund['committedGemVersion'], replay['committedGemVersion'])
        duplicate = self.api.refund('a', 1, 'different-event', h('purchase'))
        self.assertEqual(duplicate['status'], 'ALREADY_VOIDED')
        self.assertTrue(self.api.refund('a', 1, 'different-event', h('purchase'))['replayed'])
        self.assertEqual(self.api.read('a', 1)['gem'], 0)

    def test_lost_response_after_committed_transaction_recovers(self):
        actual = self.db.transact_write_items
        def lose_response(**kwargs):
            actual(**kwargs)
            raise ConnectionError('simulated lost response')
        with patch.object(self.db, 'transact_write_items', side_effect=lose_response):
            with self.assertRaises(ConnectionError): self.api.grant('a', 1, 'buy', h('purchase'), 120)
        replay = self.api.grant('a', 1, 'buy', h('purchase'), 120)
        self.assertTrue(replay['replayed'])
        self.assertEqual(self.api.read('a', 1)['gem'], 120)

    def test_void_before_grant_and_race_cannot_create_free_gems(self):
        self.assertEqual(self.api.refund('a', 1, 'void-first', h('voided'))['status'], 'VOIDED_BEFORE_GRANT')
        with self.assertRaises(GemSnapshotError): self.api.grant('a', 1, 'later-buy', h('voided'), 120)
        with self.assertRaises(GemSnapshotError):
            self.interleave(lambda items: self.has_put(items, 'gem-wallet'),
                lambda: self.api.refund('a', 1, 'racing-void', h('racing')),
                lambda: self.api.grant('a', 1, 'racing-buy', h('racing'), 120))
        self.assertEqual(self.api.read('a', 1)['gem'], 0)

    def test_concurrent_voids_with_different_request_ids_are_not_double_debited(self):
        self.api.grant('a', 1, 'buy', h('purchase'), 120)
        outer, inner = self.interleave(lambda items: self.has_put(items, 'gem-wallet'),
            lambda: self.api.refund('a', 1, 'void-inner', h('purchase')),
            lambda: self.api.refund('a', 1, 'void-outer', h('purchase')))
        self.assertEqual(inner['committedBalance'], 0)
        self.assertEqual(outer['status'], 'ALREADY_VOIDED')
        self.assertEqual(self.api.read('a', 1)['gem'], 0)

    def test_grant_wins_void_race_and_reversal_can_retry(self):
        refund, grant = self.interleave(lambda items: any(x.get('Put', {}).get('Item', {}).get('status', {}).get('S') ==
                                                           'VOIDED_BEFORE_GRANT' for x in items),
            lambda: self.api.grant('a', 1, 'racing-buy', h('racing'), 120),
            lambda: self.api.refund('a', 1, 'racing-void', h('racing')))
        self.assertEqual(grant['committedBalance'], 120)
        self.assertEqual(refund['committedBalance'], 0)
        self.assertEqual(self.api.read('a', 1)['gem'], 0)

    def test_cross_account_token_reference_and_epoch_rejected(self):
        self.api.create_player('b')
        with self.assertRaises(GemSnapshotError): self.api.save('b', 1, 'steal-ref', 0, self.payload)
        self.api.grant('a', 1, 'buy', h('purchase'), 120)
        with self.assertRaises(GemSnapshotError): self.api.grant('b', 1, 'steal-token', h('purchase'), 120)
        with self.assertRaises(GemSnapshotError): self.api.refund('b', 1, 'steal-refund', h('purchase'))
        self.table.update_item(Key={'pk': 'player#a', 'sk': 'gem-mode'}, UpdateExpression='SET #e = :two',
                               ExpressionAttributeNames={'#e': 'epoch'}, ExpressionAttributeValues={':two': 2})
        with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'stale-save', 1, self.payload)
        with self.assertRaises(GemSnapshotError): self.api.grant('a', 1, 'stale-buy', h('other'), 120)
        with self.assertRaises(GemSnapshotError): self.api.read('a', 1)
        with self.assertRaises(GemSnapshotError): self.api.save('a', 2, 'old-ref-epoch', 1, self.payload)

    def test_reference_not_issued_hash_mismatch_revocation_expiry_fail_closed(self):
        for ref in ({'id': h('missing'), 'sha256': self.ref['sha256']},
                    {'id': self.ref['id'], 'sha256': h('wrong')}):
            with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'bad-ref', 1, {'gold': 1, 'runeRef': ref})
        self.now = 2000
        with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'expired', 1, self.payload)
        with self.assertRaises(GemSnapshotError): self.api.read('a', 1)
        self.now = 1000
        self.api.revoke_reference('a', 1, self.ref['id'])
        with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'revoked', 1, self.payload)
        with self.assertRaises(GemSnapshotError): self.api.read('a', 1)
        self.assertEqual(self.row('player#a', 'non-gem-snapshot')['version'], 1)

    def test_no_rune_content_reads_or_queries_for_normal_save(self):
        # Count keys/actions for a fixed-size metadata save. Content may be
        # arbitrarily large in an imagined separate store; no such store exists.
        get, query, tx = self.table.get_item, self.table.query, self.db.transact_write_items
        with patch.object(self.table, 'get_item', wraps=get) as reads, patch.object(self.table, 'query', wraps=query) as queries, \
             patch.object(self.db, 'transact_write_items', wraps=tx) as writes:
            self.api.save('a', 1, 'metadata-only', 1, {**self.payload, 'gold': 99})
        self.assertEqual(reads.call_count, 1)  # operation receipt only
        queries.assert_not_called()
        self.assertEqual(writes.call_count, 1)
        keys = [next(iter(a.values())).get('Key') or next(iter(a.values())).get('Item')
                for a in writes.call_args.kwargs['TransactItems']]
        self.assertFalse(any(k.get('sk', {}).get('S', '').startswith('rune#') for k in keys))

    def test_snapshot_cas_rejects_stale_write(self):
        self.api.save('a', 1, 'fresh', 1, {**self.payload, 'gold': 22})
        with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'stale', 1, self.payload)
        self.assertEqual(self.api.read('a', 1)['gold'], 22)

    def test_refund_preserves_negative_debt_against_old_snapshot(self):
        self.api.grant('a', 1, 'buy', h('purchase'), 120)
        # Model a separately authorized 100-gem spend; spend is not part of
        # this prototype and requires its own operation and receipt design.
        self.table.update_item(Key={'pk': 'player#a', 'sk': 'gem-wallet'},
            UpdateExpression='SET balance = :balance, #v = :version',
            ExpressionAttributeNames={'#v': 'version'}, ExpressionAttributeValues={':balance': 20, ':version': 2})
        self.assertEqual(self.api.refund('a', 1, 'void', h('purchase'))['committedBalance'], -100)
        self.api.save('a', 1, 'old-gem-save', 1, {**self.payload, 'gem': 120})
        self.assertEqual(self.api.read('a', 1)['gem'], -100)

    def test_reference_revoked_between_preflight_and_commit_fails_closed(self):
        with self.assertRaises(GemSnapshotError):
            self.interleave(lambda items: self.has_put(items, 'non-gem-snapshot'),
                lambda: self.api.revoke_reference('a', 1, self.ref['id']),
                lambda: self.api.save('a', 1, 'racing-save', 1, self.payload))
        self.assertEqual(self.row('player#a', 'non-gem-snapshot')['version'], 1)

    def test_reference_lifetime_uses_server_clock_and_cannot_guarantee_commit_time(self):
        self.now = 2000
        # There is no request field or positional argument for a client clock.
        with self.assertRaises(TypeError): self.api.save('a', 1, 'spoof', 1, self.payload, 1000)
        with self.assertRaises(GemSnapshotError): self.api.save('a', 1, 'expired', 1, self.payload)
        self.now = 1999
        def expire_in_flight():
            self.now = 2000
        saved, _ = self.interleave(lambda items: self.has_put(items, 'non-gem-snapshot'),
                                   expire_in_flight,
                                   lambda: self.api.save('a', 1, 'expiry-race', 1, self.payload))
        # DynamoDB evaluates the earlier sampled timestamp, not its own clock.
        self.assertEqual(saved['committedSnapshotVersion'], 2)
        with self.assertRaises(GemSnapshotError): self.api.read('a', 1)


if __name__ == '__main__': unittest.main()
