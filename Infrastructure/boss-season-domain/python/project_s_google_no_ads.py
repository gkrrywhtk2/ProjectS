"""Validation boundary for the permanent Android ad-free entitlement.

This module does not grant access, acknowledge a purchase, or expose an API.
The caller must authenticate the player and fetch the purchase from Play.
"""
from copy import deepcopy
from dataclasses import dataclass
from decimal import Decimal
from typing import Optional
from botocore.exceptions import ClientError

from project_s_google_live_iap import (
    CURRENT_PACKAGE,
    LiveGooglePurchaseError,
    _digest,
    _fetch_google_purchase,
    _encoded,
    _read,
    _purchase_key,
    _test_void_key,
    _lifecycle_guards,
    _player_id,
    _validate_google_purchase,
    account_id_for_live_player,
    selected_live_package,
)
from project_s_google_iap import (
    DEV_PACKAGE,
    GooglePurchaseRejected,
    GoogleVerificationUnavailable,
    _void_before_grant_key as _dev_void_before_grant_key,
    account_id_for_player as account_id_for_dev_player,
    fetch_google_purchase as _fetch_dev_google_purchase,
    _token_hash as _dev_digest,
)


NO_ADS_PRODUCT_ID = "projects.noads.permanent"


@dataclass(frozen=True)
class VerifiedNoAdsPurchase:
    player_id: str
    product_id: str
    test_purchase: bool
    order_id: Optional[str]


def validate_no_ads_purchase(purchase, player_id, *, allow_restore_transfer=False,
                             expected_original_account_id=None):
    """Validate a Play API response for the current app and original player.

    Existing gem verification checks completed state, account attribution,
    quantity, product shape and test purchase context. No ad-free purchase may
    be consumed. Account transfers need a separate verified recovery flow.
    """
    if selected_live_package() != CURRENT_PACKAGE:
        raise LiveGooglePurchaseError("GOOGLE_LIVE_PACKAGE_INVALID")
    player_id = _player_id(player_id)
    if allow_restore_transfer:
        supplied_account = purchase.get("obfuscatedExternalAccountId") if isinstance(purchase, dict) else None
        if (not isinstance(supplied_account, str) or len(supplied_account) != 64 or any(
                char not in "0123456789abcdef" for char in supplied_account)
                or supplied_account != expected_original_account_id):
            raise LiveGooglePurchaseError("ACCOUNT_MISMATCH")
        candidate = deepcopy(purchase)
        candidate["obfuscatedExternalAccountId"] = account_id_for_live_player(player_id)
        verified = _validate_google_purchase(candidate, player_id, catalog={NO_ADS_PRODUCT_ID: 0})
    else:
        verified = _validate_google_purchase(purchase, player_id, catalog={NO_ADS_PRODUCT_ID: 0})
    if verified.consumed:
        raise LiveGooglePurchaseError("NON_CONSUMABLE_ALREADY_CONSUMED")
    return VerifiedNoAdsPurchase(player_id, verified.product_id, verified.test_purchase, verified.order_id)


def fetch_and_validate_no_ads_purchase(purchase_token, player_id, credentials_config, session_factory=None):
    """Fetch from Play using the trusted current package before validating."""
    if selected_live_package() != CURRENT_PACKAGE:
        raise LiveGooglePurchaseError("GOOGLE_LIVE_PACKAGE_INVALID")
    _digest(purchase_token)
    purchase = _fetch_google_purchase(purchase_token, credentials_config, session_factory)
    return validate_no_ads_purchase(purchase, player_id)


def no_ads_entitlement_key(player_id):
    return {"pk": "player#" + _player_id(player_id), "sk": "google-no-ads"}


def _entitlement(table, player_id):
    item = _read(table, no_ads_entitlement_key(player_id))
    if not item:
        return {"exists": False, "tokens": set(), "version": 0}
    tokens = item.get("tokenHashes", set())
    if not isinstance(tokens, (set, list, tuple)) or any(not isinstance(value, str) for value in tokens):
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    version = item.get("version", 0)
    # DynamoDB's resource API returns numbers as Decimal, including versions
    # that were originally written as integers. Do not accept fractional values.
    if isinstance(version, Decimal) and version.is_finite() and version == version.to_integral_value():
        version = int(version)
    if type(version) is not int or version < 0 or version >= 2_147_483_647:
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    return {"exists": True, "tokens": set(tokens), "version": version}


