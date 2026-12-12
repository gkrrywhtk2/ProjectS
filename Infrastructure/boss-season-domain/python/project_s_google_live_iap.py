"""Live Google Play gem ledger on the separate live gem wallet.

The caller must
authenticate the player and use the configured Play credentials; the Google
response and void entries must never come from a client. Background consume,
authenticated session fencing and notification/
reconciliation wiring remain required before enabling live billing.
"""

from dataclasses import dataclass
from contextlib import contextmanager
from contextvars import ContextVar
from decimal import Decimal
from hashlib import sha256
import os
import re
from urllib.parse import quote
from uuid import UUID

from boto3.dynamodb.types import TypeDeserializer, TypeSerializer
from botocore.exceptions import ClientError

from project_s_google_iap import (_GoogleVoidPagePacer, _google_session, _token_hash,
                                 _void_before_grant_key)
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS


# The old default preserves previously deployed recovery and refund workers.
# A separate new-app deployment must explicitly select the current package;
# never change a running worker's package while it has outstanding purchases.
LEGACY_PACKAGE = "com.ninedragonsgames.shootshoothero"
CURRENT_PACKAGE = "com.komopirates.shootshoothero"
DEV_TEST_PACKAGE = "com.ninedragonsgames.shootshoothero.dev"
LIVE_PACKAGE = os.environ.get("PROJECT_S_GOOGLE_LIVE_PACKAGE", LEGACY_PACKAGE)
if LIVE_PACKAGE not in {LEGACY_PACKAGE, CURRENT_PACKAGE}:
    raise RuntimeError("GOOGLE_LIVE_PACKAGE_INVALID")
_active_package = ContextVar("google_live_package", default=LIVE_PACKAGE)


def selected_live_package():
    return _active_package.get()


@contextmanager
def live_package_scope(package):
    dev_test_scope = (package == DEV_TEST_PACKAGE
                      and os.environ.get("EXPECTED_CLIENT_ENVIRONMENT") == "dev"
                      and os.environ.get("GOOGLE_PLAY_DEV_LIVE_PARITY_ENABLED") == "true")
    if not isinstance(package, str) or (package not in {LEGACY_PACKAGE, CURRENT_PACKAGE} and not dev_test_scope):
        raise LiveGooglePurchaseError("GOOGLE_LIVE_PACKAGE_INVALID")
    token = _active_package.set(package)
    try:
        yield
    finally:
        _active_package.reset(token)
LIVE_PRODUCTS = {
    "projects.gems.handful": 120,
    "projects.gems.pouch": 330,
    "projects.gems.basket": 720,
    "projects.gems.chest": 1560,
    "projects.gems.vault": 4200,
}
# Never remove a previously sold SKU from this historical allowlist. Refunds
# and retries must still recognize receipts after a product is discontinued.
HISTORICAL_PRODUCT_IDS = frozenset({
    "projects.gems.handful", "projects.gems.pouch", "projects.gems.basket",
    "projects.gems.chest", "projects.gems.vault",
})
if not set(LIVE_PRODUCTS).issubset(HISTORICAL_PRODUCT_IDS):
    raise RuntimeError("LIVE_PRODUCT_HISTORY_INVALID")
MAX_GEM_BALANCE = 1_000_000_000
SERIALIZER = TypeSerializer()
DESERIALIZER = TypeDeserializer()


class LiveGooglePurchaseError(ValueError):
    pass


class LiveGoogleVerificationUnavailable(RuntimeError):
    pass


def _encoded(value):
    return {key: SERIALIZER.serialize(item) for key, item in value.items()}


def _decoded(value):
    return {key: DESERIALIZER.deserialize(item) for key, item in value.items()}


def _player_id(player_id):
    try:
        return str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise LiveGooglePurchaseError("INVALID_PLAYER") from None


def account_id_for_live_player(player_id):
    return sha256(("project-s-live-google-iap-v1:" + _player_id(player_id)).encode("utf-8")).hexdigest()


def _digest(purchase_token):
    try:
        return _token_hash(purchase_token)
    except ValueError:
        raise LiveGooglePurchaseError("PURCHASE_TOKEN_INVALID") from None


