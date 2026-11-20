"""Retry live Play consumption from the encrypted, transactional outbox.

Internal primitives only. Nothing schedules these functions or exposes them
to clients. Google calls, KMS key permissions, alarms and session fencing must
be integrated and verified before live billing is enabled.
"""
from urllib.parse import quote

from boto3.dynamodb.conditions import Key
from botocore.exceptions import ClientError

from project_s_google_iap import _google_session
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS
from project_s_google_live_iap import (selected_live_package, LiveGooglePurchaseError,
    LiveGoogleVerificationUnavailable, _consume_queue_key, _consume_queue_partition, _digest, _encoded,
    _fetch_google_purchase, _integer, _player_id, _purchase_key, _read,
    _receipt_values, _replay, _token_encryption_context, _validate_google_purchase,
    claim_live_google_purchase)


def _verified_queue_item(item):
    if not isinstance(item, dict):
        raise LiveGooglePurchaseError("CONSUME_QUEUE_INVALID")
    digest = item.get("tokenHash")
    if not isinstance(digest, str) or len(digest) != 64 or any(c not in "0123456789abcdef" for c in digest):
        raise LiveGooglePurchaseError("CONSUME_QUEUE_INVALID")
    player = _player_id(item.get("playerId"))
    created = _integer(item.get("createdAt"), 1, 2**63 - 1, "CONSUME_QUEUE_INVALID")
    key = _consume_queue_key(digest, created)
    if any(item.get(field) != value for field, value in key.items()):
        raise LiveGooglePurchaseError("CONSUME_QUEUE_INVALID")
    try:
        ciphertext = bytes(item["encryptedToken"])
    except (KeyError, TypeError, ValueError):
        raise LiveGooglePurchaseError("CONSUME_QUEUE_INVALID") from None
    if not ciphertext:
        raise LiveGooglePurchaseError("CONSUME_QUEUE_INVALID")
    return digest, player, key, ciphertext


def _decrypt_token(kms, kms_key_id, ciphertext, digest):
    try:
        if not isinstance(kms_key_id, str) or not kms_key_id:
            raise ValueError("missing key")
        plaintext = kms.decrypt(KeyId=kms_key_id, CiphertextBlob=ciphertext,
                                EncryptionContext=_token_encryption_context(digest))["Plaintext"]
        token = plaintext.decode("ascii")
        if _digest(token) != digest:
            raise ValueError("token mismatch")
        return token
    except Exception:
        raise LiveGoogleVerificationUnavailable("CONSUME_TOKEN_DECRYPTION_UNAVAILABLE") from None


