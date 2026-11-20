"""Test-table-only model of an atomic state/snapshot/fence transition.

NEVER DEPLOY OR INVOKE ON REAL ACCOUNTS. The supplied projectors/aggregate
guards are trusted test harness code, not client input. Existing raw writes,
reset, withdrawal, auth and workers have not joined the fence. DynamoDB cannot
fence a phantom rune query using item conditions alone. This prototype cannot
establish that the actual set of writers is quiescent or protect real data.
"""
from copy import deepcopy
import hashlib
import json

from botocore.exceptions import ClientError

from project_s_economy_fence import (Fence, FenceError, LEGACY, PREVIEW, STORAGE_MODES, MAX_EPOCH,
    _operation_key, _player_id, _revision, _serialize, fence_key, writer_condition, require_isolated_mock_table)

REQUIRED_GUARDS = {"state", "resource-state", "hero-state", "skill-state", "stage-state",
                   "box-state", "rune-state", "player-progression", "stage-run"}
AGGREGATE_INPUT_FIELDS = {
    "resources": ("version", "migrationVersion", "normalKey", "epicKey", "dungeonKey", "energy",
        "energyUpdatedAt", "energyPurchaseDayKey", "energyPurchasesToday", "energyAdDayKey",
        "energyAdsClaimedToday", "rewardedAdClaims", "createdAt", "updatedAt"),
    "heroes": ("version", "migrationVersion", "selectedHeroId", "heroes", "createdAt", "updatedAt"),
    "skills": ("version", "migrationVersion", "skills", "createdAt", "updatedAt"),
    "stages": ("version", "migrationVersion", "stages", "createdAt", "updatedAt"),
    "box": ("version", "migrationVersion", "level", "selectedSkinId", "skins", "createdAt", "updatedAt"),
    "runes": ("version", "migrationVersion", "migrationStatus", "migrationId", "sourceFingerprint",
        "expectedCount", "uploadedCount", "totalCount", "inventoryStackCount", "heroEligibility", "equipment"),
}


def _key(player_id, sk):
    return {"pk": "player#" + player_id, "sk": sk}


def _exists_guard(table_name, key, condition, names=None, values=None):
    check = {"TableName": table_name, "Key": _serialize(key), "ConditionExpression": condition}
    if names:
        check["ExpressionAttributeNames"] = names
    if values:
        check["ExpressionAttributeValues"] = _serialize(values)
    return {"ConditionCheck": check}


def _read(table, key):
    return table.get_item(Key=key, ConsistentRead=True).get("Item")


def _item_guard(table, key, row, required_fields=()):
    fields = sorted((set(row) - {"pk", "sk"}) | set(required_fields))
    names = {"#a" + str(i): field for i, field in enumerate(fields)}
    values = {}
    terms = ["attribute_exists(pk)"]
    for i, field in enumerate(fields):
        field_name = "#a" + str(i)
        if field in row:
            value_name = ":a" + str(i)
            terms.append(field_name + " = " + value_name)
            values[value_name] = row[field]
        else:
            terms.append("attribute_not_exists(" + field_name + ")")
    return _exists_guard(table.name, key, " AND ".join(terms), names, values)


