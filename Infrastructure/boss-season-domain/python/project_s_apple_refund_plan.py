"""Calculate, but never apply, a verified Apple consumable refund adjustment.

The result must eventually be committed with the receipt, wallet, account
lifecycle fences, and notification work item in one DynamoDB transaction.
There is intentionally no production endpoint or automatic refund activation
in this module.
"""

from dataclasses import dataclass
from decimal import Decimal
from uuid import UUID

from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_notification_inbox import VerifiedAppleNotification


class AppleRefundPlanRejected(ValueError):
    """A refund requires investigation rather than an inferred adjustment."""


def _integer(value, minimum, maximum, code):
    if (isinstance(value, bool) or not isinstance(value, (int, Decimal))
            or (isinstance(value, Decimal) and not value.is_finite())
            or not minimum <= value <= maximum or value != int(value)):
        raise AppleRefundPlanRejected(code)
    return int(value)


def _player_id(value):
    try:
        return str(UUID(str(value)))
    except (TypeError, ValueError, AttributeError):
        raise AppleRefundPlanRejected("RECEIPT_INVALID") from None


@dataclass(frozen=True)
class AppleConsumableRefundPlan:
    outcome: str
    wallet_delta: int
    removed_gems: int
    refund_percentage: int
    last_signed_at: int
    last_notification_id: str


def plan_consumable_refund(*, event, receipt, previous=None, expected_environment):
    """Plan a proportional adjustment using the original grant, not today's catalog.

    Apple specifies the newest notification signedDate as the latest snapshot.
    A stale event cannot undo newer state. For indivisible gems, floor the
    proportional removal so rounding never removes more than the refunded share.
    A missing/ambiguous percentage or conflicting same-time state fails closed.
    """
    if not isinstance(event, VerifiedAppleNotification) or expected_environment not in {"Production", "Sandbox"}:
        raise AppleRefundPlanRejected("EVENT_INVALID")
    if event.environment != expected_environment or event.notification_type not in {"REFUND", "REFUND_REVERSED"}:
        raise AppleRefundPlanRejected("EVENT_NOT_SUPPORTED")
    if not isinstance(receipt, dict):
        raise AppleRefundPlanRejected("RECEIPT_MISSING")
    player_id = _player_id(receipt.get("playerId"))
    gems = _integer(receipt.get("gems"), 1, 1_000_000_000, "RECEIPT_INVALID")
    expected_pk = f"apple-iap#{expected_environment}#{LIVE_BUNDLE}#{event.transaction_id}"
    if (receipt.get("pk") != expected_pk or receipt.get("sk") != "receipt"
            or receipt.get("playerId") != player_id
            or receipt.get("mode") != "PURCHASE_LEDGER_V1"
            or receipt.get("transactionId") != event.transaction_id
            or receipt.get("productId") != event.product_id
            or (event.player_token is not None and event.player_token != player_id)):
        raise AppleRefundPlanRejected("RECEIPT_MISMATCH")
    signed_at = _integer(event.signed_at, 1, 2**63 - 1, "EVENT_INVALID")
    if previous is None:
        old_signed_at, old_removed, old_percentage, old_id = 0, 0, 0, ""
    elif isinstance(previous, dict):
        old_signed_at = _integer(previous.get("lastSignedAtMillis"), 1, 2**63 - 1, "STATE_INVALID")
        old_removed = _integer(previous.get("removedGems"), 0, gems, "STATE_INVALID")
        old_percentage = _integer(previous.get("refundPercentage"), 0, 100_000, "STATE_INVALID")
        old_id = previous.get("lastNotificationId")
        try:
            if str(UUID(str(old_id))) != old_id:
                raise ValueError()
        except (TypeError, ValueError, AttributeError):
            raise AppleRefundPlanRejected("STATE_INVALID") from None
        if old_removed != gems * old_percentage // 100_000:
            raise AppleRefundPlanRejected("STATE_INVALID")
    else:
        raise AppleRefundPlanRejected("STATE_INVALID")

    if signed_at < old_signed_at:
        return AppleConsumableRefundPlan("STALE", 0, old_removed, old_percentage, old_signed_at, old_id)
    if event.notification_type == "REFUND_REVERSED":
        if event.revocation_at is not None or event.revocation_percentage is not None or event.revocation_type is not None:
            raise AppleRefundPlanRejected("REVERSAL_STATE_AMBIGUOUS")
        percentage = 0
    else:
        if event.revocation_at is None:
            raise AppleRefundPlanRejected("REFUND_STATE_AMBIGUOUS")
        if event.revocation_type == "REFUND_FULL":
            if event.revocation_percentage not in (None, 100_000):
                raise AppleRefundPlanRejected("REFUND_STATE_AMBIGUOUS")
            percentage = 100_000
        elif event.revocation_type == "REFUND_PRORATED":
            percentage = _integer(event.revocation_percentage, 1, 99_999, "REFUND_STATE_AMBIGUOUS")
        else:
            # Old or unfamiliar Apple payloads require current Apple lookup and
            # investigation; neither a full refund nor no refund is assumed.
            raise AppleRefundPlanRejected("REFUND_STATE_AMBIGUOUS")
    removed = gems * percentage // 100_000
    if signed_at == old_signed_at:
        if percentage != old_percentage or removed != old_removed:
            raise AppleRefundPlanRejected("SAME_TIME_STATE_CONFLICT")
        return AppleConsumableRefundPlan("DUPLICATE", 0, old_removed, old_percentage, old_signed_at, old_id)
    return AppleConsumableRefundPlan("APPLY", old_removed - removed, removed, percentage,
                                     signed_at, event.notification_id)
