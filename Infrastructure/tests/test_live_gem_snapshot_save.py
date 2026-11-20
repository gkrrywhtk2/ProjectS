"""Exercise the unfinished live save internally against a mock database.

Gem writes below are injected test actions, not verified Play purchases. The
public live /save-all route remains disabled until all gem actions are wired.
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

    def request(self, *, gold=17, gem=99999):
        snapshot = copy.deepcopy(self.snapshot)
        snapshot["wallet"].update(gold=gold, gem=gem)
        return {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                "trigger": "ExplicitlyConfigured", "snapshot": snapshot}

    def save(self, request):
        return self.ns["save_all_snapshot"](self.player, self.state, request, _live_gem_mode=True)

    def update_gem(self, balance, version):
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
                               UpdateExpression="SET gem = :gem, #v = :v",
                               ExpressionAttributeNames={"#v": "version"},
                               ExpressionAttributeValues={":gem": balance, ":v": version})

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
        # The internal live domain supplies its own lifecycle checks; the
        # eventual API must separately fence the authenticated session.
        return live_iap.claim_live_google_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"], player_id=player,
            purchase_token=token, credentials_config={"type": "external_account"}, now=1790000000,
            kms=self.kms, kms_key_id=self.kms_key_id,
            session_factory=lambda _: Session())

    def play_void(self, token):
        return live_iap.revoke_live_google_purchase(self.ns["TABLE"], self.ns["RAW_DYNAMODB"],
            voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1790000000000"}, now=1790000001)

    @staticmethod
    def writes_snapshot(actions):
        return any(action.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "player-snapshot"
                   for action in actions)

    def test_saved_client_balance_never_changes_server_gems(self):
        self.update_gem(120, 2)
        result = self.save(self.request(gold=37, gem=99999))
        self.assertEqual((result["snapshot"]["wallet"]["gold"],
                          result["snapshot"]["wallet"]["gem"]), (37, 120))
        self.assertEqual(self.row("wallet")["gem"], 0)
        self.assertEqual(self.row("player-snapshot")["snapshot"]["wallet"]["gem"], 0)
        self.assertEqual((self.row("gem-wallet")["gem"], self.row("gem-wallet")["version"]), (120, 2))

    def test_gem_change_during_save_preserves_both_results(self):
        send = self.ns["DYNAMODB"].transact_write_items
        interleaved = []

        def commit(**kwargs):
            if not interleaved and self.writes_snapshot(kwargs["TransactItems"]):
                interleaved.append(True)
                self.update_gem(120, 2)
            return send(**kwargs)

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=commit):
            saved = self.save(self.request(gold=37, gem=99999))
        self.assertEqual(interleaved, [True])
        self.assertEqual((saved["snapshot"]["wallet"]["gold"], saved["snapshot"]["wallet"]["gem"]), (37, 120))
        self.update_gem(-100, 3)
        latest = self.ns["economy_snapshot"](self.player)
        self.assertEqual((latest["wallet"]["gold"], latest["wallet"]["gem"]), (37, -100))

    def test_google_grant_and_snapshot_save_both_interleavings(self):
        send = self.ns["RAW_DYNAMODB"].transact_write_items
        raced = []
        def grant_before_save(**kwargs):
            if not raced and self.writes_snapshot(kwargs["TransactItems"]):
                raced.append(None)
                raced[0] = self.play_claim("grant-before-save")
            return send(**kwargs)
        with patch.object(self.ns["RAW_DYNAMODB"], "transact_write_items", side_effect=grant_before_save):
            saved = self.save(self.request(gold=37))
        self.assertEqual((raced[0]["gem"], saved["snapshot"]["wallet"]["gold"],
                          saved["snapshot"]["wallet"]["gem"]), (120, 37, 120))

        request = self.request(gold=45)
        request["expectedSnapshotVersion"] = 1
        request["snapshot"]["snapshotVersion"] = 1
        request["snapshot"]["profileState"] = saved["snapshot"]["profileState"]
        request["snapshot"]["wallet"] = {**saved["snapshot"]["wallet"], "gold": 45}
        # The live save still updates other aggregates; use the acknowledged
        # versions instead of copying the initial pre-save baseline.
        for section in ("resources", "heroes", "skills", "stages", "box", "runes"):
            request["snapshot"][section] = copy.deepcopy(saved["snapshot"][section])
        raced.clear()
        def save_before_grant(**kwargs):
            if not raced and any(item.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "receipt"
                                 for item in kwargs["TransactItems"]):
                raced.append(None)
                raced[0] = self.save(request)
            return send(**kwargs)
        with patch.object(self.ns["RAW_DYNAMODB"], "transact_write_items", side_effect=save_before_grant):
            granted = self.play_claim("save-before-grant")
        latest = self.ns["economy_snapshot"](self.player)
        self.assertEqual((granted["gem"], raced[0]["snapshot"]["wallet"]["gold"],
                          latest["wallet"]["gold"], latest["wallet"]["gem"]), (240, 45, 45, 240))

    def test_refund_during_snapshot_save_preserves_non_gem_progress(self):
        self.play_claim("refund-race")
        self.update_gem(20, 3)  # Represents a previously verified 100-gem spend.
        send = self.ns["RAW_DYNAMODB"].transact_write_items
        raced = []
        def refund_before_save(**kwargs):
            if not raced and self.writes_snapshot(kwargs["TransactItems"]):
                raced.append(None)
                raced[0] = self.play_void("refund-race")
            return send(**kwargs)
        with patch.object(self.ns["RAW_DYNAMODB"], "transact_write_items", side_effect=refund_before_save):
            saved = self.save(self.request(gold=37, gem=120))
        self.assertEqual((raced[0]["status"], saved["snapshot"]["wallet"]["gold"],
                          saved["snapshot"]["wallet"]["gem"]), ("revoked", 37, -100))

    def test_lost_save_response_replays_only_identical_request(self):
        request = self.request()
        send = self.ns["DYNAMODB"].transact_write_items

        def lose_reply(**kwargs):
            result = send(**kwargs)
            if self.writes_snapshot(kwargs["TransactItems"]):
                raise ConnectionError("simulated lost response")
            return result

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=lose_reply):
            with self.assertRaises(ConnectionError):
                self.save(request)
        self.update_gem(120, 2)
        replayed = self.save(request)
        self.assertTrue(replayed["replayed"])
        self.assertEqual((replayed["snapshotVersion"], replayed["snapshot"]["wallet"]["gem"]), (1, 120))
        changed = copy.deepcopy(request)
        changed["snapshot"]["wallet"]["gold"] += 1
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.save(changed)
        self.assertEqual(caught.exception.code, "REQUEST_ID_REUSED")

    def test_live_public_save_route_remains_disabled(self):
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["save_all_snapshot"](self.player, self.state, self.request())
        self.assertEqual(caught.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.assertIsNone(self.row("player-snapshot"))

    def test_stale_save_and_development_only_flags_fail_closed(self):
        self.save(self.request())
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.save(self.request(gold=99))
        self.assertEqual(caught.exception.code, "STATE_REVISION_CONFLICT")
        for extra in ({"devProgression": True}, {"mailIds": ["mail-1"]}):
            request = self.request()
            request.update(extra)
            with self.assertRaises(self.ns["CommandError"]) as caught:
                self.save(request)
            self.assertEqual(caught.exception.code, "LIVE_SNAPSHOT_OPERATION_UNAVAILABLE")


if __name__ == "__main__":
    unittest.main()
