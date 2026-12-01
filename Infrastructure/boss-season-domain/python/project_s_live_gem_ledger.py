"""Common live gem spending/crediting on the dedicated live gem wallet.

Every live gem change except a Google Play purchase or refund (which have
their own receipt ledger in ``project_s_google_live_iap``) goes through
``apply_live_gem_change``. One DynamoDB transaction does all of the following
or none of it:

* checks that the account was not reset or withdrawn,
* records the request (idempotency key and request fingerprint),
* appends a ledger entry (reason, delta, balance after),
* updates the gem wallet under a version and balance condition,
* applies the caller's own effect writes (hero ownership, energy, box result).

The caller must authenticate the player and compute the price/reward on the
server. Neither ``delta`` nor ``effect_actions`` may come from a client.
"""

from hashlib import sha256
import json
import re

from botocore.exceptions import ClientError

from project_s_google_live_iap import (
    MAX_GEM_BALANCE,
    _account_inactive,
    _decoded,
    _encoded,
    _integer,
    _lifecycle_guards,
    _player_id,
    _read,
    _wallet_key,
    _wallet_values,
)

MAX_EFFECT_ACTIONS = 90
MAX_DELTA = 100_000
_REQUEST_ID = re.compile(r"[A-Za-z0-9._:-]{8,128}")
_REASON = re.compile(r"[A-Za-z0-9._:-]{1,64}")


class LiveGemLedgerError(ValueError):
    def __init__(self, code, status=409):
        super().__init__(code)
        self.code = code
        self.status = status


def request_fingerprint(**fields):
    """Stable hash of the fields that define one request's meaning."""
    return sha256(json.dumps(fields, sort_keys=True, separators=(",", ":"),
                             default=str).encode("utf-8")).hexdigest()


def _operation_key(player_id, request_id):
    return {"pk": "player#" + player_id, "sk": "gem-op#" + request_id}


def _ledger_key(player_id, now, request_id):
    return {"pk": "player#" + player_id, "sk": f"gem-ledger#{now:020d}#{request_id}"}


def replay_live_gem_change(table, player_id, request_id, fingerprint):
    """Return the stored result of an already-committed request, else None."""
    return _replay(table, _player_id(player_id), request_id, fingerprint)


def _replay(table, player_id, request_id, fingerprint):
    operation = _read(table, _operation_key(player_id, request_id))
    if operation is None:
        return None
    if operation.get("requestHash") != fingerprint:
        raise LiveGemLedgerError("REQUEST_ID_REUSED", 409)
    balance, version = _wallet_values(_read(table, _wallet_key(player_id)))
    return {"replayed": True, "reason": operation["reason"], "delta": int(operation["delta"]),
            "gem": balance, "gemVersion": version, "effect": operation.get("effect") or {}}


def apply_live_gem_change(table, dynamodb, *, player_id, request_id, reason, delta, fingerprint,
                          now, effect_actions=(), effect=None, allow_negative_balance=False,
                          lifecycle_guards=True):
    """Apply one server-decided gem change atomically and idempotently.

    ``delta`` is negative for a spend and positive for a reward. ``effect`` is a
    small JSON-safe dict returned again on replay. ``effect_actions`` are
    already-encoded DynamoDB transaction items (for example a hero ownership
    Put with its own conditions); they commit together with the wallet change.

    ``lifecycle_guards=False`` is for callers whose ``dynamodb`` is the
    game's GuardedDynamo: it already appends the same retirement and
    withdrawal checks, and DynamoDB rejects two operations on one item.
    """
    try:
        player_id = _player_id(player_id)
    except Exception:
        raise LiveGemLedgerError("INVALID_PLAYER", 422) from None
    if not isinstance(request_id, str) or not _REQUEST_ID.fullmatch(request_id):
        raise LiveGemLedgerError("REQUEST_ID_INVALID", 422)
    if not isinstance(reason, str) or not _REASON.fullmatch(reason):
        raise LiveGemLedgerError("REASON_INVALID", 422)
    if (not isinstance(fingerprint, str) or len(fingerprint) != 64
            or any(character not in "0123456789abcdef" for character in fingerprint)):
        raise LiveGemLedgerError("FINGERPRINT_INVALID", 422)
    if type(allow_negative_balance) is not bool or type(lifecycle_guards) is not bool:
        raise LiveGemLedgerError("OPTION_INVALID", 422)
    try:
        delta = _integer(delta, -MAX_DELTA, MAX_DELTA, "DELTA_INVALID")
        now = _integer(now, 1, 2**63 - 1, "TIME_INVALID")
    except Exception as error:
        raise LiveGemLedgerError(str(error), 422) from None
    effect_actions = list(effect_actions)
    if len(effect_actions) > MAX_EFFECT_ACTIONS:
        raise LiveGemLedgerError("EFFECT_TOO_LARGE", 422)
    effect = effect if effect is not None else {}
    if not isinstance(effect, dict):
        raise LiveGemLedgerError("EFFECT_INVALID", 422)

    replay = _replay(table, player_id, request_id, fingerprint)
    if replay is not None:
        return replay

    try:
        balance, version = _wallet_values(_read(table, _wallet_key(player_id)))
    except Exception:
        raise LiveGemLedgerError("LIVE_GEM_WALLET_INVALID", 409) from None
    next_balance = balance + delta
    if delta < 0 and next_balance < 0 and not allow_negative_balance:
        raise LiveGemLedgerError("INSUFFICIENT_GEMS", 409)
    if next_balance > MAX_GEM_BALANCE or version >= 2_147_483_647:
        raise LiveGemLedgerError("WALLET_LIMIT", 409)

    operation = {**_operation_key(player_id, request_id), "reason": reason, "delta": delta,
                 "requestHash": fingerprint, "balanceAfter": next_balance, "versionAfter": version + 1,
                 "createdAt": now, "effect": effect}
    ledger = {**_ledger_key(player_id, now, request_id), "requestId": request_id, "reason": reason,
              "delta": delta, "balanceAfter": next_balance, "versionAfter": version + 1, "createdAt": now}
    actions = [
        *(_lifecycle_guards(table.name, player_id) if lifecycle_guards else ()),
        {"Put": {"TableName": table.name, "Item": _encoded(operation),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": _encoded(ledger),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Update": {"TableName": table.name, "Key": _encoded(_wallet_key(player_id)),
                    "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
                    "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
                    "ExpressionAttributeNames": {"#v": "version"},
                    "ExpressionAttributeValues": _encoded({":next": next_balance,
                        ":nextVersion": version + 1, ":now": now, ":version": version,
                        ":balance": balance})}},
        *effect_actions,
    ]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        replay = _replay(table, player_id, request_id, fingerprint)
        if replay is not None:
            return replay
        if _account_inactive(table, player_id):
            raise LiveGemLedgerError("ACCOUNT_INACTIVE", 409) from error
        # A concurrent wallet change or a failed effect condition. Nothing
        # was written; the client may retry with the same request ID.
        raise LiveGemLedgerError("STATE_CONFLICT", 409) from error
    return {"replayed": False, "reason": reason, "delta": delta, "gem": next_balance,
            "gemVersion": version + 1, "effect": effect}


def read_live_gem_wallet(table, player_id):
    balance, version = _wallet_values(_read(table, _wallet_key(_player_id(player_id))))
    return {"gem": balance, "gemVersion": version}