def _purchase_key(token_hash, kind):
    return {"pk": f"google-iap#live#{selected_live_package()}#{token_hash}", "sk": kind}


def _test_void_key(token_hash):
    # Isolated from the general live void fence; never blocks other live flows.
    prefix = "google-iap#live#test-void#"
    package = selected_live_package()
    if package != LEGACY_PACKAGE:
        prefix += package + "#"
    return {"pk": prefix + token_hash, "sk": "pending"}


def _wallet_key(player_id):
    return {"pk": "player#" + player_id, "sk": "gem-wallet"}


def _history_key(player_id, sort_key):
    return {"pk": "player#" + player_id, "sk": sort_key}


def _history_sort_key(timestamp, digest):
    package = selected_live_package()
    scope = "" if package == LEGACY_PACKAGE else package + "#"
    return f"google-purchase#{timestamp:020d}#{scope}{digest}"


def _consume_queue_partition(shard):
    prefix = "google-iap#live#consume-queue#"
    package = selected_live_package()
    return prefix + (package + "#" if package != LEGACY_PACKAGE else "") + shard


def _consume_queue_key(digest, timestamp):
    return {"pk": _consume_queue_partition(digest[0]), "sk": f"{timestamp:020d}#{digest}"}


def _token_encryption_context(digest):
    return {"ProjectS": "GooglePlayConsume", "Package": selected_live_package(), "TokenHash": digest}


def _encrypt_consume_token(kms, kms_key_id, purchase_token, digest):
    if not isinstance(kms_key_id, str) or not kms_key_id:
        raise LiveGoogleVerificationUnavailable("CONSUME_TOKEN_ENCRYPTION_UNAVAILABLE")
    try:
        ciphertext = kms.encrypt(KeyId=kms_key_id, Plaintext=purchase_token.encode("ascii"),
                                 EncryptionContext=_token_encryption_context(digest))["CiphertextBlob"]
        if not isinstance(ciphertext, bytes) or not ciphertext:
            raise ValueError("invalid ciphertext")
        return ciphertext
    except Exception:
        # KMS/SDK exceptions must not expose the token or the request body.
        raise LiveGoogleVerificationUnavailable("CONSUME_TOKEN_ENCRYPTION_UNAVAILABLE") from None


def _lifecycle_guards(table_name, player_id):
    """Prevent a purchase or refund from racing account reset/withdrawal.

    These checks do not replace the caller's authenticated session check.
    Future API wiring must add that check to the same transaction, without
    appending duplicate actions for these lifecycle keys.
    """
    return [
        {"ConditionCheck": {"TableName": table_name,
                            "Key": _encoded({"pk": "retired-player#" + player_id, "sk": "reset"}),
                            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"ConditionCheck": {"TableName": table_name,
                            "Key": _encoded({"pk": "account-withdrawal#" + player_id, "sk": "state"}),
                            "ConditionExpression": "attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active",
                            "ExpressionAttributeValues": _encoded({":active": "ACTIVE"})}},
    ]


def _account_inactive(table, player_id):
    return (_read(table, {"pk": "retired-player#" + player_id, "sk": "reset"}) is not None
            or (_read(table, {"pk": "account-withdrawal#" + player_id, "sk": "state"}) or {})
            .get("withdrawalStatus", "ACTIVE") != "ACTIVE")


def _integer(value, minimum, maximum, code):
    if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
            or (isinstance(value, Decimal) and not value.is_finite())
            or not minimum <= value <= maximum or value != int(value)):
        raise LiveGooglePurchaseError(code)
    return int(value)


def _wallet_values(wallet):
    if not isinstance(wallet, dict):
        raise LiveGooglePurchaseError("LIVE_GEM_WALLET_INVALID")
    return (_integer(wallet.get("gem"), -MAX_GEM_BALANCE, MAX_GEM_BALANCE, "LIVE_GEM_WALLET_INVALID"),
            _integer(wallet.get("version"), 1, 2_147_483_647, "LIVE_GEM_WALLET_INVALID"))


