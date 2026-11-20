"""Isolated Moto-only experiment: independent gem and non-gem snapshot rows.

No routes, real accounts, payment verification, object storage or file access.
The fixed test schema stores only gold and a reference to rune data, not rune
content. Processing a real changed payload or returning full rune data still
costs O(payload bytes); this prototype makes only gem work and unchanged-rune
reference handling constant-size. All provider events and reference issuance
here are trusted test inputs. Production needs authenticated verification,
immutable blob validation, safe issuance, expiry, GC, recovery, and fencing of
*every* existing writer and worker before any transition can be considered.

Reference expiry uses a trusted injected server clock, never request input.
The DynamoDB condition compares against a sampled server time; DynamoDB cannot
compare against real commit-time wall clock. A transaction delayed until after
expiry can therefore commit a reference that subsequently fails read. A real
implementation needs an explicit, enforceable lease/expiry-at-commit design
and recovery before activation. Revocation races are checked transactionally.
"""
import hashlib
import json
import re
import time

from boto3.dynamodb.types import TypeDeserializer, TypeSerializer
from botocore.exceptions import ClientError
from project_s_economy_fence import require_isolated_mock_table

SER = TypeSerializer()
DESER = TypeDeserializer()
HEX = re.compile(r'^[0-9a-f]{64}$')


class GemSnapshotError(ValueError):
    pass


def _encode(row):
    return {k: SER.serialize(v) for k, v in row.items()}


def _decode(row):
    return {k: DESER.deserialize(v) for k, v in row.items()}


def _player(player):
    if not isinstance(player, str) or not player or len(player) > 128:
        raise GemSnapshotError('PLAYER_INVALID')
    return player


def _request(request):
    if not isinstance(request, str) or not request or len(request) > 128:
        raise GemSnapshotError('REQUEST_INVALID')
    return request


def _integer(value, *, lower=0, upper=1_000_000_000):
    if type(value) is not int or not lower <= value <= upper:
        raise GemSnapshotError('NUMBER_INVALID')
    return value


def _digest(text):
    if not isinstance(text, str) or not HEX.fullmatch(text):
        raise GemSnapshotError('HASH_INVALID')
    return text


def _key(player, sk):
    return {'pk': 'player#' + _player(player), 'sk': sk}


def _ref_key(ref):
    return {'pk': 'reference#' + _digest(ref), 'sk': 'metadata'}


def _receipt_key(token):
    return {'pk': 'purchase#' + _digest(token), 'sk': 'receipt'}


def _request_key(player, request):
    return _key(player, 'gem-model-operation#' + _request(request))


