"""Withdrawal guards exercised with actual DynamoDB conditions/atomic writes in Moto."""
import copy
from pathlib import Path
import sys
import unittest

import boto3
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(INFRA / "admin-api/src"))
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
from boss_ranking import BossRankingService, _score_key
from daily_login import DailyLoginService
from mail import MailAdminService
from service_control import _ddb_map
from validation import ApiError

PLAYER = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
REQUEST = "e09ad4e2-3d3d-4ee0-b86b-5d35395347d0"
ACTOR = {"sub": "admin", "username": "admin@example.com", "role": "admin"}
NOW = 1_780_000_000
MAIL = "1780000000-0123456789abcdef0123456789abcdef"
OPERATIONS = ("ranking", "daily-login", "send-mail", "cancel-mail")
WITHDRAWAL_KEY = {"pk": f"account-withdrawal#{PLAYER}", "sk": "state"}


class RecordingClient:
    def __init__(self, client):
        self.client = client
        self.transactions = []
        self.before_write = None
        self.failure = None

    def transact_write_items(self, **kwargs):
        self.transactions.append(copy.deepcopy(kwargs["TransactItems"]))
        identities = []
        for action in kwargs["TransactItems"]:
            operation = next(iter(action.values()))
            row = operation.get("Key") or operation["Item"]
            identities.append((operation["TableName"], str(row["pk"]), str(row["sk"])))
        assert len(identities) == len(set(identities)), "multiple operations on the same DynamoDB item"
        if self.before_write:
            self.before_write()
        try:
            return self.client.transact_write_items(**kwargs)
        except Exception as error:
            self.failure = error
            raise


class ActiveSeason:
    environment = "dev"
    def __init__(self, table):
        self.table = table

    def season(self, season_id):
        return self.table.get_item(Key={"pk": f"season#{season_id}", "sk": "state"}, ConsistentRead=True)["Item"]

    def check_active(self, row):
        if row["status"] != "ACTIVE":
            raise ApiError(409, "BOSS_SEASON_NOT_ACTIVE")

    def active(self, season_id):
        row = self.season(season_id)
        self.check_active(row)
        return row

    def guard(self, row):
        return {"ConditionCheck": {"TableName": self.table.name,
            "Key": _ddb_map({"pk": row["pk"], "sk": row["sk"]}),
            "ConditionExpression": "#status = :active",
            "ExpressionAttributeNames": {"#status": "status"},
            "ExpressionAttributeValues": _ddb_map({":active": "ACTIVE"})}}


