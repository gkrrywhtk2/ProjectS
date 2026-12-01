"""Live save with client-owned gems and a server purchase/refund ledger.

Gems behave like gold: the client saves its own balance. The server owns only
the net purchased-gem ledger (``gem-wallet``) and records how much of it the
client's saved balance already includes (``purchasedGemApplied``).
"""
import copy
import unittest
import uuid
from unittest.mock import patch

import boto3
from moto import mock_aws

import test_account_reset_api as fixture
import project_s_google_live_iap as live_iap


@mock_aws
class LiveGemSnapshotSaveTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.environment = patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live")
        self.environment.start()
        self.addCleanup(self.environment.stop)
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").Table("players")
        self.kms = boto3.client("kms", region_name="ap-northeast-2")
        self.kms_key_id = self.kms.create_key()["KeyMetadata"]["KeyId"]
        self.player, _, _ = self.ns["load_or_create_state"]("live-save-user")
        self.ns["progression_game"]().ensure(self.player)
        self.state = self.ns["get_state"](self.player)
        self.snapshot = self.ns["economy_snapshot"](self.player, self.state)
        self.snapshot["snapshotVersion"] = 0

    def row(self, kind):
        return self.table.get_item(Key={"pk": "player#" + self.player, "sk": kind},
                                   ConsistentRead=True).get("Item")

    def request(self, *, gold=17, gem=777, ack=0, version=0, base=None):
        snapshot = copy.deepcopy(base or self.snapshot)
        snapshot["wallet"].update(gold=gold, gem=gem)
        snapshot["snapshotVersion"] = version
        return {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": version,
                "trigger": "ExplicitlyConfigured", "snapshot": snapshot, "purchasedGemApplied": ack}

    def save(self, request):
        return self.ns["save_all_snapshot"](self.player, self.state, request, _live_gem_mode=True)

    def next_request(self, saved, **kwargs):
        return self.request(base=saved["snapshot"], version=saved["snapshotVersion"], **kwargs)

    def play_claim(self, token):
        player = self.player
        class Response:
            status_code = 200
            def json(self):
                return {"purchaseStateContext": {"purchaseState": "PURCHASED"},
                        "obfuscatedExternalAccountId": live_iap.account_id_for_live_player(player),
                        "productLineItem": [{"productId": "projects.gems.handful", "productOfferDetails": {
                            "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        class Session:
            def get(self, url, timeout): return Response()
        return live_iap.claim_live_google_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"], player_id=player,
            purchase_token=token, credentials_config={"type": "external_account"}, now=1790000000,
            kms=self.kms, kms_key_id=self.kms_key_id, session_factory=lambda _: Session())

    def play_void(self, token):
        return live_iap.revoke_live_google_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1790000000000"}, now=1790000001)

    @staticmethod
    def writes_snapshot(actions):
        return any(action.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "player-snapshot"
                   for action in actions)

    def test_client_gem_balance_is_saved_like_gold(self):
        saved = self.save(self.request(gold=37, gem=777))
        wallet = saved["snapshot"]["wallet"]
        self.assertEqual((wallet["gold"], wallet["gem"]), (37, 777))
        self.assertEqual((wallet["purchasedGem"], wallet["purchasedGemApplied"]), (0, 0))
        self.assertEqual(self.row("wallet")["gem"], 777)
        self.assertEqual(self.row("player-snapshot")["snapshot"]["wallet"]["gem"], 777)
        self.assertEqual((self.row("gem-wallet")["gem"], self.row("gem-wallet")["version"]), (0, 1))

    def test_purchase_is_pending_until_the_client_applies_and_acknowledges_it(self):
        self.play_claim("pending-token")
        first = self.save(self.request(gem=50, ack=0))
        wallet = first["snapshot"]["wallet"]
        self.assertEqual((wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]), (50, 120, 0))
        second = self.save(self.next_request(first, gem=50 + 120, ack=120))
        wallet = second["snapshot"]["wallet"]
        self.assertEqual((wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]), (170, 120, 120))
        self.assertEqual(self.row("wallet")["purchasedGemApplied"], 120)
        self.assertEqual(self.row("gem-wallet")["gem"], 120)

    def test_missing_or_out_of_range_acknowledgement_is_rejected(self):
        self.play_claim("ack-token")
        request = self.request()
        del request["purchasedGemApplied"]
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.save(request)
        self.assertEqual(caught.exception.code, "PURCHASED_GEM_ACK_REQUIRED")
        for ack in (self.ns["MAX_RESOURCE_COUNT"] + 1, -self.ns["MAX_RESOURCE_COUNT"] - 1):
            with self.assertRaises(self.ns["CommandError"]) as caught:
                self.save(self.request(ack=ack))
            self.assertEqual(caught.exception.code, "PURCHASED_GEM_ACK_INVALID")
        self.assertIsNone(self.row("player-snapshot"))

    def test_partial_acknowledgement_is_stored_and_the_rest_stays_pending(self):
        self.play_claim("partial-token")
        saved = self.save(self.request(gem=80, ack=60))
        wallet = saved["snapshot"]["wallet"]
        self.assertEqual((wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]), (80, 120, 60))

    def test_refund_after_the_client_applied_the_purchase_goes_negative_and_is_acknowledged(self):
        self.play_claim("refund-token")
        first = self.save(self.request(gem=120, ack=120))
        self.play_void("refund-token")
        self.assertEqual(self.row("gem-wallet")["gem"], 0)
        spent = self.save(self.next_request(first, gem=20, ack=120))
        self.assertEqual(spent["snapshot"]["wallet"]["purchasedGem"], 0)
        self.assertEqual(spent["snapshot"]["wallet"]["purchasedGemApplied"], 120)
        refunded = self.save(self.next_request(spent, gem=20 - 120, ack=0))
        wallet = refunded["snapshot"]["wallet"]
        self.assertEqual((wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]), (-100, 0, 0))

    def test_purchase_committing_during_a_save_stays_pending_for_the_client(self):
        send = self.ns["DYNAMODB"].transact_write_items
        raced = []

        def purchase_before_commit(**kwargs):
            if not raced and self.writes_snapshot(kwargs["TransactItems"]):
                raced.append(self.play_claim("race-token"))
            return send(**kwargs)

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=purchase_before_commit):
            saved = self.save(self.request(gem=300, ack=0))
        self.assertEqual((raced[0]["gem"], self.row("gem-wallet")["gem"]), (120, 120))
        self.assertEqual(self.row("wallet")["gem"], 300)
        self.assertEqual(self.row("wallet")["purchasedGemApplied"], 0)
        followed = self.save(self.next_request(saved, gem=300 + 120, ack=120))
        wallet = followed["snapshot"]["wallet"]
        self.assertEqual((wallet["gem"], wallet["purchasedGem"], wallet["purchasedGemApplied"]), (420, 120, 120))

    def test_server_granted_daily_login_gems_are_saved_like_gold_in_live(self):
        saved = self.save(self.request(gem=50, ack=0))
        first = self.ns["claim_daily_login"](self.player, self.state, {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": saved["snapshotVersion"]})
        self.assertEqual(first["snapshot"]["wallet"]["gem"], 50)
        # Pretend a day passed so the next reward (100 gems) is claimable.
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "daily-login"},
                               UpdateExpression="SET lastClaimDayKey = :d", ExpressionAttributeValues={":d": ""})
        result = self.ns["claim_daily_login"](self.player, self.state, {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": first["snapshot"]["snapshotVersion"]})
        wallet = result["snapshot"]["wallet"]
        self.assertEqual(wallet["gem"], 50 + 100)
        self.assertEqual((wallet["purchasedGem"], wallet["purchasedGemApplied"]), (0, 0))
        self.assertEqual(self.row("wallet")["gem"], 150)

    def test_lost_save_response_replays_only_identical_request(self):
        request = self.request(gem=300)
        send = self.ns["DYNAMODB"].transact_write_items

        def lose_reply(**kwargs):
            result = send(**kwargs)
            if self.writes_snapshot(kwargs["TransactItems"]):
                raise ConnectionError("simulated lost response")
            return result

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=lose_reply):
            with self.assertRaises(ConnectionError):
                self.save(request)
        replayed = self.save(request)
        self.assertTrue(replayed["replayed"])
        self.assertEqual((replayed["snapshotVersion"], replayed["snapshot"]["wallet"]["gem"]), (1, 300))
        changed = copy.deepcopy(request)
        changed["snapshot"]["wallet"]["gold"] += 1
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.save(changed)
        self.assertEqual(caught.exception.code, "REQUEST_ID_REUSED")

    def test_live_public_save_route_remains_disabled_without_the_live_flag(self):
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["save_all_snapshot"](self.player, self.state, self.request())
        self.assertEqual(caught.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.assertIsNone(self.row("player-snapshot"))

    def test_stale_save_and_development_only_flags_fail_closed(self):
        self.save(self.request())
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.save(self.request(gold=99))
        self.assertEqual(caught.exception.code, "STATE_REVISION_CONFLICT")
        for extra in ({"devProgression": True},):
            request = self.request()
            request.update(extra)
            with self.assertRaises(self.ns["CommandError"]) as caught:
                self.save(request)
            self.assertEqual(caught.exception.code, "LIVE_SNAPSHOT_OPERATION_UNAVAILABLE")


if __name__ == "__main__":
    unittest.main()
