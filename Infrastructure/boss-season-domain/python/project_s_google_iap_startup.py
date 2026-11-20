"""Development-only deferred Google Play refund primitives.

The development worker queues voids, and a development route can apply them.
The route is hard-disabled until multi-device session fencing and startup
integration are verified. A caller MUST obtain void records from authenticated
Google API responses and MUST authenticate the player for apply.
"""
from copy import deepcopy
from hashlib import sha256
from uuid import UUID

from project_s_google_iap import (DEV_PACKAGE, GooglePurchaseRejected, GoogleVerificationUnavailable,
                                  _google_session, _token_hash, fetch_google_test_voided_page)

_PENDING_PREFIX = "google-iap-pending-void#"
_EPOCH_SK = "google-iap-pending-void-epoch"
_OPERATION_PREFIX = "google-iap-startup-refund#"
_MAX_PENDING = 32


def reconcile_google_test_pending_voids(table, dynamodb, credentials_config, *, now,
                                        enabled=False, session_factory=None, max_pages=100):
    """Queue authenticated voids without changing a player's active wallet."""
    if enabled is not True:
        return {"status": "disabled"}
    if type(now) is not int or now <= 0 or type(max_pages) is not int or not 1 <= max_pages <= 100:
        raise GooglePurchaseRejected("RECONCILIATION_INVALID")
    session = _google_session(credentials_config, session_factory)
    totals = {"queued": 0, "replayed": 0, "unmatched": 0, "pages": 0}
    token, seen = None, set()
    for _ in range(max_pages):
        entries, next_token = fetch_google_test_voided_page(credentials_config, page_token=token,
                                                            session_factory=lambda _: session)
        totals["pages"] += 1
        for entry in entries:
            result = queue_google_test_void(table, dynamodb, voided_purchase=entry, now=now)
            totals[result["status"]] += 1
        if next_token is None:
            totals["status"] = "incomplete" if totals["unmatched"] else "complete"
            return totals
        if next_token in seen:
            raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LOOP")
        seen.add(next_token)
        token = next_token
    raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LIMIT")


