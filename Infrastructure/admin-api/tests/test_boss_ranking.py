import pathlib
import sys
import unittest
from unittest.mock import patch
from boto3.dynamodb.types import TypeDeserializer


sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "src"))
from boss_ranking import BossRankingService, _score_key
from validation import ApiError


PLAYER = "00000000-0000-0000-0000-000000000001"
ACTOR = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}


class FakeTable:
    def __init__(self, name, rows):
        self.name = name
        self.rows = rows

    def get_item(self, Key, **_kwargs):
        item = self.rows.get((Key["pk"], Key["sk"]))
        return {"Item": dict(item)} if item else {}

    def query(self, **kwargs):
        pk = kwargs["ExpressionAttributeValues"][":pk"]
        rows = sorted((dict(row) for row in self.rows.values() if row["pk"] == pk),
                      key=lambda row: row["sk"])
        start = kwargs.get("ExclusiveStartKey")
        if start:
            rows = [row for row in rows if row["sk"] > start["sk"]]
        page = rows[:kwargs["Limit"]]
        result = {"Items": page}
        if len(rows) > len(page):
            result["LastEvaluatedKey"] = {"pk": pk, "sk": page[-1]["sk"]}
        return result


class FakeDynamo:
    def __init__(self, tables):
        self.tables = tables

    def transact_write_items(self, TransactItems):
        for action in TransactItems:
            if "ConditionCheck" in action:
                guard = action["ConditionCheck"]
                if guard["TableName"] == "seasons":
                    assert guard["ExpressionAttributeValues"][":active"] == "ACTIVE"
                else:
                    # account_guard uses the real DynamoDB wire format even while ranking puts are patched.
                    key = {name: TypeDeserializer().deserialize(value) for name, value in guard["Key"].items()}
                    assert guard["TableName"] == "players"
                    assert key == {"pk": f"account-withdrawal#{PLAYER}", "sk": "state"}
                    assert guard["ConditionExpression"] == "attribute_not_exists(pk)"
                    assert (key["pk"], key["sk"]) not in self.tables["players"].rows
                continue
            operation = action.get("Put") or action.get("Delete")
            table = self.tables[operation["TableName"]]
            row = operation.get("Item")
            key = (row["pk"], row["sk"]) if row else (
                operation["Key"]["pk"], operation["Key"]["sk"])
            old = table.rows.get(key)
            condition = operation.get("ConditionExpression", "")
            if "#version" in condition:
                assert old and old["version"] == operation["ExpressionAttributeValues"][":version"]
                assert old["status"] == operation["ExpressionAttributeValues"][":status"]
            elif condition == "attribute_exists(pk)":
                assert old
            elif condition == "attribute_not_exists(pk)":
                assert old is None
        for action in TransactItems:
            if "ConditionCheck" in action:
                continue
            operation = action.get("Put") or action.get("Delete")
            table = self.tables[operation["TableName"]]
            if "Put" in action:
                row = operation["Item"]
                table.rows[(row["pk"], row["sk"])] = dict(row)
            else:
                key = operation["Key"]
                table.rows.pop((key["pk"], key["sk"]), None)


class FakeSeasons:
    environment = "dev"
    def season(self, season_id):
        return {"seasonId": season_id, "status": "ACTIVE", "version": 1}

    def check_active(self, season):
        assert season["status"] == "ACTIVE"

    def guard(self, season):
        return {"ConditionCheck": {"TableName": "seasons", "Key": {"pk": "SEASON#" + season["seasonId"], "sk": "META"},
                                   "ExpressionAttributeValues": {":active": "ACTIVE"}}}


