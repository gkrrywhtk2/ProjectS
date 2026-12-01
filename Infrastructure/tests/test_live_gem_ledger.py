"""Common live gem ledger; Moto only."""
import time
import unittest
from uuid import uuid4

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

import project_s_live_gem_ledger as ledger
from project_s_google_live_iap import _encoded


@mock_aws
class LiveGemLedgerTests(unittest.TestCase):
    def setUp(self):
        self.dynamodb = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.dynamodb.create_table(
            TableName="players", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"},
                       {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").Table("players")
        self.player = str(uuid4())
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "gem-wallet", "gem": 500, "version": 1})

    def wallet(self):
        item = self.table.get_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
                                   ConsistentRead=True)["Item"]
        return int(item["gem"]), int(item["version"])

    def change(self, request_id="req-00000001", delta=-300, reason="rename", **kwargs):
        fingerprint = kwargs.pop("fingerprint", ledger.request_fingerprint(reason=reason, delta=delta))
        return ledger.apply_live_gem_change(
            self.table, self.dynamodb, player_id=self.player, request_id=request_id, reason=reason,
            delta=delta, fingerprint=fingerprint, now=int(time.time()), **kwargs)

    def rows(self, prefix):
        items = self.table.scan()["Items"]
        return [item for item in items if item["sk"].startswith(prefix)]

    def test_spend_updates_wallet_operation_and_ledger_once(self):
        result = self.change()
        self.assertEqual((result["replayed"], result["gem"], result["gemVersion"]), (False, 200, 2))
        self.assertEqual(self.wallet(), (200, 2))
        self.assertEqual(len(self.rows("gem-op#")), 1)
        entry = self.rows("gem-ledger#")[0]
        self.assertEqual((int(entry["delta"]), int(entry["balanceAfter"]), entry["reason"]), (-300, 200, "rename"))

    def test_same_request_replays_without_second_charge(self):
        self.change()
        again = self.change()
        self.assertTrue(again["replayed"])
        self.assertEqual((again["gem"], again["gemVersion"]), (200, 2))
        self.assertEqual(self.wallet(), (200, 2))
        self.assertEqual(len(self.rows("gem-ledger#")), 1)

    def test_same_request_id_with_different_meaning_is_rejected(self):
        self.change()
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change(delta=-100, fingerprint=ledger.request_fingerprint(reason="rename", delta=-100))
        self.assertEqual(caught.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.wallet(), (200, 2))

    def test_insufficient_gems_never_goes_negative(self):
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change(delta=-501)
        self.assertEqual(caught.exception.code, "INSUFFICIENT_GEMS")
        self.assertEqual(self.wallet(), (500, 1))
        self.assertEqual(self.rows("gem-op#"), [])

    def test_credit_and_limits(self):
        result = self.change(request_id="req-00000002", delta=100, reason="daily-quest")
        self.assertEqual((result["gem"], result["gemVersion"]), (600, 2))
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"},
                               UpdateExpression="SET gem = :g", ExpressionAttributeValues={":g": 1_000_000_000})
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change(request_id="req-00000003", delta=1, reason="daily-quest")
        self.assertEqual(caught.exception.code, "WALLET_LIMIT")

    def test_failed_effect_rolls_back_the_charge(self):
        existing = {"pk": "player#" + self.player, "sk": "hero#owned", "heroId": "h1"}
        self.table.put_item(Item=existing)
        effect = [{"Put": {"TableName": "players", "Item": _encoded(existing),
                           "ConditionExpression": "attribute_not_exists(pk)"}}]
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change(reason="hero", effect_actions=effect)
        self.assertEqual(caught.exception.code, "STATE_CONFLICT")
        self.assertEqual(self.wallet(), (500, 1))
        self.assertEqual(self.rows("gem-op#"), [])
        self.assertEqual(self.rows("gem-ledger#"), [])

    def test_successful_effect_commits_with_the_charge_and_replays(self):
        item = {"pk": "player#" + self.player, "sk": "hero#new", "heroId": "h2"}
        effect = [{"Put": {"TableName": "players", "Item": _encoded(item),
                           "ConditionExpression": "attribute_not_exists(pk)"}}]
        first = self.change(reason="hero", effect_actions=effect, effect={"heroId": "h2"})
        again = self.change(reason="hero", effect_actions=effect, effect={"heroId": "h2"})
        self.assertEqual((first["replayed"], again["replayed"]), (False, True))
        self.assertEqual(again["effect"], {"heroId": "h2"})
        self.assertEqual(self.wallet(), (200, 2))
        self.assertEqual(len(self.rows("hero#new")), 1)

    def test_withdrawn_account_cannot_change_gems(self):
        self.table.put_item(Item={"pk": "account-withdrawal#" + self.player, "sk": "state",
                                  "withdrawalStatus": "WITHDRAWN"})
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change()
        self.assertEqual(caught.exception.code, "ACCOUNT_INACTIVE")
        self.assertEqual(self.wallet(), (500, 1))

    def test_guarded_caller_can_skip_duplicate_lifecycle_checks(self):
        result = self.change(lifecycle_guards=False)
        self.assertEqual((result["gem"], result["gemVersion"]), (200, 2))
        self.assertIsNone(ledger.replay_live_gem_change(
            self.table, self.player, "req-00000099", ledger.request_fingerprint(reason="rename", delta=-300)))
        replay = ledger.replay_live_gem_change(
            self.table, self.player, "req-00000001", ledger.request_fingerprint(reason="rename", delta=-300))
        self.assertTrue(replay["replayed"])

    def test_missing_wallet_is_never_recreated(self):
        self.table.delete_item(Key={"pk": "player#" + self.player, "sk": "gem-wallet"})
        with self.assertRaises(ledger.LiveGemLedgerError) as caught:
            self.change()
        self.assertEqual(caught.exception.code, "LIVE_GEM_WALLET_INVALID")

    def test_invalid_inputs_are_rejected_before_any_write(self):
        for kwargs, code in (({"request_id": "short"}, "REQUEST_ID_INVALID"),
                             ({"reason": "bad reason!"}, "REASON_INVALID"),
                             ({"fingerprint": "xyz"}, "FINGERPRINT_INVALID"),
                             ({"delta": 10**9}, "DELTA_INVALID")):
            with self.assertRaises(ledger.LiveGemLedgerError) as caught:
                self.change(**kwargs)
            self.assertEqual(caught.exception.code, code)
        self.assertEqual(self.wallet(), (500, 1))


if __name__ == "__main__":
    unittest.main()
