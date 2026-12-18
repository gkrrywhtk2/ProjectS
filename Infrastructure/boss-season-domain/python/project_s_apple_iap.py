"""Apple-signed consumable transaction validation for the purchase service.

The caller must provide Apple's configured SignedDataVerifier and a token
obtained from trusted server state, then commit the resulting grant and global
transaction ledger atomically.
"""

from dataclasses import dataclass
from copy import deepcopy
from uuid import UUID
import re
import hashlib
from pathlib import Path


_TRANSACTION_ID = re.compile(r"[0-9]{1,40}\Z")
_MAX_SIGNED_TRANSACTION_LENGTH = 32_768
DEV_NO_ADS_PRODUCT = "projects.noads.permanent"
DEV_UID_NO_ADS_PRODUCT = "projects.noads.uid"
LIVE_BUNDLE = "com.komopirates.shootshoothero"
LIVE_NO_ADS_PRODUCT = "projects.ios.noads.permanent"
LIVE_UID_NO_ADS_PRODUCT = "projects.ios.noads.uid"
LIVE_APPLE_IAP_PRODUCTS = {
    "projects.ios.gems.handful": 120,
    "projects.ios.gems.pouch": 330,
    "projects.ios.gems.basket": 720,
    "projects.ios.gems.chest": 1560,
    "projects.ios.gems.vault": 4200,
}


class ApplePurchaseRejected(ValueError):
    """A verified transaction is unsuitable for the requested grant."""


class AppleVerificationUnavailable(RuntimeError):
    """Apple's authoritative transaction endpoint could not be consulted."""


def _apple_root(certificate_path):
    root = Path(certificate_path).read_bytes()
    # Apple PKI Root CA - G3, SHA-256 published by Apple. Do not accept a root
    # supplied by the client or a silently substituted deployment artifact.
    if hashlib.sha256(root).hexdigest() != "63343abfb89a6a03ebb57e9b3f5fa7be7c4f5c756f3017b3a8c488c3653e9179":
        raise RuntimeError("APPLE_IAP_ROOT_CERTIFICATE_INVALID")
    return root


def make_dev_sandbox_verifier(certificate_path):
    """Configure Apple's verifier for the dedicated development app only."""
    from appstoreserverlibrary.models.Environment import Environment
    from appstoreserverlibrary.signed_data_verifier import SignedDataVerifier

    return SignedDataVerifier([_apple_root(certificate_path)], True, Environment.SANDBOX,
                              "com.ninedragonsgames.shootshoothero.dev")


def make_live_sandbox_verifier(certificate_path):
    """Accept Apple Sandbox proofs only for the official iOS app."""
    from appstoreserverlibrary.models.Environment import Environment
    from appstoreserverlibrary.signed_data_verifier import SignedDataVerifier

    return SignedDataVerifier([_apple_root(certificate_path)], True, Environment.SANDBOX, LIVE_BUNDLE)


def make_production_verifier(certificate_path):
    """Production proofs are limited to the real app and its App Store ID."""
    from appstoreserverlibrary.models.Environment import Environment
    from appstoreserverlibrary.signed_data_verifier import SignedDataVerifier

    return SignedDataVerifier([_apple_root(certificate_path)], True, Environment.PRODUCTION,
                              "com.komopirates.shootshoothero", 6842834484)


@dataclass(frozen=True)
class AppleConsumableGrant:
    environment: str
    bundle_id: str
    transaction_id: str
    product_id: str
    account_token: str
    gems: int


@dataclass(frozen=True)
class AppleNoAdsGrant:
    environment: str
    bundle_id: str
    transaction_id: str
    product_id: str
    account_token: str


