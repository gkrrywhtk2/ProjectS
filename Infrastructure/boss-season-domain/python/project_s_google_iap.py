"""Google Play test-card verification and an idempotent development gem grant.

Only the dedicated dev package and explicitly reviewed test products are
accepted. The caller authenticates the player and supplies a guarded DynamoDB
client. Production deliberately does not use this development service.
"""

from copy import deepcopy
from dataclasses import dataclass
from decimal import Decimal
from hashlib import sha256
import time
from uuid import UUID
from urllib.parse import quote


DEV_PACKAGE = "com.ninedragonsgames.shootshoothero.dev"
DEV_PRODUCTS = {"projects.gems.handful": 120}
# Server-owned quantities, including the permanently advertised bonus. This is
# not a storefront activation switch. Committed and pending test purchases
# remain recoverable even after a product is no longer offered for new checkout.
PREPARED_DEV_PRODUCTS = {
    "projects.gems.handful": 120,
    "projects.gems.pouch": 330,
    "projects.gems.basket": 720,
    "projects.gems.chest": 1560,
    "projects.gems.vault": 4200,
}
ANDROID_PUBLISHER_SCOPE = "https://www.googleapis.com/auth/androidpublisher"
MAX_PURCHASE_TOKEN_LENGTH = 4096


class _GoogleVoidPagePacer:
    """Keep this worker's page requests below Google's 30-per-30-second limit."""
    def __init__(self, clock=None, sleeper=None):
        self.clock, self.sleeper, self.last = clock or time.monotonic, sleeper or time.sleep, None

    def wait(self):
        current = self.clock()
        if self.last is not None:
            remaining = 1.1 - (current - self.last)
            if remaining > 0:
                self.sleeper(remaining)
        self.last = self.clock()


class GooglePurchaseRejected(ValueError):
    """The purchase is not an eligible, verified development test purchase."""


class GoogleVerificationUnavailable(RuntimeError):
    """A temporary Google or credential failure; the purchase may be retried."""


def account_id_for_player(player_id):
    """Stable non-PII Play account identifier, scoped to this dev integration."""
    try:
        player = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    return sha256(("project-s-dev-google-iap-v1:" + player).encode("utf-8")).hexdigest()


def _token_hash(purchase_token):
    if (not isinstance(purchase_token, str) or not 1 <= len(purchase_token) <= MAX_PURCHASE_TOKEN_LENGTH
            or any(ord(character) < 33 or ord(character) > 126 for character in purchase_token)):
        raise GooglePurchaseRejected("PURCHASE_TOKEN_INVALID")
    return sha256(purchase_token.encode("ascii")).hexdigest()


def _void_before_grant_key(digest):
    return {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "void-before-grant"}


def _recorded_receipt_gems(receipt, digest):
    """Use the original durable amount, not today's product catalog, on refund."""
    if not isinstance(receipt, dict):
        raise GooglePurchaseRejected("RECEIPT_INVALID")
    amount = receipt.get("gems")
    product_id = receipt.get("productId")
    if (receipt.get("tokenHash") != digest or not isinstance(product_id, str)
            or product_id not in PREPARED_DEV_PRODUCTS
            or isinstance(amount, bool) or not isinstance(amount, (int, Decimal))
            or (isinstance(amount, Decimal) and not amount.is_finite())
            or not 1 <= amount <= 1_000_000 or amount != int(amount)):
        raise GooglePurchaseRejected("RECEIPT_INVALID")
    return int(amount)


def _validate_grant_for_player(grant, player_id):
    if (not isinstance(grant, GoogleTestConsumableGrant) or grant.package_name != DEV_PACKAGE
            or grant.account_id != account_id_for_player(player_id)):
        raise GooglePurchaseRejected("ACCOUNT_MISMATCH")
    if (not isinstance(grant.token_hash, str) or len(grant.token_hash) != 64
            or any(character not in "0123456789abcdef" for character in grant.token_hash)
            or not isinstance(grant.product_id, str) or grant.product_id not in PREPARED_DEV_PRODUCTS
            or type(grant.gems) is not int or grant.gems != PREPARED_DEV_PRODUCTS[grant.product_id]
            or type(grant.already_consumed) is not bool):
        raise GooglePurchaseRejected("GRANT_INVALID")


def _gem_authority_guard(table, player_id):
    """Allow test settlement only where snapshot uploads cannot own gems."""
    from boto3.dynamodb.types import TypeSerializer
    key = {"pk": "player#" + player_id, "sk": "gem-authority"}
    marker = table.get_item(Key=key, ConsistentRead=True).get("Item")
    if not marker or marker.get("mode") != "SERVER_OWNED_GEM_TEST_V1":
        raise GooglePurchaseRejected("GEM_AUTHORITY_REQUIRED")
    serializer = TypeSerializer()
    def encoded(value):
        return {name: serializer.serialize(item) for name, item in value.items()}
    return {"ConditionCheck": {"TableName": table.name, "Key": encoded(key),
        "ConditionExpression": "#mode = :mode", "ExpressionAttributeNames": {"#mode": "mode"},
        "ExpressionAttributeValues": encoded({":mode": "SERVER_OWNED_GEM_TEST_V1"})}}