def _receipt_values(receipt, digest):
    if (not isinstance(receipt, dict) or receipt.get("tokenHash") != digest
            or receipt.get("packageName", LEGACY_PACKAGE) != selected_live_package()
            or not isinstance(receipt.get("productId"), str) or receipt.get("productId") not in HISTORICAL_PRODUCT_IDS
            or receipt.get("status") not in {"GRANTED", "REVOKED"}
            or type(receipt.get("testPurchase")) is not bool):
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    if selected_live_package() == DEV_TEST_PACKAGE and receipt["testPurchase"] is not True:
        raise LiveGooglePurchaseError("TEST_PURCHASE_REQUIRED")
    player = _player_id(receipt.get("playerId"))
    # A refund must reverse the originally recorded grant, not today's price
    # table. The catalog can change after a purchase was made.
    gems = _integer(receipt.get("gems"), 1, MAX_GEM_BALANCE, "RECEIPT_INVALID")
    granted_at = _integer(receipt.get("grantedAt"), 1, 2**63 - 1, "RECEIPT_INVALID")
    if receipt.get("historySk") != _history_sort_key(granted_at, digest):
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    if receipt.get("status") == "REVOKED" and receipt.get("revokedAt") is None:
        raise LiveGooglePurchaseError("RECEIPT_INVALID")
    return player, gems


def _read(table, key):
    return table.get_item(Key=key, ConsistentRead=True).get("Item")


def _receipt_and_wallet(table, dynamodb, player_id, digest, *, include_test_void=False):
    """Read a replay result atomically with the current wallet."""
    items = [
        {"Get": {"TableName": table.name, "Key": _encoded(_purchase_key(digest, "receipt"))}},
        {"Get": {"TableName": table.name, "Key": _encoded(_wallet_key(player_id))}},
    ]
    if include_test_void:
        items.append({"Get": {"TableName": table.name, "Key": _encoded(_test_void_key(digest))}})
    response = dynamodb.transact_get_items(TransactItems=items)
    records = response.get("Responses") or []
    if len(records) != len(items) or not all(isinstance(item.get("Item"), dict) for item in records[:2]):
        raise LiveGooglePurchaseError("PLAYER_STATE_INCOMPLETE")
    return (_decoded(records[0]["Item"]), _decoded(records[1]["Item"]),
            _decoded(records[2]["Item"]) if include_test_void and records[2].get("Item") else None)


def _replay(table, dynamodb, player_id, digest, *, guard_test_void=False):
    receipt, wallet, test_void = _receipt_and_wallet(table, dynamodb, player_id, digest, include_test_void=guard_test_void)
    owner, gems = _receipt_values(receipt, digest)
    if owner != player_id:
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
    if test_void and (test_void.get("tokenHash") != digest or test_void.get("status") != "RESOLVED"
                      or receipt.get("status") != "REVOKED"):
        raise LiveGooglePurchaseError("PURCHASE_VOIDED")
    balance, version = _wallet_values(wallet)
    return {"replayed": True, "productId": receipt["productId"], "gems": gems,
            "revoked": receipt["status"] == "REVOKED", "gem": balance, "gemVersion": version}


def _fetch_google_purchase(purchase_token, credentials_config, session_factory=None):
    # The package comes from trusted server code, never from the HTTP request.
    try:
        session = _google_session(credentials_config, session_factory)
        url = ("https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
               + quote(selected_live_package(), safe="") + "/purchases/productsv2/tokens/"
               + quote(purchase_token, safe=""))
        response = session.get(url, timeout=(3, 8))
    except Exception:
        # Network exceptions can contain the full URL and purchase token.
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    if response.status_code in (400, 404):
        raise LiveGooglePurchaseError("PURCHASE_NOT_FOUND")
    if response.status_code != 200:
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE")
    try:
        purchase = response.json()
    except (TypeError, ValueError):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID") from None
    if not isinstance(purchase, dict):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    return purchase


@dataclass(frozen=True)
class _VerifiedPurchase:
    product_id: str
    gems: int
    test_purchase: bool
    consumed: bool
    order_id: str