def _put_entitlement(table, player_id, previous, token_hashes, now):
    next_version = previous["version"] + 1
    item = {**no_ads_entitlement_key(player_id), "version": next_version, "updatedAt": now,
            "owned": bool(token_hashes)}
    if token_hashes:
        item["tokenHashes"] = set(token_hashes)
    if not previous["exists"]:
        condition = "attribute_not_exists(pk)"
        values = None
    else:
        condition = "#v = :v"
        values = {":v": previous["version"]}
    put = {"Put": {"TableName": table.name, "Item": _encoded(item), "ConditionExpression": condition}}
    if values is not None:
        put["Put"]["ExpressionAttributeNames"] = {"#v": "version"}
        put["Put"]["ExpressionAttributeValues"] = _encoded(values)
    return put


def live_no_ads_entitlement(table, dynamodb, *, player_id):
    """Return only the authenticated player's current server-owned entitlement."""
    player_id = _player_id(player_id)
    from project_s_google_live_iap import _encoded, _decoded
    rows = dynamodb.transact_get_items(TransactItems=[
        {"Get": {"TableName": table.name, "Key": _encoded(no_ads_entitlement_key(player_id))}},
        {"Get": {"TableName": table.name, "Key": _encoded({"pk": "player#" + player_id, "sk": "state"})}},
    ]).get("Responses") or []
    if len(rows) != 2 or not rows[1].get("Item"):
        raise LiveGooglePurchaseError("PLAYER_STATE_INCOMPLETE")
    item = _decoded(rows[0]["Item"]) if rows[0].get("Item") else None
    tokens = item.get("tokenHashes", set()) if item else set()
    if not isinstance(tokens, (set, list, tuple)) or any(
            not isinstance(value, str) or len(value) != 64 for value in tokens):
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    if item and item.get("owned") != bool(tokens):
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    owned = bool(item and item.get("owned") is True and tokens)
    return {"owned": owned, "productId": NO_ADS_PRODUCT_ID if owned else None}