def _hash(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


class GemSnapshotPrototype:
    def __init__(self, table, db, *, clock=None):
        require_isolated_mock_table(table)
        self.table, self.db = table, db
        # Trusted server clock only; never map this from a request.
        self.clock = clock or (lambda: int(time.time()))

    def _now(self):
        return _integer(self.clock(), lower=1, upper=2**63 - 1)

    def _ensure_mock(self):
        require_isolated_mock_table(self.table)

    def _read(self, key):
        return self.table.get_item(Key=key, ConsistentRead=True).get('Item')

    def _condition(self, player, epoch):
        _integer(epoch, lower=1, upper=2**31 - 1)
        return {'ConditionCheck': {'TableName': self.table.name, 'Key': _encode(_key(player, 'gem-mode')),
            'ConditionExpression': '#mode = :mode AND #epoch = :epoch',
            'ExpressionAttributeNames': {'#mode': 'mode', '#epoch': 'epoch'},
            'ExpressionAttributeValues': _encode({':mode': 'GEM_ONLY_MOCK_V1', ':epoch': epoch})}}

    def _put(self, item, condition, values=None):
        result = {'TableName': self.table.name, 'Item': _encode(item), 'ConditionExpression': condition}
        if values is not None:
            result['ExpressionAttributeValues'] = _encode(values)
        return {'Put': result}

    def _commit(self, items):
        try:
            self.db.transact_write_items(TransactItems=items)
        except ClientError as error:
            if error.response.get('Error', {}).get('Code') == 'TransactionCanceledException':
                raise GemSnapshotError('CONFLICT') from error
            raise

    def create_player(self, player, epoch=1):
        """Test setup only; never an account transition or migration API."""
        self._ensure_mock()
        _integer(epoch, lower=1, upper=2**31 - 1)
        self._commit([self._put({**_key(player, 'gem-mode'), 'mode': 'GEM_ONLY_MOCK_V1', 'epoch': epoch},
                                'attribute_not_exists(pk)'),
                      self._put({**_key(player, 'gem-wallet'), 'balance': 0, 'version': 0},
                                'attribute_not_exists(pk)')])

    def issue_reference(self, player, epoch, ref_id, canonical_sha256, expires_at):
        """Trusted mock issuance metadata only; does not verify actual content."""
        self._ensure_mock()
        now = self._now()
        _integer(expires_at, lower=now + 1, upper=2**63 - 1)
        _digest(canonical_sha256)
        item = {**_ref_key(ref_id), 'owner': _player(player), 'epoch': epoch,
                'sha256': canonical_sha256, 'expiresAt': expires_at, 'status': 'ACTIVE'}
        self._commit([self._condition(player, epoch), self._put(item, 'attribute_not_exists(pk)')])

    def revoke_reference(self, player, epoch, ref_id):
        self._ensure_mock()
        self._commit([self._condition(player, epoch), {'Update': {'TableName': self.table.name,
            'Key': _encode(_ref_key(ref_id)), 'UpdateExpression': 'SET #s = :revoked',
            'ConditionExpression': '#owner = :owner AND #epoch = :epoch AND #s = :active',
            'ExpressionAttributeNames': {'#s': 'status', '#epoch': 'epoch', '#owner': 'owner'},
            'ExpressionAttributeValues': _encode({':owner': player, ':epoch': epoch,
                                                    ':active': 'ACTIVE', ':revoked': 'REVOKED'})}}])

    def _ref_check(self, player, epoch, ref, now):
        if not isinstance(ref, dict) or set(ref) != {'id', 'sha256'}:
            raise GemSnapshotError('REFERENCE_INVALID')
        ref_id, digest = _digest(ref['id']), _digest(ref['sha256'])
        _integer(now, lower=1, upper=2**63 - 1)
        return {'ConditionCheck': {'TableName': self.table.name, 'Key': _encode(_ref_key(ref_id)),
            'ConditionExpression': '#owner = :owner AND #epoch = :epoch AND #s = :active '
                                   'AND sha256 = :hash AND expiresAt > :now',
            'ExpressionAttributeNames': {'#s': 'status', '#epoch': 'epoch', '#owner': 'owner'},
            'ExpressionAttributeValues': _encode({':owner': player, ':epoch': epoch, ':active': 'ACTIVE',
                                                   ':hash': digest, ':now': now})}}

    def _prior(self, player, request, digest):
        prior = self._read(_request_key(player, request))
        if not prior:
            return None
        if prior.get('requestHash') != digest:
            raise GemSnapshotError('REQUEST_ID_REUSED')
        return {**prior['result'], 'replayed': True}

    def save(self, player, epoch, request, expected, payload):
        """Constant-size metadata example; a supplied top-level gem is ignored.

        Reference lifetime is checked against sampled server time, not an
        atomic DynamoDB commit-time clock; see module limitations.
        """
        self._ensure_mock()
        _integer(expected)
        if not isinstance(payload, dict) or not {'gold', 'runeRef'} <= set(payload) or set(payload) - {'gold', 'runeRef', 'gem'}:
            raise GemSnapshotError('SNAPSHOT_INVALID')
        gold = _integer(payload['gold'])
        ref = payload['runeRef']
        ref_check = self._ref_check(player, epoch, ref, self._now())
        clean = {'gold': gold, 'runeRef': {'id': ref['id'], 'sha256': ref['sha256']}}
        digest = _hash({'type': 'save', 'player': player, 'epoch': epoch, 'expected': expected, 'payload': clean})
        result = {'committedSnapshotVersion': expected + 1}
        snapshot = {**_key(player, 'non-gem-snapshot'), 'version': expected + 1, **clean}
        condition = 'attribute_not_exists(pk)' if expected == 0 else '#v = :v'
        # DynamoDB reserves version; use an expression attribute name.
        put = self._put(snapshot, condition, None if expected == 0 else {':v': expected})
        if expected:
            put['Put']['ExpressionAttributeNames'] = {'#v': 'version'}
        operation = {**_request_key(player, request), 'requestHash': digest, 'result': result}
        prior = self._prior(player, request, digest)
        if prior is not None:
            return prior
        try:
            self._commit([self._condition(player, epoch), ref_check, put,
                          self._put(operation, 'attribute_not_exists(pk)')])
        except GemSnapshotError:
            prior = self._prior(player, request, digest)
            if prior is not None:
                return prior
            raise
        return {**result, 'replayed': False}

    def grant(self, player, epoch, request, token_hash, amount):
        """A verified test event; real store authentication is not implemented."""
        self._ensure_mock()
        _digest(token_hash)
        _integer(amount, lower=1)
        digest = _hash({'type': 'grant', 'player': player, 'epoch': epoch, 'token': token_hash, 'amount': amount})
        prior = self._prior(player, request, digest)
        if prior is not None:
            return prior
        wallet = self._read(_key(player, 'gem-wallet'))
        if not wallet:
            raise GemSnapshotError('WALLET_MISSING')
        balance, version = int(wallet['balance']), int(wallet['version'])
        if balance + amount > 1_000_000_000:
            raise GemSnapshotError('LIMIT')
        result = {'committedGemVersion': version + 1, 'committedBalance': balance + amount}
        receipt = {**_receipt_key(token_hash), 'playerId': player, 'amount': amount, 'status': 'GRANTED'}
        return self._change_gem(player, epoch, request, digest, wallet, result, receipt, 'attribute_not_exists(pk)')

    def refund(self, player, epoch, request, token_hash):
        """Process a trusted mock void once, including one before a grant."""
        self._ensure_mock()
        _digest(token_hash)
        digest = _hash({'type': 'refund', 'player': player, 'epoch': epoch, 'token': token_hash})
        prior = self._prior(player, request, digest)
        if prior is not None:
            return prior
        receipt = self._read(_receipt_key(token_hash))
        if not receipt:
            # Trusted mock event binds the token to the player. Production
            # must authenticate the event and its account binding first.
            result = {'status': 'VOIDED_BEFORE_GRANT'}
            tombstone = {**_receipt_key(token_hash), 'playerId': player, 'status': 'VOIDED_BEFORE_GRANT'}
            operation = {**_request_key(player, request), 'requestHash': digest, 'result': result}
            try:
                self._commit([self._condition(player, epoch), self._put(tombstone, 'attribute_not_exists(pk)'),
                              self._put(operation, 'attribute_not_exists(pk)')])
            except GemSnapshotError:
                prior = self._prior(player, request, digest)
                if prior is not None:
                    return prior
                if self._read(_receipt_key(token_hash)):
                    return self.refund(player, epoch, request, token_hash)
                raise
            return {**result, 'replayed': False}
        if receipt.get('playerId') == player and receipt.get('status') in {'VOIDED', 'VOIDED_BEFORE_GRANT'}:
            # A second authenticated event may have a different request ID.
            # Claim that ID without touching balance and bind the observed
            # voided token and account in the same transaction.
            result = {'status': 'ALREADY_VOIDED'}
            operation = {**_request_key(player, request), 'requestHash': digest, 'result': result}
            check = {'ConditionCheck': {'TableName': self.table.name, 'Key': _encode(_receipt_key(token_hash)),
                'ConditionExpression': 'playerId = :player AND #s = :status',
                'ExpressionAttributeNames': {'#s': 'status'},
                'ExpressionAttributeValues': _encode({':player': player, ':status': receipt['status']})}}
            try:
                self._commit([self._condition(player, epoch), check, self._put(operation, 'attribute_not_exists(pk)')])
            except GemSnapshotError:
                prior = self._prior(player, request, digest)
                if prior is not None:
                    return prior
                raise
            return {**result, 'replayed': False}
        if receipt.get('playerId') != player or receipt.get('status') != 'GRANTED':
            prior = self._prior(player, request, digest)
            if prior is not None:
                return prior
            raise GemSnapshotError('RECEIPT_INVALID')
        wallet = self._read(_key(player, 'gem-wallet'))
        if not wallet:
            raise GemSnapshotError('WALLET_MISSING')
        amount = int(receipt['amount'])
        balance, version = int(wallet['balance']), int(wallet['version'])
        if balance - amount < -1_000_000_000:
            raise GemSnapshotError('LIMIT')
        result = {'committedGemVersion': version + 1, 'committedBalance': balance - amount}
        updated = {**receipt, 'status': 'VOIDED'}
        try:
            return self._change_gem(player, epoch, request, digest, wallet, result, updated,
                                    'playerId = :player AND #s = :status AND amount = :amount',
                                    {':player': player, ':status': 'GRANTED', ':amount': amount}, {'#s': 'status'})
        except GemSnapshotError as error:
            latest = self._read(_receipt_key(token_hash))
            if (str(error) == 'CONFLICT' and latest and latest.get('playerId') == player
                    and latest.get('status') == 'VOIDED'):
                return self.refund(player, epoch, request, token_hash)
            raise

    def _change_gem(self, player, epoch, request, digest, wallet, result, receipt, condition, values=None, names=None):
        receipt_put = self._put(receipt, condition, values)
        if names:
            receipt_put['Put']['ExpressionAttributeNames'] = names
        wallet_put = self._put({**wallet, 'balance': result['committedBalance'], 'version': result['committedGemVersion']},
                               '#v = :v AND balance = :balance',
                               {':v': int(wallet['version']), ':balance': int(wallet['balance'])})
        wallet_put['Put']['ExpressionAttributeNames'] = {'#v': 'version'}
        operation = {**_request_key(player, request), 'requestHash': digest, 'result': result}
        try:
            self._commit([self._condition(player, epoch), wallet_put, receipt_put,
                          self._put(operation, 'attribute_not_exists(pk)')])
        except GemSnapshotError:
            prior = self._prior(player, request, digest)
            if prior is not None:
                return prior
            raise
        return {**result, 'replayed': False}

    def read(self, player, epoch):
        """Atomically compose metadata and gem balance; never read rune content."""
        self._ensure_mock()
        self._condition(player, epoch)
        key = _key(player, 'non-gem-snapshot')
        for _ in range(3):
            candidate = self._read(key)
            if not candidate:
                raise GemSnapshotError('SNAPSHOT_MISSING')
            ref = candidate.get('runeRef')
            self._ref_check(player, epoch, ref, self._now())
            keys = [_key(player, 'gem-mode'), key, _key(player, 'gem-wallet'), _ref_key(ref['id'])]
            response = self.db.transact_get_items(TransactItems=[{'Get': {'TableName': self.table.name,
                'Key': _encode(item)}} for item in keys])
            rows = [_decode(item['Item']) if item.get('Item') else None for item in response['Responses']]
            mode, snapshot, wallet, reference = rows
            if not mode or mode.get('mode') != 'GEM_ONLY_MOCK_V1' or mode.get('epoch') != epoch:
                raise GemSnapshotError('CONFLICT')
            if not snapshot or snapshot.get('version') != candidate.get('version') or snapshot.get('runeRef') != ref:
                continue
            if (not reference or reference.get('owner') != player or reference.get('epoch') != epoch
                    or reference.get('status') != 'ACTIVE' or reference.get('sha256') != ref['sha256']
                    or reference.get('expiresAt', 0) <= self._now()):
                raise GemSnapshotError('REFERENCE_INVALID')
            if not wallet:
                raise GemSnapshotError('WALLET_MISSING')
            return {'snapshotVersion': int(snapshot['version']), 'gold': int(snapshot['gold']),
                    'runeRef': ref, 'gem': int(wallet['balance']), 'gemVersion': int(wallet['version'])}
        raise GemSnapshotError('CONFLICT')
