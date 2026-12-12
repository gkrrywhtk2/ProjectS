"""Read an account's production ad-removal entitlement across both stores.

The caller must already have authenticated the game account.  Apple Sandbox
entitlements are deliberately excluded from this production-only union.
"""

from project_s_apple_live_no_ads import _validate_entitlement
from project_s_google_live_iap import LiveGooglePurchaseError, _decoded, _encoded, _player_id
from project_s_google_no_ads import NO_ADS_PRODUCT_ID, no_ads_entitlement_key


def live_cross_store_no_ads(table, dynamodb, *, player_id):
    """Read both store records and player state in one consistent snapshot."""
    player_id = _player_id(player_id)
    player_key = {"pk": "player#" + player_id, "sk": "state"}
    apple_key = {"pk": "player#" + player_id, "sk": "apple-live-no-ads"}
    keys = (player_key, no_ads_entitlement_key(player_id), apple_key)
    rows = dynamodb.transact_get_items(TransactItems=[
        {"Get": {"TableName": table.name, "Key": _encoded(key)}} for key in keys
    ]).get("Responses") or []
    if len(rows) != 3 or not rows[0].get("Item"):
        raise LiveGooglePurchaseError("PLAYER_STATE_INCOMPLETE")
    google = _decoded(rows[1]["Item"]) if rows[1].get("Item") else None
    apple = _decoded(rows[2]["Item"]) if rows[2].get("Item") else None
    tokens = google.get("tokenHashes", set()) if google else set()
    if not isinstance(tokens, (set, list, tuple)) or any(
            not isinstance(value, str) or len(value) != 64 for value in tokens):
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    if google and google.get("owned") != bool(tokens):
        raise LiveGooglePurchaseError("NO_ADS_ENTITLEMENT_INVALID")
    apple_transactions, _ = _validate_entitlement(apple, player_id)
    owned = bool(tokens or apple_transactions)
    return {"owned": owned, "productId": NO_ADS_PRODUCT_ID if owned else None}
