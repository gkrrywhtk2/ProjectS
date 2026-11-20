"""Exercise optional guard injection only; no game route enables this prototype."""
from contextvars import copy_context
import sys
import unittest
from pathlib import Path
from unittest.mock import Mock, patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "prototypes"))
from project_s_economy_fence import Fence, LEGACY, PREVIEW, fence_key, writer_condition
from project_s_account_reset import (AUTH_GUARD, ECONOMY_WRITE_FENCE, PLAYER, WITHDRAWAL_GUARD,
                                     EconomyFenceContext, GuardedDynamo, GuardedTable, encoded)


@mock_aws
class GuardedEconomyWriteTests(unittest.TestCase):
    def setUp(self):
        for guard in (AUTH_GUARD, ECONOMY_WRITE_FENCE, PLAYER, WITHDRAWAL_GUARD):
            token = guard.set(None)
            self.addCleanup(guard.reset, token)
        self.resource = boto3.resource("dynamodb", region_name="us-east-1")
        self.client = boto3.client("dynamodb", region_name="us-east-1")
        self.table = self.resource.create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"}, {"AttributeName": "sk", "AttributeType": "S"}])
        self.player = "player-1"
        self.wallet = {"pk": "player#" + self.player, "sk": "wallet"}
        self.table.put_item(Item={**self.wallet, "gem": 500})
        self.guarded = GuardedDynamo(self.client, self.table.name)
        self.guarded_table = GuardedTable(self.table, self.guarded)

    def context(self, mode=LEGACY, epoch=0, allowed=LEGACY, player_id=None):
        return EconomyFenceContext(player_id or self.player, Fence(mode, epoch), allowed, writer_condition)

    def update(self, gem=400):
        return {"Update": {"TableName": self.table.name, "Key": encoded(self.wallet),
            "UpdateExpression": "SET gem = :gem", "ExpressionAttributeValues": encoded({":gem": gem})}}

    def assert_code(self, code, callback):
        with self.assertRaises(ClientError) as caught:
            callback()
        self.assertEqual(caught.exception.response["Error"]["Code"], code)

    def test_default_disabled_preserves_unbound_and_bound_writes(self):
        self.guarded_table.update_item(Key=self.wallet, UpdateExpression="SET gem = :g", ExpressionAttributeValues={":g": 499})
        PLAYER.set(self.player)
        self.guarded.transact_write_items(TransactItems=[self.update()])
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_atomic_fence_blocks_stale_writer_after_mode_change(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        # Context was captured from the old server state; a concurrent mode
        # change appears before the writer's actual transaction.
        self.table.put_item(Item={**fence_key(self.player), "mode": PREVIEW, "epoch": 1})
        self.assert_code("TransactionCanceledException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_transition_immediately_before_transaction_blocks_preexisting_request(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        original = self.client.transact_write_items

        def change_mode_then_commit(**kwargs):
            self.table.put_item(Item={**fence_key(self.player), "mode": PREVIEW, "epoch": 1})
            return original(**kwargs)

        with patch.object(self.client, "transact_write_items", side_effect=change_mode_then_commit):
            self.assert_code("TransactionCanceledException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_preview_writer_passes_matching_epoch_and_fails_after_refence(self):
        self.table.put_item(Item={**fence_key(self.player), "mode": PREVIEW, "epoch": 1})
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context(PREVIEW, 1, PREVIEW))
        self.guarded.transact_write_items(TransactItems=[self.update()])
        self.table.update_item(Key=fence_key(self.player), UpdateExpression="SET #e = :e",
            ExpressionAttributeNames={"#e": "epoch"}, ExpressionAttributeValues={":e": 2})
        self.assert_code("TransactionCanceledException", lambda: self.guarded.transact_write_items(TransactItems=[self.update(300)]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_guarded_table_rejects_stale_fence_and_preserves_conditional_error(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        self.assert_code("ConditionalCheckFailedException", lambda: self.guarded_table.put_item(
            Item={**self.wallet, "gem": 0}, ConditionExpression="attribute_not_exists(pk)"))
        self.table.put_item(Item={**fence_key(self.player), "mode": PREVIEW, "epoch": 1})
        self.assert_code("TransactionCanceledException", lambda: self.guarded_table.update_item(
            Key=self.wallet, UpdateExpression="SET gem = :g", ExpressionAttributeValues={":g": 0}))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_identical_existing_check_is_deduplicated(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        check = writer_condition(self.table.name, self.player, Fence(LEGACY, 0), allowed_mode=LEGACY)
        self.guarded.transact_write_items(TransactItems=[self.update(), check])
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_existing_auth_guard_on_same_key_is_deduplicated_or_rejected(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        AUTH_GUARD.set((fence_key(self.player), "attribute_not_exists(pk)", None))
        self.guarded.transact_write_items(TransactItems=[self.update()])
        AUTH_GUARD.set((fence_key(self.player), "attribute_exists(pk)", None))
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update(0)]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_fence_key_mutation_or_different_guard_rejected_before_write(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fence = encoded(fence_key(self.player))
        bad_put = {"Put": {"TableName": self.table.name, "Item": {**fence, **encoded({"mode": PREVIEW, "epoch": 1})}}}
        for action in (bad_put, {"Delete": {"TableName": self.table.name, "Key": fence}},
                       {"ConditionCheck": {"TableName": self.table.name, "Key": fence,
                                           "ConditionExpression": "attribute_exists(pk)"}}):
            self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update(), action]))
        self.assertNotIn("Item", self.table.get_item(Key=fence_key(self.player)))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_fence_context_without_player_and_wrong_mode_fail_closed(self):
        ECONOMY_WRITE_FENCE.set(self.context())
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        self.assert_code("ValidationException", lambda: self.guarded_table.update_item(Key=self.wallet,
            UpdateExpression="SET gem = :g", ExpressionAttributeValues={":g": 0}))
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context(PREVIEW, 1, LEGACY))
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        ECONOMY_WRITE_FENCE.set(self.context(player_id="other-player"))
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_transaction_action_limit_and_identical_guard_inclusion(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        wrapped = GuardedDynamo(fake, self.table.name)
        # The fake records transaction structure, avoiding unrelated DynamoDB
        # semantics; 98 caller actions plus retirement and fence are 100.
        items = [{"Put": {"TableName": self.table.name, "Item": encoded({"pk": "player#" + self.player, "sk": str(i)})}} for i in range(99)]
        wrapped.transact_write_items(TransactItems=items[:98])
        self.assertEqual(len(fake.transact_write_items.call_args.kwargs["TransactItems"]), 100)
        fake.reset_mock()
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=items))
        fake.transact_write_items.assert_not_called()

        AUTH_GUARD.set(({"pk": "identity#user", "sk": "mapping"}, "attribute_exists(pk)", None))
        wrapped.transact_write_items(TransactItems=items[:97])
        self.assertEqual(len(fake.transact_write_items.call_args.kwargs["TransactItems"]), 100)
        fake.reset_mock()
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=items[:98]))
        fake.transact_write_items.assert_not_called()

    def test_injected_factory_cannot_target_another_player_or_table(self):
        PLAYER.set(self.player)
        def bad_factory(table, player, expected, *, allowed_mode):
            return writer_condition(table, "other-player", expected, allowed_mode=allowed_mode)
        ECONOMY_WRITE_FENCE.set(EconomyFenceContext(self.player, Fence(LEGACY, 0), LEGACY, bad_factory))
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update()]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)

    def test_context_token_reset_and_context_copy_are_isolated(self):
        PLAYER.set(self.player)
        token = ECONOMY_WRITE_FENCE.set(self.context())
        other_context = copy_context()
        ECONOMY_WRITE_FENCE.reset(token)
        self.assertIsNone(ECONOMY_WRITE_FENCE.get())
        self.assertIsNotNone(other_context.run(ECONOMY_WRITE_FENCE.get))
        self.guarded.transact_write_items(TransactItems=[self.update()])

    def test_raw_client_bypasses_this_optional_wrapper(self):
        # Explicit proof of the remaining integration gap; never enable mode
        # transitions until raw writers and workers are fenced separately.
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        self.table.put_item(Item={**fence_key(self.player), "mode": PREVIEW, "epoch": 1})
        self.client.transact_write_items(TransactItems=[self.update()])
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_other_player_keys_rejected_for_all_actions_and_checks(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        other = {"pk": "player#player-2", "sk": "wallet"}
        self.table.put_item(Item={**other, "gem": 900})
        for kind in ("Put", "Update", "Delete", "ConditionCheck"):
            body = {"TableName": self.table.name}
            if kind == "Put": body["Item"] = encoded({**other, "gem": 1})
            else: body["Key"] = encoded(other)
            if kind == "Update":
                body.update(UpdateExpression="SET gem = :g", ExpressionAttributeValues=encoded({":g": 1}))
            if kind == "ConditionCheck": body["ConditionExpression"] = "attribute_exists(pk)"
            self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(
                TransactItems=[self.update(), {kind: body}]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 500)
        self.assertEqual(self.table.get_item(Key=other)["Item"]["gem"], 900)

    def test_guarded_table_other_player_write_is_rejected(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        self.assert_code("ValidationException", lambda: self.guarded_table.put_item(
            Item={"pk": "player#player-2", "sk": "wallet", "gem": 0}))
        self.assertNotIn("Item", self.table.get_item(Key={"pk": "player#player-2", "sk": "wallet"}))

    def test_foreign_boss_namespace_and_opaque_shared_rows_are_rejected(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        for pk, sk in (("PLAYER#player-2", "RUN#x"), ("boss#season", "score#000000#player-2"),
                       ("identity#someone", "mapping"), ("mail#admin", "mail#x")):
            self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(
                TransactItems=[{"ConditionCheck": {"TableName": "shared", "Key": encoded({"pk": pk, "sk": sk}),
                                                    "ConditionExpression": "attribute_exists(pk)"}}]))

    def test_own_boss_partition_allowed_but_mismatched_item_owner_rejected(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        wrapped = GuardedDynamo(fake, self.table.name, boss_player_table_name="bosses")
        owned = {"pk": "PLAYER#" + self.player, "sk": "RUN#1", "playerId": self.player}
        wrapped.transact_write_items(TransactItems=[{"Put": {"TableName": "bosses", "Item": encoded(owned)}}])
        self.assertEqual(fake.transact_write_items.call_count, 1)
        owned["playerId"] = "player-2"
        fake.reset_mock()
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(
            TransactItems=[{"Put": {"TableName": "bosses", "Item": encoded(owned)}}]))
        fake.transact_write_items.assert_not_called()

        # A pk-looking non-key attribute on an unrelated table cannot prove
        # the true partition belongs to this player.
        fake.reset_mock()
        owned["playerId"] = self.player
        owned["actualKey"] = "another-owner"
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(
            TransactItems=[{"Put": {"TableName": "unrelated", "Item": encoded(owned)}}]))
        fake.transact_write_items.assert_not_called()

    def test_directory_requires_explicit_table_and_allows_only_own_player(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        action = {"Put": {"TableName": "directory", "Item": encoded({"playerId": self.player, "displayName": "A"})}}
        self.assert_code("ValidationException", lambda: GuardedDynamo(fake, self.table.name).transact_write_items(TransactItems=[action]))
        wrapped = GuardedDynamo(fake, self.table.name, player_directory_table_name="directory")
        wrapped.transact_write_items(TransactItems=[action])
        self.assertEqual(fake.transact_write_items.call_count, 1)
        for player in ("player-2", "__META__"):
            fake.reset_mock()
            other = {"Delete": {"TableName": "directory", "Key": encoded({"playerId": player})}}
            self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=[other]))
            fake.transact_write_items.assert_not_called()
        # An arbitrary table containing a playerId attribute is not the directory.
        fake.reset_mock()
        action["Put"]["TableName"] = "unrelated"
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=[action]))
        fake.transact_write_items.assert_not_called()

    def test_trusted_internal_identity_guard_is_kept_but_foreign_player_guard_rejected(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        self.table.put_item(Item={"pk": "identity#my-identity", "sk": "mapping", "playerId": self.player})
        AUTH_GUARD.set(({"pk": "identity#my-identity", "sk": "mapping"}, "attribute_exists(pk)", None))
        self.guarded.transact_write_items(TransactItems=[self.update()])
        # A trusted guard using a recognizable other-player key still fails closed.
        AUTH_GUARD.set(({"pk": "player#player-2", "sk": "state"}, "attribute_exists(pk)", None))
        self.assert_code("ValidationException", lambda: self.guarded.transact_write_items(TransactItems=[self.update(0)]))
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_default_disabled_keeps_existing_cross_player_operations(self):
        PLAYER.set(self.player)
        # The isolated preview restrictions do not apply until explicitly bound.
        other = {"pk": "player#player-2", "sk": "wallet", "gem": 900}
        self.guarded.transact_write_items(TransactItems=[{"Put": {"TableName": self.table.name, "Item": encoded(other)}}])
        self.assertEqual(self.table.get_item(Key={"pk": other["pk"], "sk": other["sk"]})["Item"]["gem"], 900)

    def test_configured_table_requires_exact_identity_not_other_account_arn(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        wrapped = GuardedDynamo(fake, "players", boss_player_table_name="bosses", player_directory_table_name="directory")
        for name, key in (("players", {"pk": "player#" + self.player, "sk": "wallet"}),
                          ("bosses", {"pk": "PLAYER#" + self.player, "sk": "RUN#1"}),
                          ("directory", {"playerId": self.player})):
            arn = "arn:aws:dynamodb:us-east-1:999999999999:table/" + name
            action = {"Delete": {"TableName": arn, "Key": encoded(key)}}
            self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=[action]))
            fake.transact_write_items.assert_not_called()

    def test_arn_configured_table_rejects_name_alias_but_allows_exact_arn(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        arn = "arn:aws:dynamodb:us-east-1:111111111111:table/players"
        wrapped = GuardedDynamo(fake, arn)
        key = encoded(self.wallet)
        action = {"Delete": {"TableName": "players", "Key": key}}
        self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=[action]))
        fake.transact_write_items.assert_not_called()
        action["Delete"]["TableName"] = arn
        wrapped.transact_write_items(TransactItems=[action])
        self.assertEqual(fake.transact_write_items.call_count, 1)

    def test_withdrawal_guard_only_accepts_bound_player_exact_table_and_state_key(self):
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        fake = Mock()
        wrapped = GuardedDynamo(fake, self.table.name)
        def withdrawal(player, *, table="players", sk="state"):
            return {"ConditionCheck": {"TableName": table, "Key": encoded({"pk": "account-withdrawal#" + player, "sk": sk}),
                                       "ConditionExpression": "attribute_not_exists(withdrawalStatus)"}}
        WITHDRAWAL_GUARD.set(withdrawal(self.player))
        wrapped.transact_write_items(TransactItems=[self.update()])
        self.assertEqual(fake.transact_write_items.call_count, 1)
        variants = (withdrawal("player-2"), withdrawal(self.player, sk="other"),
                    withdrawal(self.player, table="arn:aws:dynamodb:us-east-1:999999999999:table/players"),
                    {"Delete": {"TableName": "players", "Key": encoded({"pk": "account-withdrawal#" + self.player, "sk": "state"})}},
                    {})
        for guard in variants:
            fake.reset_mock()
            WITHDRAWAL_GUARD.set(guard)
            self.assert_code("ValidationException", lambda: wrapped.transact_write_items(TransactItems=[self.update()]))
            fake.transact_write_items.assert_not_called()

    def test_auth_guard_opaque_identity_is_trusted_and_not_bound_to_player_by_fence(self):
        # Documents a missing integration: the guard only checks an opaque
        # session condition. Provider authorization must prove the identity
        # belongs to PLAYER before this optional fence may ever be enabled.
        PLAYER.set(self.player)
        ECONOMY_WRITE_FENCE.set(self.context())
        self.table.put_item(Item={"pk": "identity#other", "sk": "mapping", "playerId": "player-2"})
        AUTH_GUARD.set(({"pk": "identity#other", "sk": "mapping"}, "attribute_exists(pk)", None))
        self.guarded.transact_write_items(TransactItems=[self.update()])
        self.assertEqual(self.table.get_item(Key=self.wallet)["Item"]["gem"], 400)

    def test_disabled_fence_does_not_change_withdrawal_or_table_alias_behavior(self):
        PLAYER.set(self.player)
        fake = Mock()
        wrapped = GuardedDynamo(fake, "players")
        other_withdrawal = {"ConditionCheck": {"TableName": "players",
            "Key": encoded({"pk": "account-withdrawal#player-2", "sk": "state"}),
            "ConditionExpression": "attribute_exists(pk)"}}
        WITHDRAWAL_GUARD.set(other_withdrawal)
        arn = "arn:aws:dynamodb:us-east-1:999999999999:table/players"
        action = {"Delete": {"TableName": arn, "Key": encoded(self.wallet)}}
        wrapped.transact_write_items(TransactItems=[action])
        items = fake.transact_write_items.call_args.kwargs["TransactItems"]
        self.assertEqual(items[0], action)
        self.assertEqual(items[-1], other_withdrawal)
