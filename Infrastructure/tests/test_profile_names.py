"""Sequential default names through the real guest API and DynamoDB transactions."""
import copy
from contextvars import copy_context
import json
import os
import unittest
from unittest.mock import patch
import uuid

import boto3
from moto import mock_aws

from test_player_progression import inline_source
from project_s_account_reset import AUTH_GUARD, PLAYER, WITHDRAWAL_GUARD


@mock_aws
class ProfileNameTests(unittest.TestCase):
    def setUp(self):
        for guard in (PLAYER, AUTH_GUARD, WITHDRAWAL_GUARD):
            token = guard.set(None)
            self.addCleanup(guard.reset, token)
        environment = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2",
            TABLE_NAME="players", BOSS_SEASON_TABLE_NAME="bosses",
            SERVICE_CONTROL_TABLE_NAME="control", USER_DIRECTORY_TABLE_NAME="directory",
            EXPECTED_CLIENT_ENVIRONMENT="dev")
        environment.start()
        self.addCleanup(environment.stop)
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        for name, keys in (("players", ("pk", "sk")), ("directory", ("playerId",))):
            resource.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
                KeySchema=[{"AttributeName": key, "KeyType": "HASH" if i == 0 else "RANGE"}
                           for i, key in enumerate(keys)],
                AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in keys])
        self.table = resource.Table("players")
        self.directory = resource.Table("directory")
        self.ns = {}
        exec(compile(inline_source(), "guest-api", "exec"), self.ns)
        self.ns["read_service_control"] = lambda: {"mode": "OPEN"}
        self.ns["public_service_control"] = lambda *_: {"access": "ALLOWED"}
        self.ns["client_metadata_from_event"] = lambda _: dict(platform="EDITOR", version="1.0.0",
            build=1, environment="dev", deviceModel="test", region="ap-northeast-2")
        self.ns["emit_api_metrics"] = lambda *_: None

    def request(self, identity, path="/bootstrap"):
        response = self.ns["lambda_handler"]({"resource": path, "httpMethod": "GET",
            "requestContext": {"identity": {"cognitoIdentityId": identity}}}, None)
        body = json.loads(response["body"])
        self.assertEqual(response["statusCode"], 200, body)
        return body

    def counter(self):
        return self.table.get_item(Key=self.ns["PROFILE_NAME_SEQUENCE_KEY"],
                                   ConsistentRead=True).get("Item")

    def seed_counter(self, value):
        self.table.put_item(Item={**self.ns["PROFILE_NAME_SEQUENCE_KEY"], "nextValue": value})

    @staticmethod
    def creates_state(transaction):
        return any(item.get("Put", {}).get("Item", {}).get("sk") == {"S": "state"}
                   for item in transaction["TransactItems"])

    def test_first_accounts_fill_sequence_and_all_profile_projections(self):
        for index in range(3):
            with self.subTest(index=index):
                identity = "guest-" + str(index)
                bootstrap = self.request(identity)
                expected = f"Player#A{index:03d}"
                self.assertTrue(bootstrap["created"])
                self.assertEqual(bootstrap["state"]["profile"]["displayName"], expected)
                self.assertEqual(bootstrap["economySnapshot"]["profileState"]["profile"]["displayName"], expected)
                self.assertEqual(self.request(identity, "/profile")["state"]["profile"]["displayName"], expected)
                self.assertEqual(self.request(identity, "/economy")["profileState"]["profile"]["displayName"], expected)
                directory = self.directory.get_item(Key={"playerId": bootstrap["state"]["playerId"]})["Item"]
                self.assertEqual(directory["displayName"], expected)
                self.assertEqual(directory["displayNameNormalized"], expected.casefold())
        self.assertEqual(self.counter()["nextValue"], 3)
        self.assertEqual(self.ns["DEFAULT_PROFILE"]["displayName"], "Player")

    def test_a999_rolls_into_b000(self):
        self.seed_counter(998)
        names = [self.request("guest-" + str(i))["state"]["profile"]["displayName"] for i in range(4)]
        self.assertEqual(names, ["Player#A998", "Player#A999", "Player#B000", "Player#B001"])
        self.assertEqual(self.counter()["nextValue"], 1002)

    def test_z999_wraps_to_a000_without_resetting_persisted_counter(self):
        self.seed_counter(25999)
        names = [self.request("guest-" + str(i))["state"]["profile"]["displayName"] for i in range(3)]
        self.assertEqual(names, ["Player#Z999", "Player#A000", "Player#A001"])
        self.assertEqual(self.counter()["nextValue"], 26002)

    def test_a_later_cycle_also_wraps(self):
        self.seed_counter(51999)
        self.assertEqual(self.request("last")["state"]["profile"]["displayName"], "Player#Z999")
        self.assertEqual(self.request("first")["state"]["profile"]["displayName"], "Player#A000")

    def test_reconnect_and_lost_bootstrap_reply_keep_name_and_number(self):
        first = self.request("returning")
        second = self.request("returning")
        self.assertFalse(second["created"])
        self.assertEqual(second["state"]["playerId"], first["state"]["playerId"])
        self.assertEqual(second["state"]["profile"]["displayName"], "Player#A000")
        self.assertEqual(self.counter()["nextValue"], 1)
        self.assertEqual(self.request("next")["state"]["profile"]["displayName"], "Player#A001")

    def test_legacy_and_custom_names_do_not_allocate_or_change(self):
        for index, name in enumerate(("Player", "My chosen name", "Player#Z999")):
            identity, player = "existing-" + str(index), str(uuid.uuid4())
            self.table.put_item(Item={"pk": "identity#" + identity, "sk": "mapping", "playerId": player})
            self.table.put_item(Item={"pk": "player#" + player, "sk": "state", "playerId": player,
                "schemaVersion": 1, "version": 5, "profile": {**self.ns["DEFAULT_PROFILE"], "displayName": name}})
            bootstrap = self.request(identity)
            self.assertFalse(bootstrap["created"])
            self.assertEqual(bootstrap["state"]["profile"]["displayName"], name)
        self.assertIsNone(self.counter())
        self.assertEqual(self.request("new")["state"]["profile"]["displayName"], "Player#A000")

    def test_interleaved_new_accounts_retry_counter_conflict_without_gaps(self):
        original = self.ns["DYNAMODB"].transact_write_items
        winner = []

        def commit(**kwargs):
            if not winner and self.creates_state(kwargs):
                winner.append(None)
                winner[0] = copy_context().run(self.request, "competing")
            return original(**kwargs)

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=commit):
            retried = self.request("first")
        self.assertEqual(winner[0]["state"]["profile"]["displayName"], "Player#A000")
        self.assertEqual(retried["state"]["profile"]["displayName"], "Player#A001")
        self.assertTrue(retried["created"])
        self.assertEqual(self.counter()["nextValue"], 2)

    def test_duplicate_first_login_commits_one_name(self):
        original = self.ns["DYNAMODB"].transact_write_items
        winner = []

        def commit(**kwargs):
            if not winner and self.creates_state(kwargs):
                winner.append(None)
                winner[0] = copy_context().run(self.request, "same-guest")
            return original(**kwargs)

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=commit):
            duplicate = self.request("same-guest")
        self.assertEqual(duplicate["state"]["playerId"], winner[0]["state"]["playerId"])
        self.assertEqual(duplicate["state"]["profile"]["displayName"], "Player#A000")
        self.assertFalse(duplicate["created"])
        self.assertEqual(self.counter()["nextValue"], 1)

    def test_failed_initial_state_rolls_back_number_and_all_aggregates(self):
        original = self.ns["DYNAMODB"].transact_write_items

        def fail_aggregate(**kwargs):
            if self.creates_state(kwargs):
                kwargs = copy.deepcopy(kwargs)
                for action in kwargs["TransactItems"]:
                    if action.get("Put", {}).get("Item", {}).get("sk") == {"S": "hero-state"}:
                        action["Put"]["ConditionExpression"] = "attribute_exists(pk)"
            return original(**kwargs)

        with patch.object(self.ns["DYNAMODB"], "transact_write_items", side_effect=fail_aggregate):
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["load_or_create_state"]("retry-after-failure")
            self.assertEqual(error.exception.code, "RETRY_LATER")
        self.assertIsNone(self.counter())
        mapping = self.table.get_item(Key={"pk": "identity#retry-after-failure", "sk": "mapping"})["Item"]
        rows = self.table.query(KeyConditionExpression="pk = :pk",
            ExpressionAttributeValues={":pk": "player#" + mapping["playerId"]})["Items"]
        self.assertEqual(rows, [])
        self.assertEqual(self.request("retry-after-failure")["state"]["profile"]["displayName"], "Player#A000")
        self.assertEqual(self.counter()["nextValue"], 1)

    def test_read_only_lookup_never_consumes_a_number(self):
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["load_or_create_state"]("read-only", allow_create=False, allow_repairs=False)
        self.assertEqual(error.exception.code, "PLAYER_STATE_NOT_FOUND")
        self.assertIsNone(self.counter())


if __name__ == "__main__":
    unittest.main()