class BossRankingTests(unittest.TestCase):
    def setUp(self):
        self.rows = {}
        self.audit_rows = {}
        self.players = FakeTable("players", self.rows)
        self.audit = FakeTable("audit", self.audit_rows)
        self.service = BossRankingService(self.players, self.audit,
            FakeDynamo({"players": self.players, "audit": self.audit}), clock=lambda: 1000, seasons=FakeSeasons())
        self.patch_map = patch("boss_ranking._ddb_map", side_effect=lambda value: value)
        self.patch_map.start()
        self.addCleanup(self.patch_map.stop)
        rank_key = _score_key("season-01", PLAYER, 1500)
        self.rows[(f"player#{PLAYER}", "boss-rank#season-01")] = {
            "pk": f"player#{PLAYER}", "sk": "boss-rank#season-01",
            "playerId": PLAYER, "seasonId": "season-01", "score": 1500,
            "rankKey": rank_key["sk"], "status": "ACTIVE", "version": 1,
            "displayName": "Knight", "languageCode": "ko", "profileIconId": "3",
            "updatedAt": 900,
        }
        self.rows[(rank_key["pk"], rank_key["sk"])] = {
            **rank_key, "playerId": PLAYER, "score": 1500,
            "displayName": "Knight", "languageCode": "ko", "profileIconId": "3",
            "status": "ACTIVE", "version": 1, "updatedAt": 900,
        }

    @staticmethod
    def payload(version, **changes):
        return {"requestId": "00000000-0000-0000-0000-000000000099",
                "expectedVersion": version, "reason": "비정상 점수 운영자 검토", **changes}

    def test_score_edit_reorders_and_replays_without_duplicate_audit(self):
        result = self.service.change("season-01", PLAYER, self.payload(1, score=2500), ACTOR)
        self.assertEqual(result["entry"]["score"], 2500)
        self.assertEqual(result["entry"]["version"], 2)
        self.assertEqual(self.service.list_entries("season-01", 50)["items"][0]["score"], 2500)
        replay = self.service.change("season-01", PLAYER, self.payload(1, score=2500), ACTOR)
        self.assertTrue(replay["replayed"])
        events = [key for key in self.audit_rows if key[0] == "GLOBAL"]
        self.assertEqual(len(events), 1)
        self.assertEqual(self.audit_rows[events[0]]["eventType"], "BOSS_RANKING_SCORE_EDITED")

    def test_removal_keeps_player_record_and_restore_is_explicit(self):
        removed = self.service.change("season-01", PLAYER, self.payload(1), ACTOR, remove=True)
        self.assertEqual(removed["entry"]["status"], "REMOVED")
        self.assertEqual(self.service.list_entries("season-01", 50)["items"], [])
        self.assertEqual(self.service.get_entry("season-01", PLAYER)["entry"]["status"], "REMOVED")
        restored = self.service.change("season-01", PLAYER,
            {**self.payload(2, score=800), "requestId": "00000000-0000-0000-0000-000000000098"}, ACTOR)
        self.assertEqual(restored["entry"]["status"], "ACTIVE")
        self.assertEqual(self.service.list_entries("season-01", 50)["items"][0]["score"], 800)

    def test_admin_only_and_optimistic_version(self):
        with self.assertRaises(ApiError) as forbidden:
            self.service.change("season-01", PLAYER, self.payload(1, score=2000),
                                {**ACTOR, "role": "operator"})
        self.assertEqual(forbidden.exception.status_code, 403)
        with self.assertRaises(ApiError) as stale:
            self.service.change("season-01", PLAYER, self.payload(2, score=2000), ACTOR)
        self.assertEqual(stale.exception.status_code, 409)

    def test_rank_order_and_pagination(self):
        second_id = "00000000-0000-0000-0000-000000000002"
        second_key = _score_key("season-01", second_id, 2000)
        self.rows[(second_key["pk"], second_key["sk"])] = {
            **second_key, "playerId": second_id, "score": 2000,
            "displayName": "Mage", "languageCode": "ja", "profileIconId": "2",
        }
        first_page = self.service.list_entries("season-01", 1)
        self.assertEqual(first_page["items"][0]["playerId"], second_id)
        second_page = self.service.list_entries("season-01", 1, first_page["nextCursor"])
        self.assertEqual(second_page["items"][0]["rank"], 2)
        self.assertEqual(second_page["items"][0]["playerId"], PLAYER)


if __name__ == "__main__":
    unittest.main()
