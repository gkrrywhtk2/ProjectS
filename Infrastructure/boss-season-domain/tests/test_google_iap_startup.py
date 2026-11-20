import sys
import unittest
from pathlib import Path
from uuid import uuid4
from unittest.mock import patch

import boto3
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'python'))
from project_s_google_iap import GooglePurchaseRejected, validate_google_test_consumable, commit_google_test_grant
from project_s_google_iap_startup import (queue_google_test_void, apply_google_test_pending_voids,
                                         reconcile_google_test_pending_voids)
from test_google_iap import test_purchase


@mock_aws
class GoogleStartupRefundTests(unittest.TestCase):
    def setUp(self):
        db = boto3.resource('dynamodb', region_name='us-east-1')
        self.table = db.create_table(TableName='startup-voids', BillingMode='PAY_PER_REQUEST',
            KeySchema=[{'AttributeName': 'pk', 'KeyType': 'HASH'}, {'AttributeName': 'sk', 'KeyType': 'RANGE'}],
            AttributeDefinitions=[{'AttributeName': 'pk', 'AttributeType': 'S'}, {'AttributeName': 'sk', 'AttributeType': 'S'}])
        self.client = boto3.client('dynamodb', region_name='us-east-1')
        self.player = str(uuid4())
        self.wallet_key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
        self.snapshot_key = {'pk': 'player#' + self.player, 'sk': 'player-snapshot'}
        wallet = {**self.wallet_key, 'version': 1, 'gem': 0, 'gold': 5, 'createdAt': 1, 'updatedAt': 1}
        snapshot = {'snapshotVersion': 1, 'wallet': {k: wallet[k] for k in ('version', 'gem', 'gold', 'createdAt', 'updatedAt')}, 'progress': {'stage': 3}}
        self.table.put_item(Item=wallet)
        self.table.put_item(Item={**self.snapshot_key, 'snapshotVersion': 1, 'snapshot': snapshot})

    def grant(self, token, version):
        grant = validate_google_test_consumable(test_purchase(self.player), token, player_id=self.player)
        commit_google_test_grant(self.table, self.client, player_id=self.player, grant=grant, expected_snapshot_version=version, now=100)

    def queue(self, token='token1', client=None):
        return queue_google_test_void(self.table, client or self.client,
            voided_purchase={'purchaseToken': token, 'voidedTimeMillis': '1234'}, now=200)

    def apply(self, version, request='request1', client=None):
        return apply_google_test_pending_voids(self.table, client or self.client,
            player_id=self.player, request_id=request, expected_snapshot_version=version, now=300)

    def test_queue_is_idempotent_and_does_not_change_wallet_or_store_token(self):
        self.grant('token1', 1)
        self.assertEqual(self.queue()['status'], 'queued')
        self.assertEqual(self.queue()['status'], 'queued')
        self.assertEqual(self.table.get_item(Key=self.wallet_key)['Item']['gem'], 120)
        all_items = str(self.table.scan()['Items'])
        self.assertNotIn('token1', all_items)
        self.assertEqual(self.table.get_item(Key=self.snapshot_key)['Item']['snapshotVersion'], 2)

    def test_apply_multiple_refunds_once_and_duplicate_requests(self):
        self.grant('token1', 1)
        self.grant('token2', 2)
        self.queue('token1')
        self.queue('token2')
        outcome = self.apply(3)
        self.assertEqual((outcome['appliedCount'], outcome['snapshot']['wallet']['gem'], outcome['snapshot']['snapshotVersion']), (2, 0, 4))
        self.assertEqual(outcome['snapshot']['wallet']['version'], 4)
        self.assertEqual(outcome['snapshot']['progress'], {'stage': 3})
        self.assertTrue(self.apply(3)['replayed'])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)['Item']['gem'], 0)
        self.assertEqual(self.queue('token1')['status'], 'replayed')
        with self.assertRaisesRegex(GooglePurchaseRejected, 'REQUEST_ID_REUSED'):
            self.apply(4)

    def test_empty_batch_has_no_wallet_change_and_is_idempotent(self):
        self.assertEqual(self.apply(1)['appliedCount'], 0)
        self.assertTrue(self.apply(1)['replayed'])
        self.assertEqual(self.table.get_item(Key=self.snapshot_key)['Item']['snapshotVersion'], 1)

    def test_response_loss_replays_exactly_once(self):
        self.grant('token1', 1)
        self.queue()
        real = self.client
        class Lost:
            def transact_write_items(self, **kwargs):
                real.transact_write_items(**kwargs)
                raise TimeoutError('lost')
        with self.assertRaises(TimeoutError): self.apply(2, client=Lost())
        self.assertTrue(self.apply(2)['replayed'])
        self.assertEqual(self.table.get_item(Key=self.wallet_key)['Item']['gem'], 0)

    def test_stale_version_and_later_snapshot_change_fail_closed(self):
        self.grant('token1', 1)
        self.queue()
        with self.assertRaisesRegex(GooglePurchaseRejected, 'STATE_CONFLICT'):
            self.apply(1)
        self.apply(2)
        item = self.table.get_item(Key=self.snapshot_key)['Item']
        item['snapshotVersion'] += 1
        self.table.put_item(Item=item)
        with self.assertRaisesRegex(GooglePurchaseRejected, 'STATE_CONFLICT'):
            self.apply(2)

    def test_retired_player_and_partial_refund_are_rejected(self):
        self.grant('token1', 1)
        with self.assertRaisesRegex(GooglePurchaseRejected, 'PARTIAL_VOID_UNSUPPORTED'):
            queue_google_test_void(self.table, self.client,
                voided_purchase={'purchaseToken': 'token1', 'voidedTimeMillis': '1234', 'voidedQuantity': 1}, now=200)
        self.table.put_item(Item={'pk': 'retired-player#' + self.player, 'sk': 'reset'})
        with self.assertRaisesRegex(GooglePurchaseRejected, 'STATE_CONFLICT'):
            self.queue()

    def test_new_pending_during_apply_causes_no_partial_commit(self):
        self.grant('token1', 1)
        self.grant('token2', 2)
        self.queue('token1')
        real = self.client
        outer = self
        class Concurrent:
            def transact_write_items(self, **kwargs):
                outer.queue('token2')
                return real.transact_write_items(**kwargs)
        with self.assertRaisesRegex(GooglePurchaseRejected, 'STATE_CONFLICT'):
            self.apply(3, client=Concurrent())
        self.assertEqual(self.table.get_item(Key=self.wallet_key)['Item']['gem'], 240)
        self.assertEqual(self.apply(3)['appliedCount'], 2)

    def test_authenticated_reconciliation_queues_without_debit(self):
        self.grant('token1', 1)
        self.grant('token2', 2)
        class Response:
            status_code = 200
            def __init__(self, page): self.page = page
            def json(self):
                if self.page == 1:
                    return {'voidedPurchases': [{'purchaseToken': 'token1', 'voidedTimeMillis': '1234'}],
                            'tokenPagination': {'nextPageToken': 'next'}}
                return {'voidedPurchases': [{'purchaseToken': 'token2', 'voidedTimeMillis': '1234'}]}
        class Session:
            def get(self, url, params, timeout):
                return Response(2 if params.get('token') else 1)
        result = reconcile_google_test_pending_voids(self.table, self.client, {'type': 'external_account'},
            now=200, enabled=True, session_factory=lambda _: Session())
        self.assertEqual((result['status'], result['pages'], result['queued']), ('complete', 2, 2))
        self.assertEqual(self.table.get_item(Key=self.wallet_key)['Item']['gem'], 240)
        self.assertEqual(self.apply(3)['appliedCount'], 2)


if __name__ == '__main__':
    unittest.main()