def _snapshot_aggregate_guards(table, player_id, snapshot):
    """Fail closed if the stored snapshot predates any separate aggregate.

    Checks are returned as transaction condition checks as well as being read
    beforehand, so a concurrent profile/aggregate change cannot race a grant
    or refund. A stale/missing baseline is never repaired by this operation.
    """
    from boto3.dynamodb.types import TypeSerializer
    serializer = TypeSerializer()
    def encoded(value):
        return {key: serializer.serialize(item) for key, item in value.items()}
    def revision(value):
        if isinstance(value, bool) or not isinstance(value, (int, Decimal)):
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        if isinstance(value, Decimal) and not value.is_finite():
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        if not 0 <= value <= 2_147_483_647 or value != int(value):
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        return int(value)
    if not isinstance(snapshot, dict):
        raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
    result = []
    sections = (("profileState", "state"), ("resources", "resource-state"),
                ("heroes", "hero-state"), ("skills", "skill-state"),
                ("stages", "stage-state"), ("box", "box-state"), ("runes", "rune-state"))
    for section, sk in sections:
        source = snapshot.get(section)
        if not isinstance(source, dict):
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        expected = revision(source.get("version"))
        key = {"pk": "player#" + player_id, "sk": sk}
        item = table.get_item(Key=key, ConsistentRead=True).get("Item")
        if not item or revision(item.get("version")) != expected:
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        result.append({"ConditionCheck": {"TableName": table.name, "Key": encoded(key),
            "ConditionExpression": "attribute_exists(pk) AND #v = :v",
            "ExpressionAttributeNames": {"#v": "version"},
            "ExpressionAttributeValues": encoded({":v": expected})}})
    profile = snapshot["profileState"].get("profile")
    if not isinstance(profile, dict):
        raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
    expected_progression = revision(profile.get("progressionVersion", 0))
    progression_key = {"pk": "player#" + player_id, "sk": "player-progression"}
    progression = table.get_item(Key=progression_key, ConsistentRead=True).get("Item")
    if progression:
        if revision(progression.get("version")) != expected_progression:
            raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
        result.append({"ConditionCheck": {"TableName": table.name, "Key": encoded(progression_key),
            "ConditionExpression": "attribute_exists(pk) AND #v = :v",
            "ExpressionAttributeNames": {"#v": "version"},
            "ExpressionAttributeValues": encoded({":v": expected_progression})}})
    elif expected_progression == 0:
        result.append({"ConditionCheck": {"TableName": table.name, "Key": encoded(progression_key),
            "ConditionExpression": "attribute_not_exists(pk)"}})
    else:
        raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
    # Existing deferred-snapshot sessions do not own a remote stage run. Never
    # hand back a snapshot that silently omits a concurrently active run.
    stage_key = {"pk": "player#" + player_id, "sk": "stage-run"}
    if table.get_item(Key=stage_key, ConsistentRead=True).get("Item"):
        raise GooglePurchaseRejected("SNAPSHOT_AGGREGATE_CONFLICT")
    result.append({"ConditionCheck": {"TableName": table.name, "Key": encoded(stage_key),
                                       "ConditionExpression": "attribute_not_exists(pk)"}})
    return result


def google_test_grant_exists(table, *, player_id, purchase_token):
    """Check the durable receipt before the client writes its runtime snapshot."""
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{_token_hash(purchase_token)}", "sk": "receipt"}
    receipt = table.get_item(Key=key, ConsistentRead=True).get("Item")
    if receipt and receipt.get("playerId") != player_id:
        raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
    return bool(receipt)


