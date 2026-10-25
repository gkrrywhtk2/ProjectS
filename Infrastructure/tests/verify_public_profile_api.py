#!/usr/bin/env python3
"""Verify public profiles using two isolated dev guests; never submit ranking scores."""
import argparse
import copy
import json
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from uuid import uuid4

import boto3
from botocore.auth import SigV4Auth
from botocore.awsrequest import AWSRequest
from botocore.credentials import Credentials


def verify(args):
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    if session.client('sts').get_caller_identity()['Account'] != args.expected_account:
        raise RuntimeError('AWS account mismatch')
    stack = session.client('cloudformation').describe_stacks(StackName='project-s-dev-guest-crud')['Stacks'][0]
    outputs = {x['OutputKey']: x['OutputValue'] for x in stack['Outputs']}
    endpoint = outputs['ApiEndpoint'].rstrip('/')
    if outputs['PlayerStateTableName'] != 'project-s-dev-player-state' or not endpoint.endswith('/dev'):
        raise RuntimeError('This verification only supports dev')
    identity = session.client('cognito-identity')

    def guest():
        value = identity.get_id(IdentityPoolId=outputs['GuestIdentityPoolId'])['IdentityId']
        temporary = identity.get_credentials_for_identity(IdentityId=value)['Credentials']
        return Credentials(temporary['AccessKeyId'], temporary['SecretKey'], temporary['SessionToken'])

    def call(credentials, method, path, payload=None, expected=200):
        body = json.dumps(payload).encode() if payload is not None else None
        headers = {'Accept': 'application/json', 'Content-Type': 'application/json',
                   'X-ProjectS-Client-Platform': 'macOS', 'X-ProjectS-Client-Version': '1.0.0',
                   'X-ProjectS-Client-Build': str(args.client_build), 'X-ProjectS-Environment': 'dev'}
        signed = AWSRequest(method=method, url=endpoint + path, data=body, headers=headers)
        SigV4Auth(credentials, 'execute-api', args.region).add_auth(signed)
        for attempt in range(3):
            try:
                result = urlopen(Request(signed.url, data=body, headers=dict(signed.headers), method=method), timeout=30)
            except HTTPError as error:
                result = error
            with result:
                status, value = result.code, json.load(result)
            if status == 429 and attempt < 2:
                time.sleep(1 + attempt)
                continue
            if status != expected:
                raise RuntimeError(f'{method} {path}: HTTP {status}, {value.get("error", "unexpected response")}')
            return value

    viewer, target = guest(), guest()
    viewer_bootstrap = call(viewer, 'GET', '/bootstrap')
    target_bootstrap = call(target, 'GET', '/bootstrap')
    assert viewer_bootstrap['created'] and target_bootstrap['created']
    target_id = target_bootstrap['state']['playerId']
    path = '/players/' + target_id + '/public-profile'
    initial = call(viewer, 'GET', path)
    assert initial['profile']['playerId'] == target_id
    assert initial['loadout']['selectedHero']['heroId'] == 'hero_shuri'
    assert len(initial['loadout']['slots']) == 6
    print('PASS: A reads B through the authenticated route before B has a full snapshot')
    snapshot = copy.deepcopy(target_bootstrap['economySnapshot'])
    snapshot['profileState']['profile'].update(displayName='PublicProfile QA', level=7, equippedProfileIconId='3', unlockedProfileIconIds=['0', '3'])
    for hero in snapshot['heroes']['heroes']:
        if hero['heroId'] == 'hero_shuri': hero['level'] = 15
    owned = uuid4().hex
    snapshot['runes']['equipment'] = [{'heroId': 'hero_shuri', 'slots': [owned, '', '', '', '', '']}]
    snapshot['runes']['heroEligibility'] = [{'heroId': 'hero_shuri', 'isOwned': True, 'level': 15}]
    snapshot['runeInstances'] = [{'ownedRuneId': owned, 'runeDefinitionId': '100103', 'location': 'EQUIPPED', 'equippedHeroId': 'hero_shuri', 'equippedSlotIndex': 0}]
    saved = call(target, 'POST', '/save-all', {'requestId': str(uuid4()), 'trigger': 'ExplicitlyConfigured',
        'expectedSnapshotVersion': snapshot.get('snapshotVersion', 0), 'snapshot': snapshot})
    profile = call(viewer, 'GET', path)
    assert profile['profile']['displayName'] == 'PublicProfile QA'
    assert profile['profile']['playerLevel'] == 7 and profile['profile']['profileIconId'] == '3'
    assert profile['profile']['countryCode'] == target_bootstrap['state']['profile']['countryCode']
    assert profile['loadout']['selectedHero']['heroLevel'] == 15
    assert profile['loadout']['slots'][0]['grade'] == 3
    assert profile['loadout']['slots'][0]['effects'][0]['value'] == 15
    assert profile['loadout']['slots'][5]['status'] == 'EMPTY'
    assert set(profile['profile']) == {'playerId', 'displayName', 'countryCode', 'profileIconId', 'playerLevel', 'version'}
    for private in ('ownedRuneId', 'wallet', 'languageCode', 'lastLogin', 'rawIp', 'inventory'):
        assert private not in json.dumps(profile)
    print('PASS: saved box, nickname, IP country, player/hero levels and six rune slots match B')
    snapshot = saved['snapshot']
    for hero in snapshot['heroes']['heroes']:
        if hero['heroId'] == 'hero_cozic': hero.update(isOwned=True, level=20)
    snapshot['heroes']['selectedHeroId'] = 'hero_cozic'
    snapshot['runes']['equipment'].append({'heroId': 'hero_cozic', 'slots': ['', '', '', '', '', '']})
    snapshot['runes']['heroEligibility'].append({'heroId': 'hero_cozic', 'isOwned': True, 'level': 20})
    call(target, 'POST', '/save-all', {'requestId': str(uuid4()), 'trigger': 'ExplicitlyConfigured',
        'expectedSnapshotVersion': saved['snapshotVersion'], 'snapshot': snapshot})
    changed = call(viewer, 'GET', path)
    assert changed['loadout']['selectedHero'] == {'heroId': 'hero_cozic', 'heroLevel': 20}
    assert all(slot['status'] == 'EMPTY' for slot in changed['loadout']['slots'])
    assert changed['loadout']['snapshotVersion'] > profile['loadout']['snapshotVersion']
    print('PASS: changing the selected hero updates public loadout without leaking the other hero runes')
    missing = call(viewer, 'GET', '/players/' + str(uuid4()) + '/public-profile', expected=404)
    assert missing['error'] == 'PLAYER_NOT_FOUND'
    again = call(viewer, 'GET', path)
    assert again['loadout']['snapshotVersion'] == changed['loadout']['snapshotVersion']
    assert again['profile']['version'] == changed['profile']['version']
    print('PASS: missing-player error and read-only repeated lookup')
    print(json.dumps({'environment': 'dev', 'testPlayerId': target_id, 'checks': 4}))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--profile', required=True)
    parser.add_argument('--region', default='ap-northeast-2')
    parser.add_argument('--expected-account', required=True)
    parser.add_argument('--client-build', type=int, required=True)
    verify(parser.parse_args())
