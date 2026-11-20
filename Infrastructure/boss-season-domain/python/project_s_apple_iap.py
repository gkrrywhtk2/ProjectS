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


class ApplePurchaseRejected(ValueError):
    """A verified transaction is unsuitable for the requested grant."""


def make_dev_sandbox_verifier(certificate_path):
    """Configure Apple's verifier for the dedicated development app only."""
    from appstoreserverlibrary.models.Environment import Environment
    from appstoreserverlibrary.signed_data_verifier import SignedDataVerifier

    root = Path(certificate_path).read_bytes()
    # Apple PKI Root CA - G3, SHA-256 published by Apple. Do not accept a root
    # supplied by the client or a silently substituted deployment artifact.
    if hashlib.sha256(root).hexdigest() != "63343abfb89a6a03ebb57e9b3f5fa7be7c4f5c756f3017b3a8c488c3653e9179":
        raise RuntimeError("APPLE_IAP_ROOT_CERTIFICATE_INVALID")
    return SignedDataVerifier([root], True, Environment.SANDBOX,
                              "com.ninedragonsgames.shootshoothero.dev")


@dataclass(frozen=True)
class AppleConsumableGrant:
    environment: str
    bundle_id: str
    transaction_id: str
    product_id: str
    account_token: str
    gems: int


def validate_signed_consumable(signed_transaction, verifier, *, expected_bundle_id,
                               expected_environment, expected_account_token, catalog):
    """Verify the signed Apple transaction and derive its server-owned grant.

    verifier must be Apple's SignedDataVerifier configured with Apple root
    certificates, the expected bundle and environment. Never pass a decoder
    that skips signature verification. catalog and expected_account_token must
    be server-owned; neither may come from the purchase request body.
    """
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
    if product_type != "Consumable" or not isinstance(product_id, str) or product_id not in catalog:
        raise ApplePurchaseRejected("PRODUCT_NOT_SUPPORTED")
    if not isinstance(transaction_id, str) or not _TRANSACTION_ID.fullmatch(transaction_id):
        raise ApplePurchaseRejected("TRANSACTION_ID_INVALID")
    if getattr(transaction, "revocationDate", None) is not None:
        raise ApplePurchaseRejected("TRANSACTION_REVOKED")
    quantity = getattr(transaction, "quantity", None)
    if type(quantity) is not int or quantity != 1:
        raise ApplePurchaseRejected("QUANTITY_NOT_SUPPORTED")
    gems = catalog[product_id]
    if type(gems) is not int or not 1 <= gems <= 1_000_000:
        raise ApplePurchaseRejected("CATALOG_INVALID")
    return AppleConsumableGrant(environment, expected_bundle_id, transaction_id,
                                product_id, account_token, gems)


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
        return {"replayed": True, "snapshot": current["snapshot"]}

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
    return {"replayed": False, "snapshot": snapshot}