def google_test_grant_status(table, dynamodb, *, player_id, purchase_token):
    """Return a validated current snapshot for a previously granted token.

    An ungranted answer is a point-in-time observation. A caller may only
    change an older expected version after observing a strictly newer durable
    snapshot: that version fences any still-running request using the old one.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    digest = _token_hash(purchase_token)
    receipt_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
    receipt = table.get_item(Key=receipt_key, ConsistentRead=True).get("Item")
    if not receipt:
        return {"granted": False}
    if receipt.get("playerId") != player_id:
        raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
    recorded_gems = _recorded_receipt_gems(receipt, digest)
    wallet_key = {"pk": "player#" + player_id, "sk": "wallet"}
    snapshot_key = {"pk": "player#" + player_id, "sk": "player-snapshot"}
    saved = table.get_item(Key=snapshot_key, ConsistentRead=True).get("Item")
    wallet = table.get_item(Key=wallet_key, ConsistentRead=True).get("Item")
    if not saved or not isinstance(saved.get("snapshot"), dict) or not wallet:
        raise GooglePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    snapshot = saved["snapshot"]
    if (not isinstance(snapshot.get("wallet"), dict)
            or any(int(snapshot["wallet"].get(field, -1)) != int(wallet.get(field, -2))
                   for field in ("version", "gem", "gold"))
            or int(snapshot.get("snapshotVersion", -1)) != int(saved.get("snapshotVersion", -2))):
        raise GooglePurchaseRejected("WALLET_SNAPSHOT_MISMATCH")
    serializer = TypeSerializer()
    def encoded(value):
        return {field: serializer.serialize(item) for field, item in value.items()}
    receipt_check = {"TableName": table.name, "Key": encoded(receipt_key),
        "ConditionExpression": ("attribute_exists(pk) AND #player = :player AND #hash = :hash "
                                "AND #product = :product AND #gems = :gems"),
        "ExpressionAttributeNames": {"#player": "playerId", "#hash": "tokenHash", "#product": "productId",
                                     "#gems": "gems", "#revoked": "revokedAt"},
        "ExpressionAttributeValues": encoded({":player": player_id, ":hash": digest,
                                               ":product": receipt["productId"], ":gems": recorded_gems})}
    if receipt.get("revokedAt") is None:
        receipt_check["ConditionExpression"] += " AND attribute_not_exists(#revoked)"
    else:
        receipt_check["ConditionExpression"] += " AND #revoked = :revokedAt"
        receipt_check["ExpressionAttributeValues"].update(encoded({":revokedAt": receipt["revokedAt"]}))
    guards = [_gem_authority_guard(table, player_id), *_snapshot_aggregate_guards(table, player_id, snapshot),
        {"ConditionCheck": receipt_check},
        {"ConditionCheck": {"TableName": table.name, "Key": encoded(snapshot_key),
            "ConditionExpression": "attribute_exists(pk) AND #v = :v",
            "ExpressionAttributeNames": {"#v": "snapshotVersion"},
            "ExpressionAttributeValues": encoded({":v": int(saved["snapshotVersion"])})}},
        {"ConditionCheck": {"TableName": table.name, "Key": encoded(wallet_key),
            "ConditionExpression": "attribute_exists(pk) AND #v = :v",
            "ExpressionAttributeNames": {"#v": "version"},
            "ExpressionAttributeValues": encoded({":v": int(wallet["version"])})}},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=guards)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"granted": True, "snapshot": snapshot, "revoked": receipt.get("revokedAt") is not None,
            "productId": receipt["productId"], "gems": recorded_gems}


def _google_session(credentials_config, session_factory=None):
    if not isinstance(credentials_config, dict) or credentials_config.get("type") != "external_account":
        raise GoogleVerificationUnavailable("GOOGLE_CREDENTIALS_UNAVAILABLE")
    if session_factory is None:
        try:
            import google.auth
            from google.auth.transport.requests import AuthorizedSession
            credentials, _ = google.auth.load_credentials_from_dict(
                credentials_config, scopes=[ANDROID_PUBLISHER_SCOPE])
            return AuthorizedSession(credentials)
        except Exception:
            raise GoogleVerificationUnavailable("GOOGLE_CREDENTIALS_UNAVAILABLE") from None
    else:
        return session_factory(credentials_config)


def fetch_google_purchase(purchase_token, credentials_config, *, session_factory=None):
    """Fetch an authenticated Play response without logging credentials or tokens.

    credentials_config is trusted server configuration, never a client field.
    This development service accepts keyless workload identity federation only.
    """
    _token_hash(purchase_token)
    session = _google_session(credentials_config, session_factory)

    url = ("https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
           + quote(DEV_PACKAGE, safe="") + "/purchases/productsv2/tokens/"
           + quote(purchase_token, safe=""))
    try:
        response = session.get(url, timeout=(3, 8))
    except Exception:
        raise GoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    if response.status_code in (400, 404):
        raise GooglePurchaseRejected("PURCHASE_NOT_FOUND")
    if response.status_code != 200:
        raise GoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE")
    try:
        result = response.json()
    except (ValueError, TypeError):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID") from None
    if not isinstance(result, dict):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    return result


def fetch_google_test_voided_page(credentials_config, *, page_token=None, session_factory=None):
    """Read a page of developer-owned voids; do not log its body or tokens.

    Google retains at most 30 days of voids. The development worker must
    paginate, repeatedly reconcile unmatched grants, monitor missed windows and
    handle developer refund-only orders separately.
    """
    if page_token is not None and (not isinstance(page_token, str)
                                   or not 1 <= len(page_token) <= 4096):
        raise GoogleVerificationUnavailable("GOOGLE_PAGE_TOKEN_INVALID")
    session = _google_session(credentials_config, session_factory)
    url = ("https://androidpublisher.googleapis.com/androidpublisher/v3/applications/"
           + quote(DEV_PACKAGE, safe="") + "/purchases/voidedpurchases")
    # Google's generated Android Publisher v3 client sends these page
    # parameters as flat wire names, matching its documented sample.
    params = {"maxResults": 1000, "type": 0,
              "includeQuantityBasedPartialRefund": "true"}
    if page_token:
        params["token"] = page_token
    try:
        response = session.get(url, params=params, timeout=(3, 8))
    except Exception:
        raise GoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE") from None
    if response.status_code != 200:
        raise GoogleVerificationUnavailable("GOOGLE_VERIFICATION_UNAVAILABLE")
    try:
        result = response.json()
    except (ValueError, TypeError):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID") from None
    if not isinstance(result, dict) or not isinstance(result.get("voidedPurchases", []), list):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    pagination = result.get("tokenPagination", {})
    if not isinstance(pagination, dict):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    next_token = pagination.get("nextPageToken")
    if next_token is not None and (not isinstance(next_token, str) or not 1 <= len(next_token) <= 4096):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    page_info = result.get("pageInfo")
    if page_info is not None and not isinstance(page_info, dict):
        raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
    if next_token is None and isinstance(page_info, dict) and {"startIndex", "totalResults"} <= set(page_info):
        start, total = page_info["startIndex"], page_info["totalResults"]
        if type(start) is not int or type(total) is not int or start < 0 or total < 0:
            raise GoogleVerificationUnavailable("GOOGLE_RESPONSE_INVALID")
        if start + len(result.get("voidedPurchases", [])) < total:
            raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_INCOMPLETE")
    return result.get("voidedPurchases", []), next_token


@dataclass(frozen=True)
class GoogleTestConsumableGrant:
    package_name: str
    token_hash: str
    product_id: str
    account_id: str
    gems: int
    already_consumed: bool


def validate_google_test_consumable(purchase, purchase_token, *, player_id, catalog=DEV_PRODUCTS):
    """Derive the grant exclusively from Google's response and the server catalog."""
    digest = _token_hash(purchase_token)
    if not isinstance(purchase, dict):
        raise GooglePurchaseRejected("PURCHASE_INVALID")
    # A Play test track can still charge real money. Only Google's explicit test
    # card indication is eligible for this development-only grant path.
    test = purchase.get("testPurchaseContext")
    if not isinstance(test, dict) or test.get("fopType") != "TEST":
        raise GooglePurchaseRejected("TEST_CARD_REQUIRED")
    state = purchase.get("purchaseStateContext")
    state = state.get("purchaseState") if isinstance(state, dict) else None
    if state == "PENDING":
        raise GooglePurchaseRejected("PAYMENT_PENDING")
    if state != "PURCHASED":
        raise GooglePurchaseRejected("PURCHASE_NOT_COMPLETED")
    account_id = account_id_for_player(player_id)
    if purchase.get("obfuscatedExternalAccountId") != account_id:
        raise GooglePurchaseRejected("ACCOUNT_MISMATCH")
    lines = purchase.get("productLineItem")
    if not isinstance(lines, list) or len(lines) != 1 or not isinstance(lines[0], dict):
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    line = lines[0]
    product_id = line.get("productId")
    if not isinstance(product_id, str) or product_id not in catalog:
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    details = line.get("productOfferDetails")
    if not isinstance(details, dict) or type(details.get("quantity")) is not int or details["quantity"] != 1:
        raise GooglePurchaseRejected("QUANTITY_NOT_SUPPORTED")
    consumed = details.get("consumptionState")
    if consumed not in ("CONSUMPTION_STATE_YET_TO_BE_CONSUMED", "CONSUMPTION_STATE_CONSUMED"):
        raise GooglePurchaseRejected("CONSUMPTION_STATE_INVALID")
    gems = catalog[product_id]
    if (type(gems) is not int or product_id not in PREPARED_DEV_PRODUCTS
            or gems != PREPARED_DEV_PRODUCTS[product_id]):
        raise GooglePurchaseRejected("CATALOG_INVALID")
    return GoogleTestConsumableGrant(DEV_PACKAGE, digest, product_id, account_id, gems,
                                     consumed == "CONSUMPTION_STATE_CONSUMED")


