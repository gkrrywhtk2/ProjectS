import ast
import copy
import importlib.util
import json
from pathlib import Path
import time
import unittest
import uuid
from unittest.mock import Mock

import boto3
from boto3.dynamodb.types import TypeSerializer, TypeDeserializer
from moto import mock_aws

ROOT = Path(__file__).resolve().parents[2]
TEMPLATE = ROOT / 'Infrastructure/cloudformation/project-s-dev-guest-crud.yml'
PLAYER = '1e4ec1f8-c74a-4506-bf9c-fb11354e3e70'


class CommandError(Exception):
    def __init__(self, code, status=400):
        self.code, self.status = code, status
        super().__init__(code)


def namespace():
    text = TEMPLATE.read_text().split('      Code:\n        ZipFile: |\n', 1)[1].split('\n  GuestCrudFunctionLogGroup:', 1)[0]
    tree = ast.parse('\n'.join(line[10:] if line.startswith('          ') else line for line in text.splitlines()))
    names = {'public_profile_int', 'public_profile_read', 'public_profile_loadout', 'load_public_profile', 'serialize_map', 'serialize'}
    nodes = [n for n in tree.body if isinstance(n, ast.FunctionDef) and n.name in names
             or isinstance(n, ast.Assign) and any(isinstance(t, ast.Name) and t.id in
                {'PUBLIC_PROFILE_CONTENT_VERSION', 'PUBLIC_RUNE_CATALOG', 'HERO_CATALOG'} for t in n.targets)]
    ns = dict(json=json, time=time, uuid=uuid, CommandError=CommandError,
              SERIALIZER=TypeSerializer(), DESERIALIZER=TypeDeserializer())
    exec(compile(ast.Module(body=nodes, type_ignores=[]), str(TEMPLATE), 'exec'), ns)
    return ns