def _validate_google_purchase(purchase, player_id, *, catalog=None):
    # Only trusted server callers may provide an older receipt's catalog.
    catalog = LIVE_PRODUCTS if catalog is None else catalog
    state = purchase.get("purchaseStateContext")
    state = state.get("purchaseState") if isinstance(state, dict) else None
    if state == "PENDING":
        raise LiveGooglePurchaseError("PAYMENT_PENDING")
    if state != "PURCHASED":
        raise LiveGooglePurchaseError("PURCHASE_NOT_COMPLETED")
    if purchase.get("obfuscatedExternalAccountId") != account_id_for_live_player(player_id):
        raise LiveGooglePurchaseError("ACCOUNT_MISMATCH")
    test_context = purchase.get("testPurchaseContext")
    if test_context is not None and (not isinstance(test_context, dict) or test_context.get("fopType") != "TEST"):
        raise LiveGooglePurchaseError("TEST_PURCHASE_INVALID")
    if selected_live_package() == DEV_TEST_PACKAGE and test_context is None:
        raise LiveGooglePurchaseError("TEST_PURCHASE_REQUIRED")
    items = purchase.get("productLineItem")
    if not isinstance(items, list) or len(items) != 1 or not isinstance(items[0], dict):
        raise LiveGooglePurchaseError("PRODUCT_NOT_SUPPORTED")
    product_id = items[0].get("productId")
    if not isinstance(product_id, str) or product_id not in catalog:
        raise LiveGooglePurchaseError("PRODUCT_NOT_SUPPORTED")
    offer = items[0].get("productOfferDetails")
    if (not isinstance(offer, dict) or type(offer.get("quantity")) is not int or offer["quantity"] != 1
            or offer.get("rentOfferDetails") is not None or offer.get("preorderOfferDetails") is not None):
        raise LiveGooglePurchaseError("QUANTITY_NOT_SUPPORTED")
    if "refundableQuantity" in offer and (type(offer["refundableQuantity"]) is not int
                                           or offer["refundableQuantity"] != 1):
        raise LiveGooglePurchaseError("PURCHASE_REFUNDED")
    consumed = offer.get("consumptionState")
    if consumed not in {"CONSUMPTION_STATE_YET_TO_BE_CONSUMED", "CONSUMPTION_STATE_CONSUMED"}:
        raise LiveGooglePurchaseError("CONSUMPTION_STATE_INVALID")
    order_id = purchase.get("orderId")
    if order_id is not None and (not isinstance(order_id, str) or len(order_id) > 256
                                 or not re.fullmatch(r"[A-Za-z0-9._:-]+", order_id)):
        raise LiveGooglePurchaseError("ORDER_ID_INVALID")
    return _VerifiedPurchase(product_id, catalog[product_id], test_context is not None,
                             consumed == "CONSUMPTION_STATE_CONSUMED", order_id)