def finalize_google_test_cancelled_purchase(table, dynamodb, *, player_id, purchase_token, purchase, now):
    """Fence an authenticated final cancellation against a simultaneous grant.

    Only a Google-verified CANCELLED test purchase for the bound player and
    supported single-quantity product is eligible. The hash-only tombstone and
    a condition that no grant receipt exists are committed atomically. If a
    grant won the race, return already_granted and never declare it cancelled.
    The caller must pass the authenticated request's guarded DynamoDB client.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError
    digest = _token_hash(purchase_token)
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    if type(now) is not int or now <= 0 or not isinstance(purchase, dict):
        raise GooglePurchaseRejected("PURCHASE_INVALID")
    test = purchase.get("testPurchaseContext")
    state = purchase.get("purchaseStateContext")
    lines = purchase.get("productLineItem")
    if not isinstance(test, dict) or test.get("fopType") != "TEST":
        raise GooglePurchaseRejected("TEST_CARD_REQUIRED")
    if not isinstance(state, dict) or state.get("purchaseState") != "CANCELLED":
        raise GooglePurchaseRejected("PURCHASE_NOT_CANCELLED")
    if purchase.get("obfuscatedExternalAccountId") != account_id_for_player(player_id):
        raise GooglePurchaseRejected("ACCOUNT_MISMATCH")
    if not isinstance(lines, list) or len(lines) != 1 or not isinstance(lines[0], dict):
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    line = lines[0]
    product_id = line.get("productId")
    if not isinstance(product_id, str) or product_id not in PREPARED_DEV_PRODUCTS:
        raise GooglePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    details = line.get("productOfferDetails")
    if not isinstance(details, dict) or type(details.get("quantity")) is not int or details["quantity"] != 1:
        raise GooglePurchaseRejected("QUANTITY_NOT_SUPPORTED")
    receipt_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
    marker_key = _void_before_grant_key(digest)
    def read(key):
        return table.get_item(Key=key, ConsistentRead=True).get("Item")
    def receipt_status(receipt):
        if receipt and (receipt.get("playerId") != player_id or receipt.get("tokenHash") != digest
                        or receipt.get("productId") != product_id):
            raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        if receipt:
            _recorded_receipt_gems(receipt, digest)
        return {"status": "already_granted"} if receipt else None
    existing_receipt = read(receipt_key)
    if existing_receipt:
        return receipt_status(existing_receipt)
    serializer = TypeSerializer()
    def encoded(value):
        return {field: serializer.serialize(item) for field, item in value.items()}
    for _ in range(2):
        marker = read(marker_key)
        if marker and marker.get("tokenHash") != digest:
            raise GooglePurchaseRejected("VOID_MARKER_INVALID")
        marker_operation = ({"ConditionCheck": {"TableName": table.name, "Key": encoded(marker_key),
            "ConditionExpression": "attribute_exists(pk) AND tokenHash = :hash",
            "ExpressionAttributeValues": encoded({":hash": digest})}} if marker else
            {"Put": {"TableName": table.name,
                "Item": encoded({**marker_key, "tokenHash": digest, "recordedAt": now,
                                 "source": "google-cancelled-purchase"}),
                "ConditionExpression": "attribute_not_exists(pk)"}})
        try:
            dynamodb.transact_write_items(TransactItems=[
                {"ConditionCheck": {"TableName": table.name, "Key": encoded(receipt_key),
                                    "ConditionExpression": "attribute_not_exists(pk)"}},
                marker_operation,
            ])
            return {"status": "cancelled"}
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                raise
            existing_receipt = read(receipt_key)
            if existing_receipt:
                return receipt_status(existing_receipt)
    raise GooglePurchaseRejected("STATE_CONFLICT")


def finalize_google_test_recorded_void(table, dynamodb, *, player_id, grant):
    """Prove a verified void marker fenced this validated purchase's grant."""
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    _validate_grant_for_player(grant, player_id)
    digest = grant.token_hash
    receipt_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
    marker_key = _void_before_grant_key(digest)
    def read(key):
        return table.get_item(Key=key, ConsistentRead=True).get("Item")
    def check_receipt(receipt):
        if receipt and (receipt.get("playerId") != player_id or receipt.get("tokenHash") != digest
                        or receipt.get("productId") != grant.product_id):
            raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        if receipt:
            _recorded_receipt_gems(receipt, digest)
        return {"status": "already_granted"} if receipt else None
    receipt = read(receipt_key)
    if receipt:
        return check_receipt(receipt)
    marker = read(marker_key)
    if not marker or marker.get("tokenHash") != digest:
        raise GooglePurchaseRejected("STATE_CONFLICT")
    serializer = TypeSerializer()
    def encoded(value):
        return {field: serializer.serialize(item) for field, item in value.items()}
    try:
        dynamodb.transact_write_items(TransactItems=[
            {"ConditionCheck": {"TableName": table.name, "Key": encoded(receipt_key),
                                "ConditionExpression": "attribute_not_exists(pk)"}},
            {"ConditionCheck": {"TableName": table.name, "Key": encoded(marker_key),
                "ConditionExpression": "attribute_exists(pk) AND tokenHash = :hash",
                "ExpressionAttributeValues": encoded({":hash": digest})}},
        ])
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        receipt = read(receipt_key)
        if receipt:
            return check_receipt(receipt)
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"status": "cancelled"}


