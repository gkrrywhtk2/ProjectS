import sys
import unittest
from dataclasses import replace
from decimal import Decimal
from pathlib import Path
from uuid import uuid4

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "python"))
from project_s_apple_iap import LIVE_BUNDLE
from project_s_apple_notification_inbox import VerifiedAppleNotification
from project_s_apple_refund_plan import AppleRefundPlanRejected, plan_consumable_refund


class AppleRefundPlanningTests(unittest.TestCase):
    def setUp(self):
        self.player = str(uuid4())
        self.event = VerifiedAppleNotification(
            "Production", str(uuid4()), "REFUND", 1000, "123", "projects.ios.gems.handful",
            self.player, 999, 900, 40_000, "REFUND_PRORATED")
        self.receipt = {"pk": f"apple-iap#Production#{LIVE_BUNDLE}#123", "sk": "receipt",
                        "mode": "PURCHASE_LEDGER_V1", "transactionId": "123", "playerId": self.player,
                        "productId": self.event.product_id, "gems": Decimal(120)}

    def plan(self, event=None, previous=None, environment="Production"):
        return plan_consumable_refund(event=event or self.event, receipt=self.receipt,
                                      previous=previous, expected_environment=environment)

    @staticmethod
    def state(plan):
        return {"lastSignedAtMillis": plan.last_signed_at, "removedGems": plan.removed_gems,
                "refundPercentage": plan.refund_percentage, "lastNotificationId": plan.last_notification_id}

    def test_partial_refund_removes_only_proportional_original_grant(self):
        partial = self.plan()
        self.assertEqual((partial.outcome, partial.wallet_delta, partial.removed_gems), ("APPLY", -48, 48))
        full = replace(self.event, notification_id=str(uuid4()), signed_at=2000,
                       revocation_type="REFUND_FULL", revocation_percentage=100_000)
        additional = self.plan(full, self.state(partial))
        self.assertEqual((additional.wallet_delta, additional.removed_gems), (-72, 120))

    def test_fractional_gem_is_rounded_in_players_favor(self):
        event = replace(self.event, revocation_percentage=33_333)
        result = self.plan(event)
        self.assertEqual((result.wallet_delta, result.removed_gems), (-39, 39))

    def test_reversal_restores_exactly_what_was_previously_removed(self):
        partial = self.plan()
        reversed_event = replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                                 signed_at=2000, revocation_at=None, revocation_percentage=None,
                                 revocation_type=None)
        reversal = self.plan(reversed_event, self.state(partial))
        self.assertEqual((reversal.wallet_delta, reversal.removed_gems), (48, 0))
        stale = self.plan(self.event, self.state(reversal))
        self.assertEqual((stale.outcome, stale.wallet_delta, stale.removed_gems), ("STALE", 0, 0))

    def test_reverse_before_older_refund_remains_active(self):
        reversed_event = replace(self.event, notification_id=str(uuid4()), notification_type="REFUND_REVERSED",
                                 signed_at=2000, revocation_at=None, revocation_percentage=None,
                                 revocation_type=None)
        reversal = self.plan(reversed_event)
        self.assertEqual(reversal.wallet_delta, 0)
        self.assertEqual(self.plan(self.event, self.state(reversal)).outcome, "STALE")

    def test_retry_is_idempotent_and_same_time_conflicts_fail(self):
        first = self.plan()
        duplicate = self.plan(previous=self.state(first))
        self.assertEqual((duplicate.outcome, duplicate.wallet_delta), ("DUPLICATE", 0))
        conflict = replace(self.event, notification_id=str(uuid4()), revocation_percentage=70_000)
        with self.assertRaisesRegex(AppleRefundPlanRejected, "SAME_TIME_STATE_CONFLICT"):
            self.plan(conflict, self.state(first))

    def test_refund_uses_stored_grant_even_if_catalog_changes(self):
        self.receipt["gems"] = 123
        self.assertEqual(self.plan().wallet_delta, -49)

    def test_ambiguous_refunds_and_reversals_are_not_guessed(self):
        for event in (replace(self.event, revocation_type=None),
                      replace(self.event, revocation_percentage=None),
                      replace(self.event, revocation_type="REFUND_FULL", revocation_percentage=40_000),
                      replace(self.event, revocation_type="ASSIGNMENT_REVOKE"),
                      replace(self.event, revocation_at=None),
                      replace(self.event, notification_type="REFUND_REVERSED")):
            with self.subTest(event=event), self.assertRaises(AppleRefundPlanRejected):
                self.plan(event)

    def test_foreign_player_transaction_and_environment_never_match(self):
        for event in (replace(self.event, player_token=str(uuid4())),
                      replace(self.event, transaction_id="999"),
                      replace(self.event, product_id="other"),
                      replace(self.event, environment="Sandbox"),
                      replace(self.event, notification_type="TEST")):
            with self.subTest(event=event), self.assertRaises(AppleRefundPlanRejected):
                self.plan(event)

    def test_corrupt_previous_state_cannot_change_the_wallet(self):
        first = self.plan()
        previous = self.state(first)
        previous["removedGems"] += 1
        with self.assertRaisesRegex(AppleRefundPlanRejected, "STATE_INVALID"):
            self.plan(previous=previous)


if __name__ == "__main__":
    unittest.main()
