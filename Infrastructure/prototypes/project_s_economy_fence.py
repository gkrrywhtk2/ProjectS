"""Isolated prototype for fencing economy writers during storage-mode changes.

DO NOT DEPLOY OR USE WITH REAL ACCOUNTS. This isolated prototype does not
register an API, enable a mode, or protect existing writers. Its transition
updates state but does not update the stored snapshot, so even a fully fenced
writer set would not yet make the resulting account usable.
Every writer, including reset, withdrawal, workers, and raw writes, must first
be integrated and checked. In particular, rune-range phantom inserts require
their own complete writer discipline before any account can be transitioned.
"""
from dataclasses import dataclass
from decimal import Decimal
import hashlib
import json

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError

LEGACY = "LEGACY"
PREVIEW = "PREVIEW"
STORAGE_MODES = {LEGACY: "SERVER_ONLY_V1", PREVIEW: "SERVER_AUTHORITATIVE_PREVIEW_V1"}
MAX_EPOCH = 2**63 - 1
ISOLATED_TABLE_PREFIX = "project-s-isolated-economy-test-"
_SERIALIZER = TypeSerializer()


class FenceError(ValueError):
    """Stable error code without disclosing a request or account."""


def require_isolated_mock_table(table):
    """Require an active Moto context and a dedicated test-table name."""
    try:
        from moto.core.models import MockAWS
    except ImportError as error:
        raise FenceError("MOCK_CONTEXT_REQUIRED") from error
    if MockAWS._nested_count < 1:
        raise FenceError("MOCK_CONTEXT_REQUIRED")
    if not isinstance(getattr(table, "name", None), str) or not table.name.startswith(ISOLATED_TABLE_PREFIX):
        raise FenceError("ISOLATED_TABLE_REQUIRED")


@dataclass(frozen=True)
class Fence:
    mode: str
    epoch: int

    def __post_init__(self):
        if (not isinstance(self.mode, str) or self.mode not in STORAGE_MODES or isinstance(self.epoch, bool)
                or not isinstance(self.epoch, int) or self.epoch < 0 or self.epoch > MAX_EPOCH
                or (self.mode == LEGACY and self.epoch != 0)
                or (self.mode == PREVIEW and self.epoch == 0)):
            raise FenceError("FENCE_INVALID")


def _player_id(player_id):
    if not isinstance(player_id, str) or not player_id or len(player_id) > 128:
        raise FenceError("PLAYER_INVALID")
    return player_id


def _serialize(value):
    return {key: _SERIALIZER.serialize(item) for key, item in value.items()}


def fence_key(player_id):
    return {"pk": "player#" + _player_id(player_id), "sk": "economy-write-fence"}


def _operation_key(player_id, request_id):
    return {"pk": "player#" + _player_id(player_id), "sk": "economy-fence-transition#" + request_id}


def _revision(value, name):
    if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
            or (isinstance(value, Decimal) and not value.is_finite()) or value != int(value)):
        raise FenceError(name)
    value = int(value)
    if value < 1 or value > MAX_EPOCH:
        raise FenceError(name)
    return value


def read_fence(table, player_id):
    """Absence is the only representation of the initial legacy epoch."""
    row = table.get_item(Key=fence_key(player_id), ConsistentRead=True).get("Item")
    if row is None:
        return Fence(LEGACY, 0)
    epoch = _revision(row.get("epoch"), "FENCE_INVALID")
    return Fence(row.get("mode"), epoch)


def writer_condition(table_name, player_id, expected, *, allowed_mode):
    """Return a low-level ConditionCheck to include in the writer transaction.

    A preflight read is insufficient: this condition must execute atomically
    with every write, including auxiliary writes and background workers.
    The caller must hardcode its own supported mode; deriving ``allowed_mode``
    from the observed fence would let a legacy writer bypass the mode boundary.
    """
    if not isinstance(expected, Fence):
        raise FenceError("FENCE_INVALID")
    if not isinstance(allowed_mode, str) or allowed_mode not in STORAGE_MODES or expected.mode != allowed_mode:
        raise FenceError("WRITER_MODE_NOT_ALLOWED")
    check = {"TableName": table_name, "Key": _serialize(fence_key(player_id))}
    if expected.epoch == 0:
        check["ConditionExpression"] = "attribute_not_exists(pk)"
    else:
        check.update(ConditionExpression="attribute_exists(pk) AND #mode = :mode AND #epoch = :epoch",
                     ExpressionAttributeNames={"#mode": "mode", "#epoch": "epoch"},
                     ExpressionAttributeValues=_serialize({":mode": expected.mode, ":epoch": expected.epoch}))
    return {"ConditionCheck": check}