def commit_google_test_grant(table, dynamodb, *, player_id, grant, expected_snapshot_version, now,
                             guard_snapshot_aggregates=False):
    """Atomically commit one validated purchase, wallet and readable snapshot."""
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError

    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise GooglePurchaseRejected("INVALID_PLAYER") from None
    _validate_grant_for_player(grant, player_id)
    if type(expected_snapshot_version) is not int or expected_snapshot_version < 0:
        raise GooglePurchaseRejected("SNAPSHOT_VERSION_INVALID")
    if type(now) is not int or now <= 0:
        raise GooglePurchaseRejected("TIME_INVALID")

    serializer = TypeSerializer()

    def encoded(value):
        return {key: serializer.serialize(item) for key, item in value.items()}

    key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{grant.token_hash}", "sk": "receipt"}
    wallet_key = {"pk": "player#" + player_id, "sk": "wallet"}
    snapshot_key = {"pk": "player#" + player_id, "sk": "player-snapshot"}

    def read(key_value):
        return table.get_item(Key=key_value, ConsistentRead=True).get("Item")

    def replay(receipt):
        if receipt.get("playerId") != player_id or receipt.get("productId") != grant.product_id:
            raise GooglePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        recorded_gems = _recorded_receipt_gems(receipt, grant.token_hash)
        current = read(snapshot_key)
        if not current or not isinstance(current.get("snapshot"), dict):
            raise GooglePurchaseRejected("PLAYER_STATE_INCOMPLETE")
        if guard_snapshot_aggregates:
            current_snapshot = current["snapshot"]
            current_wallet = read(wallet_key)
            if not current_wallet or not isinstance(current_snapshot.get("wallet"), dict) or any(
                    int(current_snapshot["wallet"].get(field, -1)) != int(current_wallet.get(field, -2))
                    for field in ("version", "gem", "gold")):
                raise GooglePurchaseRejected("WALLET_SNAPSHOT_MISMATCH")
            guards = [_gem_authority_guard(table, player_id),
                      *_snapshot_aggregate_guards(table, player_id, current_snapshot)]
            guards.extend([
                {"ConditionCheck": {"TableName": table.name, "Key": encoded(snapshot_key),
                    "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                    "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                    "ExpressionAttributeValues": encoded({":v": int(current["snapshotVersion"])})}},
                {"ConditionCheck": {"TableName": table.name, "Key": encoded(wallet_key),
                    "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                    "ExpressionAttributeNames": {"#v": "version"},
                    "ExpressionAttributeValues": encoded({":v": int(current_wallet["version"])})}},
            ])
            try:
                dynamodb.transact_write_items(TransactItems=guards)
            except ClientError as error:
                if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                    raise
                raise GooglePurchaseRejected("STATE_CONFLICT") from error
        return {"replayed": True, "snapshot": current["snapshot"],
                "productId": receipt["productId"], "gems": recorded_gems}

    previous = read(key)
    if previous:
        return replay(previous)
    if read(_void_before_grant_key(grant.token_hash)):
        raise GooglePurchaseRejected("PURCHASE_VOIDED")
    if grant.already_consumed:
        raise GooglePurchaseRejected("CONSUMED_WITHOUT_LEDGER")
    wallet, snapshot_item = read(wallet_key), read(snapshot_key)
    if not wallet or not snapshot_item or not isinstance(snapshot_item.get("snapshot"), dict):
        raise GooglePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    snapshot_version = int(snapshot_item.get("snapshotVersion", -1))
    if snapshot_version != expected_snapshot_version:
        raise GooglePurchaseRejected("SNAPSHOT_CONFLICT")
    snapshot = deepcopy(snapshot_item["snapshot"])
    snapshot_wallet = snapshot.get("wallet")
    if not isinstance(snapshot_wallet, dict) or any(
            int(snapshot_wallet.get(field, -1)) != int(wallet.get(field, -2))
            for field in ("version", "gem", "gold")):
        raise GooglePurchaseRejected("WALLET_SNAPSHOT_MISMATCH")
    aggregate_guards = ([_gem_authority_guard(table, player_id),
                         *_snapshot_aggregate_guards(table, player_id, snapshot)]
                        if guard_snapshot_aggregates else [])
    old_gems = int(wallet.get("gem", -1))
    if old_gems < -1_000_000_000 or old_gems > 1_000_000_000 - grant.gems:
        raise GooglePurchaseRejected("WALLET_LIMIT")
    updated_wallet = dict(wallet)
    updated_wallet.update(gem=old_gems + grant.gems, version=int(wallet["version"]) + 1, updatedAt=now)
    snapshot_wallet.update(gem=updated_wallet["gem"], version=updated_wallet["version"], updatedAt=now)
    snapshot["snapshotVersion"] = snapshot_version + 1
    updated_snapshot = dict(snapshot_item)
    updated_snapshot.update(snapshot=snapshot, snapshotVersion=snapshot_version + 1,
                            trigger="GoogleIapTest", updatedAt=now)
    receipt = {**key, "playerId": player_id, "productId": grant.product_id,
               "tokenHash": grant.token_hash, "gems": grant.gems, "grantedAt": now}
    operations = [
        {"ConditionCheck": {"TableName": table.name, "Key": encoded(_void_before_grant_key(grant.token_hash)),
                            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": encoded(receipt), "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_wallet),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "version"},
                 "ExpressionAttributeValues": encoded({":v": int(wallet["version"])})}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_snapshot),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                 "ExpressionAttributeValues": encoded({":v": snapshot_version})}},
    ] + aggregate_guards
    try:
        dynamodb.transact_write_items(TransactItems=operations)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        receipt = read(key)
        if receipt:
            return replay(receipt)
        if read(_void_before_grant_key(grant.token_hash)):
            raise GooglePurchaseRejected("PURCHASE_VOIDED") from error
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"replayed": False, "snapshot": snapshot, "productId": grant.product_id, "gems": grant.gems}