def transition_isolated(table, dynamodb, *, player_id, identity_id, request_id, expected_fence,
                        expected_state_version, expected_snapshot_version, state_projector,
                        wallet_projector, aggregate_projectors, aggregate_guard_factory):
    """Transition an explicitly isolated guest with a current saved snapshot.

    The permanent receipt reports committed revisions only, never current
    revisions. No failed transition changes account state, including when an
    identity, deletion marker, aggregate, snapshot or state changes in flight.
    """
    # This is a Moto-only experiment, not a general AWS transition API. A
    # familiar-looking table name alone is not an isolation guarantee.
    require_isolated_mock_table(table)
    _player_id(player_id)
    if (not isinstance(identity_id, str) or not identity_id or len(identity_id) > 256
            or not isinstance(request_id, str) or not request_id or len(request_id) > 128
            or request_id.strip() != request_id or any(ord(c) < 32 for c in request_id)):
        raise FenceError("REQUEST_INVALID")
    if not isinstance(expected_fence, Fence):
        raise FenceError("FENCE_INVALID")
    state_version = _revision(expected_state_version, "STATE_VERSION_INVALID")
    snapshot_version = _revision(expected_snapshot_version, "SNAPSHOT_VERSION_INVALID")
    if expected_fence.epoch >= MAX_EPOCH or state_version >= MAX_EPOCH or snapshot_version >= MAX_EPOCH:
        raise FenceError("TRANSITION_INVALID")
    if not all(callable(fn) for fn in (state_projector, wallet_projector, aggregate_guard_factory)):
        raise FenceError("TRUSTED_TEST_PROJECTION_REQUIRED")
    aggregate_keys = {"resources", "heroes", "skills", "stages", "box", "runes"}
    if (not isinstance(aggregate_projectors, dict) or set(aggregate_projectors) != aggregate_keys
            or not all(callable(fn) for fn in aggregate_projectors.values())):
        raise FenceError("TRUSTED_TEST_PROJECTION_REQUIRED")

    identity_key = {"pk": "identity#" + identity_id, "sk": "mapping"}
    retired_identity = {"pk": "retired-identity#" + identity_id, "sk": "reset"}
    retired_player = {"pk": "retired-player#" + player_id, "sk": "reset"}
    withdrawal = {"pk": "account-withdrawal#" + player_id, "sk": "state"}
    authority = _key(player_id, "gem-authority")
    mapping = _read(table, identity_key)
    auth_fields = ("appleLinked", "googleLinked", "appleSubject", "googleSubject")
    if (not mapping or mapping.get("playerId") != player_id or any(field in mapping for field in auth_fields)
            or any(_read(table, k) is not None for k in
                                                   (retired_identity, retired_player, withdrawal, authority))):
        raise FenceError("ACCOUNT_NOT_ELIGIBLE")
    account_guards = [_item_guard(table, identity_key, mapping, ("playerId", *auth_fields))]
    account_guards += [_exists_guard(table.name, k, "attribute_not_exists(pk)") for k in
                       (retired_identity, retired_player, withdrawal, authority)]

    digest = hashlib.sha256(json.dumps({"identity": identity_id, "fromMode": expected_fence.mode,
        "fromEpoch": expected_fence.epoch, "stateVersion": state_version, "snapshotVersion": snapshot_version},
        sort_keys=True, separators=(",", ":")).encode()).hexdigest()
    operation_key = _operation_key(player_id, request_id)

    def replay():
        operation = _read(table, operation_key)
        if operation is None:
            return None
        if operation.get("requestHash") != digest:
            raise FenceError("REQUEST_ID_REUSED")
        result = operation.get("response")
        if not isinstance(result, dict) or result.get("committedMode") != PREVIEW:
            raise FenceError("FENCE_RECEIPT_INVALID")
        for field in ("committedEpoch", "committedStateVersion", "committedSnapshotVersion"):
            _revision(result.get(field), "FENCE_RECEIPT_INVALID")
        try:
            dynamodb.transact_write_items(TransactItems=account_guards)
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                raise
            raise FenceError("FENCE_CONFLICT") from error
        return {**result, "replayed": True}

    prior = replay()
    if prior is not None:
        return prior

    state_key, snapshot_key, wallet_key = (_key(player_id, sk) for sk in ("state", "player-snapshot", "wallet"))
    state, saved, wallet = (_read(table, key) for key in (state_key, snapshot_key, wallet_key))
    if not state or not saved or not wallet or state.get("playerId") != player_id:
        raise FenceError("STATE_INCOMPLETE")
    snapshot = saved.get("snapshot")
    if (not isinstance(snapshot, dict) or state.get("storageMode") != STORAGE_MODES[expected_fence.mode]
            or state.get("version") != state_version or saved.get("snapshotVersion") != snapshot_version
            or snapshot.get("snapshotVersion") != snapshot_version
            or snapshot.get("profileState") != state_projector(state)
            or snapshot.get("wallet") != wallet_projector(wallet)):
        raise FenceError("STATE_INCONSISTENT")
    sections = {"resources": "resource-state", "heroes": "hero-state", "skills": "skill-state",
                "stages": "stage-state", "box": "box-state", "runes": "rune-state"}
    inspected_guards = []
    for name, sk in sections.items():
        key = _key(player_id, sk)
        actual = _read(table, key)
        section = snapshot.get(name)
        if not actual or not isinstance(section, dict):
            raise FenceError("AGGREGATE_INCONSISTENT")
        try:
            projection = aggregate_projectors[name](actual, section)
        except Exception as error:
            raise FenceError("AGGREGATE_INCONSISTENT") from error
        if section != projection:
            raise FenceError("AGGREGATE_INCONSISTENT")
        # Fence the exact same item used for the full projection comparison.
        # A separate helper read could otherwise validate a different row.
        inspected_guards.append(_item_guard(table, key, actual, AGGREGATE_INPUT_FIELDS[name]))
    try:
        aggregate_guards = aggregate_guard_factory(player_id, snapshot)
    except Exception as error:
        raise FenceError("AGGREGATE_INCONSISTENT") from error
    if not isinstance(aggregate_guards, list):
        raise FenceError("AGGREGATE_GUARDS_INVALID")
    guard_keys = []
    for guard in aggregate_guards:
        check = guard.get("ConditionCheck") if isinstance(guard, dict) else None
        if (not isinstance(check, dict) or check.get("TableName") != table.name
                or check.get("Key", {}).get("pk", {}).get("S") != "player#" + player_id):
            raise FenceError("AGGREGATE_GUARDS_INVALID")
        guard_keys.append(check.get("Key", {}).get("sk", {}).get("S"))
    if len(set(guard_keys)) != len(guard_keys) or not REQUIRED_GUARDS.issubset(guard_keys):
        raise FenceError("AGGREGATE_GUARDS_INVALID")
    replaced_guard_keys = {"state", *sections.values()}
    aggregate_guards = [guard for guard in aggregate_guards
                        if guard["ConditionCheck"]["Key"]["sk"]["S"] not in replaced_guard_keys]

    next_state = {**state, "storageMode": STORAGE_MODES[PREVIEW], "version": state_version + 1}
    next_snapshot = deepcopy(snapshot)
    next_snapshot["profileState"] = state_projector(next_state)
    next_snapshot["snapshotVersion"] = snapshot_version + 1
    next_epoch = expected_fence.epoch + 1
    result = {"committedMode": PREVIEW, "committedEpoch": next_epoch,
              "committedStateVersion": state_version + 1, "committedSnapshotVersion": snapshot_version + 1}
    receipt = {**operation_key, "requestHash": digest, "response": result}
    fence_condition = writer_condition(table.name, player_id, expected_fence, allowed_mode=expected_fence.mode)["ConditionCheck"]
    fence_put = {k: v for k, v in fence_condition.items() if k != "Key"}
    fence_put["Item"] = _serialize({**fence_key(player_id), "mode": PREVIEW, "epoch": next_epoch})
    state_fields = ("version", "storageMode", "profile", "playerId", "schemaVersion", "newPlayerBaselineVersion",
        "tutorialEligibleVersion", "profileMigrationVersion", "firstLoginPlatform", "firstLoginAt", "lastLoginPlatform",
        "lastClientVersion", "lastClientBuild", "lastClientEnvironment", "lastDeviceModel", "lastRegion", "lastLoginAt",
        "createdAt", "updatedAt")
    state_condition = _item_guard(table, state_key, state, state_fields)["ConditionCheck"]
    state_condition.update(UpdateExpression="SET #storage = :nextMode, #version = :nextVersion")
    state_condition["ExpressionAttributeNames"].update({"#storage": "storageMode", "#version": "version"})
    state_condition.setdefault("ExpressionAttributeValues", {}).update(_serialize({":nextMode": STORAGE_MODES[PREVIEW],
                                                                                  ":nextVersion": state_version + 1}))
    saved_condition = _item_guard(table, snapshot_key, saved, ("snapshotVersion", "snapshot"))["ConditionCheck"]
    saved_condition.update(UpdateExpression="SET #snapshot = :snapshot, #snapshotVersion = :snapshotVersion")
    saved_condition["ExpressionAttributeNames"].update({"#snapshot": "snapshot", "#snapshotVersion": "snapshotVersion"})
    saved_condition["ExpressionAttributeValues"].update(_serialize({":snapshot": next_snapshot,
                                                                    ":snapshotVersion": snapshot_version + 1}))
    items = [{"Put": fence_put}, {"Update": state_condition}, {"Update": saved_condition},
             {"Put": {"TableName": table.name, "Item": _serialize(receipt), "ConditionExpression": "attribute_not_exists(pk)"}},
             _item_guard(table, wallet_key, wallet, ("version", "gem", "gold", "migrationVersion", "createdAt", "updatedAt")),
             *account_guards, *inspected_guards, *aggregate_guards]
    if len(items) > 100:
        raise FenceError("TRANSITION_CAPACITY_EXCEEDED")
    try:
        dynamodb.transact_write_items(TransactItems=items)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        prior = replay()
        if prior is not None:
            return prior
        raise FenceError("FENCE_CONFLICT") from error
    return {**result, "replayed": False}