def _player(value):
    try:
        return str(UUID(str(value)))
    except (TypeError, ValueError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None


def _read(table, key):
    return table.get_item(Key=key, ConsistentRead=True).get("Item")


def _encoded(value):
    from boto3.dynamodb.types import TypeSerializer
    serializer = TypeSerializer()
    return {key: serializer.serialize(item) for key, item in value.items()}


def queue_google_test_void(table, dynamodb, *, voided_purchase, now):
    """Idempotently enqueue a trusted full void; never store the raw token."""
    from botocore.exceptions import ClientError

    if not isinstance(voided_purchase, dict) or type(now) is not int or now <= 0:
        raise GooglePurchaseRejected("VOID_INVALID")
    if "voidedQuantity" in voided_purchase:
        raise GooglePurchaseRejected("PARTIAL_VOID_UNSUPPORTED")
    try:
        voided_at = int(voided_purchase.get("voidedTimeMillis", ""))
    except (ValueError, TypeError):
        raise GooglePurchaseRejected("VOID_INVALID") from None
    if voided_at <= 0:
        raise GooglePurchaseRejected("VOID_INVALID")
    digest = _token_hash(voided_purchase.get("purchaseToken"))
    receipt_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
    receipt = _read(table, receipt_key)
    if receipt is None:
        return {"status": "unmatched"}
    if (receipt.get("tokenHash") != digest or receipt.get("productId") != "projects.gems.handful"
            or receipt.get("gems") != 120):
        raise GooglePurchaseRejected("RECEIPT_INVALID")
    player_id = _player(receipt.get("playerId"))
    if receipt.get("revokedAt") is not None:
        return {"status": "replayed", "playerId": player_id}
    key = {"pk": "player#" + player_id, "sk": _PENDING_PREFIX + digest}
    prior = _read(table, key)
    if prior is not None:
        if prior.get("tokenHash") != digest or prior.get("voidedTimeMillis") != voided_at:
            raise GooglePurchaseRejected("VOID_CONFLICT")
        return {"status": "queued", "playerId": player_id}
    pending = {**key, "tokenHash": digest, "voidedTimeMillis": voided_at,
               "productId": "projects.gems.handful", "gems": 120, "queuedAt": now}
    operations = [
        {"ConditionCheck": {"TableName": table.name,
            "Key": _encoded({"pk": "retired-player#" + player_id, "sk": "reset"}),
            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"ConditionCheck": {"TableName": table.name,
            "Key": _encoded({"pk": "account-withdrawal#" + player_id, "sk": "state"}),
            "ConditionExpression": "attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active",
            "ExpressionAttributeValues": _encoded({":active": "ACTIVE"})}},
        {"ConditionCheck": {"TableName": table.name, "Key": _encoded(receipt_key),
            "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(revokedAt) AND playerId = :player AND tokenHash = :digest",
            "ExpressionAttributeValues": _encoded({":player": player_id, ":digest": digest})}},
        {"Put": {"TableName": table.name, "Item": _encoded(pending),
            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Update": {"TableName": table.name,
            "Key": _encoded({"pk": "player#" + player_id, "sk": _EPOCH_SK}),
            "UpdateExpression": "ADD generation :one", "ExpressionAttributeValues": _encoded({":one": 1})}},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=operations)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        prior = _read(table, key)
        if prior is not None and prior.get("tokenHash") == digest and prior.get("voidedTimeMillis") == voided_at:
            return {"status": "queued", "playerId": player_id}
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"status": "queued", "playerId": player_id}


def apply_google_test_pending_voids(table, dynamodb, *, player_id, request_id, expected_snapshot_version, now):
    """Apply one bounded pending batch once after authenticated startup recovery.

    A stale or otherwise uncertain state is rejected; callers must stop startup.
    The returned raw snapshot still needs the caller's normal aggregate validation.
    """
    from botocore.exceptions import ClientError
    from boto3.dynamodb.conditions import Key

    player_id = _player(player_id)
    if (not isinstance(request_id, str) or not 1 <= len(request_id) <= 128
            or any(not (c.isascii() and (c.isalnum() or c in "-_")) for c in request_id)
            or type(expected_snapshot_version) is not int or expected_snapshot_version < 0
            or type(now) is not int or now <= 0):
        raise GooglePurchaseRejected("REQUEST_INVALID")
    pk = "player#" + player_id
    operation_key = {"pk": pk, "sk": _OPERATION_PREFIX + request_id}
    snapshot_key = {"pk": pk, "sk": "player-snapshot"}
    wallet_key = {"pk": pk, "sk": "wallet"}
    epoch_key = {"pk": pk, "sk": _EPOCH_SK}
    request_hash = sha256((request_id + ":" + str(expected_snapshot_version)).encode()).hexdigest()

    def replay(operation):
        if operation.get("requestHash") != request_hash:
            raise GooglePurchaseRejected("REQUEST_ID_REUSED")
        snapshot = _read(table, snapshot_key)
        wallet = _read(table, wallet_key)
        if (not snapshot or not wallet or snapshot.get("snapshotVersion") != operation.get("committedSnapshotVersion")
                or wallet.get("version") != operation.get("committedWalletVersion")
                or not isinstance(snapshot.get("snapshot"), dict)
                or snapshot["snapshot"].get("wallet", {}).get("gem") != wallet.get("gem")):
            raise GooglePurchaseRejected("STATE_CONFLICT")
        return {"requestId": request_id, "replayed": True, "appliedCount": int(operation["appliedCount"]),
                "snapshot": snapshot["snapshot"]}

    existing = _read(table, operation_key)
    if existing is not None:
        return replay(existing)
    epoch = _read(table, epoch_key)
    generation = int(epoch.get("generation", 0)) if epoch else 0
    query = table.query(KeyConditionExpression=Key("pk").eq(pk) & Key("sk").begins_with(_PENDING_PREFIX),
                        ConsistentRead=True, Limit=_MAX_PENDING + 1)
    pending = query.get("Items", [])
    if len(pending) > _MAX_PENDING or query.get("LastEvaluatedKey"):
        raise GooglePurchaseRejected("PENDING_LIMIT")
    snapshot_item, wallet = _read(table, snapshot_key), _read(table, wallet_key)
    if not snapshot_item or not wallet or not isinstance(snapshot_item.get("snapshot"), dict):
        raise GooglePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    snapshot = deepcopy(snapshot_item["snapshot"])
    snapshot_wallet = snapshot.get("wallet")
    if (int(snapshot_item.get("snapshotVersion", -1)) != expected_snapshot_version
            or int(snapshot.get("snapshotVersion", -1)) != expected_snapshot_version
            or not isinstance(snapshot_wallet, dict)
            or any(int(snapshot_wallet.get(field, -1)) != int(wallet.get(field, -2))
                   for field in ("version", "gem", "gold"))):
        raise GooglePurchaseRejected("STATE_CONFLICT")
    old_gems = int(wallet["gem"])
    adjusted = old_gems - 120 * len(pending)
    if adjusted < -1_000_000_000 or old_gems > 1_000_000_000:
        raise GooglePurchaseRejected("WALLET_LIMIT")
    new_version = expected_snapshot_version + int(bool(pending))
    new_wallet_version = int(wallet["version"]) + int(bool(pending))
    operation = {**operation_key, "requestHash": request_hash, "appliedCount": len(pending),
                 "committedSnapshotVersion": new_version, "committedWalletVersion": new_wallet_version,
                 "createdAt": now}
    operations = [
        {"ConditionCheck": {"TableName": table.name,
            "Key": _encoded({"pk": "retired-player#" + player_id, "sk": "reset"}),
            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"ConditionCheck": {"TableName": table.name,
            "Key": _encoded({"pk": "account-withdrawal#" + player_id, "sk": "state"}),
            "ConditionExpression": "attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active",
            "ExpressionAttributeValues": _encoded({":active": "ACTIVE"})}},
        {"ConditionCheck": {"TableName": table.name, "Key": _encoded(epoch_key),
            "ConditionExpression": "generation = :generation" if epoch else "attribute_not_exists(pk)",
            **({"ExpressionAttributeValues": _encoded({":generation": generation})} if epoch else {})}},
        {"Put": {"TableName": table.name, "Item": _encoded(operation),
            "ConditionExpression": "attribute_not_exists(pk)"}},
    ]
    for item in pending:
        digest = item.get("tokenHash")
        if (not isinstance(digest, str) or len(digest) != 64 or item.get("sk") != _PENDING_PREFIX + digest
                or item.get("productId") != "projects.gems.handful" or item.get("gems") != 120):
            raise GooglePurchaseRejected("PENDING_INVALID")
        receipt_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
        receipt = _read(table, receipt_key)
        if (not receipt or receipt.get("playerId") != player_id or receipt.get("tokenHash") != digest
                or receipt.get("revokedAt") is not None or receipt.get("gems") != 120):
            raise GooglePurchaseRejected("RECEIPT_INVALID")
        updated = dict(receipt)
        updated.update(revokedAt=now, revokedGems=120, voidedTimeMillis=int(item["voidedTimeMillis"]))
        operations.append({"Put": {"TableName": table.name, "Item": _encoded(updated),
            "ConditionExpression": "attribute_exists(pk) AND attribute_not_exists(revokedAt) AND playerId = :player",
            "ExpressionAttributeValues": _encoded({":player": player_id})}})
        operations.append({"Delete": {"TableName": table.name,
            "Key": _encoded({"pk": pk, "sk": item["sk"]}),
            "ConditionExpression": "attribute_exists(pk) AND tokenHash = :digest",
            "ExpressionAttributeValues": _encoded({":digest": digest})}})
    if pending:
        updated_wallet = dict(wallet)
        updated_wallet.update(gem=adjusted, version=new_wallet_version, updatedAt=now)
        snapshot_wallet.update(gem=adjusted, version=new_wallet_version, updatedAt=now)
        snapshot["snapshotVersion"] = new_version
        updated_snapshot = dict(snapshot_item)
        updated_snapshot.update(snapshot=snapshot, snapshotVersion=new_version, trigger="GoogleIapStartupVoid", updatedAt=now)
        operations.extend([
            {"Put": {"TableName": table.name, "Item": _encoded(updated_wallet),
                "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                "ExpressionAttributeNames": {"#v": "version"},
                "ExpressionAttributeValues": _encoded({":v": int(wallet["version"])})}},
            {"Put": {"TableName": table.name, "Item": _encoded(updated_snapshot),
                "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                "ExpressionAttributeValues": _encoded({":v": expected_snapshot_version})}},
        ])
    else:
        operations.extend([
            {"ConditionCheck": {"TableName": table.name, "Key": _encoded(wallet_key),
                "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                "ExpressionAttributeNames": {"#v": "version"},
                "ExpressionAttributeValues": _encoded({":v": int(wallet["version"])})}},
            {"ConditionCheck": {"TableName": table.name, "Key": _encoded(snapshot_key),
                "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                "ExpressionAttributeValues": _encoded({":v": expected_snapshot_version})}},
        ])
    try:
        dynamodb.transact_write_items(TransactItems=operations)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        existing = _read(table, operation_key)
        if existing is not None:
            return replay(existing)
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"requestId": request_id, "replayed": False, "appliedCount": len(pending), "snapshot": snapshot}
