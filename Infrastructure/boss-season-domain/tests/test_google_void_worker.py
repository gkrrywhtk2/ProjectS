import os
import sys
import unittest
from pathlib import Path
from unittest.mock import patch
from uuid import uuid4

import boto3
from moto import mock_aws
from botocore.exceptions import ClientError

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'python'))
from project_s_google_void_worker import LEASE_SECONDS, STATUS_KEY, WINDOW_SECONDS, lambda_handler, run_reconciliation
from project_s_google_iap import (commit_google_test_grant, reconcile_google_test_voids,
                                  validate_google_test_consumable)
from test_google_iap import test_purchase


@mock_aws
class GoogleVoidWorkerTests(unittest.TestCase):
    def setUp(self):
        dynamodb = boto3.resource('dynamodb', region_name='us-east-1')
        self.table = dynamodb.create_table(
            TableName='project-s-dev-player-state', BillingMode='PAY_PER_REQUEST',
            KeySchema=[{'AttributeName': 'pk', 'KeyType': 'HASH'}, {'AttributeName': 'sk', 'KeyType': 'RANGE'}],
            AttributeDefinitions=[{'AttributeName': 'pk', 'AttributeType': 'S'}, {'AttributeName': 'sk', 'AttributeType': 'S'}])
        self.client = boto3.client('dynamodb', region_name='us-east-1')

    def status(self):
        return self.table.get_item(Key=STATUS_KEY, ConsistentRead=True)['Item']

    def complete(self, table, client, config, *, now, enabled, guard_snapshot_aggregates):
        self.assertTrue(enabled)
        self.assertTrue(guard_snapshot_aggregates)
        return {'status': 'complete', 'revoked': 2, 'replayed': 3, 'unmatched': 0, 'pages': 4}

    def test_disabled_or_wrong_environment_never_accesses_external_services(self):
        for env in ({}, {'PROJECT_S_ENVIRONMENT': 'live', 'GOOGLE_VOID_RECONCILIATION_ENABLED': 'true'},
                    {'PROJECT_S_ENVIRONMENT': 'dev', 'GOOGLE_VOID_RECONCILIATION_ENABLED': 'false'}):
            with self.subTest(env=env), patch.dict(os.environ, env, clear=True):
                self.assertEqual(lambda_handler({}, None), {'status': 'disabled'})

    def test_complete_only_records_aggregate_progress(self):
        self.assertEqual(run_reconciliation(self.table, self.client, {}, now=1000, reconcile=self.complete),
                         {'status': 'complete', 'pages': 4})
        item = self.status()
        self.assertEqual((item['lastCompletedAt'], item['status'], item['revokedCount']), (1000, 'complete', 2))
        self.assertNotIn('purchaseToken', item)

    def test_failure_and_unmatched_do_not_advance_success_or_leak_tokens(self):
        run_reconciliation(self.table, self.client, {}, now=1000, reconcile=self.complete)
        def failure(*args, **kwargs): raise ValueError('private-purchase-token')
        for reconciler in (failure, lambda *args, **kwargs: {'status': 'incomplete'}):
            with self.subTest(reconciler=reconciler), self.assertRaisesRegex(RuntimeError, '^GOOGLE_VOID_RECONCILIATION_FAILED$'):
                run_reconciliation(self.table, self.client, {}, now=1100, reconcile=reconciler)
            self.assertEqual(self.status()['lastCompletedAt'], 1000)
            self.assertEqual(self.status()['status'], 'failed')
            self.assertNotIn('private-purchase-token', str(self.status()))

    def test_thirty_day_outage_sets_persistent_gap_and_fails_closed(self):
        run_reconciliation(self.table, self.client, {}, now=1000, reconcile=self.complete)
        for now in (1000 + WINDOW_SECONDS, 1001 + WINDOW_SECONDS):
            with self.assertRaisesRegex(RuntimeError, '^GOOGLE_VOID_RECONCILIATION_FAILED$'):
                run_reconciliation(self.table, self.client, {}, now=now, reconcile=self.complete)
            self.assertEqual(self.status()['lastCompletedAt'], 1000)
            self.assertEqual(self.status()['historyGapAt'], 1000 + WINDOW_SECONDS)

    def test_uninterrupted_full_window_scan_can_advance(self):
        run_reconciliation(self.table, self.client, {}, now=1000, reconcile=self.complete)
        run_reconciliation(self.table, self.client, {}, now=1000 + WINDOW_SECONDS - 1, reconcile=self.complete)
        self.assertEqual(self.status()['lastCompletedAt'], 1000 + WINDOW_SECONDS - 1)

    def test_status_records_only_safe_failure_categories_and_clears_on_success(self):
        from project_s_google_iap import GooglePurchaseRejected, GoogleVerificationUnavailable
        for exception, expected in ((GooglePurchaseRejected('PARTIAL_VOID_UNSUPPORTED'), 'PARTIAL_VOID_UNSUPPORTED'),
                                    (GoogleVerificationUnavailable('secret token'), 'GOOGLE_UNAVAILABLE'),
                                    (ValueError('secret token'), 'OTHER_ERROR')):
            def failure(*args, **kwargs): raise exception
            with self.subTest(expected=expected), self.assertRaises(RuntimeError):
                run_reconciliation(self.table, self.client, {}, now=1000, reconcile=failure)
            self.assertEqual(self.status()['failureReason'], expected)
            self.assertNotIn('secret token', str(self.status()))
        run_reconciliation(self.table, self.client, {}, now=1001, reconcile=self.complete)
        self.assertNotIn('failureReason', self.status())

    def test_worker_uses_single_immediate_refund_path_and_is_idempotent(self):
        self.assertIs(run_reconciliation.__kwdefaults__['reconcile'], reconcile_google_test_voids)
        player = str(uuid4())
        wallet_key = {'pk': 'player#' + player, 'sk': 'wallet'}
        snapshot_key = {'pk': 'player#' + player, 'sk': 'player-snapshot'}
        wallet = {**wallet_key, 'version': 1, 'gem': 0, 'gold': 9, 'updatedAt': 1}
        snapshot = {'snapshotVersion': 1, 'wallet': {'version': 1, 'gem': 0, 'gold': 9}}
        self.table.put_item(Item={'pk': 'player#' + player, 'sk': 'gem-authority', 'mode': 'SERVER_OWNED_GEM_TEST_V1'})
        for section, sk in (('profileState', 'state'), ('resources', 'resource-state'),
                            ('heroes', 'hero-state'), ('skills', 'skill-state'), ('stages', 'stage-state'),
                            ('box', 'box-state'), ('runes', 'rune-state')):
            snapshot[section] = {'version': 1}
            self.table.put_item(Item={'pk': 'player#' + player, 'sk': sk, 'version': 1})
        snapshot['profileState']['profile'] = {'progressionVersion': 0}
        self.table.put_item(Item=wallet)
        self.table.put_item(Item={**snapshot_key, 'snapshotVersion': 1, 'snapshot': snapshot})
        grant = validate_google_test_consumable(test_purchase(player), 'test-token', player_id=player)
        commit_google_test_grant(self.table, self.client, player_id=player, grant=grant,
                                 expected_snapshot_version=1, now=10)
        class Response:
            status_code = 200
            def json(self):
                return {'voidedPurchases': [{'purchaseToken': 'test-token', 'voidedTimeMillis': '100'}]}
        class Session:
            def get(self, *args, **kwargs): return Response()
        def google_reconcile(table, client, config, *, now, enabled, guard_snapshot_aggregates):
            return reconcile_google_test_voids(table, client, config, now=now, enabled=enabled,
                                               session_factory=lambda _: Session(),
                                               guard_snapshot_aggregates=guard_snapshot_aggregates)
        for now in (11, 12):
            self.assertEqual(run_reconciliation(self.table, self.client, {'type': 'external_account'},
                                                now=now, reconcile=google_reconcile)['status'], 'complete')
            self.assertEqual(self.table.get_item(Key=wallet_key)['Item']['gem'], 0)
        self.assertEqual(self.status()['replayedCount'], 1)
        self.assertEqual(self.table.get_item(Key=snapshot_key)['Item']['snapshotVersion'], 3)

    def test_overlapping_worker_is_busy_and_does_not_touch_status(self):
        def outer(table, client, config, *, now, enabled, guard_snapshot_aggregates):
            before = self.status()
            result = run_reconciliation(table, self.client, {}, now=now + 1, reconcile=self.complete)
            self.assertEqual(result, {'status': 'busy'})
            self.assertEqual(self.status(), before)
            return self.complete(table, client, config, now=now, enabled=enabled,
                                 guard_snapshot_aggregates=guard_snapshot_aggregates)
        self.assertEqual(run_reconciliation(self.table, self.client, {}, now=1000, reconcile=outer)['status'], 'complete')
        self.assertNotIn('leaseOwner', self.status())
        self.assertNotIn('leaseUntil', self.status())

    def test_exception_releases_lease_and_later_worker_can_retry(self):
        def fail(*args, **kwargs): raise ValueError('private token')
        with self.assertRaisesRegex(RuntimeError, 'GOOGLE_VOID_RECONCILIATION_FAILED'):
            run_reconciliation(self.table, self.client, {}, now=1000, reconcile=fail)
        self.assertNotIn('leaseOwner', self.status())
        self.assertEqual(run_reconciliation(self.table, self.client, {}, now=1001, reconcile=self.complete)['status'], 'complete')
        self.assertEqual(self.status()['lastCompletedAt'], 1001)

    def test_expired_old_owner_cannot_write_or_overwrite_successor_status(self):
        tick = [1000]
        def outer(table, leased_client, config, *, now, enabled, guard_snapshot_aggregates):
            tick[0] = 1000 + LEASE_SECONDS + 1
            self.assertEqual(run_reconciliation(table, self.client, {}, now=tick[0], reconcile=self.complete,
                                                clock=lambda: tick[0])['status'], 'complete')
            # Even after a successor has finished, an old invocation cannot
            # execute a delayed refund transaction using its stale lease.
            with self.assertRaises(ClientError) as caught:
                leased_client.transact_write_items(TransactItems=[{'Put': {'TableName': table.name,
                    'Item': {'pk': {'S': 'test#stale'}, 'sk': {'S': 'write'}}}}])
            self.assertEqual(caught.exception.response['Error']['Code'], 'TransactionCanceledException')
            self.assertNotIn('Item', table.get_item(Key={'pk': 'test#stale', 'sk': 'write'}))
            return self.complete(table, leased_client, config, now=now, enabled=enabled,
                                 guard_snapshot_aggregates=guard_snapshot_aggregates)
        with self.assertRaisesRegex(RuntimeError, 'GOOGLE_VOID_RECONCILIATION_FAILED'):
            run_reconciliation(self.table, self.client, {}, now=1000, reconcile=outer, clock=lambda: tick[0])
        self.assertEqual(self.status()['lastCompletedAt'], tick[0])
        self.assertEqual(self.status()['status'], 'complete')
        self.assertNotIn('leaseOwner', self.status())

    def test_expired_lease_without_successor_cannot_mark_complete_or_release(self):
        tick = [1000]
        def expire(table, client, config, *, now, enabled, guard_snapshot_aggregates):
            tick[0] += LEASE_SECONDS
            return self.complete(table, client, config, now=now, enabled=enabled,
                                 guard_snapshot_aggregates=guard_snapshot_aggregates)
        with self.assertRaisesRegex(RuntimeError, 'GOOGLE_VOID_RECONCILIATION_FAILED'):
            run_reconciliation(self.table, self.client, {}, now=1000, reconcile=expire, clock=lambda: tick[0])
        self.assertNotIn('lastCompletedAt', self.status())
        self.assertIn('leaseOwner', self.status())
        self.assertEqual(run_reconciliation(self.table, self.client, {}, now=tick[0], reconcile=self.complete,
                                            clock=lambda: tick[0])['status'], 'complete')


if __name__ == '__main__':
    unittest.main()