def _finalize(table, dynamodb, item, receipt, now, *, cancelled):
    digest, player, key, _ = _verified_queue_item(item)
    product = receipt["productId"]
    status = "REVOKED" if cancelled else "GRANTED"
    consumed = "CANCELLED" if cancelled else "CONSUMED"
    try:
        dynamodb.transact_write_items(TransactItems=[
            {"Update": {"TableName": table.name, "Key": _encoded(_purchase_key(digest, "receipt")),
                "UpdateExpression": "SET consumeStatus = :done, consumeCompletedAt = :now",
                "ConditionExpression": "#s = :status AND consumeStatus = :pending AND playerId = :player "
                                       "AND tokenHash = :token AND productId = :product AND consumeQueueSk = :queue",
                "ExpressionAttributeNames": {"#s": "status"},
                "ExpressionAttributeValues": _encoded({":status": status, ":pending": "PENDING", ":done": consumed,
                    ":now": now, ":player": player, ":token": digest, ":product": product, ":queue": key["sk"]})}},
            {"Delete": {"TableName": table.name, "Key": _encoded(key),
                "ConditionExpression": "tokenHash = :token AND playerId = :player AND productId = :product",
                "ExpressionAttributeValues": _encoded({":token": digest, ":player": player, ":product": product})}},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = _read(table, _purchase_key(digest, "receipt"))
        if not _read(table, key) and latest and latest.get("consumeStatus") in {"CONSUMED", "CANCELLED"}:
            return "replayed"
        if not cancelled and latest and latest.get("status") == "REVOKED":
            return _finalize(table, dynamodb, item, latest, now, cancelled=True)
        raise LiveGooglePurchaseError("STATE_CONFLICT") from None
    return "cancelled" if cancelled else "consumed"


def consume_queued_purchase(table, dynamodb, *, queue_item, kms, kms_key_id, credentials_config, now,
                            session_factory=None):
    """Complete one outbox entry. All inputs except the token originated server-side."""
    now = _integer(now, 1, 2**63 - 1, "TIME_INVALID")
    digest, player, key, ciphertext = _verified_queue_item(queue_item)
    current = _read(table, key)
    if not current:
        return "replayed"
    if current != queue_item:
        raise LiveGooglePurchaseError("CONSUME_QUEUE_CHANGED")
    receipt = _read(table, _purchase_key(digest, "receipt"))
    owner, _ = _receipt_values(receipt, digest)
    if (owner != player or receipt.get("productId") != queue_item.get("productId")
            or receipt.get("consumeStatus") != "PENDING" or receipt.get("consumeQueueSk") != key["sk"]):
        raise LiveGooglePurchaseError("CONSUME_RECEIPT_MISMATCH")
    if receipt["status"] == "REVOKED":
        return _finalize(table, dynamodb, queue_item, receipt, now, cancelled=True)

    token = _decrypt_token(kms, kms_key_id, ciphertext, digest)
    try:
        session = _google_session(credentials_config, session_factory)
    except Exception:
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    def verified_state():
        purchase = _fetch_google_purchase(token, credentials_config, lambda _: session)
        # The current sales catalog may no longer offer this SKU; the original
        # durable receipt remains authoritative for consume recovery.
        verified = _validate_google_purchase(purchase, player,
            catalog={receipt["productId"]: int(receipt["gems"])})
        if verified.product_id != receipt["productId"]:
            raise LiveGooglePurchaseError("CONSUME_RECEIPT_MISMATCH")
        return verified.consumed
    if not verified_state():
        url = ("https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
               + quote(selected_live_package(), safe="") + "/purchases/products/"
               + quote(receipt["productId"], safe="") + "/tokens/" + quote(token, safe="") + ":consume")
        try:
            response = session.post(url, timeout=(3, 8))
            succeeded = response.status_code == 200
        except Exception:
            succeeded = False
        # A lost response or two workers racing can mean Google consumed it
        # even when POST failed. Check authoritative state before retrying.
        if not succeeded and not verified_state():
            raise LiveGoogleVerificationUnavailable("GOOGLE_CONSUME_UNAVAILABLE")
    return _finalize(table, dynamodb, queue_item, receipt, now, cancelled=False)


def claim_and_consume_live_purchase(table, dynamodb, *, player_id, purchase_token, credentials_config,
                                    kms, kms_key_id, now, session_factory=None, allowed_new_products=None,
                                    guard_test_void=False):
    """Attempt consume immediately; a durable outbox survives any failure.

    This is an internal service, not an HTTP handler. The future handler still
    needs atomic authenticated session fencing and must protect response
    projection against concurrent operations and account changes.
    """
    result = claim_live_google_purchase(table, dynamodb, player_id=player_id, purchase_token=purchase_token,
        credentials_config=credentials_config, now=now, kms=kms, kms_key_id=kms_key_id,
        session_factory=session_factory, allowed_new_products=allowed_new_products, guard_test_void=guard_test_void)
    digest = _digest(purchase_token)
    receipt = _read(table, _purchase_key(digest, "receipt"))
    owner, _ = _receipt_values(receipt, digest)
    if owner != _player_id(player_id):
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
    def current_result(pending):
        latest = _replay(table, dynamodb, owner, digest, guard_test_void=guard_test_void)
        return {**latest, "replayed": result["replayed"], "consumePending": pending,
                "consumeState": "PENDING" if pending else "SETTLED"}
    queue = _read(table, _consume_queue_key(digest, int(receipt["grantedAt"])))
    if not queue:
        if receipt.get("consumeStatus") not in {"CONSUMED", "CANCELLED"}:
            raise LiveGooglePurchaseError("CONSUME_QUEUE_MISSING")
        return current_result(False)
    try:
        consume_queued_purchase(table, dynamodb, queue_item=queue, kms=kms, kms_key_id=kms_key_id,
            credentials_config=credentials_config, now=now, session_factory=session_factory)
    except Exception:
        # The grant already committed with the retry item. Do not pretend it
        # failed and invite a second grant. Worker alarms report failures.
        return current_result(True)
    return current_result(False)


def process_live_consume_queue(table, dynamodb, *, kms, kms_key_id, credentials_config, now,
                               session_factory=None, per_shard_limit=100, allowed_player_id=None, allowed_player_ids=None):
    """Process a bounded oldest-first batch on each of 16 cheap hash shards.

    Failures do not stop other entries, but are counted so the eventual worker
    can alarm and retry. No exception text or token enters the result.
    """
    _integer(now, 1, 2**63 - 1, "TIME_INVALID")
    if type(per_shard_limit) is not int or not 1 <= per_shard_limit <= 1000:
        raise ValueError("CONSUME_BATCH_LIMIT_INVALID")
    if allowed_player_id is not None and allowed_player_ids is not None:
        raise ValueError("CONSUME_SCOPE_INVALID")
    if allowed_player_id is not None:
        allowed_player_ids = frozenset({_player_id(allowed_player_id)})
    elif allowed_player_ids is not None:
        if not isinstance(allowed_player_ids, (set, frozenset, list, tuple)) or not 1 <= len(allowed_player_ids) <= MAX_INTERNAL_TEST_PLAYERS:
            raise ValueError("CONSUME_SCOPE_INVALID")
        normalized = [_player_id(value) for value in allowed_player_ids]
        if len(set(normalized)) != len(normalized):
            raise ValueError("CONSUME_SCOPE_INVALID")
        allowed_player_ids = frozenset(normalized)
    counts = {"consumed": 0, "cancelled": 0, "replayed": 0, "failed": 0, "saturatedShards": 0}
    oldest = None
    for shard in "0123456789abcdef":
        page = table.query(KeyConditionExpression=Key("pk").eq(_consume_queue_partition(shard)),
                           ConsistentRead=True, Limit=per_shard_limit + 1)
        items = page.get("Items", [])
        if len(items) > per_shard_limit or page.get("LastEvaluatedKey"):
            counts["saturatedShards"] += 1
        for item in items[:per_shard_limit]:
            try:
                if allowed_player_ids is not None and item.get("playerId") not in allowed_player_ids:
                    # Unexpected live backlog needs operator review; never
                    # contact Google or decrypt it under the test-only gate.
                    counts["failed"] += 1
                    continue
                created = _integer(item.get("createdAt"), 1, 2**63 - 1, "CONSUME_QUEUE_INVALID")
                oldest = created if oldest is None else min(oldest, created)
                result = consume_queued_purchase(table, dynamodb, queue_item=item, kms=kms, kms_key_id=kms_key_id,
                    credentials_config=credentials_config, now=now, session_factory=session_factory)
                counts[result] += 1
            except Exception:
                counts["failed"] += 1
    return {**counts, "oldestSeenAt": oldest}
