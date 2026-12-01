"""Disabled service boundary for approved multi-tester live purchases.

The HTTP adapter passes the IAM-authenticated identity and server session;
client-supplied identity or player IDs are not trusted. General live and refund
gates remain independent.
"""
import os

from project_s_google_live_consume import claim_and_consume_live_purchase
from project_s_google_live_iap import (LEGACY_PACKAGE, LIVE_PRODUCTS, LiveGooglePurchaseError, _player_id,
    live_package_scope)
from project_s_google_live_session import LiveGoogleTestPurchaseDynamo, live_google_purchase_status
from project_s_google_live_limits import MAX_INTERNAL_TEST_PLAYERS

# The isolated internal-test route can be used when its separately managed
# environment flag and network policy are enabled. General live billing and
# the purchase/recovery flags remain independently disabled by default.
LIVE_GOOGLE_MULTI_TEST_READY = True

# New checkout is limited to the first product unless this separately managed
# flag is enabled. Existing receipts of every historical SKU stay recoverable
# regardless of the flag, so turning it off never strands a paid purchase.
FIRST_LIVE_PRODUCTS = frozenset({"projects.gems.handful"})


def new_checkout_products():
    if os.environ.get("GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED") == "true":
        return frozenset(LIVE_PRODUCTS)
    return FIRST_LIVE_PRODUCTS


class GoogleLiveTestGateway:
    def __init__(self, auth, table, raw_dynamodb):
        self.auth, self.table, self.raw_dynamodb = auth, table, raw_dynamodb

    def _guard(self, identity, session_token):
        if (not LIVE_GOOGLE_MULTI_TEST_READY or os.environ.get("GOOGLE_LIVE_MULTI_TEST_ENABLED") != "true"
                or os.environ.get("GOOGLE_PLAY_LIVE_IAP_RECOVERY_ENABLED") != "true"):
            raise LiveGooglePurchaseError("GOOGLE_LIVE_TEST_UNAVAILABLE")
        if not isinstance(identity, str) or not identity:
            raise LiveGooglePurchaseError("ACCOUNT_CHANGED")
        mapping = self.auth.read({"pk": "identity#" + identity, "sk": "mapping"})
        self.auth.authorize_mapping(identity, session_token, mapping)
        subject = mapping[self.auth.subject_field]
        account = self.auth.read(self.auth.key("subject", subject))
        try:
            raw = os.environ.get("GOOGLE_LIVE_MULTI_RECOVERY_PLAYER_IDS", "")
            items = raw.split(",") if raw else []
            if not 1 <= len(items) <= MAX_INTERNAL_TEST_PLAYERS:
                raise ValueError()
            approved = [_player_id(value) for value in items]
            if len(set(approved)) != len(approved) or mapping["playerId"] not in approved:
                raise ValueError()
        except Exception:
            raise LiveGooglePurchaseError("GOOGLE_LIVE_TEST_RECOVERY_SCOPE_REQUIRED") from None
        session = self.auth.session(session_token)
        return LiveGoogleTestPurchaseDynamo(self.raw_dynamodb, self.table.name, identity, mapping["playerId"],
            subject, session_token, account["approvedEmailHash"], session.get("sessionEpoch")), mapping["playerId"]

    def capabilities(self, identity, session_token):
        self._guard(identity, session_token)
        checkout = os.environ.get("GOOGLE_PLAY_LIVE_IAP_CHECKOUT_ENABLED") == "true"
        return {"recovery": True, "checkout": checkout,
                "allProducts": checkout and new_checkout_products() == frozenset(LIVE_PRODUCTS)}

    def status(self, identity, session_token, purchase_token, package=LEGACY_PACKAGE):
        guard, player = self._guard(identity, session_token)
        with live_package_scope(package):
            return live_google_purchase_status(self.table, guard, player_id=player, purchase_token=purchase_token,
                                               include_test_void=True)

    def claim(self, identity, session_token, purchase_token, *, credentials_config, kms, kms_key_id, now,
              session_factory=None, package=LEGACY_PACKAGE):
        guard, player = self._guard(identity, session_token)
        # Recovery remains available if the UI checkout switch is turned off:
        # a paid-but-unsubmitted token may still need its first durable grant.
        with live_package_scope(package):
            return claim_and_consume_live_purchase(self.table, guard, player_id=player, purchase_token=purchase_token,
                credentials_config=credentials_config, kms=kms, kms_key_id=kms_key_id, now=now,
                session_factory=session_factory, allowed_new_products=new_checkout_products(), guard_test_void=True)
