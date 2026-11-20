"""Guard client-declared legacy balances once dev gem authority is enabled."""
import unittest
from unittest.mock import patch

from moto import mock_aws

import test_google_play_iap_api as fixture


@mock_aws
class DevGemLegacyWalletBoundaryTests(unittest.TestCase):
    def setUp(self):
        fixture.GooglePlayIapApiTests.setUp(self)
        self.table = self.ns['TABLE'].raw
        self.key = {'pk': 'player#' + self.player, 'sk': 'wallet'}
        self.marker = {'pk': 'player#' + self.player, 'sk': 'gem-authority'}
        self.table.update_item(Key={'pk': 'player#' + self.player, 'sk': 'state'},
                               UpdateExpression='REMOVE storageMode')
        self.table.delete_item(Key=self.key)
        self.table.delete_item(Key={'pk': 'player#' + self.player, 'sk': 'player-snapshot'})

    def command(self, request_id='legacy-wallet'):
        return self.request('/commands', 'iap-test-guest', {
            'requestId': request_id, 'command': 'MigrateLegacyWalletV1',
            'expectedWalletVersion': 0, 'payload': {'gold': 500, 'gem': 9999}})

    def test_unprotected_legacy_player_keeps_existing_migration_behavior(self):
        with patch.dict('os.environ', GOOGLE_PLAY_IAP_TEST_ENABLED='false',
                        GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED='false'):
            status, result = self.command()
        self.assertEqual(status, 200, result)
        wallet = self.table.get_item(Key=self.key)['Item']
        self.assertEqual((wallet['gold'], wallet['gem']), (500, 9999))
        self.assertNotIn('Item', self.table.get_item(Key=self.marker))

    def test_protected_player_cannot_import_client_gems_even_if_flag_later_turns_off(self):
        with patch.dict('os.environ', GOOGLE_PLAY_IAP_TEST_ENABLED='true',
                        GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED='true'):
            status, result = self.command()
        self.assertEqual((status, result['error']), (409, 'SERVER_OWNED_GEM_MIGRATION_BLOCKED'))
        self.assertNotIn('Item', self.table.get_item(Key=self.key))
        self.assertEqual(self.table.get_item(Key=self.marker)['Item']['mode'], 'SERVER_OWNED_GEM_TEST_V1')
        with patch.dict('os.environ', GOOGLE_PLAY_IAP_TEST_ENABLED='false',
                        GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED='false'):
            status, result = self.command('retry-disabled')
        self.assertEqual((status, result['error']), (409, 'SERVER_OWNED_GEM_MIGRATION_BLOCKED'))
        self.assertNotIn('Item', self.table.get_item(Key=self.key))

    def test_marker_created_during_legacy_migration_fences_the_write(self):
        db = self.ns['DYNAMODB']
        send = db.transact_write_items
        installed = []
        def activate_during_migration(**kwargs):
            if not installed and any(item.get('Put', {}).get('Item', {}).get('sk', {}).get('S') == 'wallet'
                                     for item in kwargs['TransactItems']):
                installed.append(True)
                self.table.put_item(Item={**self.marker, 'mode': 'SERVER_OWNED_GEM_TEST_V1', 'createdAt': 1})
            return send(**kwargs)
        with patch.dict('os.environ', GOOGLE_PLAY_IAP_TEST_ENABLED='false',
                        GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED='false'):
            with patch.object(db, 'transact_write_items', side_effect=activate_during_migration):
                status, result = self.command()
            self.assertEqual((status, result['error']), (503, 'RETRY_LATER'))
            status, result = self.command()
        self.assertTrue(installed)
        self.assertEqual((status, result['error']), (409, 'SERVER_OWNED_GEM_MIGRATION_BLOCKED'))
        self.assertNotIn('Item', self.table.get_item(Key=self.key))
        operation = {'pk': 'player#' + self.player, 'sk': 'operation#legacy-wallet'}
        self.assertNotIn('Item', self.table.get_item(Key=operation))

    def test_live_does_not_accept_a_client_declared_legacy_wallet(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT='live'):
            status, result = self.command()
        self.assertEqual((status, result['error']), (403, 'CLIENT_WALLET_MIGRATION_DISABLED'))
        self.assertNotIn('Item', self.table.get_item(Key=self.key))


if __name__ == '__main__':
    unittest.main()