@mock_aws
class AccountGuardTests(unittest.TestCase):
    def setUp(self):
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        self.tables = [resource.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")])
            for name in ("players", "audit", "seasons")]
        self.players, self.audit, self.seasons = self.tables
        self.raw_client = boto3.client("dynamodb", region_name="ap-northeast-2")

    def rows(self, table):
        return {(row["pk"], row["sk"]): row for row in table.scan(ConsistentRead=True)["Items"]}

    def withdrawal(self, status, epoch=7):
        self.players.put_item(Item={**WITHDRAWAL_KEY, "withdrawalStatus": status, "sessionEpoch": epoch})

    def arrange(self, operation, status=None):
        for table in self.tables:
            for pk, sk in self.rows(table):
                table.delete_item(Key={"pk": pk, "sk": sk})
        self.client = RecordingClient(self.raw_client)
        self.players.put_item(Item={"pk": f"player#{PLAYER}", "sk": "state", "playerId": PLAYER})
        self.seasons.put_item(Item={"pk": "season#season-01", "sk": "state", "seasonId": "season-01", "status": "ACTIVE"})
        if status:
            self.withdrawal(status)
        if operation == "ranking":
            rank = _score_key("season-01", PLAYER, 1500)
            row = {"playerId": PLAYER, "seasonId": "season-01", "score": 1500,
                   "rankKey": rank["sk"], "status": "ACTIVE", "version": 1}
            self.players.put_item(Item={"pk": f"player#{PLAYER}", "sk": "boss-rank#season-01", **row})
            self.players.put_item(Item={**rank, **row})
            service = BossRankingService(self.players, self.audit, self.client, clock=lambda: NOW,
                                         seasons=ActiveSeason(self.seasons))
            return lambda: service.change("season-01", PLAYER,
                {"requestId": REQUEST, "expectedVersion": 1, "score": 2500}, ACTOR)
        if operation == "daily-login":
            service = DailyLoginService(self.players, self.audit, self.client, clock=lambda: NOW)
            return lambda: service.update(PLAYER,
                {"requestId": REQUEST, "expectedVersion": 0, "nextDay": 2, "lastClaimDayKey": ""}, ACTOR)
        service = MailAdminService(self.players, self.audit, self.client, clock=lambda: NOW)
        if operation == "send-mail":
            return lambda: service.send({"requestId": REQUEST, "scope": "PLAYER", "playerId": PLAYER,
                "itemId": "gold", "quantity": 10, "expiresAt": NOW + 86400}, ACTOR)
        row = {"pk": f"player#{PLAYER}", "sk": f"mail#{MAIL}", "mailId": MAIL, "playerId": PLAYER,
               "scope": "PLAYER", "expiresAt": NOW + 86400}
        self.players.put_item(Item=row)
        index = {**row, "pk": "mail#admin", "mailExpiresAt": row["expiresAt"]}
        del index["expiresAt"]
        self.players.put_item(Item=index)
        return lambda: service.cancel(MAIL, {"requestId": REQUEST}, ACTOR)

    def test_active_and_legacy_accounts_commit_once_and_replay_without_another_write(self):
        for operation in OPERATIONS:
            for status in (None, "ACTIVE"):
                with self.subTest(operation=operation, status=status):
                    action = self.arrange(operation, status)
                    action()
                    self.assertEqual(len(self.client.transactions), 1)
                    self.assertEqual(len(self.rows(self.audit)), 2)  # event + idempotency ledger
                    committed = self.rows(self.players)
                    self.assertTrue(action()["replayed"])
                    self.assertEqual(len(self.client.transactions), 1)
                    self.assertEqual(self.rows(self.players), committed)

    def test_pending_and_deleting_accounts_are_rejected_before_any_transaction(self):
        for operation in OPERATIONS:
            for status in ("PENDING_DELETION", "DELETING"):
                with self.subTest(operation=operation, status=status):
                    action = self.arrange(operation, status)
                    before = self.rows(self.players)
                    with self.assertRaises(ApiError) as pending:
                        action()
                    self.assertEqual((pending.exception.status_code, pending.exception.code), (409, "ACCOUNT_WITHDRAWAL_PENDING"))
                    self.assertEqual(self.client.transactions, [])
                    self.assertEqual(self.rows(self.players), before)
                    self.assertEqual(self.rows(self.audit), {})

    def test_withdrawal_and_relogin_races_cancel_every_business_write_and_audit(self):
        for operation in OPERATIONS:
            for before_status, after_status in ((None, "PENDING_DELETION"), ("ACTIVE", "PENDING_DELETION"), ("ACTIVE", "ACTIVE")):
                with self.subTest(operation=operation, before=before_status, after=after_status):
                    action = self.arrange(operation, before_status)
                    before = self.rows(self.players)
                    before.pop((WITHDRAWAL_KEY["pk"], WITHDRAWAL_KEY["sk"]), None)
                    self.client.before_write = lambda: self.withdrawal(after_status, epoch=8)
                    with self.assertRaises(ApiError):
                        action()
                    self.assertEqual(len(self.client.transactions), 1)
                    self.assertIsNotNone(self.client.failure)
                    self.assertEqual(self.client.failure.response["Error"]["Code"], "TransactionCanceledException")
                    guard_index = next(i for i, entry in enumerate(self.client.transactions[0])
                        if entry.get("ConditionCheck", {}).get("Key") == _ddb_map(WITHDRAWAL_KEY))
                    self.assertEqual(self.client.failure.response["CancellationReasons"][guard_index]["Code"], "ConditionalCheckFailed")
                    after = self.rows(self.players)
                    changed_guard = after.pop((WITHDRAWAL_KEY["pk"], WITHDRAWAL_KEY["sk"]))
                    self.assertEqual(changed_guard["sessionEpoch"], 8)
                    self.assertEqual(after, before)
                    self.assertEqual(self.rows(self.audit), {})


if __name__ == "__main__":
    unittest.main()
