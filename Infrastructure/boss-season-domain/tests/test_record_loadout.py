"""Record-time hero/skill snapshots stay paired with the accepted best score."""
import copy
import json
from pathlib import Path
import sys
import unittest
import uuid
from unittest.mock import patch

import boto3
from moto import mock_aws

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
sys.path.insert(0, str(ROOT / "admin-api/src"))
from boss_ranking import BossRankingService
from project_s_boss.domain import BossError, player_rank_key, score_key
from project_s_boss.game import BossGame
from project_s_boss.seasons import Seasons
from project_s_boss.storage import get

CONTENT = json.loads((ROOT.parent / "Docs/BackendContent/content.v1.json").read_text())
REWARDS = json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v1.json").read_text())


@mock_aws
class BossRecordLoadoutTests(unittest.TestCase):
    def setUp(self):
        self.clock = [1_790_000_000]
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        self.tables = {}
        for name in ("seasons", "players", "audit"):
            self.db.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
                AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
                KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
            self.tables[name] = resource.Table(name)
        self.service = Seasons(self.tables["seasons"], self.tables["players"], self.tables["audit"], self.db,
                               "dev", lambda: self.clock[0])
        self.game = BossGame(self.service,
            hero_ids=[hero["heroId"] for hero in CONTENT["heroes"]],
            skill_ids=[skill["skillId"] for skill in CONTENT["skills"]])
        self.service.bootstrap({"contentId": "season-01", "bossId": "Boss04", "durationSeconds": 180,
                                "minimumClientBuild": 10}, REWARDS, ends_at=self.clock[0] + 1000, enabled=True)
        self.player = str(uuid.uuid4())
        self.state = {"pk": "player#" + self.player, "sk": "state", "playerId": self.player,
                      "profile": {"displayName": "Record holder", "languageCode": "ko"}}
        self.tables["players"].put_item(Item=self.state)

    @staticmethod
    def loadout():
        # In-game trait-node counts, including zero; these are not permanent skill levels.
        return {"schemaVersion": 1, "heroId": "hero_shuri", "heroLevel": 7,
                "skills": [{"skillId": 0, "level": 0}, {"skillId": 3, "level": 20}]}

    def payload(self, score=100, with_loadout=True):
        run = self.game.start(self.player, {"seasonId": "season-01", "contentId": "season-01",
                                           "requestId": str(uuid.uuid4())}, 10)
        result = {"seasonId": "season-01", "runId": run["runId"],
                  "requestId": str(uuid.uuid4()), "score": score}
        if with_loadout:
            result["recordLoadout"] = self.loadout()
        return result

    def rank(self):
        return get(self.tables["players"], player_rank_key("season-01", self.player))

    def test_new_best_stores_score_hero_skills_and_record_identity_in_both_rank_rows(self):
        payload = self.payload()
        self.game.submit(self.player, self.state, payload)
        personal = self.rank()
        sorted_row = get(self.tables["players"], score_key("season-01", self.player, 100))
        for row in (personal, sorted_row):
            self.assertEqual(row["score"], payload["score"])
            self.assertEqual(row["recordId"], payload["runId"])
            self.assertEqual(row["recordedAt"], self.clock[0])
            self.assertEqual(row["recordScore"], payload["score"])
            self.assertEqual(row["recordLoadout"], self.loadout())
        response = self.game.ranking(self.player)
        for entry in (response["entries"][0], response["myEntry"]):
            self.assertEqual(entry["recordLoadout"], self.loadout())
            self.assertEqual(entry["recordId"], payload["runId"])
            self.assertEqual(entry["recordedAt"], self.clock[0])
            self.assertEqual(entry["seasonId"], "season-01")
            self.assertNotIn("recordScore", entry)

    def test_tie_and_lower_score_keep_the_entire_previous_record(self):
        self.game.submit(self.player, self.state, self.payload())
        before = self.rank()
        for score in (100, 50):
            self.clock[0] += 1
            payload = self.payload(score)
            payload["recordLoadout"].update(heroId="hero_soni", heroLevel=9)
            payload["recordLoadout"]["skills"] = [{"skillId": 3, "level": 2}]
            self.game.submit(self.player, self.state, payload)
            self.assertEqual(self.rank(), before)

    def test_higher_score_replaces_all_record_fields_together(self):
        first = self.payload()
        self.game.submit(self.player, self.state, first)
        self.clock[0] += 1
        second = self.payload(200)
        second["recordLoadout"].update(heroId="hero_soni", heroLevel=8)
        second["recordLoadout"]["skills"] = [{"skillId": 3, "level": 1}]
        self.game.submit(self.player, self.state, second)
        self.assertEqual(self.rank()["recordLoadout"], second["recordLoadout"])
        self.assertEqual(self.rank()["recordId"], second["runId"])
        self.assertEqual(self.rank()["recordedAt"], self.clock[0])
        self.assertIsNone(get(self.tables["players"], score_key("season-01", self.player, 100)))

    def test_legacy_higher_score_clears_the_older_snapshot(self):
        self.game.submit(self.player, self.state, self.payload())
        legacy = self.payload(200, with_loadout=False)
        self.game.submit(self.player, self.state, legacy)
        row = self.rank()
        self.assertEqual(row["score"], 200)
        self.assertEqual(row["recordId"], legacy["runId"])
        self.assertIsNone(row["recordLoadout"])
        self.assertIsNone(self.game.ranking(self.player)["myEntry"]["recordLoadout"])

    def test_legacy_row_is_readable_without_inventing_a_record(self):
        key = score_key("season-01", self.player, 100)
        row = {**player_rank_key("season-01", self.player), "playerId": self.player,
               "seasonId": "season-01", "score": 100, "rankKey": key["sk"],
               "version": 1, "status": "ACTIVE"}
        self.tables["players"].put_item(Item=row)
        sorted_row = {**row, **key}
        del sorted_row["seasonId"]  # The existing administrator writer omits this field.
        self.tables["players"].put_item(Item=sorted_row)
        response = self.game.ranking(self.player)
        for entry in (response["entries"][0], response["myEntry"]):
            self.assertIsNone(entry["recordId"])
            self.assertEqual(entry["recordedAt"], 0)
            self.assertIsNone(entry["recordLoadout"])
            self.assertEqual(entry["seasonId"], "season-01")
        # A tie cannot attach a different run's skills to this old score.
        self.game.submit(self.player, self.state, self.payload())
        self.assertNotIn("recordLoadout", self.rank())

    def test_existing_admin_score_edit_hides_old_record_and_new_best_replaces_it(self):
        self.game.submit(self.player, self.state, self.payload())
        admin = BossRankingService(self.tables["players"], self.tables["audit"], self.db,
                                   clock=lambda: self.clock[0], seasons=self.service)
        admin.change("season-01", self.player, {
            "requestId": str(uuid.uuid4()), "expectedVersion": 1,
            "reason": "Existing admin score adjustment compatibility", "score": 150,
        }, {"sub": "admin-one", "username": "admin@example.com", "role": "admin"})
        # The unchanged admin implementation preserves the old build on the
        # personal row but omits it and seasonId from the sorted row.
        self.assertEqual(self.rank()["recordScore"], 100)
        self.assertEqual(self.rank()["recordLoadout"], self.loadout())
        response = self.game.ranking(self.player)
        for entry in (response["entries"][0], response["myEntry"]):
            self.assertEqual(entry["score"], 150)
            self.assertEqual(entry["seasonId"], "season-01")
            self.assertIsNone(entry["recordId"])
            self.assertEqual(entry["recordedAt"], 0)
            self.assertIsNone(entry["recordLoadout"])
        fresh = self.payload(200)
        fresh["recordLoadout"]["heroLevel"] = 8
        self.game.submit(self.player, self.state, fresh)
        response = self.game.ranking(self.player)
        for entry in (response["entries"][0], response["myEntry"]):
            self.assertEqual(entry["recordId"], fresh["runId"])
            self.assertEqual(entry["recordLoadout"], fresh["recordLoadout"])

    def test_submission_and_response_mutations_do_not_change_saved_record(self):
        payload = self.payload()
        self.game.submit(self.player, self.state, payload)
        payload["recordLoadout"]["skills"][0]["level"] = 19
        payload["recordLoadout"]["heroId"] = "hero_soni"
        response = self.game.ranking(self.player)
        response["myEntry"]["recordLoadout"]["skills"].clear()
        self.assertEqual(self.rank()["recordLoadout"], self.loadout())

    def test_same_request_replays_after_catalogue_changes_and_ledger_expiry(self):
        payload = self.payload()
        self.game.submit(self.player, self.state, payload)
        original = self.rank()
        self.game.hero_ids = self.game.skill_ids = frozenset()
        self.assertTrue(self.game.submit(self.player, self.state, payload)["replayed"])
        self.tables["players"].delete_item(Key={"pk": "player#" + self.player,
                                                "sk": "operation#" + payload["requestId"]})
        self.assertTrue(self.game.submit(self.player, self.state, payload)["replayed"])
        self.assertEqual(self.rank(), original)

    def test_legacy_retry_payload_is_unchanged_and_adding_metadata_is_hash_mismatch(self):
        payload = self.payload(with_loadout=False)
        self.game.submit(self.player, self.state, payload)
        self.assertTrue(self.game.submit(self.player, self.state, copy.deepcopy(payload))["replayed"])
        with self.assertRaises(BossError) as changed:
            self.game.submit(self.player, self.state, {**payload, "recordLoadout": self.loadout()})
        self.assertEqual(changed.exception.code, "REQUEST_ID_REUSE_MISMATCH")
        self.assertIsNone(self.rank()["recordLoadout"])

    def test_snapshot_changes_and_array_reordering_cannot_reuse_an_existing_request(self):
        payload = self.payload()
        self.game.submit(self.player, self.state, payload)
        for change in (lambda value: value.update(heroLevel=8),
                       lambda value: value["skills"].reverse()):
            changed = copy.deepcopy(payload)
            change(changed["recordLoadout"])
            with self.assertRaises(BossError) as mismatch:
                self.game.submit(self.player, self.state, changed)
            self.assertEqual(mismatch.exception.code, "REQUEST_ID_REUSE_MISMATCH")

    def test_unknown_content_and_extra_record_fields_do_not_block_scores(self):
        payload = self.payload()
        payload["recordLoadout"].update(heroId="hero_not_yet_in_server_catalog", futureField="ignored")
        payload["recordLoadout"]["skills"] = [{"skillId": 999, "level": 1, "cosmetic": "ignored"}]
        result = self.game.submit(self.player, self.state, payload)
        self.assertEqual(result["bestScore"], 100)
        self.assertEqual(self.rank()["recordLoadout"], {
            "schemaVersion": 1, "heroId": "hero_not_yet_in_server_catalog", "heroLevel": 7,
            "skills": [{"skillId": 999, "level": 1}]})
        self.assertTrue(self.game.submit(self.player, self.state, payload)["replayed"])

    def test_malformed_or_newer_record_does_not_block_the_score(self):
        valid = self.loadout()
        malformed = [None, [], {}, {**valid, "schemaVersion": 2},
            {**valid, "schemaVersion": True}, {**valid, "heroId": "x" * 65},
            {**valid, "heroId": []}, {**valid, "heroLevel": 0}, {**valid, "heroLevel": 1001},
            {**valid, "heroLevel": True}, {**valid, "heroLevel": 1.0},
            {**valid, "skills": None}, {**valid, "skills": []},
            {**valid, "skills": [{"skillId": index, "level": 1} for index in range(6)]},
            {**valid, "skills": [None]}, {**valid, "skills": [{"skillId": 0}]},
            {**valid, "skills": [{"skillId": 0, "level": 0}, {"skillId": 0, "level": 1}]},
            {**valid, "skills": [{"skillId": True, "level": 0}]},
            {**valid, "skills": [{"skillId": 0, "level": -1}]},
            {**valid, "skills": [{"skillId": 0, "level": 21}]},
            {**valid, "skills": [{"skillId": 0, "level": True}]},
            {**valid, "skills": [{"skillId": 0, "level": 1.0}]}]
        for index, value in enumerate(malformed):
            with self.subTest(recordLoadout=value):
                payload = {**self.payload(score=100 + index), "recordLoadout": value}
                self.assertEqual(self.game.submit(self.player, self.state, payload)["bestScore"], 100 + index)
                self.assertIsNone(self.rank()["recordLoadout"])
                self.assertEqual(get(self.tables["seasons"], self.game.run_key(self.player, payload["runId"]))["status"],
                                 "FINISHED")
                self.assertTrue(self.game.submit(self.player, self.state, payload)["replayed"])

    def test_extra_metadata_is_accepted_but_missing_required_fields_are_rejected(self):
        payload = self.payload()
        with self.assertRaises(BossError) as invalid:
            self.game.submit(self.player, self.state, {key: value for key, value in payload.items() if key != "score"})
        self.assertEqual((invalid.exception.code, invalid.exception.status_code), ("BOSS_REQUEST_INVALID", 422))
        payload["futureMetadata"] = {"display": "new"}
        self.assertEqual(self.game.submit(self.player, self.state, payload)["bestScore"], 100)
        self.assertTrue(self.game.submit(self.player, self.state, payload)["replayed"])

    def test_missing_catalogue_does_not_block_attached_snapshot(self):
        game = BossGame(self.service)
        payload = self.payload()
        self.assertEqual(game.submit(self.player, self.state, payload)["bestScore"], 100)
        self.assertEqual(self.rank()["recordLoadout"], self.loadout())

    def test_concurrent_new_best_conflict_preserves_winner_snapshot_and_retry(self):
        self.game.submit(self.player, self.state, self.payload())
        loser = self.payload(200)
        winner = self.payload(300)
        winner["recordLoadout"].update(heroId="hero_soni", heroLevel=9)
        original = self.db.transact_write_items
        fired = False

        def race(**kwargs):
            nonlocal fired
            if not fired:
                fired = True
                with patch.object(self.db, "transact_write_items", side_effect=original):
                    self.game.submit(self.player, self.state, winner)
            return original(**kwargs)

        with patch.object(self.db, "transact_write_items", side_effect=race):
            with self.assertRaises(BossError) as conflict:
                self.game.submit(self.player, self.state, loser)
        self.assertEqual(conflict.exception.code, "BOSS_RANKING_CONFLICT")
        self.assertEqual(self.rank()["recordLoadout"], winner["recordLoadout"])
        self.assertEqual(self.rank()["recordId"], winner["runId"])
        self.assertEqual(get(self.tables["seasons"], self.game.run_key(self.player, loser["runId"]))["status"], "RUNNING")
        self.assertEqual(self.game.submit(self.player, self.state, loser)["bestScore"], 300)
        self.assertEqual(self.rank()["recordId"], winner["runId"])


if __name__ == "__main__":
    unittest.main()