@mock_aws
class PublicProfileTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource('dynamodb', region_name='ap-northeast-2')
        self.table = resource.create_table(TableName='public-profile-test', BillingMode='PAY_PER_REQUEST',
            AttributeDefinitions=[{'AttributeName': k, 'AttributeType': 'S'} for k in ('pk', 'sk')],
            KeySchema=[{'AttributeName': 'pk', 'KeyType': 'HASH'}, {'AttributeName': 'sk', 'KeyType': 'RANGE'}])
        self.ns = namespace()
        self.ns.update(TABLE=self.table, DYNAMODB=boto3.client('dynamodb', region_name='ap-northeast-2'))
        self.profile = {'displayName': 'Other Player', 'equippedProfileIconId': '3', 'countryCode': 'KR',
                        'languageCode': 'en', 'level': 25, 'exp': 100, 'unlockedProfileIconIds': ['0', '3']}
        self.heroes = {'selectedHeroId': 'hero_shuri', 'heroes': [
            {'heroId': 'hero_shuri', 'level': 10, 'isOwned': True},
            {'heroId': 'hero_firero', 'level': 20, 'isOwned': True}], 'version': 2, 'updatedAt': 123}
        self.runes = {'equipment': [{'heroId': 'hero_shuri', 'slots': ['a', '', 'b', '', '', '']}], 'version': 3}
        self.instances = [{'ownedRuneId': 'a', 'runeDefinitionId': '100101', 'location': 'EQUIPPED',
                           'equippedHeroId': 'hero_shuri', 'equippedSlotIndex': 0},
                          {'ownedRuneId': 'b', 'runeDefinitionId': '102102', 'location': 'EQUIPPED',
                           'equippedHeroId': 'hero_shuri', 'equippedSlotIndex': 2}]
        self.put('state', profile=self.profile, playerId=PLAYER, version=7, rawIp='private', deviceModel='private')
        self.save_snapshot()

    def put(self, sk, **data):
        self.table.put_item(Item={'pk': 'player#' + PLAYER, 'sk': sk, **data})

    def save_snapshot(self):
        self.put('player-snapshot', snapshotVersion=8, updatedAt=345,
                 snapshot={'heroes': self.heroes, 'runes': self.runes, 'runeInstances': self.instances,
                           'profileState': {'profile': {**self.profile, 'countryCode': 'US'}},
                           'wallet': {'gold': 12345}})

    def read(self):
        return self.ns['load_public_profile'](PLAYER)

    def test_exact_public_fields_and_server_country(self):
        response = self.read()
        self.assertEqual(set(response), {'schemaVersion', 'serverNow', 'profile', 'loadout'})
        self.assertEqual(response['profile'], {'playerId': PLAYER, 'displayName': 'Other Player',
            'profileIconId': '3', 'countryCode': 'KR', 'playerLevel': 25, 'version': 7})
        self.assertEqual(response['loadout']['selectedHero'], {'heroId': 'hero_shuri', 'heroLevel': 10})
        serialized = json.dumps(response)
        for private in ('rawIp', 'deviceModel', 'wallet', 'unlockedProfile', 'ownedRuneId', 'hero_firero', 'languageCode'):
            self.assertNotIn(private, serialized)

    def test_slots_preserve_positions_and_include_exported_effect_values(self):
        loadout = self.read()['loadout']
        self.assertEqual(loadout['status'], 'READY')
        self.assertEqual([x['status'] for x in loadout['slots']], ['EQUIPPED', 'EMPTY', 'EQUIPPED', 'EMPTY', 'EMPTY', 'LOCKED'])
        self.assertEqual(loadout['slots'][0]['effects'], [{'effectType': 'AttackFlat', 'value': 5, 'skillId': 0}])
        self.assertEqual(loadout['slots'][2]['grade'], 2)
        self.assertEqual(loadout['savedAt'], 345)

    def test_snapshot_precedes_stale_legacy_rows(self):
        self.put('hero-state', selectedHeroId='hero_firero', heroes=[])
        self.put('rune#a', **{**self.instances[0], 'runeDefinitionId': '100106'})
        self.assertEqual(self.read()['loadout']['slots'][0]['grade'], 1)

    def test_no_writes_and_missing_player_does_not_create_state(self):
        before = self.table.scan()['Items']
        self.read()
        with self.assertRaises(CommandError) as raised:
            self.ns['load_public_profile']('00000000-0000-4000-8000-000000000000')
        self.assertEqual(raised.exception.status, 404)
        self.assertEqual(self.table.scan()['Items'], before)

    def test_invalid_identifier_is_rejected_before_database_access(self):
        self.ns['public_profile_read'] = Mock(side_effect=AssertionError('must not read'))
        for value in (None, '', 'player#abc', '../state', PLAYER.upper()):
            with self.subTest(value=value), self.assertRaises(CommandError) as raised:
                self.ns['load_public_profile'](value)
            self.assertEqual(raised.exception.code, 'PLAYER_ID_INVALID')

    def test_unlock_boundaries_and_level_twenty(self):
        for level in (4, 5, 9, 10, 14, 15, 20):
            self.heroes['heroes'][0]['level'] = level
            self.save_snapshot()
            loadout = self.read()['loadout']
            self.assertEqual(loadout['selectedHero']['heroLevel'], level)
            for index, unlock in ((3, 5), (4, 10), (5, 15)):
                self.assertEqual(loadout['slots'][index]['status'], 'EMPTY' if level >= unlock else 'LOCKED')

    def test_bad_instance_does_not_become_an_empty_slot_or_leak_private_data(self):
        for patch in ({'equippedHeroId': 'hero_firero'}, {'location': 'INVENTORY'}, {'equippedSlotIndex': 1}, {'runeDefinitionId': 'missing'}):
            original = self.instances[0]
            self.instances[0] = {**original, **patch}
            self.save_snapshot()
            loadout = self.read()['loadout']
            self.assertEqual(loadout['status'], 'PARTIAL')
            self.assertEqual(loadout['slots'][0]['status'], 'UNAVAILABLE')
            self.assertEqual(loadout['slots'][0]['effects'], [])
            self.instances[0] = original

    def test_duplicate_or_missing_instance_is_unavailable(self):
        for items in (self.instances[1:], self.instances + [self.instances[0]]):
            loadout = self.ns['public_profile_loadout'](self.heroes, self.runes, items, 0, 0)
            self.assertEqual(loadout['slots'][0]['status'], 'UNAVAILABLE')
        self.runes['equipment'][0]['slots'][1] = 'a'
        self.save_snapshot()
        self.assertEqual([s['status'] for s in self.read()['loadout']['slots'][:2]], ['UNAVAILABLE'] * 2)

    def test_no_selection_and_invalid_selection_are_different(self):
        for selected, expected in (('', 'NO_SELECTED_HERO'), ('missing', 'UNAVAILABLE')):
            self.heroes['selectedHeroId'] = selected
            self.save_snapshot()
            self.assertEqual(self.read()['loadout']['status'], expected)

    def test_legacy_uses_only_referenced_runes_and_rechecks_versions(self):
        self.table.delete_item(Key={'pk': 'player#' + PLAYER, 'sk': 'player-snapshot'})
        self.put('hero-state', **self.heroes)
        self.put('rune-state', **self.runes)
        for rune in self.instances:
            self.put('rune#' + rune['ownedRuneId'], **rune)
        self.put('rune#private', ownedRuneId='private', location='INVENTORY')
        loadout = self.read()['loadout']
        self.assertEqual(loadout['status'], 'READY')
        self.assertEqual(loadout['snapshotVersion'], 0)
        self.assertEqual(loadout['savedAt'], 123)

    def test_concurrent_legacy_migration_retries_then_uses_full_snapshot(self):
        state = {'profile': self.profile}
        saved = {'snapshot': {'heroes': self.heroes, 'runes': self.runes, 'runeInstances': self.instances}}
        self.ns['public_profile_read'] = Mock(side_effect=[
            [state, {}, self.heroes, self.runes], [state, saved, self.heroes, self.runes],
            [state, saved, self.heroes, self.runes]])
        self.assertEqual(self.read()['loadout']['status'], 'READY')
        self.assertEqual(self.ns['public_profile_read'].call_count, 3)

    def test_repeated_concurrent_changes_return_bounded_retry_error(self):
        state = {'profile': self.profile}
        first = [state, {}, self.heroes, self.runes]
        changed = [state, {}, {**self.heroes, 'version': 5}, self.runes]
        self.ns['public_profile_read'] = Mock(side_effect=[first, changed, first, changed])
        with self.assertRaises(CommandError) as raised:
            self.read()
        self.assertEqual(raised.exception.code, 'PUBLIC_PROFILE_CHANGED')

    def test_generated_catalog_matches_current_content(self):
        spec = importlib.util.spec_from_file_location('profile_catalog', ROOT / 'Infrastructure/scripts/generate_public_profile_catalog.py')
        module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
        self.assertIn(module.generated_block(), TEMPLATE.read_text())

    def test_new_route_branches_before_account_creation_and_is_deployed(self):
        source = TEMPLATE.read_text()
        handler = source[source.index('          def lambda_handler'):]
        branch = handler.index('if resource == "/players/{playerId}/public-profile"')
        self.assertLess(branch, handler.index('player_id, state, state_created = load_or_create_state(', handler.index('read_only_display')))
        self.assertIn('      - PublicProfileGetMethod\n', source)
        self.assertIn('PathPart: public-profile', source)
        self.assertEqual(source.count('"/boss-season", "/players/{playerId}/public-profile"}'), 3)


if __name__ == '__main__':
    unittest.main()