def commit_google_test_voided_purchase(table, dynamodb, *, voided_purchase, now,
                                       guard_snapshot_aggregates=False):
    """Apply a full Google Play void once to its previously granted test receipt.

    This is an internal primitive: ``voided_purchase`` must be an entry from an
    authenticated Google Play Voided Purchases API response, not an RTDN or a
    client request. Pass a raw DynamoDB client: this background operation adds
    its own retirement and withdrawal guards. The disabled-by-default worker
    reconciles this operation. Unknown receipts are retained as hash-only
    tombstones and reported for review; they cannot later receive a grant.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError

    if not isinstance(voided_purchase, dict) or type(now) is not int or now <= 0:
        raise GooglePurchaseRejected("VOID_INVALID")
    # This catalog supports quantity one only; never guess how to prorate a
    # multi-quantity/partial refund or trust a client-supplied amount.
    if "voidedQuantity" in voided_purchase:
        raise GooglePurchaseRejected("PARTIAL_VOID_UNSUPPORTED")
    try:
        voided_at = int(voided_purchase.get("voidedTimeMillis", ""))
    except (TypeError, ValueError):
        raise GooglePurchaseRejected("VOID_INVALID") from None
    if voided_at <= 0:
        raise GooglePurchaseRejected("VOID_INVALID")
    digest = _token_hash(voided_purchase.get("purchaseToken"))
    key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}

    def read(item_key):
        return table.get_item(Key=item_key, ConsistentRead=True).get("Item")

    receipt = read(key)
    if not receipt:
        # A trusted Google void can precede the game's grant.  Record a
        # token-hash-only tombstone atomically against receipt creation so a
        # later or concurrent grant cannot award already-voided goods.  Unknown
        # orders remain visible to reconciliation as unmatched for review.
        marker_key = _void_before_grant_key(digest)
        if read(marker_key):
            return {"status": "unmatched"}
        serializer = TypeSerializer()
        def encoded_marker(value):
            return {field: serializer.serialize(item) for field, item in value.items()}
        marker = {**marker_key, "tokenHash": digest, "voidedTimeMillis": voided_at, "recordedAt": now}
        try:
            dynamodb.transact_write_items(TransactItems=[
                {"ConditionCheck": {"TableName": table.name, "Key": encoded_marker(key),
                                    "ConditionExpression": "attribute_not_exists(pk)"}},
                {"Put": {"TableName": table.name, "Item": encoded_marker(marker),
                         "ConditionExpression": "attribute_not_exists(pk)"}},
            ])
            return {"status": "unmatched"}
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
                raise
            receipt = read(key)
            if not receipt:
                if read(marker_key):
                    return {"status": "unmatched"}
                raise GooglePurchaseRejected("STATE_CONFLICT") from error
    if receipt.get("productType") == "NON_CONSUMABLE_NO_ADS":
        from project_s_google_no_ads import revoke_dev_no_ads_purchase
        return revoke_dev_no_ads_purchase(table, dynamodb, voided_purchase=voided_purchase, now=now)
    gems = _recorded_receipt_gems(receipt, digest)
    try:
        player_id = str(UUID(str(receipt.get("playerId"))))
    except (TypeError, ValueError, AttributeError):
        raise GooglePurchaseRejected("RECEIPT_INVALID") from None
    if receipt.get("revokedAt") is not None:
        return {"status": "replayed", "playerId": player_id}
    wallet_key = {"pk": "player#" + player_id, "sk": "wallet"}
    snapshot_key = {"pk": "player#" + player_id, "sk": "player-snapshot"}
    wallet, snapshot_item = read(wallet_key), read(snapshot_key)
    if not wallet or not snapshot_item or not isinstance(snapshot_item.get("snapshot"), dict):
        raise GooglePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    snapshot = deepcopy(snapshot_item["snapshot"])
    snapshot_wallet = snapshot.get("wallet")
    if not isinstance(snapshot_wallet, dict) or any(
            int(snapshot_wallet.get(field, -1)) != int(wallet.get(field, -2))
            for field in ("version", "gem", "gold")):
        raise GooglePurchaseRejected("WALLET_SNAPSHOT_MISMATCH")
    aggregate_guards = ([_gem_authority_guard(table, player_id),
                         *_snapshot_aggregate_guards(table, player_id, snapshot)]
                        if guard_snapshot_aggregates else [])
    snapshot_version = int(snapshot_item.get("snapshotVersion", -1))
    if snapshot_version < 0 or int(snapshot.get("snapshotVersion", -1)) != snapshot_version:
        raise GooglePurchaseRejected("SNAPSHOT_CONFLICT")
    old_gems = int(wallet.get("gem", -1))
    if not -1_000_000_000 + gems <= old_gems <= 1_000_000_000:
        raise GooglePurchaseRejected("WALLET_LIMIT")
    updated_wallet = dict(wallet)
    updated_wallet.update(gem=old_gems - gems, version=int(wallet["version"]) + 1, updatedAt=now)
    snapshot_wallet.update(gem=updated_wallet["gem"], version=updated_wallet["version"], updatedAt=now)
    snapshot["snapshotVersion"] = snapshot_version + 1
    updated_snapshot = dict(snapshot_item)
    updated_snapshot.update(snapshot=snapshot, snapshotVersion=snapshot_version + 1,
                            trigger="GoogleIapTestVoid", updatedAt=now)
    updated_receipt = dict(receipt)
    updated_receipt.update(revokedAt=now, voidedTimeMillis=voided_at, revokedGems=gems)
    # Preserve an immutable version transition so a rejected, pre-refund
    # save can be rebased without guessing from the current balance.  The
    # record is written in the same transaction as the refund itself.
    refund_event = {
        "pk": "player#" + player_id,
        "sk": f"google-iap-refund#snapshot#{snapshot_version + 1:020d}",
        "fromSnapshotVersion": snapshot_version,
        "toSnapshotVersion": snapshot_version + 1,
        "fromWalletVersion": int(wallet["version"]),
        "toWalletVersion": int(wallet["version"]) + 1,
        "fromGem": old_gems,
        "toGem": updated_wallet["gem"],
        "gemAdjustment": -gems,
        "purchaseTokenHash": digest,
        "productId": receipt["productId"],
        "createdAt": now,
    }
    serializer = TypeSerializer()
    def encoded(value):
        return {field: serializer.serialize(item) for field, item in value.items()}
    operations = [
        {"ConditionCheck": {"TableName": table.name,
                            "Key": encoded({"pk": "retired-player#" + player_id, "sk": "reset"}),
                            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"ConditionCheck": {"TableName": table.name,
                            "Key": encoded({"pk": "account-withdrawal#" + player_id, "sk": "state"}),
                            "ConditionExpression": "attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active",
                            "ExpressionAttributeValues": encoded({":active": "ACTIVE"})}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_receipt),
                 "ConditionExpression": ("attribute_exists(pk) AND attribute_not_exists(#revoked) "
                                         "AND #player = :player AND #hash = :hash "
                                         "AND #product = :product AND #gems = :gems"),
                 "ExpressionAttributeNames": {"#revoked": "revokedAt", "#player": "playerId",
                                              "#hash": "tokenHash", "#product": "productId", "#gems": "gems"},
                 "ExpressionAttributeValues": encoded({":player": player_id, ":hash": digest,
                                                        ":product": receipt["productId"], ":gems": gems})}},
        {"Put": {"TableName": table.name, "Item": encoded(refund_event),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_wallet),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "version"},
                 "ExpressionAttributeValues": encoded({":v": int(wallet["version"])})}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_snapshot),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                 "ExpressionAttributeValues": encoded({":v": snapshot_version})}},
    ] + aggregate_guards
    try:
        dynamodb.transact_write_items(TransactItems=operations)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        latest = read(key)
        if latest and latest.get("revokedAt") is not None:
            if (latest.get("playerId") != player_id or latest.get("productId") != receipt["productId"]
                    or _recorded_receipt_gems(latest, digest) != gems
                    or latest.get("revokedGems") != gems):
                raise GooglePurchaseRejected("RECEIPT_INVALID") from error
            return {"status": "replayed", "playerId": player_id}
        raise GooglePurchaseRejected("STATE_CONFLICT") from error
    return {"status": "revoked", "playerId": player_id}


def reconcile_google_test_voids(table, dynamodb, credentials_config, *, now, enabled=False, session_factory=None,
                                max_pages=100, guard_snapshot_aggregates=False, page_pacer=None):
    """Reconcile Google's last 30 days; disabled unless explicitly enabled.

    Every page is fetched using server-held credentials. Unmatched voids return
    status=incomplete and prevent the worker from recording a completed scan;
    they may be an unknown product or a void before any eligible game grant.
    Conflicts and malformed pages raise, likewise preventing progress. Re-running
    the full window is safe. Developer refund-only operations do not appear in
    this API and require separate reconciliation.
    """
    if enabled is not True:
        return {"status": "disabled"}
    if type(now) is not int or now <= 0 or type(max_pages) is not int or not 1 <= max_pages <= 100:
        raise GooglePurchaseRejected("RECONCILIATION_INVALID")
    session = _google_session(credentials_config, session_factory)
    totals = {"revoked": 0, "replayed": 0, "unmatched": 0, "pages": 0}
    token = None
    seen = set()
    pacer = page_pacer or _GoogleVoidPagePacer()
    for _ in range(max_pages):
        pacer.wait()
        entries, next_token = fetch_google_test_voided_page(credentials_config, page_token=token,
                                                            session_factory=lambda _: session)
        totals["pages"] += 1
        for entry in entries:
            outcome = commit_google_test_voided_purchase(table, dynamodb, voided_purchase=entry, now=now,
                                                          guard_snapshot_aggregates=guard_snapshot_aggregates)
            totals[outcome["status"]] += 1
        if next_token is None:
            totals["status"] = "incomplete" if totals["unmatched"] else "complete"
            return totals
        if next_token in seen:
            raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LOOP")
        seen.add(next_token)
        token = next_token
    raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LIMIT")
