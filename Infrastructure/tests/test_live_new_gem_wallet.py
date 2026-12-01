"""New live accounts get a dedicated gem row; no live API is enabled here."""
import copy
import unittest
from unittest.mock import patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

import test_account_reset_api as fixture


@mock_aws
class NewLiveGemWalletTests(unittest.TestCase):
    def setUp(self):
        fixture.AccountResetApiTests.setUp(self)
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").Table("players")

    def row(self, player_id, kind):
        return self.table.get_item(Key={"pk": "player#" + player_id, "sk": kind},
                                   ConsistentRead=True).get("Item")

    def test_new_live_wallet_is_created_once_without_client_balance(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
            player, state, created = self.ns["load_or_create_state"]("live-identity")
            self.assertTrue(created)
            self.assertEqual(state["stateOrigin"], "SERVER_DEFAULT")
            wallet = self.row(player, "gem-wallet")
            self.assertEqual((wallet["gem"], wallet["version"]), (0, 1))
            self.assertNotIn("expiresAt", wallet)
            self.table.update_item(Key={"pk": "player#" + player, "sk": "gem-wallet"},
                                   UpdateExpression="SET gem = :gem, #v = :v",
                                   ExpressionAttributeNames={"#v": "version"},
                                   ExpressionAttributeValues={":gem": 120, ":v": 2})
            same_player, _, created_again = self.ns["load_or_create_state"]("live-identity")
            self.assertFalse(created_again)
            self.assertEqual(same_player, player)
            self.assertEqual((self.row(player, "gem-wallet")["gem"],
                              self.row(player, "gem-wallet")["version"]), (120, 2))

    def test_missing_live_wallet_is_never_silently_recreated_as_zero(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
            player, _, _ = self.ns["load_or_create_state"]("missing-wallet")
            self.table.delete_item(Key={"pk": "player#" + player, "sk": "gem-wallet"})
            same_player, _, created = self.ns["load_or_create_state"]("missing-wallet", allow_repairs=True)
            self.assertEqual(same_player, player)
            self.assertFalse(created)
            self.assertIsNone(self.row(player, "gem-wallet"))
            with self.assertRaises(self.ns["CommandError"]) as caught:
                self.ns["economy_snapshot"](player)
            self.assertEqual(caught.exception.code, "LIVE_GEM_WALLET_INVALID")

    def test_live_read_uses_dedicated_balance_even_with_stale_snapshot(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
            player, state, _ = self.ns["load_or_create_state"]("live-snapshot")
            self.table.update_item(Key={"pk": "player#" + player, "sk": "gem-wallet"},
                                   UpdateExpression="SET gem = :gem, #v = :v",
                                   ExpressionAttributeNames={"#v": "version"},
                                   ExpressionAttributeValues={":gem": 120, ":v": 2})
            fresh = self.ns["economy_snapshot"](player, state)
            # Gems are client-owned; the gem-wallet row is the purchase ledger.
            self.assertEqual((fresh["wallet"]["gem"], fresh["wallet"]["purchasedGem"],
                              fresh["wallet"]["purchasedGemVersion"], fresh["wallet"]["purchasedGemApplied"]),
                             (0, 120, 2, 0))
            stale = copy.deepcopy(fresh)
            stale["wallet"]["gem"] = 99999
            stale["wallet"]["gold"] = 42
            stale["snapshotVersion"] = 1
            self.table.put_item(Item={"pk": "player#" + player, "sk": "player-snapshot",
                                      "snapshotVersion": 1, "snapshot": stale})
            projected = self.ns["economy_snapshot"](player, state)
            self.assertEqual((projected["wallet"]["gem"], projected["wallet"]["purchasedGem"],
                              projected["wallet"]["purchasedGemVersion"], projected["wallet"]["gold"]),
                             (99999, 120, 2, 42))
            self.assertEqual(self.row(player, "player-snapshot")["snapshot"]["wallet"]["gem"], 99999)
            self.assertEqual(self.row(player, "gem-wallet")["gem"], 120)
            # A refund may leave debt; a later read must preserve it.
            self.table.update_item(Key={"pk": "player#" + player, "sk": "gem-wallet"},
                                   UpdateExpression="SET gem = :gem, #v = :v",
                                   ExpressionAttributeNames={"#v": "version"},
                                   ExpressionAttributeValues={":gem": -100, ":v": 3})
            projected = self.ns["economy_snapshot"](player, state)
            self.assertEqual((projected["wallet"]["purchasedGem"], projected["wallet"]["purchasedGemVersion"]),
                             (-100, 3))

    def test_corrupt_live_balance_is_not_returned_or_replaced(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
            player, state, _ = self.ns["load_or_create_state"]("corrupt-wallet")
            self.table.update_item(Key={"pk": "player#" + player, "sk": "gem-wallet"},
                                   UpdateExpression="SET gem = :bad",
                                   ExpressionAttributeValues={":bad": "unexpected"})
            with self.assertRaises(self.ns["CommandError"]) as caught:
                self.ns["economy_snapshot"](player, state)
            self.assertEqual(caught.exception.code, "LIVE_GEM_WALLET_INVALID")
            self.assertEqual(self.row(player, "gem-wallet")["gem"], "unexpected")

    def test_live_balance_projection_uses_one_consistent_row_read(self):
        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"):
            player, _, _ = self.ns["load_or_create_state"]("read-cost")
            table = self.ns["TABLE"]
            with patch.object(table, "get_item", wraps=table.get_item) as reads:
                actual = self.ns["wallet_with_live_gems"](player, {"gold": 42, "gem": 99})
            self.assertEqual((actual["gold"], actual["gem"], actual["purchasedGem"]), (42, 99, 0))
            # One consistent read of the ledger row and one of the legacy wallet row.
            self.assertEqual(reads.call_count, 2)
            self.assertEqual([call.kwargs for call in reads.call_args_list], [
                {"Key": {"pk": "player#" + player, "sk": "gem-wallet"}, "ConsistentRead": True},
                {"Key": {"pk": "player#" + player, "sk": "wallet"}, "ConsistentRead": True}])

    def test_live_account_and_wallet_are_one_atomic_creation(self):
        real_transaction = self.ns["DYNAMODB"].transact_write_items

        def fail_account_transaction(**arguments):
            actions = arguments["TransactItems"]
            if any(action.get("Put", {}).get("Item", {}).get("sk", {}).get("S") == "gem-wallet"
                   for action in actions):
                raise ClientError({"Error": {"Code": "InternalServerError", "Message": "simulated"}},
                                  "TransactWriteItems")
            return real_transaction(**arguments)

        with patch.dict(self.ns, EXPECTED_CLIENT_ENVIRONMENT="live"), \
                patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=fail_account_transaction):
            with self.assertRaises(ClientError):
                self.ns["load_or_create_state"]("failed-create")
        mapping = self.table.get_item(Key={"pk": "identity#failed-create", "sk": "mapping"},
                                      ConsistentRead=True)["Item"]
        self.assertIsNone(self.row(mapping["playerId"], "state"))
        self.assertIsNone(self.row(mapping["playerId"], "gem-wallet"))

    def test_development_accounts_keep_existing_wallet_layout(self):
        player, _, created = self.ns["load_or_create_state"]("development-identity")
        self.assertTrue(created)
        self.assertIsNotNone(self.row(player, "wallet"))
        self.assertIsNone(self.row(player, "gem-wallet"))


if __name__ == "__main__":
    unittest.main()