def claim_live_google_purchase(table, dynamodb, *, player_id, purchase_token, credentials_config, now, kms, kms_key_id,
                               session_factory=None, allowed_new_products=None, guard_test_void=False):
    """Fetch and verify with Google, then grant the purchased gems once.

    Do not expose until server-side consume/recovery and authenticated session fencing are
    wired. Only authenticated player_id and the token may originate in a
    request; credentials_config and session_factory are trusted server inputs.
    """
    player_id, digest = _player_id(player_id), _digest(purchase_token)
    if type(guard_test_void) is not bool:
        raise LiveGooglePurchaseError("TEST_VOID_SCOPE_INVALID")
    now = _integer(now, 1, 2**63 - 1, "TIME_INVALID")
    # The DEV package has existing receipts and void fences in its original
    # namespace. A historical void or receipt must never be re-granted through
    # the new settlement path; the transaction below also fences a race.
    dev_legacy_void = _void_before_grant_key(digest) if selected_live_package() == DEV_TEST_PACKAGE else None
    dev_legacy_receipt = ({"pk": f"google-iap#dev#{DEV_TEST_PACKAGE}#{digest}", "sk": "receipt"}
                          if dev_legacy_void else None)
    if dev_legacy_void and _read(table, dev_legacy_void):
        raise LiveGooglePurchaseError("PURCHASE_VOIDED")
    if dev_legacy_receipt and _read(table, dev_legacy_receipt):
        raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
    existing = _read(table, _purchase_key(digest, "receipt"))
    if existing:
        return _replay(table, dynamodb, player_id, digest, guard_test_void=guard_test_void)
    purchase = _fetch_google_purchase(purchase_token, credentials_config, session_factory)
    verified = _validate_google_purchase(purchase, player_id)
    # Existing receipts always remain recoverable even if new checkout is
    # later restricted. This allowlist is trusted server configuration only.
    if allowed_new_products is not None and verified.product_id not in allowed_new_products:
        raise LiveGooglePurchaseError("PRODUCT_NOT_ENABLED")
    if verified.consumed:
        raise LiveGooglePurchaseError("CONSUMED_WITHOUT_LEDGER")
    wallet = _read(table, _wallet_key(player_id))
    balance, version = _wallet_values(wallet)
    if balance > MAX_GEM_BALANCE - verified.gems or version == 2_147_483_647:
        raise LiveGooglePurchaseError("WALLET_LIMIT")
    history_sk = _history_sort_key(now, digest)
    queue_key = _consume_queue_key(digest, now)
    ciphertext = _encrypt_consume_token(kms, kms_key_id, purchase_token, digest)
    receipt = {**_purchase_key(digest, "receipt"), "playerId": player_id, "tokenHash": digest,
               "packageName": selected_live_package(),
               "productId": verified.product_id, "gems": verified.gems, "testPurchase": verified.test_purchase,
               "orderId": verified.order_id, "historySk": history_sk, "consumeQueueSk": queue_key["sk"],
               "status": "GRANTED", "consumeStatus": "PENDING", "grantedAt": now}
    # A small player-partition index supports paginated support lookup without
    # scanning the entire purchase table or storing the raw purchase token.
    history = {**_history_key(player_id, history_sk), "tokenHash": digest, "packageName": selected_live_package(), "productId": verified.product_id,
               "gems": verified.gems, "testPurchase": verified.test_purchase, "orderId": verified.order_id,
               "status": "GRANTED", "grantedAt": now}
    consume_queue = {**queue_key, "tokenHash": digest, "playerId": player_id,
                     "productId": verified.product_id, "createdAt": now, "encryptedToken": ciphertext}
    actions = [*_lifecycle_guards(table.name, player_id),
        {"ConditionCheck": {"TableName": table.name, "Key": _encoded(_purchase_key(digest, "void")),
                            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": _encoded(receipt),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": _encoded(history),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": _encoded(consume_queue),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Update": {"TableName": table.name, "Key": _encoded(_wallet_key(player_id)),
                    "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
                    "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
                    "ExpressionAttributeNames": {"#v": "version"},
                    "ExpressionAttributeValues": _encoded({":next": balance + verified.gems,
                        ":nextVersion": version + 1, ":now": now, ":version": version, ":balance": balance})}},
    ]
    if guard_test_void:
        actions.append({"ConditionCheck": {"TableName": table.name, "Key": _encoded(_test_void_key(digest)),
                                           "ConditionExpression": "attribute_not_exists(pk)"}})
    if dev_legacy_void:
        for key in (dev_legacy_void, dev_legacy_receipt):
            actions.append({"ConditionCheck": {"TableName": table.name, "Key": _encoded(key),
                                               "ConditionExpression": "attribute_not_exists(pk)"}})
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        if dev_legacy_void and _read(table, dev_legacy_void):
            raise LiveGooglePurchaseError("PURCHASE_VOIDED") from error
        if dev_legacy_receipt and _read(table, dev_legacy_receipt):
            raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND") from error
        if _read(table, _purchase_key(digest, "receipt")):
            return _replay(table, dynamodb, player_id, digest, guard_test_void=guard_test_void)
        if _read(table, _purchase_key(digest, "void")):
            raise LiveGooglePurchaseError("PURCHASE_VOIDED") from error
        if guard_test_void and _read(table, _test_void_key(digest)):
            raise LiveGooglePurchaseError("PURCHASE_VOIDED") from error
        if _account_inactive(table, player_id):
            raise LiveGooglePurchaseError("ACCOUNT_INACTIVE") from error
        raise LiveGooglePurchaseError("STATE_CONFLICT") from error
    return {"replayed": False, "productId": verified.product_id, "gems": verified.gems,
            "revoked": False, "gem": balance + verified.gems, "gemVersion": version + 1}


def revoke_live_google_purchase(table, dynamodb, *, voided_purchase, now, allowed_player_ids=None):
    """Apply a trusted Google void once; a void before grant fences the token.

    The caller must fetch/verify the void via Google's API. Quantity other than
    one and refund-only orders need separate handling and must not be guessed.
    """
    now = _integer(now, 1, 2**63 - 1, "TIME_INVALID")
    scope = None
    if allowed_player_ids is not None:
        if not isinstance(allowed_player_ids, (set, frozenset, list, tuple)) or not 1 <= len(allowed_player_ids) <= MAX_INTERNAL_TEST_PLAYERS:
            raise LiveGooglePurchaseError("VOID_TEST_SCOPE_INVALID")
        normalized = [_player_id(value) for value in allowed_player_ids]
        if len(set(normalized)) != len(normalized):
            raise LiveGooglePurchaseError("VOID_TEST_SCOPE_INVALID")
        scope = frozenset(normalized)
    if not isinstance(voided_purchase, dict):
        raise LiveGooglePurchaseError("VOID_INVALID")
    digest = _digest(voided_purchase.get("purchaseToken"))
    timestamp = voided_purchase.get("voidedTimeMillis")
    if (not isinstance(timestamp, str) or not timestamp.isascii() or not timestamp.isdigit()
            or len(timestamp) > 19 or not 0 < int(timestamp) < 2**63):
        raise LiveGooglePurchaseError("VOID_INVALID")
    if "voidedQuantity" in voided_purchase and (type(voided_purchase["voidedQuantity"]) is not int
                                                 or voided_purchase["voidedQuantity"] != 1):
        raise LiveGooglePurchaseError("VOID_QUANTITY_UNSUPPORTED")
    receipt_key = _purchase_key(digest, "receipt")
    void_key = _test_void_key(digest) if scope is not None else _purchase_key(digest, "void")
    receipt = _read(table, receipt_key)
    if receipt and receipt.get("productType") == "NON_CONSUMABLE_NO_ADS":
        from project_s_google_no_ads import revoke_live_no_ads_purchase
        return revoke_live_no_ads_purchase(table, dynamodb, voided_purchase=voided_purchase, now=now,
                                           allowed_player_ids=scope)
    if not receipt:
        tombstone = {**void_key, "tokenHash": digest, "voidedTimeMillis": timestamp, "observedAt": now}
        if scope is not None:
            tombstone["status"] = "PENDING_MATCH"
        try:
            dynamodb.transact_write_items(TransactItems=[
                {"ConditionCheck": {"TableName": table.name, "Key": _encoded(receipt_key),
                                    "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": table.name, "Item": _encoded(tombstone),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
            ])
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                raise
            if _read(table, receipt_key):
                return revoke_live_google_purchase(table, dynamodb, voided_purchase=voided_purchase, now=now,
                                                   allowed_player_ids=scope)
            previous_void = _read(table, void_key)
            if not previous_void:
                raise LiveGooglePurchaseError("STATE_CONFLICT") from error
            if previous_void.get("tokenHash") != digest:
                raise LiveGooglePurchaseError("VOID_RECORD_INVALID") from error
            if scope is not None and previous_void.get("status") != "PENDING_MATCH":
                raise LiveGooglePurchaseError("VOID_RECORD_INVALID") from error
        return {"status": "pending_match"}
    player_id, gems = _receipt_values(receipt, digest)
    if scope is not None and player_id not in scope:
        return {"status": "out_of_scope"}
    pending = _read(table, void_key) if scope is not None else None
    if pending and (pending.get("tokenHash") != digest or pending.get("status") not in {"PENDING_MATCH", "RESOLVED"}):
        raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
    if pending and pending.get("status") == "RESOLVED" and receipt.get("status") != "REVOKED":
        raise LiveGooglePurchaseError("VOID_RECORD_INVALID")
    if receipt["status"] == "REVOKED":
        if pending and pending["status"] == "PENDING_MATCH":
            try:
                dynamodb.transact_write_items(TransactItems=[
                    {"ConditionCheck": {"TableName": table.name, "Key": _encoded(receipt_key),
                        "ConditionExpression": "#s = :revoked AND playerId = :player AND tokenHash = :token",
                        "ExpressionAttributeNames": {"#s": "status"},
                        "ExpressionAttributeValues": _encoded({":revoked": "REVOKED", ":player": player_id, ":token": digest})}},
                    {"Update": {"TableName": table.name, "Key": _encoded(void_key),
                        "UpdateExpression": "SET #s = :resolved, resolvedAt = :now",
                        "ConditionExpression": "#s = :pending AND tokenHash = :token",
                        "ExpressionAttributeNames": {"#s": "status"},
                        "ExpressionAttributeValues": _encoded({":resolved": "RESOLVED", ":pending": "PENDING_MATCH", ":now": now, ":token": digest})}},
                ])
            except ClientError as error:
                if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                    raise
                latest = _read(table, void_key)
                if not latest or latest.get("tokenHash") != digest or latest.get("status") != "RESOLVED":
                    raise LiveGooglePurchaseError("STATE_CONFLICT") from None
        replay = _replay(table, dynamodb, player_id, digest)
        return {**replay, "status": "replayed"}
    wallet = _read(table, _wallet_key(player_id))
    balance, version = _wallet_values(wallet)
    if balance < -MAX_GEM_BALANCE + gems or version == 2_147_483_647:
        raise LiveGooglePurchaseError("WALLET_LIMIT")
    actions = [*_lifecycle_guards(table.name, player_id),
        {"Update": {"TableName": table.name, "Key": _encoded(receipt_key),
                    "UpdateExpression": "SET #s = :revoked, revokedAt = :now, voidedTimeMillis = :when",
                    "ConditionExpression": "#s = :granted AND playerId = :player AND tokenHash = :token "
                                           "AND productId = :product AND gems = :gems AND historySk = :history "
                                           "AND attribute_not_exists(revokedAt)",
                    "ExpressionAttributeNames": {"#s": "status"},
                    "ExpressionAttributeValues": _encoded({":revoked": "REVOKED", ":granted": "GRANTED",
                        ":player": player_id, ":token": digest, ":product": receipt["productId"],
                        ":gems": gems, ":history": receipt["historySk"], ":now": now, ":when": timestamp})}},
        {"Update": {"TableName": table.name, "Key": _encoded(_history_key(player_id, receipt["historySk"])),
                    "UpdateExpression": "SET #s = :revoked, revokedAt = :now",
                    "ConditionExpression": "#s = :granted AND tokenHash = :token AND productId = :product AND gems = :gems",
                    "ExpressionAttributeNames": {"#s": "status"},
                    "ExpressionAttributeValues": _encoded({":revoked": "REVOKED", ":granted": "GRANTED",
                        ":token": digest, ":product": receipt["productId"], ":gems": gems, ":now": now})}},
        {"Update": {"TableName": table.name, "Key": _encoded(_wallet_key(player_id)),
                    "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
                    "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
                    "ExpressionAttributeNames": {"#v": "version"},
                    "ExpressionAttributeValues": _encoded({":next": balance - gems, ":nextVersion": version + 1,
                        ":now": now, ":version": version, ":balance": balance})}},
    ]
    if pending and pending["status"] == "PENDING_MATCH":
        actions.append({"Update": {"TableName": table.name, "Key": _encoded(void_key),
            "UpdateExpression": "SET #s = :resolved, resolvedAt = :now",
            "ConditionExpression": "#s = :pending AND tokenHash = :token",
            "ExpressionAttributeNames": {"#s": "status"},
            "ExpressionAttributeValues": _encoded({":resolved": "RESOLVED", ":pending": "PENDING_MATCH", ":now": now, ":token": digest})}})
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = _read(table, receipt_key)
        if latest and latest.get("status") == "REVOKED":
            return revoke_live_google_purchase(table, dynamodb, voided_purchase=voided_purchase, now=now,
                                               allowed_player_ids=scope)
        if _account_inactive(table, player_id):
            raise LiveGooglePurchaseError("ACCOUNT_INACTIVE") from error
        raise LiveGooglePurchaseError("STATE_CONFLICT") from error
    return {"status": "revoked", "replayed": False, "productId": receipt["productId"],
            "gems": gems, "revoked": True, "gem": balance - gems, "gemVersion": version + 1}


def _fetch_voided_page(session, page_token=None):
    if page_token is not None and (not isinstance(page_token, str) or not 1 <= len(page_token) <= 4096):
        raise LiveGoogleVerificationUnavailable("GOOGLE_PAGE_TOKEN_INVALID")
    url = ("https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
           + quote(selected_live_package(), safe="") + "/purchases/voidedpurchases")
    # Match Google's generated v3 client and the official sample. Some REST
    # reference headings use pageSelection.*, but the wire client uses flat
    # maxResults/token; real Play pagination must still be verified before use.
    params = {"maxResults": 1000, "type": 0, "includeQuantityBasedPartialRefund": "true"}
    if page_token:
        params["token"] = page_token
    try:
        response = session.get(url, params=params, timeout=(3, 8))
    except Exception:
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    if response.status_code != 200:
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE")
    try:
        data = response.json()
    except (TypeError, ValueError):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID") from None
    if not isinstance(data, dict) or not isinstance(data.get("voidedPurchases", []), list):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    pagination = data.get("tokenPagination", {})
    if not isinstance(pagination, dict):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    next_token = pagination.get("nextPageToken")
    if next_token is not None and (not isinstance(next_token, str) or not 1 <= len(next_token) <= 4096):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    page_info = data.get("pageInfo")
    if page_info is not None and not isinstance(page_info, dict):
        raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    if next_token is None and isinstance(page_info, dict) and {"startIndex", "totalResults"} <= set(page_info):
        start, total = page_info["startIndex"], page_info["totalResults"]
        if type(start) is not int or type(total) is not int or start < 0 or total < 0:
            raise LiveGoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
        if start + len(data.get("voidedPurchases", [])) < total:
            raise LiveGoogleVerificationUnavailable("GOOGLE_PAGINATION_INCOMPLETE")
    return data.get("voidedPurchases", []), next_token


def reconcile_live_google_voids(table, dynamodb, credentials_config, *, now, enabled=False,
                                session_factory=None, max_pages=100, page_pacer=None, allowed_player_ids=None):
    """Process Google-approved voids; never initiate a monetary refund.

    The worker must not mark an incomplete scan as successful. Unmatched voids
    are fenced against future grant and reported for support investigation.
    """
    if enabled is not True:
        return {"status": "disabled"}
    if type(now) is not int or now <= 0 or type(max_pages) is not int or not 1 <= max_pages <= 100:
        raise LiveGooglePurchaseError("RECONCILIATION_INVALID")
    if allowed_player_ids is not None:
        if not isinstance(allowed_player_ids, (set, frozenset, list, tuple)) or not 1 <= len(allowed_player_ids) <= MAX_INTERNAL_TEST_PLAYERS:
            raise LiveGooglePurchaseError("VOID_TEST_SCOPE_INVALID")
        normalized = [_player_id(value) for value in allowed_player_ids]
        if len(set(normalized)) != len(normalized):
            raise LiveGooglePurchaseError("VOID_TEST_SCOPE_INVALID")
        allowed_player_ids = frozenset(normalized)
    try:
        session = _google_session(credentials_config, session_factory)
    except Exception:
        raise LiveGoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    totals = {"revoked": 0, "replayed": 0, "unmatched": 0, "pages": 0}
    if allowed_player_ids is not None:
        totals["out_of_scope"] = 0
    token, seen = None, set()
    pacer = page_pacer or _GoogleVoidPagePacer()
    for _ in range(max_pages):
        pacer.wait()
        entries, next_token = _fetch_voided_page(session, token)
        totals["pages"] += 1
        for entry in entries:
            outcome = revoke_live_google_purchase(table, dynamodb, voided_purchase=entry, now=now,
                                                   allowed_player_ids=allowed_player_ids)
            kind = "unmatched" if outcome["status"] == "pending_match" else outcome["status"]
            if kind not in totals:
                raise LiveGooglePurchaseError("RECONCILIATION_INVALID")
            totals[kind] += 1
        if next_token is None:
            return {"status": "incomplete" if totals["unmatched"] or totals.get("out_of_scope", 0) else "complete", **totals}
        if next_token in seen:
            raise LiveGoogleVerificationUnavailable("GOOGLE_PAGINATION_LOOP")
        seen.add(next_token)
        token = next_token
    raise LiveGoogleVerificationUnavailable("GOOGLE_PAGINATION_LIMIT")