def _validate_signed_transaction(signed_transaction, verifier, *, expected_bundle_id,
                                 expected_environment, expected_account_token, expected_type):
    """Validate common signed fields before looking at any server-owned product."""
    if not isinstance(signed_transaction, str) or not 1 <= len(signed_transaction) <= _MAX_SIGNED_TRANSACTION_LENGTH:
        raise ApplePurchaseRejected("INVALID_SIGNED_TRANSACTION")
    if expected_environment not in ("Sandbox", "Production"):
        raise ApplePurchaseRejected("INVALID_ENVIRONMENT")
    if not isinstance(expected_bundle_id, str) or not expected_bundle_id:
        raise ApplePurchaseRejected("INVALID_BUNDLE")
    try:
        account_token = str(UUID(str(expected_account_token)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_ACCOUNT_TOKEN") from None

    # Signature/chain/bundle/environment failures must propagate and never
    # fall back to parsing the unverified payload.
    transaction = verifier.verify_and_decode_signed_transaction(signed_transaction)
    environment = getattr(transaction, "environment", None)
    environment = getattr(environment, "value", environment)
    product_type = getattr(transaction, "type", None)
    product_type = getattr(product_type, "value", product_type)
    product_id = getattr(transaction, "productId", None)
    transaction_id = getattr(transaction, "transactionId", None)
    try:
        signed_token = str(UUID(str(getattr(transaction, "appAccountToken", None))))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("ACCOUNT_TOKEN_MISSING") from None
    if signed_token != account_token:
        raise ApplePurchaseRejected("ACCOUNT_MISMATCH")
    if getattr(transaction, "bundleId", None) != expected_bundle_id or environment != expected_environment:
        raise ApplePurchaseRejected("APP_OR_ENVIRONMENT_MISMATCH")
    if product_type != expected_type or not isinstance(product_id, str):
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    if not isinstance(transaction_id, str) or not _TRANSACTION_ID.fullmatch(transaction_id):
        raise ApplePurchaseRejected("TRANSACTION_ID_INVALID")
    if getattr(transaction, "revocationDate", None) is not None:
        raise ApplePurchaseRejected("TRANSACTION_REVOKED")
    quantity = getattr(transaction, "quantity", None)
    if type(quantity) is not int or quantity != 1:
        raise ApplePurchaseRejected("QUANTITY_NOT_SUPPORTED")
    return transaction_id, product_id, account_token


def validate_signed_consumable(signed_transaction, verifier, *, expected_bundle_id,
                               expected_environment, expected_account_token, catalog):
    """Verify Apple's signature and derive the grant from a server-owned catalog."""
    transaction_id, product_id, account_token = _validate_signed_transaction(
        signed_transaction, verifier, expected_bundle_id=expected_bundle_id,
        expected_environment=expected_environment, expected_account_token=expected_account_token,
        expected_type="Consumable")
    if product_id not in catalog:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    gems = catalog[product_id]
    if type(gems) is not int or not 1 <= gems <= 1_000_000:
        raise ApplePurchaseRejected("CATALOG_INVALID")
    return AppleConsumableGrant(expected_environment, expected_bundle_id, transaction_id,
                                product_id, account_token, gems)


def validate_signed_no_ads(signed_transaction, verifier, *, expected_bundle_id,
                           expected_environment, expected_account_token,
                           expected_product_id=DEV_NO_ADS_PRODUCT):
    """Verify the configured app's non-consumable, bound to the current game account."""
    transaction_id, product_id, account_token = _validate_signed_transaction(
        signed_transaction, verifier, expected_bundle_id=expected_bundle_id,
        expected_environment=expected_environment, expected_account_token=expected_account_token,
        expected_type="Non-Consumable")
    if product_id != expected_product_id:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    return AppleNoAdsGrant(expected_environment, expected_bundle_id, transaction_id,
                           product_id, account_token)


def validate_signed_uid_no_ads(signed_transaction, verifier, *, expected_bundle_id,
                               expected_environment, expected_account_token,
                               expected_product_id=DEV_UID_NO_ADS_PRODUCT):
    """Verify the separate repeatable purchase used for a UID-bound entitlement."""
    transaction_id, product_id, account_token = _validate_signed_transaction(
        signed_transaction, verifier, expected_bundle_id=expected_bundle_id,
        expected_environment=expected_environment, expected_account_token=expected_account_token,
        expected_type="Consumable")
    if product_id != expected_product_id:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    return AppleNoAdsGrant(expected_environment, expected_bundle_id, transaction_id,
                           product_id, account_token)


def verify_current_live_transaction(signed_transaction, verifier, api_client, *, player_id, catalog, no_ads=False):
    """Check both the client's proof and Apple's current server transaction.

    This primitive does not enable production billing: notification handling,
    refunds, recovery, production credentials, and session fencing must be
    wired and verified before the LIVE route is exposed.
    """
    if type(no_ads) is not bool:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    args = dict(expected_bundle_id="com.komopirates.shootshoothero",
                expected_environment="Production", expected_account_token=player_id)
    def verify(proof):
        if no_ads:
            try:
                return validate_signed_no_ads(proof, verifier, expected_product_id=LIVE_NO_ADS_PRODUCT, **args)
            except ApplePurchaseRejected as error:
                if str(error) != "PRODUCT_NOT_SUPPORTED":
                    raise
                return validate_signed_uid_no_ads(proof, verifier,
                    expected_product_id=LIVE_UID_NO_ADS_PRODUCT, **args)
        return validate_signed_consumable(proof, verifier, catalog=catalog, **args)
    presented = verify(signed_transaction)
    try:
        response = api_client.get_transaction_info(presented.transaction_id)
        authoritative = getattr(response, "signedTransactionInfo", None)
    except Exception as error:
        raise AppleVerificationUnavailable("APPLE_TRANSACTION_LOOKUP_UNAVAILABLE") from error
    if not isinstance(authoritative, str) or not authoritative:
        raise AppleVerificationUnavailable("APPLE_TRANSACTION_LOOKUP_UNAVAILABLE")
    current = verify(authoritative)
    if current != presented:
        raise ApplePurchaseRejected("TRANSACTION_CHANGED")
    return current


def commit_consumable_grant(table, dynamodb, *, player_id, grant, expected_snapshot_version, now):
    """Atomically record a verified purchase and update wallet and read snapshot.

    The caller must authenticate player_id, validate the signed transaction
    with validate_signed_consumable, and use the account-reset guarded DynamoDB
    client.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError

    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    if not isinstance(grant, AppleConsumableGrant) or grant.account_token != player_id:
        raise ApplePurchaseRejected("ACCOUNT_MISMATCH")
    if type(expected_snapshot_version) is not int or expected_snapshot_version < 0:
        raise ApplePurchaseRejected("SNAPSHOT_VERSION_INVALID")
    if type(now) is not int or now <= 0:
        raise ApplePurchaseRejected("TIME_INVALID")
    serializer = TypeSerializer()
    def encoded(value):
        return {key: serializer.serialize(item) for key, item in value.items()}

    key = {"pk": f"apple-iap#{grant.environment}#{grant.bundle_id}#{grant.transaction_id}", "sk": "receipt"}
    wallet_key = {"pk": "player#" + player_id, "sk": "wallet"}
    snapshot_key = {"pk": "player#" + player_id, "sk": "player-snapshot"}

    def read(key_value):
        return table.get_item(Key=key_value, ConsistentRead=True).get("Item")

    def replay(receipt):
        if receipt.get("playerId") != player_id or receipt.get("productId") != grant.product_id:
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        current = read(snapshot_key)
        if not current:
            raise ApplePurchaseRejected("PLAYER_STATE_INCOMPLETE")
        if receipt.get("gems") != grant.gems:
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        return {"replayed": True, "productId": grant.product_id, "gems": grant.gems,
                "snapshot": current["snapshot"]}

    previous = read(key)
    if previous:
        return replay(previous)
    wallet, snapshot_item = read(wallet_key), read(snapshot_key)
    if not wallet or not snapshot_item or not isinstance(snapshot_item.get("snapshot"), dict):
        raise ApplePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    snapshot_version = int(snapshot_item.get("snapshotVersion", -1))
    if snapshot_version != expected_snapshot_version:
        raise ApplePurchaseRejected("SNAPSHOT_CONFLICT")
    snapshot = deepcopy(snapshot_item["snapshot"])
    snapshot_wallet = snapshot.get("wallet")
    if not isinstance(snapshot_wallet, dict) or any(
        int(snapshot_wallet.get(field, -1)) != int(wallet.get(field, -2))
        for field in ("version", "gem", "gold")
    ):
        raise ApplePurchaseRejected("WALLET_SNAPSHOT_MISMATCH")
    old_gems = int(wallet.get("gem", -1))
    if old_gems < -1_000_000_000 or old_gems > 1_000_000_000 - grant.gems:
        raise ApplePurchaseRejected("WALLET_LIMIT")
    updated_wallet = dict(wallet)
    updated_wallet.update(gem=old_gems + grant.gems, version=int(wallet["version"]) + 1, updatedAt=now)
    snapshot_wallet.update(gem=updated_wallet["gem"], version=updated_wallet["version"], updatedAt=now)
    snapshot["snapshotVersion"] = snapshot_version + 1
    updated_snapshot = dict(snapshot_item)
    updated_snapshot.update(snapshot=snapshot, snapshotVersion=snapshot_version + 1,
                            trigger="AppleIap", updatedAt=now)
    receipt = {**key, "playerId": player_id, "productId": grant.product_id,
               "transactionId": grant.transaction_id, "gems": grant.gems, "grantedAt": now}
    operations = [
        {"Put": {"TableName": table.name, "Item": encoded(receipt), "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_wallet),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "version"},
                 "ExpressionAttributeValues": encoded({":v": int(wallet["version"])})}},
        {"Put": {"TableName": table.name, "Item": encoded(updated_snapshot),
                 "ConditionExpression": "attribute_exists(pk) AND #v = :v",
                 "ExpressionAttributeNames": {"#v": "snapshotVersion"},
                 "ExpressionAttributeValues": encoded({":v": snapshot_version})}},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=operations)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        receipt = read(key)
        if receipt:
            return replay(receipt)
        raise ApplePurchaseRejected("STATE_CONFLICT") from error
    return {"replayed": False, "productId": grant.product_id, "gems": grant.gems, "snapshot": snapshot}


def consumable_grant_status(table, *, player_id, grant):
    """Read the global receipt only after validating the signed transaction."""
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    if not isinstance(grant, AppleConsumableGrant) or grant.account_token != player_id:
        raise ApplePurchaseRejected("ACCOUNT_MISMATCH")
    key = {"pk": f"apple-iap#{grant.environment}#{grant.bundle_id}#{grant.transaction_id}", "sk": "receipt"}
    receipt = table.get_item(Key=key, ConsistentRead=True).get("Item")
    if receipt is None:
        return {"granted": False, "productId": grant.product_id, "gems": grant.gems}
    if (receipt.get("playerId") != player_id or receipt.get("productId") != grant.product_id
            or receipt.get("gems") != grant.gems):
        raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
    snapshot = table.get_item(Key={"pk": "player#" + player_id, "sk": "player-snapshot"},
                              ConsistentRead=True).get("Item")
    if not snapshot or not isinstance(snapshot.get("snapshot"), dict):
        raise ApplePurchaseRejected("PLAYER_STATE_INCOMPLETE")
    return {"granted": True, "productId": grant.product_id, "gems": grant.gems,
            "snapshot": snapshot["snapshot"]}


def commit_ledger_consumable_grant(table, dynamodb, *, player_id, grant, now, live_sandbox=False):
    """Add a verified purchase to the shared purchased-gem ledger exactly once.

    The caller must supply a verified grant and a DynamoDB wrapper which fences
    the authenticated session, account retirement, and withdrawal. This is
    separate from the older snapshot-based Sandbox contract. A receipt in the
    older contract is never credited a second time through this one.
    """
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError
    from project_s_google_live_iap import _wallet_values, MAX_GEM_BALANCE

    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    expected_bundle = LIVE_BUNDLE if live_sandbox is True else "com.ninedragonsgames.shootshoothero.dev"
    if type(live_sandbox) is not bool:
        raise ApplePurchaseRejected("CONFIGURATION_INVALID")
    if (not isinstance(grant, AppleConsumableGrant) or grant.account_token != player_id
            or grant.environment != "Sandbox" or grant.bundle_id != expected_bundle
            or not _TRANSACTION_ID.fullmatch(grant.transaction_id)
            or type(grant.gems) is not int or not 1 <= grant.gems <= 1_000_000):
        raise ApplePurchaseRejected("ACCOUNT_MISMATCH")
    if live_sandbox and LIVE_APPLE_IAP_PRODUCTS.get(grant.product_id) != grant.gems:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    logical_product_id = grant.product_id.replace("projects.ios.", "projects.", 1) if live_sandbox else grant.product_id
    if type(now) is not int or now <= 0:
        raise ApplePurchaseRejected("TIME_INVALID")
    encode = lambda value: {key: TypeSerializer().serialize(item) for key, item in value.items()}
    receipt_key = {"pk": f"apple-iap#{grant.environment}#{grant.bundle_id}#{grant.transaction_id}", "sk": "receipt"}
    revocation_key = {**receipt_key, "sk": "revocation"}
    wallet_key = {"pk": "player#" + player_id, "sk": "gem-wallet"}

    def read(key):
        return table.get_item(Key=key, ConsistentRead=True).get("Item")

    def result(receipt, replayed):
        if (receipt.get("mode") != "PURCHASE_LEDGER_V1" or receipt.get("playerId") != player_id
                or receipt.get("productId") != grant.product_id or receipt.get("gems") != grant.gems):
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        balance, version = _wallet_values(read(wallet_key))
        return {"replayed": replayed, "productId": logical_product_id, "gems": grant.gems,
                "gem": balance, "gemVersion": version}

    previous = read(receipt_key)
    if previous:
        return result(previous, True)
    if read(revocation_key):
        raise ApplePurchaseRejected("TRANSACTION_REVOKED")
    balance, version = _wallet_values(read(wallet_key))
    if balance > MAX_GEM_BALANCE - grant.gems or version >= 2_147_483_647:
        raise ApplePurchaseRejected("WALLET_LIMIT")
    receipt = {**receipt_key, "mode": "PURCHASE_LEDGER_V1", "playerId": player_id,
               "productId": grant.product_id, "transactionId": grant.transaction_id,
               "gems": grant.gems, "grantedAt": now}
    actions = [
        {"ConditionCheck": {"TableName": table.name, "Key": encode(revocation_key),
                            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Put": {"TableName": table.name, "Item": encode(receipt),
                 "ConditionExpression": "attribute_not_exists(pk)"}},
        {"Update": {"TableName": table.name, "Key": encode(wallet_key),
                    "UpdateExpression": "SET gem = :next, #v = :nextVersion, updatedAt = :now",
                    "ConditionExpression": "attribute_exists(pk) AND #v = :version AND gem = :balance",
                    "ExpressionAttributeNames": {"#v": "version"},
                    "ExpressionAttributeValues": encode({":next": balance + grant.gems, ":nextVersion": version + 1,
                                                         ":now": now, ":version": version, ":balance": balance})}},
    ]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        previous = read(receipt_key)
        if previous:
            return result(previous, True)
        if read(revocation_key):
            raise ApplePurchaseRejected("TRANSACTION_REVOKED") from error
        raise ApplePurchaseRejected("STATE_CONFLICT") from error
    return {"replayed": False, "productId": logical_product_id, "gems": grant.gems,
            "gem": balance + grant.gems, "gemVersion": version + 1}


def no_ads_status(table, *, player_id, live_sandbox=False):
    """Return the current DEV Apple entitlement for the authenticated player."""
    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    if type(live_sandbox) is not bool:
        raise ApplePurchaseRejected("CONFIGURATION_INVALID")
    products = ({LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} if live_sandbox
                else {DEV_NO_ADS_PRODUCT, DEV_UID_NO_ADS_PRODUCT})
    key_suffix = "apple-testflight-no-ads" if live_sandbox else "apple-no-ads"
    item = table.get_item(Key={"pk": "player#" + player_id, "sk": key_suffix},
                          ConsistentRead=True).get("Item")
    if item is None:
        return {"owned": False, "productId": None}
    if (item.get("owned") is not True or item.get("productId") not in products
            or not isinstance(item.get("transactionId"), str)):
        raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
    return {"owned": True, "productId": DEV_NO_ADS_PRODUCT}


def commit_no_ads_grant(table, dynamodb, *, player_id, grant, now, live_sandbox=False):
    """Atomically bind one verified DEV transaction and its player entitlement."""
    from boto3.dynamodb.types import TypeSerializer
    from botocore.exceptions import ClientError

    try:
        player_id = str(UUID(str(player_id)))
    except (ValueError, TypeError, AttributeError):
        raise ApplePurchaseRejected("INVALID_PLAYER") from None
    if type(live_sandbox) is not bool:
        raise ApplePurchaseRejected("CONFIGURATION_INVALID")
    products = ({LIVE_NO_ADS_PRODUCT, LIVE_UID_NO_ADS_PRODUCT} if live_sandbox
                else {DEV_NO_ADS_PRODUCT, DEV_UID_NO_ADS_PRODUCT})
    product = grant.product_id if isinstance(grant, AppleNoAdsGrant) else None
    key_suffix = "apple-testflight-no-ads" if live_sandbox else "apple-no-ads"
    if (not isinstance(grant, AppleNoAdsGrant) or grant.account_token != player_id
            or grant.environment != "Sandbox" or product not in products
            or (live_sandbox and grant.bundle_id != LIVE_BUNDLE)):
        raise ApplePurchaseRejected("ACCOUNT_MISMATCH")
    if type(now) is not int or now <= 0:
        raise ApplePurchaseRejected("TIME_INVALID")
    receipt_key = {"pk": f"apple-iap#{grant.environment}#{grant.bundle_id}#{grant.transaction_id}", "sk": "receipt"}
    entitlement_key = {"pk": "player#" + player_id, "sk": key_suffix}
    serializer = TypeSerializer()
    def encoded(value):
        return {key: serializer.serialize(item) for key, item in value.items()}
    def read(key):
        return table.get_item(Key=key, ConsistentRead=True).get("Item")
    def replay(receipt):
        if (receipt.get("playerId") != player_id or receipt.get("productId") != product
                or receipt.get("productType") != "NON_CONSUMABLE_NO_ADS"):
            raise ApplePurchaseRejected("TRANSACTION_ALREADY_BOUND")
        if live_sandbox:
            refund = read({"pk": receipt_key["pk"], "sk": "refund-state"})
            if refund is not None:
                if refund.get("playerId") != player_id or refund.get("entitlementState") not in {"ACTIVE", "REVOKED"}:
                    raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
                if refund["entitlementState"] == "REVOKED":
                    raise ApplePurchaseRejected("TRANSACTION_REVOKED")
        if not no_ads_status(table, player_id=player_id, live_sandbox=live_sandbox)["owned"]:
            raise ApplePurchaseRejected("NO_ADS_ENTITLEMENT_INVALID")
        return {"owned": True, "productId": DEV_NO_ADS_PRODUCT, "replayed": True}

    receipt = read(receipt_key)
    if receipt:
        return replay(receipt)
    previous = read(entitlement_key)
    if previous:
        # A second verified transaction for this player may be recorded, but
        # it must not silently replace an invalid or different entitlement.
        no_ads_status(table, player_id=player_id, live_sandbox=live_sandbox)
    entitlement = {**entitlement_key, "playerId": player_id, "owned": True,
                   "productId": product, "transactionId": grant.transaction_id, "updatedAt": now}
    if previous:
        condition = "transactionId = :previous AND owned = :owned"
        values = encoded({":previous": previous["transactionId"], ":owned": True})
    else:
        condition, values = "attribute_not_exists(pk)", None
    put_entitlement = {"TableName": table.name, "Item": encoded(entitlement), "ConditionExpression": condition}
    if values:
        put_entitlement["ExpressionAttributeValues"] = values
    receipt = {**receipt_key, "playerId": player_id, "productId": product,
               "productType": "NON_CONSUMABLE_NO_ADS", "transactionId": grant.transaction_id, "grantedAt": now}
    actions = [{"Put": {"TableName": table.name, "Item": encoded(receipt),
                        "ConditionExpression": "attribute_not_exists(pk)"}}, {"Put": put_entitlement}]
    try:
        dynamodb.transact_write_items(TransactItems=actions)
    except ClientError as error:
        if error.response.get("Error", {}).get("Code") != "TransactionCanceledException":
            raise
        receipt = read(receipt_key)
        if receipt:
            return replay(receipt)
        raise ApplePurchaseRejected("STATE_CONFLICT") from error
    return {"owned": True, "productId": DEV_NO_ADS_PRODUCT, "replayed": False}