def transition(table, dynamodb, *, player_id, request_id, expected_fence, expected_state_version, target_mode):
    """Atomically update state, fence and a permanent idempotency receipt.

    Only legacy -> preview and preview -> preview re-fencing are prototyped;
    a downgrade is deliberately unsupported. The caller must provide a separate
    recovery policy and verify every writer participates before integration.
    """
    require_isolated_mock_table(table)
    _player_id(player_id)
    if (not isinstance(request_id, str) or not request_id or len(request_id) > 128
            or request_id != request_id.strip() or any(ord(c) < 32 for c in request_id)):
        raise FenceError("REQUEST_ID_INVALID")
    if not isinstance(expected_fence, Fence):
        raise FenceError("FENCE_INVALID")
    version = _revision(expected_state_version, "STATE_VERSION_INVALID")
    if target_mode != PREVIEW or expected_fence.epoch >= MAX_EPOCH or version >= MAX_EPOCH:
        raise FenceError("TRANSITION_INVALID")
    # There is no supported explicit legacy fence row in this prototype.
    if expected_fence.mode == LEGACY and expected_fence.epoch != 0:
        raise FenceError("TRANSITION_INVALID")
    digest = hashlib.sha256(json.dumps({"fromMode": expected_fence.mode, "fromEpoch": expected_fence.epoch,
        "toMode": target_mode, "stateVersion": version}, sort_keys=True, separators=(",", ":")).encode()).hexdigest()
    operation_key = _operation_key(player_id, request_id)

    def prior():
        operation = table.get_item(Key=operation_key, ConsistentRead=True).get("Item")
        if operation is None:
            return None
        if operation.get("requestHash") != digest:
            raise FenceError("REQUEST_ID_REUSED")
        response = operation.get("response")
        if not isinstance(response, dict) or response.get("committedMode") != PREVIEW:
            raise FenceError("FENCE_RECEIPT_INVALID")
        # This receipt must never be treated as the current fence. A later
        # transition may have advanced it; writers must read and re-fence.
        return {"committedMode": PREVIEW,
                "committedEpoch": _revision(response.get("committedEpoch"), "FENCE_RECEIPT_INVALID"),
                "committedStateVersion": _revision(response.get("committedStateVersion"), "FENCE_RECEIPT_INVALID"),
                "replayed": True}

    existing = prior()
    if existing is not None:
        return existing
    next_epoch = expected_fence.epoch + 1
    result = {"committedMode": PREVIEW, "committedEpoch": next_epoch, "committedStateVersion": version + 1}
    row = {**fence_key(player_id), "mode": PREVIEW, "epoch": next_epoch}
    condition = writer_condition(table.name, player_id, expected_fence, allowed_mode=expected_fence.mode)["ConditionCheck"]
    fence_put = {key: value for key, value in condition.items() if key != "Key"}
    fence_put["Item"] = _serialize(row)
    state_key = {"pk": "player#" + player_id, "sk": "state"}
    receipt = {**operation_key, "requestHash": digest, "response": result}
    try:
        dynamodb.transact_write_items(TransactItems=[
            {"Put": fence_put},
            {"Update": {"TableName": table.name, "Key": _serialize(state_key),
                "UpdateExpression": "SET #mode = :nextMode, #version = :nextVersion",
                "ConditionExpression": "attribute_exists(pk) AND #mode = :currentMode AND #version = :currentVersion",
                "ExpressionAttributeNames": {"#mode": "storageMode", "#version": "version"},
                "ExpressionAttributeValues": _serialize({":nextMode": STORAGE_MODES[target_mode],
                    ":nextVersion": version + 1, ":currentMode": STORAGE_MODES[expected_fence.mode],
                    ":currentVersion": version})}},
            {"Put": {"TableName": table.name, "Item": _serialize(receipt),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        existing = prior()
        if existing is not None:
            return existing
        raise FenceError("FENCE_CONFLICT") from error
    return {**result, "replayed": False}