def claim_live_no_ads_purchase(table, dynamodb, *, player_id, purchase_token, credentials_config, now,
                               session_factory=None, restore=False, checkout_enabled=True):
    """Verify, grant or explicitly transfer the permanent entitlement atomically."""
    if type(restore) is not bool:
        raise LiveGooglePurchaseError("RESTORE_REQUEST_INVALID")
    if type(checkout_enabled) is not bool:
        raise LiveGooglePurchaseError("CHECKOUT_CONFIGURATION_INVALID")
    if selected_live_package() != CURRENT_PACKAGE:
        raise LiveGooglePurchaseError("GOOGLE_LIVE_PACKAGE_INVALID")
    player_id = _player_id(player_id)
    digest = _digest(purchase_token)
    if type(now) is not int or now <= 0:
        raise LiveGooglePurchaseError("TIME_INVALID")
    purchase = _fetch_google_purchase(purchase_token, credentials_config, session_factory)
    receipt_key = _purchase_key(digest, "receipt")
    void_key = _purchase_key(digest, "void")
    if _read(table, void_key) or _read(table, _test_void_key(digest)):
        raise LiveGooglePurchaseError("PURCHASE_VOIDED")
    receipt = _read(table, receipt_key)
    if receipt is not None and (receipt.get("productType") != "NON_CONSUMABLE_NO_ADS"
                                or receipt.get("productId") != NO_ADS_PRODUCT_ID
                                or receipt.get("tokenHash") != digest):
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
    if receipt and receipt.get("status") == "REVOKED":
        raise LiveGooglePurchaseError("PURCHASE_VOIDED")
    if receipt and receipt.get("status") != "GRANTED":
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    restore_transfer = bool(restore and receipt and receipt.get("playerId") != player_id)
    expected_original_account_id = None
    if restore_transfer:
        original_player = receipt.get("originalPlayerId")
        expected_original_account_id = receipt.get("obfuscatedAccountId")
        if (not isinstance(original_player, str)
                or expected_original_account_id != account_id_for_live_player(original_player)):
            raise LiveGooglePurchaseError("ACCOUNT_MISMATCH")
    verified = validate_no_ads_purchase(
        purchase, player_id,
        allow_restore_transfer=restore_transfer,
        expected_original_account_id=expected_original_account_id,
    )
    # A disabled checkout still permits replay or transfer of a previously
    # recorded receipt. It cannot be used to create a new server entitlement.
    if receipt is None and not checkout_enabled:
        raise LiveGooglePurchaseError("PRODUCT_NOT_ENABLED")
    if receipt and receipt.get("playerId") != player_id and not restore:
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")

    old_player = receipt.get("playerId") if receipt else None
    old_ent = _entitlement(table, old_player) if old_player else None
    new_ent = _entitlement(table, player_id)
    if receipt and old_player == player_id and digest in new_ent["tokens"]:
        return {"granted": True, "replayed": True, "transferred": False,
                "productId": NO_ADS_PRODUCT_ID, "owned": True}
    if old_player and old_player != player_id:
        if digest not in old_ent["tokens"]:
            raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
        old_tokens = old_ent["tokens"] - {digest}
    else:
        old_tokens = None
    new_tokens = new_ent["tokens"] | {digest}
    actions = list(_lifecycle_guards(table.name, player_id))
    if receipt:
        actions.append({"Update": {"TableName": table.name, "Key": _encoded(receipt_key),
            "UpdateExpression": "SET playerId = :player, lastVerifiedAt = :now",
            "ConditionExpression": "#s = :granted AND productType = :type AND productId = :product AND tokenHash = :token AND playerId = :old",
            "ExpressionAttributeNames": {"#s": "status"}, "ExpressionAttributeValues": _encoded({
                ":player": player_id, ":now": now, ":granted": "GRANTED", ":type": "NON_CONSUMABLE_NO_ADS",
                ":product": NO_ADS_PRODUCT_ID, ":token": digest, ":old": old_player})}})
    else:
        actions.extend([
            {"ConditionCheck": {"TableName": table.name, "Key": _encoded(void_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": {"TableName": table.name, "Item": _encoded({**receipt_key, "tokenHash": digest,
                "packageName": CURRENT_PACKAGE, "productId": NO_ADS_PRODUCT_ID,
                "productType": "NON_CONSUMABLE_NO_ADS", "playerId": player_id,
                "originalPlayerId": player_id, "status": "GRANTED", "testPurchase": verified.test_purchase,
                "orderId": verified.order_id, "grantedAt": now, "lastVerifiedAt": now,
                "obfuscatedAccountId": purchase.get("obfuscatedExternalAccountId")}),
                "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
    if old_player and old_player != player_id:
        actions.append(_put_entitlement(table, old_player, old_ent, old_tokens, now))
        actions.extend(_lifecycle_guards(table.name, old_player))
    actions.append(_put_entitlement(table, player_id, new_ent, new_tokens, now))
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = _read(table, receipt_key)
        if latest and latest.get("status") == "GRANTED" and latest.get("playerId") == player_id:
            return {"granted": True, "replayed": True, "transferred": bool(old_player and old_player != player_id),
                    "productId": NO_ADS_PRODUCT_ID, "owned": True}
        if _read(table, void_key):
            raise LiveGooglePurchaseError("PURCHASE_VOIDED") from error
        raise LiveGooglePurchaseError("STATE_CONFLICT") from error
    return {"granted": True, "replayed": bool(receipt), "transferred": bool(old_player and old_player != player_id),
            "productId": NO_ADS_PRODUCT_ID, "owned": True}


def revoke_live_no_ads_purchase(table, dynamodb, *, voided_purchase, now, allowed_player_ids=None):
    """Revoke one verified receipt and update its player's entitlement atomically."""
    if type(now) is not int or now <= 0:
        raise LiveGooglePurchaseError("TIME_INVALID")
    if not isinstance(voided_purchase, dict):
        raise LiveGooglePurchaseError("VOID_INVALID")
    digest = _digest(voided_purchase.get("purchaseToken"))
    timestamp = voided_purchase.get("voidedTimeMillis")
    if (not isinstance(timestamp, str) or not timestamp.isascii() or not timestamp.isdigit()
            or len(timestamp) > 19 or not 0 < int(timestamp) < 2**63):
        raise LiveGooglePurchaseError("VOID_INVALID")
    key, void_key = _purchase_key(digest, "receipt"), _purchase_key(digest, "void")
    receipt = _read(table, key)
    if not receipt:
        tombstone = {**void_key, "tokenHash": digest, "voidedTimeMillis": timestamp, "observedAt": now}
        try:
            dynamodb.transact_write_items(TransactItems=[
                {"ConditionCheck": {"TableName": table.name, "Key": _encoded(key), "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": table.name, "Item": _encoded(tombstone), "ConditionExpression": "attribute_not_exists(pk)"}},
            ])
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException": raise
        return {"status": "pending_match"}
    if receipt.get("productType") != "NON_CONSUMABLE_NO_ADS":
        raise LiveGooglePurchaseError("PRODUCT_TYPE_MISMATCH")
    player = _player_id(receipt.get("playerId"))
    if allowed_player_ids is not None and player not in allowed_player_ids:
        return {"status": "out_of_scope"}
    if receipt.get("status") == "REVOKED":
        return {"status": "replayed", "revoked": True, "productId": NO_ADS_PRODUCT_ID}
    if receipt.get("status") != "GRANTED":
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    ent = _entitlement(table, player)
    if digest not in ent["tokens"]:
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    actions = [
        {"Update": {"TableName": table.name, "Key": _encoded(key),
            "UpdateExpression": "SET #s = :revoked, revokedAt = :now, voidedTimeMillis = :when",
            "ConditionExpression": "#s = :granted AND playerId = :player AND tokenHash = :token AND productType = :type",
            "ExpressionAttributeNames": {"#s": "status"}, "ExpressionAttributeValues": _encoded({
                ":revoked": "REVOKED", ":granted": "GRANTED", ":now": now,
                ":when": timestamp, ":player": player, ":token": digest, ":type": "NON_CONSUMABLE_NO_ADS"})}},
        _put_entitlement(table, player, ent, ent["tokens"] - {digest}, now),
        {"Put": {"TableName": table.name, "Item": _encoded({**void_key, "tokenHash": digest,
            "voidedTimeMillis": timestamp, "observedAt": now}), "ConditionExpression": "attribute_not_exists(pk)"}},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException": raise
        latest = _read(table, key)
        if latest and latest.get("status") == "REVOKED":
            return {"status": "replayed", "revoked": True, "productId": NO_ADS_PRODUCT_ID}
        raise LiveGooglePurchaseError("STATE_CONFLICT") from error
    return {"status": "revoked", "revoked": True, "productId": NO_ADS_PRODUCT_ID,
            "owned": bool(ent["tokens"] - {digest})}


def _dev_receipt_key(digest):
    return {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}


def _dev_validate_purchase(purchase, player_id, *, restore=False):
    if not isinstance(purchase, dict):
        raise GooglePurchaseRejected("PURCHASE_INVALID")
    test_context = purchase.get("testPurchaseContext")
    if not isinstance(test_context, dict) or test_context.get("fopType") != "TEST":
        raise GooglePurchaseRejected("TEST_CARD_REQUIRED")
    state = purchase.get("purchaseStateContext")
    purchase_state = state.get("purchaseState") if isinstance(state, dict) else None
    if purchase_state == "PENDING":
        raise GooglePurchaseRejected("PAYMENT_PENDING")
    if purchase_state != "PURCHASED":
        raise GooglePurchaseRejected("PURCHASE_NOT_COMPLETED")
    supplied_account = purchase.get("obfuscatedExternalAccountId")
    if restore:
        if (not isinstance(supplied_account, str) or len(supplied_account) != 64
                or any(character not in "0123456789abcdef" for character in supplied_account)):
            raise GooglePurchaseRejected("ACCOUNT_MISMATCH")
    elif supplied_account != account_id_for_dev_player(player_id):
        raise GooglePurchaseRejected("ACCOUNT_MISMATCH")
    items = purchase.get("productLineItem")
    if not isinstance(items, list) or len(items) != 1 or not isinstance(items[0], dict):
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    item = items[0]
    if item.get("productId") != NO_ADS_PRODUCT_ID:
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    details = item.get("productOfferDetails")
    if not isinstance(details, dict) or type(details.get("quantity")) is not int or details["quantity"] != 1:
        raise GooglePurchaseRejected("QUANTITY_NOT_SUPPORTED")
    if details.get("consumptionState") != "CONSUMPTION_STATE_YET_TO_BE_CONSUMED":
        raise GooglePurchaseRejected("NON_CONSUMABLE_STATE_INVALID")
    if "refundableQuantity" in details and details["refundableQuantity"] != 1:
        raise GooglePurchaseRejected("PURCHASE_REFUNDED")
    order_id = purchase.get("orderId")
    if order_id is not None and (not isinstance(order_id, str) or len(order_id) > 256):
        raise GooglePurchaseRejected("ORDER_ID_INVALID")
    return {"testPurchase": True, "orderId": order_id, "obfuscatedAccountId": supplied_account}


def dev_no_ads_entitlement(table, *, player_id):
    """Return the authenticated DEV player's ad-removal state."""
    try:
        player = _player_id(player_id)
    except LiveGooglePurchaseError as error:
        raise GooglePurchaseRejected(str(error)) from None
    item = _read(table, no_ads_entitlement_key(player))
    if not item:
        return {"owned": False, "productId": None}
    tokens = item.get("tokenHashes", set())
    if (not isinstance(tokens, (set, list, tuple))
            or any(not isinstance(value, str) or len(value) != 64 for value in tokens)
            or item.get("owned") != bool(tokens)):
        raise GooglePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    return {"owned": bool(tokens), "productId": NO_ADS_PRODUCT_ID if tokens else None}


def claim_dev_no_ads_purchase(table, dynamodb, *, player_id, purchase_token, credentials_config, now,
                              session_factory=None, restore=False, checkout_enabled=True):
    """Verify a DEV test-card purchase, then atomically grant or restore its entitlement."""
    if type(restore) is not bool or type(checkout_enabled) is not bool:
        raise GooglePurchaseRejected("REQUEST_INVALID")
    try:
        player = _player_id(player_id)
    except LiveGooglePurchaseError as error:
        raise GooglePurchaseRejected(str(error)) from None
    digest = _dev_digest(purchase_token)
    if type(now) is not int or now <= 0:
        raise GooglePurchaseRejected("TIME_INVALID")
    purchase = _fetch_dev_google_purchase(purchase_token, credentials_config, session_factory=session_factory)
    verified = _dev_validate_purchase(purchase, player, restore=restore)
    receipt_key = _dev_receipt_key(digest)
    void_key = _dev_void_before_grant_key(digest)
    if _read(table, void_key):
        raise GooglePurchaseRejected("PURCHASE_VOIDED")
    receipt = _read(table, receipt_key)
    if receipt is None and not checkout_enabled:
        raise GooglePurchaseRejected("PRODUCT_NOT_ENABLED")
    if receipt and (receipt.get("productType") != "NON_CONSUMABLE_NO_ADS"
                    or receipt.get("packageName") != DEV_PACKAGE
                    or receipt.get("productId") != NO_ADS_PRODUCT_ID
                    or receipt.get("tokenHash") != digest):
        raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
    if receipt and receipt.get("status") == "REVOKED":
        raise GooglePurchaseRejected("PURCHASE_VOIDED")
    if receipt and receipt.get("status") != "GRANTED":
        raise GooglePurchaseRejected("RECEIPT_INVALID")
    if receipt and receipt.get("playerId") != player and not restore:
        raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")

    old_player = receipt.get("playerId") if receipt else None
    old_ent = _entitlement(table, old_player) if old_player else None
    new_ent = _entitlement(table, player)
    if receipt and old_player == player and digest in new_ent["tokens"]:
        return {"granted": True, "replayed": True, "transferred": False,
                "productId": NO_ADS_PRODUCT_ID, "owned": True}
    if old_player and old_player != player:
        if digest not in old_ent["tokens"]:
            raise GooglePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
        old_tokens = old_ent["tokens"] - {digest}
    else:
        old_tokens = None
    new_tokens = new_ent["tokens"] | {digest}
    actions = []
    if receipt:
        actions.append({"Update": {"TableName": table.name, "Key": _encoded(receipt_key),
            "UpdateExpression": "SET playerId = :player, lastVerifiedAt = :now",
            "ConditionExpression": "#s = :granted AND productType = :type AND productId = :product AND tokenHash = :token AND playerId = :old",
            "ExpressionAttributeNames": {"#s": "status"}, "ExpressionAttributeValues": _encoded({
                ":player": player, ":now": now, ":granted": "GRANTED", ":type": "NON_CONSUMABLE_NO_ADS",
                ":product": NO_ADS_PRODUCT_ID, ":token": digest, ":old": old_player})}})
    else:
        actions.extend([
            {"ConditionCheck": {"TableName": table.name, "Key": _encoded(void_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": {"TableName": table.name, "Item": _encoded({**receipt_key, "tokenHash": digest,
                "packageName": DEV_PACKAGE, "productId": NO_ADS_PRODUCT_ID,
                "productType": "NON_CONSUMABLE_NO_ADS", "playerId": player,
                "originalPlayerId": player, "status": "GRANTED", "testPurchase": verified["testPurchase"],
                "orderId": verified["orderId"], "grantedAt": now, "lastVerifiedAt": now,
                "obfuscatedAccountId": verified["obfuscatedAccountId"]}),
                "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
    if old_player and old_player != player:
        actions.append(_put_entitlement(table, old_player, old_ent, old_tokens, now))
        actions.extend(_lifecycle_guards(table.name, old_player))
    actions.append(_put_entitlement(table, player, new_ent, new_tokens, now))
    actions.extend(_lifecycle_guards(table.name, player))
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = _read(table, receipt_key)
        if latest and latest.get("status") == "GRANTED" and latest.get("playerId") == player:
            return {"granted": True, "replayed": True, "transferred": bool(old_player and old_player != player),
                    "productId": NO_ADS_PRODUCT_ID, "owned": True}
        if _read(table, void_key):
            raise GooglePurchaseRejected("PURCHASE_VOIDED") from error
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"granted": True, "replayed": bool(receipt), "transferred": bool(old_player and old_player != player),
            "productId": NO_ADS_PRODUCT_ID, "owned": True}


def revoke_dev_no_ads_purchase(table, dynamodb, *, voided_purchase, now):
    """Revoke a DEV entitlement from a Google-authenticated void event."""
    if type(now) is not int or now <= 0 or not isinstance(voided_purchase, dict):
        raise GooglePurchaseRejected("VOID_INVALID")
    if "voidedQuantity" in voided_purchase:
        raise GooglePurchaseRejected("PARTIAL_VOID_UNSUPPORTED")
    timestamp = voided_purchase.get("voidedTimeMillis")
    if (not isinstance(timestamp, str) or not timestamp.isascii() or not timestamp.isdigit()
            or len(timestamp) > 19 or not 0 < int(timestamp) < 2**63):
        raise GooglePurchaseRejected("VOID_INVALID")
    digest = _dev_digest(voided_purchase.get("purchaseToken"))
    receipt_key, void_key = _dev_receipt_key(digest), _dev_void_before_grant_key(digest)
    receipt = _read(table, receipt_key)
    if not receipt:
        tombstone = {**void_key, "tokenHash": digest, "voidedTimeMillis": timestamp, "recordedAt": now}
        try:
            dynamodb.transact_write_items(TransactItems=[
                {"ConditionCheck": {"TableName": table.name, "Key": _encoded(receipt_key),
                                    "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": table.name, "Item": _encoded(tombstone),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
            ])
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException": raise
        return {"status": "unmatched"}
    if (receipt.get("productType") != "NON_CONSUMABLE_NO_ADS" or receipt.get("packageName") != DEV_PACKAGE
            or receipt.get("productId") != NO_ADS_PRODUCT_ID or receipt.get("tokenHash") != digest):
        raise GooglePurchaseRejected("PRODUCT_TYPE_MISMATCH")
    try:
        player = _player_id(receipt.get("playerId"))
    except LiveGooglePurchaseError as error:
        raise GooglePurchaseRejected(str(error)) from None
    if receipt.get("status") == "REVOKED":
        return {"status": "replayed", "revoked": True, "productId": NO_ADS_PRODUCT_ID}
    if receipt.get("status") != "GRANTED":
        raise GooglePurchaseRejected("RECEIPT_INVALID")
    ent = _entitlement(table, player)
    if digest not in ent["tokens"]:
        raise GooglePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    actions = [
        {"Update": {"TableName": table.name, "Key": _encoded(receipt_key),
            "UpdateExpression": "SET #s = :revoked, revokedAt = :now, voidedTimeMillis = :when",
            "ConditionExpression": "#s = :granted AND playerId = :player AND tokenHash = :token AND productType = :type",
            "ExpressionAttributeNames": {"#s": "status"}, "ExpressionAttributeValues": _encoded({
                ":revoked": "REVOKED", ":granted": "GRANTED", ":now": now,
                ":when": timestamp, ":player": player, ":token": digest,
                ":type": "NON_CONSUMABLE_NO_ADS"})}},
        _put_entitlement(table, player, ent, ent["tokens"] - {digest}, now),
        {"Put": {"TableName": table.name, "Item": _encoded({**void_key, "tokenHash": digest,
            "voidedTimeMillis": timestamp, "recordedAt": now}), "ConditionExpression": "attribute_not_exists(pk)"}},
        *_lifecycle_guards(table.name, player),
    ]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException": raise
        latest = _read(table, receipt_key)
        if latest and latest.get("status") == "REVOKED":
            return {"status": "replayed", "revoked": True, "productId": NO_ADS_PRODUCT_ID}
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"status": "revoked", "revoked": True, "productId": NO_ADS_PRODUCT_ID,
            "owned": bool(ent["tokens"] - {digest})}
