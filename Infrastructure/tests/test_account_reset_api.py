"""Exercise the real Lambda adapter and fresh bootstrap against isolated DynamoDB tables."""
import json
import os
import unittest
from unittest.mock import patch

import boto3
from moto import mock_aws
from test_player_progression import inline_source
from project_s_account_reset import AUTH_GUARD, PLAYER, WITHDRAWAL_GUARD


@mock_aws
class AccountResetApiTests(unittest.TestCase):
    def setUp(self):
        for guard in (PLAYER, AUTH_GUARD, WITHDRAWAL_GUARD):
            token = guard.set(None)
            self.addCleanup(guard.reset, token)
        self.env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2", TABLE_NAME="players",
            BOSS_SEASON_TABLE_NAME="bosses", SERVICE_CONTROL_TABLE_NAME="control",
            USER_DIRECTORY_TABLE_NAME="directory", EXPECTED_CLIENT_ENVIRONMENT="dev")
        self.env.start()
        self.addCleanup(self.env.stop)
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        for name, keys in (("players", ("pk", "sk")), ("bosses", ("pk", "sk")), ("directory", ("playerId",))):
            resource.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
                KeySchema=[{"AttributeName": key, "KeyType": "HASH" if i == 0 else "RANGE"} for i, key in enumerate(keys)],
                AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in keys])
        self.ns = {}
        exec(compile(inline_source(), "guest-api", "exec"), self.ns)
        self.ns["read_service_control"] = lambda: {"mode": "OPEN"}
        self.ns["public_service_control"] = lambda *_: {"access": "ALLOWED"}
        self.ns["client_metadata_from_event"] = lambda _: dict(platform="EDITOR", version="1.0.0", build=1,
            environment="dev", deviceModel="test", region="ap-northeast-2")
        self.ns["emit_api_metrics"] = lambda *_: None

    def request(self, path, identity, body=None):
        event = {"resource": path, "httpMethod": "GET" if body is None else "POST",
                 "requestContext": {"identity": {"cognitoIdentityId": identity}}}
        if body is not None: event["body"] = json.dumps(body)
        response = self.ns["lambda_handler"](event, None)
        return response["statusCode"], json.loads(response["body"])

    def reset(self, identity, player_id):
        import uuid
        body = {"requestId": str(uuid.uuid4()), "playerId": player_id}
        for _ in range(50):
            status, reply = self.request("/account-reset", identity, body)
            self.assertEqual(status, 200, reply)
            if reply["completed"]: return body, reply
        self.fail("reset did not complete")

    def test_reset_retires_old_identity_and_next_guest_gets_new_player_id(self):
        status, first = self.request("/bootstrap", "old-guest")
        self.assertEqual(status, 200, first)
        self.assertEqual(first["state"]["profile"]["displayName"], "Player#A000")
        self.assertTrue(first["capabilities"]["accountReset"])
        player_id = first["state"]["playerId"]
        body, reply = self.reset("old-guest", player_id)
        self.assertEqual(self.request("/account-reset", "old-guest", body), (200, reply))
        status, blocked = self.request("/bootstrap", "old-guest")
        self.assertEqual((status, blocked["error"]), (403, "ACCOUNT_RETIRED"))
        status, fresh = self.request("/bootstrap", "new-guest")
        self.assertEqual(status, 200, fresh)
        self.assertNotEqual(fresh["state"]["playerId"], player_id)
        self.assertTrue(fresh["created"])
        self.assertEqual(fresh["state"]["profile"]["displayName"], "Player#A001")
        self.assertEqual(fresh["economySnapshot"]["wallet"]["gold"], 0)
        self.assertEqual(fresh["economySnapshot"]["wallet"]["gem"], 0)

    def test_bootstrap_that_passed_early_check_cannot_recreate_retired_identity(self):
        _, first = self.request("/bootstrap", "old-guest")
        self.reset("old-guest", first["state"]["playerId"])
        PLAYER.set(None)
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["load_or_create_state"]("old-guest")
        self.assertEqual(caught.exception.code, "ACCOUNT_RETIRED")

    def test_reset_requires_identity_and_never_takes_player_id_as_authority(self):
        _, first = self.request("/bootstrap", "owner")
        import uuid
        payload = {"requestId": str(uuid.uuid4()), "playerId": first["state"]["playerId"]}
        self.assertEqual(self.request("/account-reset", None, payload)[0], 401)
        self.assertEqual(self.request("/account-reset", "other", payload)[0], 409)
        self.assertEqual(self.request("/bootstrap", "owner")[1]["state"]["playerId"], payload["playerId"])
