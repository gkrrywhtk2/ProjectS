"""Reconcile legacy DEV receipts and DEV receipts using the live gem ledger.

The same Play package has both types of history. Use a single worker and lease
so a void is dispatched to its existing receipt's model. Unknown voids use the
legacy tombstone: both the legacy and parity grant paths fence against it.
"""
from project_s_google_iap import (
    DEV_PACKAGE, GooglePurchaseRejected, GoogleVerificationUnavailable,
    _GoogleVoidPagePacer, _google_session, _token_hash,
    commit_google_test_voided_purchase, fetch_google_test_voided_page,
)
from project_s_google_live_iap import (
    DEV_TEST_PACKAGE, LiveGooglePurchaseError, _purchase_key, _read,
    live_package_scope, revoke_live_google_purchase,
)


def reconcile_dev_mixed_voids(table, dynamodb, credentials_config, *, now, enabled=False,
                              session_factory=None, max_pages=100, guard_snapshot_aggregates=True,
                              page_pacer=None):
    if enabled is not True:
        return {"status": "disabled"}
    if type(now) is not int or now <= 0 or type(max_pages) is not int or not 1 <= max_pages <= 100:
        raise GooglePurchaseRejected("RECONCILIATION_INVALID")
    totals = {"revoked": 0, "replayed": 0, "unmatched": 0, "pages": 0}
    token, seen = None, set()
    session = _google_session(credentials_config, session_factory)
    pacer = page_pacer or _GoogleVoidPagePacer()
    with live_package_scope(DEV_TEST_PACKAGE):
        for _ in range(max_pages):
            pacer.wait()
            entries, next_token = fetch_google_test_voided_page(
                credentials_config, page_token=token, session_factory=lambda _: session)
            totals["pages"] += 1
            for entry in entries:
                if not isinstance(entry, dict):
                    raise GooglePurchaseRejected("VOID_INVALID")
                digest = _token_hash(entry.get("purchaseToken"))
                legacy_key = {"pk": f"google-iap#dev#{DEV_PACKAGE}#{digest}", "sk": "receipt"}
                old, parity = _read(table, legacy_key), _read(table, _purchase_key(digest, "receipt"))
                if old and parity:
                    raise LiveGooglePurchaseError("TRANSACTION_ALREADY_BOUND")
                if parity:
                    result = revoke_live_google_purchase(table, dynamodb, voided_purchase=entry, now=now)
                else:
                    # For an unknown token this writes a durable legacy void
                    # fence. A racing parity claim checks that fence atomically.
                    result = commit_google_test_voided_purchase(table, dynamodb, voided_purchase=entry,
                        now=now, guard_snapshot_aggregates=guard_snapshot_aggregates)
                status = result.get("status")
                if status not in totals:
                    raise GooglePurchaseRejected("RECONCILIATION_INVALID")
                totals[status] += 1
            if next_token is None:
                return {**totals, "status": "incomplete" if totals["unmatched"] else "complete"}
            if next_token in seen:
                raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LOOP")
            seen.add(next_token)
            token = next_token
    raise GoogleVerificationUnavailable("GOOGLE_PAGINATION_LIMIT")
