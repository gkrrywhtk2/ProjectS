import copy
from datetime import datetime
import json
import os
from pathlib import Path
import sys
import unittest
import uuid
from types import SimpleNamespace
from unittest.mock import patch

import boto3
from moto import mock_aws

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
sys.path.insert(0, str(ROOT / "admin-api/src"))
from project_s_boss.domain import (BossError, SERIES_KEY, digest, month_end, player_rank_key,
                                  reward_for, score_key, season_key)
from project_s_boss.game import BossGame
from project_s_boss.seasons import Seasons
from project_s_boss.settlement import Settlement
from project_s_boss.storage import get, query

ACTOR = {"sub": "admin-one", "username": "admin@example.com", "role": "admin"}
REWARDS = json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v1.json").read_text())


class CalendarTests(unittest.TestCase):
    def test_month_boundaries_and_kst(self):
        for start, expected in [("2024-02-01T00:00:00+09:00", "2024-03-01T00:00:00+09:00"),
                                ("2026-02-28T23:59:59+09:00", "2026-03-01T00:00:00+09:00"),
                                ("2026-10-31T15:00:00+00:00", "2026-12-01T00:00:00+09:00"),
                                ("2026-12-30T12:00:00+09:00", "2027-01-01T00:00:00+09:00")]:
            self.assertEqual(month_end(datetime.fromisoformat(start).timestamp()), int(datetime.fromisoformat(expected).timestamp()))

    def test_fixed_rank_precedence_and_ceil_percentages(self):
        tiers = REWARDS["rewardTiers"]
        self.assertIsNone(reward_for(tiers, 1, 0))
        self.assertEqual(reward_for(tiers, 1, 1)["rewards"][0]["quantity"], 5)
        self.assertIsNone(reward_for(tiers, 101, 200))
        self.assertEqual(reward_for(tiers, 101, 1000)["rewards"][0]["quantity"], 50)
        self.assertEqual(reward_for(tiers, 101, 1001)["rewards"][0]["quantity"], 70)
        self.assertIsNone(reward_for(tiers, 502, 1001))


@mock_aws
class SeasonIntegrationTests(unittest.TestCase):
    def setUp(self):
        self.clock = [int(datetime.fromisoformat("2026-10-17T12:00:00+09:00").timestamp())]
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
        self.game = BossGame(self.service)
        self.worker = Settlement(self.service)
        self.content = {"contentId": "season-01", "bossId": "Boss04", "durationSeconds": 300, "minimumClientBuild": 10}
        self.service.bootstrap(self.content, REWARDS, ends_at=self.clock[0] + 1000, enabled=True)

    def request(self, version=1, **fields):
        return {"expectedVersion": version, "requestId": str(uuid.uuid4()), "reason": "시즌 운영 테스트 일정 변경", **fields}

    def rewards_migration_request(self):
        current = self.service.current()
        return self.request(expectedRewardTableVersion=REWARDS["rewardTableVersion"],
            expectedRewardTableHash=REWARDS["rewardTableHash"], expectedNextVersion=current["next"]["version"],
            rewards=json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v2.json").read_text()))

    def test_live_overdue_reward_recovery_and_monthly_transition(self):
        sys.path.insert(0, str(ROOT / "scripts"))
        from recover_live_boss_rewards import recover
        self.service.environment = "live"
        self.service.mutate(None, "automation", self.request(enabled=False), ACTOR)
        player, _ = self.player(score=500)
        before = self.service.current()
        self.clock[0] = before["current"]["endsAt"] + 1
        rewards = json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v3.json").read_text())
        request = str(uuid.uuid4())
        args = (self.service, "season-01", before["version"], 1, 1,
                REWARDS["rewardTableHash"], rewards, ACTOR, request)
        self.assertFalse(recover(*args)["applied"])
        self.assertEqual(self.service.current()["current"]["rewardTableVersion"], "boss-rank-v1")
        self.assertTrue(recover(*args, apply=True)["applied"])
        self.assertTrue(recover(*args, apply=True)["replayed"])
        self.assertEqual(self.service.current()["next"]["rewardTableVersion"], "boss-rank-v3")
        self.service.mutate(None, "automation", self.request(version=before["version"], enabled=True), ACTOR)
        self.assertTrue(self.service.advance())
        self.assertEqual(self.service.current()["current"]["seasonId"], "season-02")
        self.assertEqual(self.service.current()["next"]["rewardTableVersion"], "boss-rank-v3")
        while self.worker.step("season-01", "test-worker"):
            pass
        award = self.service.award("season-01", player)
        self.assertEqual(award["rewards"], [{"itemId": "gem", "quantity": 1000}])
        self.assertEqual(self.service.settlement("season-01")["phase"], "COMPLETED")

    def test_live_overdue_recovery_rejects_started_settlement_or_enabled_automation(self):
        sys.path.insert(0, str(ROOT / "scripts"))
        from recover_live_boss_rewards import recover
        self.service.environment = "live"
        before = self.service.current()
        self.clock[0] = before["current"]["endsAt"] + 1
        rewards = json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v3.json").read_text())
        def args(version):
            return (self.service, "season-01", version, 1, 1, REWARDS["rewardTableHash"],
                    rewards, ACTOR, str(uuid.uuid4()))
        with self.assertRaises(BossError):
            recover(*args(before["version"]), apply=True)
        self.service.mutate(None, "automation", self.request(version=before["version"], enabled=False), ACTOR)
        pointer_version = self.service.current()["version"]
        self.tables["seasons"].put_item(Item={**season_key("season-01", "JOB"), "phase": "SNAPSHOTTING"})
        with self.assertRaises(BossError):
            recover(*args(pointer_version), apply=True)
        self.assertEqual(self.service.current()["current"]["rewardTableVersion"], "boss-rank-v1")

        self.tables["seasons"].delete_item(Key=season_key("season-01", "JOB"))
        transact = self.db.transact_write_items
        def start_settlement(**kwargs):
            self.tables["seasons"].put_item(Item={**season_key("season-01", "JOB"), "phase": "SNAPSHOTTING"})
            return transact(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=start_settlement), self.assertRaises(BossError):
            recover(*args(pointer_version), apply=True)
        self.assertEqual(self.service.current()["current"]["rewardTableVersion"], "boss-rank-v1")
        self.assertEqual(self.service.current()["next"]["rewardTableVersion"], "boss-rank-v1")
        self.assertIsNone(get(self.tables["seasons"], {"pk": "REWARD_TABLE#boss-rank-v3", "sk": "META"}))

    def test_dev_rewards_migration_preview_apply_replay_preserves_scores_and_schedule(self):
        from project_s_boss.reward_migration import migrate_current_rewards
        player_id, _ = self.player(score=500)
        players_before = copy.deepcopy(self.tables["players"].scan()["Items"])
        before = self.service.current()
        request = self.rewards_migration_request()
        preview = migrate_current_rewards(self.service, "season-01", request, ACTOR)
        self.assertTrue(preview["dryRun"])
        self.assertEqual(before, self.service.current())
        self.assertIsNone(get(self.tables["seasons"], {"pk": "REWARD_TABLE#boss-rank-v2", "sk": "META"}))
        applied = migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
        self.assertTrue(applied["applied"])
        self.assertTrue(applied["nextCompatible"])
        after = self.service.current()
        for label in ("current", "next"):
            for key, value in before[label].items():
                if key not in ("version", "rewardTableVersion", "rewardTableHash", "rewardTiers"):
                    self.assertEqual(after[label][key], value, key)
            self.service.validate_snapshot(self.service.season(after[label]["seasonId"]))
        self.assertEqual(players_before, self.tables["players"].scan()["Items"])
        replay = migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
        self.assertTrue(replay["replayed"])
        self.assertEqual(after, self.service.current())
        events = self.tables["audit"].scan()["Items"]
        self.assertEqual(sum(row.get("eventType") == "BOSS_SEASON_REWARDS_MIGRATED" for row in events), 1)
        request["reason"] += " altered"
        with self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)

    def test_dev_rewards_migration_rejects_stale_state_hash_catalog_and_live(self):
        from project_s_boss.reward_migration import migrate_current_rewards
        before = copy.deepcopy(self.tables["seasons"].scan()["Items"])
        for field, value in (("expectedVersion", 99), ("expectedNextVersion", 99),
                             ("expectedRewardTableHash", "wrong")):
            request = self.rewards_migration_request(); request[field] = value
            with self.assertRaises(BossError):
                migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
            self.assertEqual(before, self.tables["seasons"].scan()["Items"])
        request = self.rewards_migration_request()
        request["rewards"]["rewardTiers"][0]["rewards"][0]["quantity"] += 1
        with self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
        self.service.environment = "live"
        with self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", self.rewards_migration_request(), ACTOR, apply=True)
        self.service.environment = "dev"
        with self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", self.rewards_migration_request(), {**ACTOR, "role": "viewer"}, apply=True)
        self.assertEqual(before, self.tables["seasons"].scan()["Items"])

    def test_dev_rewards_migration_collision_and_concurrent_change_are_atomic(self):
        from project_s_boss.reward_migration import migrate_current_rewards
        request = self.rewards_migration_request()
        collision = {**request["rewards"], "rewardTiers": copy.deepcopy(REWARDS["rewardTiers"])}
        collision["rewardTableHash"] = digest(collision["rewardTiers"])
        self.service.register_catalog(None, collision, ACTOR, "collision fixture")
        before = self.service.current()
        with self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
        self.assertEqual(before, self.service.current())
        request["rewards"]["rewardTableVersion"] = "boss-rank-test-v3"
        transact = self.db.transact_write_items
        def race(**kwargs):
            row = self.service.season("season-02"); row["version"] += 1
            self.tables["seasons"].put_item(Item=row)
            return transact(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=race), self.assertRaises(BossError):
            migrate_current_rewards(self.service, "season-01", request, ACTOR, apply=True)
        self.assertEqual(before["current"], self.service.current()["current"])
        self.assertIsNone(get(self.tables["seasons"], {"pk": "REWARD_TABLE#boss-rank-test-v3", "sk": "META"}))

    def test_fixed_seven_reward_tiers_have_no_participation_or_percentage_fallback(self):
        tiers = self.rewards_migration_request()["rewards"]["rewardTiers"]
        self.assertEqual(len(tiers), 7)
        for rank, gems in ((1,1000),(2,500),(3,300),(4,200),(10,200),(11,100),
                           (100,100),(101,70),(500,70),(501,50),(1000,50)):
            for participants in (rank, 1000, 10000):
                reward = reward_for(tiers, rank, participants)
                self.assertEqual(reward["rewards"][-1], {"itemId": "gem", "quantity": gems})
        for rank, participants in ((0,1000),(1001,1001),(1001,10000),(5000,10000),(1,0)):
            self.assertIsNone(reward_for(tiers, rank, participants))

    def test_season_change_without_reason_still_has_audit_and_replay(self):
        request = self.request(enabled=False)
        request.pop("reason")
        result = self.service.mutate(None, "automation", request, ACTOR)
        self.assertFalse(self.service.current()["automationEnabled"])
        replay = self.service.mutate(None, "automation", request, ACTOR)
        self.assertTrue(replay["replayed"])
        events = self.tables["audit"].scan()["Items"]
        self.assertTrue(any(item.get("reason") == "" and item.get("actorSub") == ACTOR["sub"] for item in events))

    def test_existing_note_hash_is_preserved_for_pre_upgrade_retries(self):
        request = self.request(enabled=False, reason="  support correction  ")
        self.service.mutate(None, "automation", request, ACTOR)
        from project_s_boss.domain import digest
        row = self.tables["audit"].get_item(Key={"pk": "OPERATION#" + ACTOR["sub"] + "#" + request["requestId"], "sk": "RESULT"})["Item"]
        self.assertEqual(row["requestHash"], digest({"action": "boss-season-automation", "seasonId": None, **request}))

    def player(self, index=1, score=None, padding=""):
        player_id = str(uuid.UUID(int=index))
        state = {"pk": "player#" + player_id, "sk": "state", "playerId": player_id,
                 "profile": {"displayName": "Player " + str(index), "languageCode": "ko", "equippedProfileIconId": "3"}}
        self.tables["players"].put_item(Item=state)
        if score:
            sorted_key = score_key("season-01", player_id, score)
            row = {**player_rank_key("season-01", player_id), "playerId": player_id, "seasonId": "season-01",
                   "score": score, "version": 1, "status": "ACTIVE", "rankKey": sorted_key["sk"],
                   "displayName": "Player", "languageCode": "ko", "profileIconId": "3", "updatedAt": self.clock[0]}
            self.tables["players"].put_item(Item=row)
            self.tables["players"].put_item(Item={**row, **sorted_key, "padding": padding})
        return player_id, state

    def start(self, player_id):
        return self.game.start(player_id, {"seasonId": "season-01", "contentId": "season-01", "requestId": str(uuid.uuid4())}, 10)

    def score_payload(self, run, score=100):
        return {"seasonId": run["seasonId"], "runId": run["runId"], "requestId": str(uuid.uuid4()), "score": score}

    def duration_migration(self, **changes):
        return {**self.request(), "expectedContentId": "season-01", "expectedDurationSeconds": 300,
                "contentId": "season-01-3min-v1", "durationSeconds": 180,
                "expectedNextVersion": None, **changes}

    def close(self):
        self.clock[0] = self.service.season("season-01")["endsAt"]
        self.assertTrue(self.service.advance())

    def complete(self):
        for _ in range(300):
            if not self.worker.step("season-01", "execution-one"):
                return
        self.fail("Settlement did not finish")

    def test_retired_account_is_excluded_from_snapshot_and_never_receives_mail(self):
        player, _ = self.player(score=100)
        self.tables["players"].put_item(Item={"pk": "retired-player#" + player, "sk": "reset"})
        self.close()
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["participantCount"], 0)
        self.assertEqual(query(self.tables["players"], "mail#admin")["Items"], [])

    def test_retirement_after_planning_does_not_recreate_data_or_break_settlement(self):
        player, _ = self.player(score=100)
        self.close()
        self.worker.step("season-01", "execution-one")
        self.worker.step("season-01", "execution-one")
        self.assertEqual(self.service.settlement("season-01")["phase"], "DELIVERING")
        self.tables["players"].put_item(Item={"pk": "retired-player#" + player, "sk": "reset"})
        self.tables["players"].delete_item(Key={"pk": "player#" + player, "sk": "state"})
        self.complete()
        job = self.service.settlement("season-01")
        self.assertEqual(job["phase"], "COMPLETED")
        self.assertEqual(job["deliveredCount"], 0)
        self.assertEqual(query(self.tables["players"], "mail#admin")["Items"], [])

    def test_seed_does_not_overwrite_or_reset_scores(self):
        player, _ = self.player(score=100)
        self.service.bootstrap(self.content, REWARDS, ends_at=self.clock[0] + 9999)
        self.assertEqual(self.service.season("season-01")["endsAt"], self.clock[0] + 1000)
        self.assertEqual(get(self.tables["players"], player_rank_key("season-01", player))["score"], 100)

    def test_three_minute_seed_preserves_an_existing_five_minute_season_and_catalog(self):
        shorter = {**self.content, "durationSeconds": 180}
        result = self.service.bootstrap(shorter, REWARDS, ends_at=self.clock[0] + 9999)
        self.assertEqual(result["current"]["durationSeconds"], 300)
        self.assertEqual(result["next"]["durationSeconds"], 300)
        self.assertEqual(self.service.configuration("season-01", "boss-rank-v1")["durationSeconds"], 300)
        with self.assertRaises(BossError) as immutable:
            self.service.register_catalog(shorter, None, ACTOR, "기존 전투 시간을 180초로 변경 시도")
        self.assertEqual(immutable.exception.code, "BOSS_CATALOG_VERSION_EXISTS")

    def test_versioned_three_minute_content_transitions_and_uses_190_second_start_guard(self):
        shorter = {**self.content, "contentId": "season-boss-180-v1", "durationSeconds": 180}
        self.service.register_catalog(shorter, None, ACTOR, "다음 시즌 180초 콘텐츠 신규 등록")
        self.service.mutate("season-02", "configuration", self.request(
            contentId=shorter["contentId"], rewardTableVersion="boss-rank-v1"), ACTOR)
        self.assertEqual(self.service.current()["current"]["durationSeconds"], 300)
        self.close()
        current = self.service.current()
        self.assertEqual(current["current"]["durationSeconds"], 180)
        self.assertEqual(current["next"]["durationSeconds"], 180)
        player, _ = self.player()
        payload = {"seasonId": "season-02", "contentId": shorter["contentId"], "requestId": str(uuid.uuid4())}
        self.clock[0] = current["current"]["endsAt"] - 190
        self.game.start(player, payload, 10)
        self.clock[0] += 1
        with self.assertRaises(BossError) as ending:
            self.game.start(player, {**payload, "requestId": str(uuid.uuid4())}, 10)
        self.assertEqual(ending.exception.code, "BOSS_SEASON_ENDING")

    def test_current_duration_migration_dry_run_never_writes(self):
        before = self.service.current()
        audit_count = self.tables["audit"].scan()["Count"]
        result = self.service.migrate_current_duration("season-01", self.duration_migration(), ACTOR)
        self.assertTrue(result["dryRun"])
        self.assertFalse(result["applied"])
        self.assertFalse(result["nextCompatible"])
        self.assertEqual(result["currentAfter"]["durationSeconds"], 180)
        self.assertEqual(self.service.current(), before)
        self.assertEqual(self.tables["audit"].scan()["Count"], audit_count)
        self.assertIsNone(get(self.tables["seasons"], {"pk": "CATALOG", "sk": "CONTENT#season-01-3min-v1"}))

    def test_current_duration_migration_preserves_rankings_rewards_schedule_and_old_tickets(self):
        player, state = self.player(score=100)
        old_ticket = self.start(player)
        before = self.service.current()
        payload = self.duration_migration(expectedNextVersion=1)
        first = self.service.migrate_current_duration("season-01", payload, ACTOR, apply=True)
        self.assertTrue(first["applied"])
        self.assertTrue(first["updatesNext"])
        self.assertTrue(first["nextCompatible"])
        after = self.service.current()
        for key in ("current", "next"):
            unchanged = {field: value for field, value in before[key].items()
                         if field not in {"version", "contentId", "durationSeconds"}}
            self.assertEqual({field: value for field, value in after[key].items()
                              if field not in {"version", "contentId", "durationSeconds"}}, unchanged)
            self.assertEqual(after[key]["durationSeconds"], 180)
            self.assertEqual(after[key]["contentId"], "season-01-3min-v1")
            self.assertEqual(after[key]["version"], 2)
        self.assertEqual(self.service.pointer()["version"], before["version"])
        self.assertEqual(self.service.list()["items"][1]["durationSeconds"], 180)
        self.assertEqual(self.game.ranking(player)["myEntry"]["score"], 100)
        self.assertEqual(self.game.ranking(player)["durationSeconds"], 180)
        self.assertEqual(self.service.configuration("season-01", "boss-rank-v1")["durationSeconds"], 300)
        replayed_start = self.game.start(player, {"seasonId": "season-01", "contentId": "season-01",
            "requestId": old_ticket["runId"]}, 10)
        self.assertTrue(replayed_start["replayed"])
        self.assertEqual(replayed_start["contentId"], "season-01")
        submitted = self.game.submit(player, state, self.score_payload(old_ticket, 200))
        self.assertEqual(submitted["bestScore"], 200)
        self.assertEqual(self.game.ranking(player)["myEntry"]["score"], 200)
        replayed = self.service.migrate_current_duration("season-01", payload, ACTOR, apply=True)
        self.assertTrue(replayed["replayed"])
        self.assertEqual(replayed["currentAfter"], first["currentAfter"])
        self.assertEqual(len(query(self.tables["audit"], "GLOBAL")["Items"]), 2)
        with self.assertRaises(BossError) as reused:
            self.service.migrate_current_duration("season-01", {**payload, "reason": "다른 내용으로 요청 아이디 재사용"}, ACTOR, apply=True)
        self.assertEqual(reused.exception.code, "REQUEST_ID_REUSE_MISMATCH")

    def test_current_duration_migration_rejects_old_content_for_new_runs_and_uses_shorter_cutoff(self):
        player, _ = self.player()
        self.service.migrate_current_duration("season-01", self.duration_migration(), ACTOR, apply=True)
        with self.assertRaises(BossError) as old_content:
            self.start(player)
        self.assertEqual(old_content.exception.code, "BOSS_CONTENT_MISMATCH")
        end = self.service.season("season-01")["endsAt"]
        self.clock[0] = end - 190
        start = {"seasonId": "season-01", "contentId": "season-01-3min-v1", "requestId": str(uuid.uuid4())}
        self.game.start(player, start, 10)
        self.clock[0] = end - 189
        with self.assertRaises(BossError) as ending:
            self.game.start(player, {**start, "requestId": str(uuid.uuid4())}, 10)
        self.assertEqual(ending.exception.code, "BOSS_SEASON_ENDING")

    def test_current_duration_migration_strict_identity_version_and_role_guards(self):
        for change in ({"expectedVersion": 2}, {"expectedContentId": "another-content"},
                       {"expectedDurationSeconds": 299}, {"expectedNextVersion": 2}):
            with self.subTest(change=change), self.assertRaises(BossError) as conflict:
                self.service.migrate_current_duration("season-01", self.duration_migration(**change), ACTOR, apply=True)
            self.assertEqual(conflict.exception.code, "BOSS_SEASON_VERSION_CONFLICT")
        with self.assertRaises(BossError):
            self.service.migrate_current_duration("season-02", self.duration_migration(), ACTOR, apply=True)
        with self.assertRaises(BossError) as viewer:
            self.service.migrate_current_duration("season-01", self.duration_migration(), {**ACTOR, "role": "viewer"}, apply=True)
        self.assertEqual(viewer.exception.code, "ADMIN_ROLE_REQUIRED")
        self.clock[0] = self.service.season("season-01")["endsAt"]
        with self.assertRaises(BossError) as ended:
            self.service.migrate_current_duration("season-01", self.duration_migration(), ACTOR, apply=True)
        self.assertEqual(ended.exception.code, "BOSS_SEASON_CLOSED")
        self.assertEqual(self.service.season("season-01")["durationSeconds"], 300)

    def test_current_duration_migration_pointer_race_rolls_back_catalog_meta_and_audit(self):
        real_write = self.db.transact_write_items
        def race(**kwargs):
            pointer = self.service.pointer()
            self.tables["seasons"].put_item(Item={**pointer, "version": pointer["version"] + 1})
            return real_write(**kwargs)
        with patch.object(self.db, "transact_write_items", side_effect=race):
            with self.assertRaises(BossError) as conflict:
                self.service.migrate_current_duration("season-01", self.duration_migration(), ACTOR, apply=True)
        self.assertEqual(conflict.exception.code, "BOSS_SEASON_VERSION_CONFLICT")
        self.assertEqual(self.service.season("season-01")["durationSeconds"], 300)
        self.assertIsNone(get(self.tables["seasons"], {"pk": "CATALOG", "sk": "CONTENT#season-01-3min-v1"}))
        self.assertEqual(len(query(self.tables["audit"], "GLOBAL")["Items"]), 1)

    def test_current_duration_migration_does_not_replace_a_different_planned_boss(self):
        other = {**self.content, "contentId": "another-boss", "bossId": "Boss05"}
        self.service.register_catalog(other, None, ACTOR, "다음 시즌에 별도 보스 콘텐츠 준비")
        self.service.mutate("season-02", "configuration", self.request(
            contentId=other["contentId"], rewardTableVersion="boss-rank-v1"), ACTOR)
        with self.assertRaises(BossError):
            self.service.migrate_current_duration("season-01", self.duration_migration(expectedNextVersion=2), ACTOR, apply=True)
        current_only = self.service.migrate_current_duration("season-01", self.duration_migration(), ACTOR, apply=True)
        self.assertFalse(current_only["nextCompatible"])
        self.assertEqual(self.service.season("season-02")["bossId"], "Boss05")

    def test_schedule_updates_next_and_idempotent_audit(self):
        payload = self.request(endMode="CUSTOM_TIME", endsAt=self.clock[0] + 600)
        first = self.service.mutate("season-01", "schedule", payload, ACTOR)
        self.assertEqual(first["value"]["version"], 2)
        self.assertEqual(self.service.season("season-02")["startsAt"], payload["endsAt"])
        self.assertTrue(self.service.mutate("season-01", "schedule", payload, ACTOR)["replayed"])
        self.assertEqual(len(query(self.tables["audit"], "GLOBAL")["Items"]), 2)  # Initialization + one schedule change.
        with self.assertRaises(BossError) as reused:
            self.service.mutate("season-01", "schedule", {**payload, "endsAt": payload["endsAt"] + 1}, ACTOR)
        self.assertEqual(reused.exception.code, "REQUEST_ID_REUSE_MISMATCH")
        with self.assertRaises(BossError):
            self.service.mutate("season-01", "schedule", self.request(endMode="MONTH_END", endsAt=None), ACTOR)

    def test_deadline_role_and_configuration_guards(self):
        for fields in [{"endMode": "CUSTOM_TIME", "endsAt": self.clock[0] + 299},
                       {"endMode": "CUSTOM_TIME", "endsAt": True}]:
            with self.assertRaises(BossError):
                self.service.mutate("season-01", "schedule", self.request(**fields), ACTOR)
        with self.assertRaises(BossError) as role:
            self.service.mutate("season-01", "schedule", self.request(endMode="MONTH_END", endsAt=None), {**ACTOR, "role": "operator"})
        self.assertEqual(role.exception.status_code, 403)
        with self.assertRaises(BossError):
            self.service.mutate("season-01", "configuration", self.request(contentId="season-01", rewardTableVersion="boss-rank-v1"), ACTOR)
        self.clock[0] += 1000
        with self.assertRaises(BossError) as ended:
            self.service.mutate("season-01", "schedule", self.request(endMode="MONTH_END", endsAt=None), ACTOR)
        self.assertEqual(ended.exception.code, "BOSS_SEASON_CLOSED")

    def test_scores_require_owned_run_and_deadline_even_before_scheduler(self):
        player, state = self.player()
        run = self.start(player)
        payload = self.score_payload(run)
        self.assertEqual(self.game.submit(player, state, payload)["bestScore"], 100)
        with self.assertRaises(BossError):
            self.game.submit(player, state, {**payload, "score": 101})
        run2 = self.start(player)
        payload2 = self.score_payload(run2, 999)
        self.clock[0] += 1000
        with self.assertRaises(BossError) as ended:
            self.game.submit(player, state, payload2)
        self.assertEqual(ended.exception.code, "BOSS_SEASON_CLOSED")
        self.assertTrue(self.game.submit(player, state, payload)["replayed"])
        with self.assertRaises(BossError):
            self.game.submit(str(uuid.UUID(int=2)), {}, payload2)

    def test_zero_low_and_moderated_scores(self):
        player, state = self.player(score=100)
        for score in (0, 50):
            run = self.start(player)
            payload = self.score_payload(run, score)
            self.assertEqual(self.game.submit(player, state, payload)["bestScore"], 100)
            self.assertEqual(get(self.tables["seasons"], self.game.run_key(player, run["runId"]))["status"], "FINISHED")
        run = self.start(player)
        self.tables["players"].update_item(Key=player_rank_key("season-01", player),
            UpdateExpression="SET #s = :removed", ExpressionAttributeNames={"#s": "status"}, ExpressionAttributeValues={":removed": "REMOVED"})
        with self.assertRaises(BossError) as removed:
            self.game.submit(player, state, self.score_payload(run))
        self.assertEqual(removed.exception.code, "BOSS_RANKING_REMOVED")

    def test_next_season_opens_before_rewards_and_empty_season_completes(self):
        self.close()
        self.assertEqual(self.service.current()["current"]["seasonId"], "season-02")
        self.assertEqual(self.service.settlement("season-01")["phase"], "SNAPSHOTTING")
        self.assertFalse(self.service.advance())
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["phase"], "COMPLETED")
        self.assertFalse(self.worker.step("season-01", "duplicate"))

    def test_full_roster_ties_and_two_mail_atomic_rewards(self):
        for index in range(1, 103):
            self.player(index, score=1000 if index <= 2 else 1000 - index)
        self.close()
        self.complete()
        job = self.service.settlement("season-01")
        self.assertEqual((job["participantCount"], job["eligibleCount"], job["deliveredMailCount"]), (102, 100, 103))
        first = self.service.award("season-01", str(uuid.UUID(int=1)))
        self.assertEqual(first["rank"], 1)
        self.assertEqual(len(first["mails"]), 2)
        self.assertEqual(self.service.award("season-01", str(uuid.UUID(int=102)))["deliveryStatus"], "NO_REWARD")
        for mail in first["mails"]:
            self.assertRegex(mail["mailId"], r"^[0-9]{10}-[0-9a-f]{32}$")
        self.assertEqual(job["verifiedTotals"], job["expectedTotals"])
        self.assertEqual(job["mailExpiresAt"], job["deliveryEpoch"] + 30 * 86400)

    def test_lost_response_after_award_does_not_duplicate(self):
        self.player(score=100)
        self.close()
        while self.service.settlement("season-01")["phase"] != "DELIVERING":
            self.worker.step("season-01", "execution-one")
        original = self.db.transact_write_items
        lost = [False]
        def response_lost(**kwargs):
            result = original(**kwargs)
            if not lost[0] and any(op.get("Put", {}).get("Item", {}).get("sk", {}).get("S", "").startswith("AWARD#") for op in kwargs["TransactItems"]):
                lost[0] = True
                raise TimeoutError("response lost after commit")
            return result
        self.db.transact_write_items = response_lost
        with self.assertRaises(TimeoutError):
            self.worker.step("season-01", "execution-one")
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["deliveredMailCount"], 2)
        self.assertEqual(len(query(self.tables["players"], "mail#admin")["Items"]), 2)

    def test_expired_lease_fences_old_worker(self):
        self.close()
        old = self.worker.claim("season-01", "old")
        with self.assertRaises(BossError):
            self.worker.claim("season-01", "new")
        self.clock[0] += 181
        self.worker.claim("season-01", "new")
        with self.assertRaises(Exception):
            self.worker.commit(old, {"participantCount": 999})
        self.assertEqual(self.service.settlement("season-01")["participantCount"], 0)

    def test_failure_resume_and_no_reissue_after_mail_deletion(self):
        player, state = self.player(score=100)
        self.close()
        while self.service.settlement("season-01")["phase"] != "DELIVERING":
            self.worker.step("season-01", "execution-one")
        self.tables["players"].delete_item(Key={"pk": state["pk"], "sk": "state"})
        with self.assertRaises(Exception):
            self.worker.step("season-01", "execution-one")
        self.worker.fail("season-01", "execution-one", "PLAYER_NOT_FOUND")
        job = self.service.settlement("season-01")
        self.assertEqual(job["deliveredCount"], 0)
        self.assertEqual(query(self.tables["players"], "mail#admin")["Items"], [])
        self.tables["players"].put_item(Item=state)
        self.service.mutate("season-01", "retry", self.request(job["version"]), ACTOR)
        self.complete()
        for mail in self.service.award("season-01", player)["mails"]:
            self.tables["players"].delete_item(Key={"pk": "player#" + player, "sk": "mail#" + mail["mailId"]})
        self.clock[0] += 61 * 86400
        self.assertFalse(self.worker.step("season-01", "late"))
        with self.assertRaises(BossError) as complete:
            self.service.mutate("season-01", "retry", self.request(self.service.settlement("season-01")["version"]), ACTOR)
        self.assertEqual(complete.exception.code, "BOSS_SETTLEMENT_ALREADY_COMPLETE")

    def test_wrong_cursor_and_unsupported_reward_are_rejected(self):
        for cursor in ("invalid", "bnVsbA==", "W10="):
            with self.subTest(cursor=cursor), self.assertRaises(BossError):
                self.service.list(cursor=cursor)
        with self.assertRaises(BossError):
            self.service.mutate("season-01", "schedule", self.request(endMode="CUSTOM_TIME", endsAt=999999999999), ACTOR)
        from project_s_boss.domain import validate_rewards
        rewards = copy.deepcopy(REWARDS["rewardTiers"])
        rewards[0]["rewards"][0]["itemId"] = "unsupported"
        with self.assertRaises(BossError):
            validate_rewards(rewards)

    def test_catalog_versions_are_immutable_and_planned_configuration_is_frozen(self):
        rewards = copy.deepcopy(REWARDS)
        rewards["rewardTableVersion"] = "boss-rank-v2"
        rewards["rewardTiers"][0]["rewards"][0]["quantity"] = 6
        rewards["rewardTableHash"] = digest(rewards["rewardTiers"])
        self.assertTrue(self.service.register_catalog(None, rewards, ACTOR, "새 시즌 보상 수량 조정 등록")["registered"])
        self.assertTrue(self.service.register_catalog(None, rewards, ACTOR, "새 시즌 보상 수량 조정 등록")["replayed"])
        altered = copy.deepcopy(rewards)
        altered["rewardTiers"][0]["rewards"][0]["quantity"] = 7
        altered["rewardTableHash"] = digest(altered["rewardTiers"])
        with self.assertRaises(BossError) as immutable:
            self.service.register_catalog(None, altered, ACTOR, "같은 버전 보상 수량 수정 시도")
        self.assertEqual(immutable.exception.code, "BOSS_CATALOG_VERSION_EXISTS")
        self.service.mutate("season-02", "configuration", self.request(
            contentId="season-01", rewardTableVersion="boss-rank-v2"), ACTOR)
        self.assertEqual(self.service.season("season-01")["rewardTableHash"], REWARDS["rewardTableHash"])
        self.close()
        self.assertEqual(self.service.current()["current"]["rewardTableHash"], rewards["rewardTableHash"])
        with self.assertRaises(BossError):
            self.service.mutate("season-02", "configuration", self.request(3,
                contentId="season-01", rewardTableVersion="boss-rank-v1"), ACTOR)

    def test_missing_next_configuration_does_not_block_close_or_awards(self):
        self.player(score=100)
        next_season = self.service.season("season-02")
        self.tables["seasons"].delete_item(Key=season_key("season-02"))
        self.clock[0] += 1000
        self.assertFalse(self.service.advance())
        self.assertEqual(self.service.current()["transitionStatus"], "WAITING_NEXT")
        self.assertIsNone(self.service.current()["next"])
        self.assertEqual(self.service.current()["current"]["status"], "CLOSED")
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["deliveredMailCount"], 2)
        self.tables["seasons"].put_item(Item=next_season)
        self.assertTrue(self.service.advance())
        self.assertEqual(self.service.current()["current"]["seasonId"], "season-02")

    def test_score_transaction_losing_to_close_never_changes_snapshot(self):
        player, state = self.player(score=100)
        run, original = self.start(player), self.db.transact_write_items
        interrupted = [False]
        def close_first(**kwargs):
            if not interrupted[0]:
                interrupted[0] = True
                self.clock[0] += 1000
                self.assertTrue(self.service.advance())
            return original(**kwargs)
        self.db.transact_write_items = close_first
        with self.assertRaises(BossError) as closed:
            self.game.submit(player, state, self.score_payload(run, 1000))
        self.assertEqual(closed.exception.code, "BOSS_SEASON_CLOSED")
        self.complete()
        self.assertEqual(self.service.award("season-01", player)["score"], 100)
        self.assertEqual(get(self.tables["seasons"], self.game.run_key(player, run["runId"]))["status"], "RUNNING")

    def test_admin_transaction_losing_to_close_never_changes_snapshot(self):
        from boss_ranking import BossRankingService
        player, _ = self.player(score=100)
        admin = BossRankingService(self.tables["players"], self.tables["audit"], self.db,
                                   clock=lambda: self.clock[0], seasons=self.service)
        original, interrupted = self.db.transact_write_items, [False]
        def close_first(**kwargs):
            if not interrupted[0]:
                interrupted[0] = True
                self.clock[0] += 1000
                self.service.advance()
            return original(**kwargs)
        self.db.transact_write_items = close_first
        with self.assertRaises(BossError) as closed:
            admin.change("season-01", player, self.request(score=999), ACTOR)
        self.assertEqual(closed.exception.code, "BOSS_SEASON_CLOSED")
        self.complete()
        self.assertEqual(self.service.award("season-01", player)["score"], 100)

    def test_excluded_player_remains_inspectable_after_close_without_an_award(self):
        from boss_ranking import BossRankingService
        player, _ = self.player(score=100)
        admin = BossRankingService(self.tables["players"], self.tables["audit"], self.db,
                                   clock=lambda: self.clock[0], seasons=self.service)
        admin.change("season-01", player, self.request(), ACTOR, remove=True)
        self.close()
        self.complete()
        self.assertEqual(admin.get_entry("season-01", player)["entry"]["status"], "REMOVED")
        self.assertEqual(self.service.settlement("season-01")["participantCount"], 0)
        self.assertEqual(query(self.tables["players"], "mail#admin")["Items"], [])

    def test_snapshot_follows_one_mb_boundary_and_empty_page_cursor(self):
        for index in range(1, 22):
            self.player(index, score=1000 - index, padding="x" * 70000)
        self.close()
        self.worker.step("season-01", "execution-one")
        self.assertLess(self.service.settlement("season-01")["participantCount"], 21)
        self.assertEqual(self.service.settlement("season-01")["phase"], "SNAPSHOTTING")
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["participantCount"], 21)
        self.assertEqual(self.service.settlement("season-01")["deliveredMailCount"], 24)

    def test_empty_page_with_cursor_does_not_finish_snapshot(self):
        self.player(score=100)
        self.close()
        with patch("project_s_boss.settlement.query", return_value={"Items": [], "LastEvaluatedKey": {
                "pk": "boss#season-01", "sk": "score#000000000000#" + str(uuid.UUID(int=0))}}):
            self.worker.step("season-01", "execution-one")
        self.assertEqual(self.service.settlement("season-01")["phase"], "SNAPSHOTTING")
        self.complete()
        self.assertEqual(self.service.settlement("season-01")["participantCount"], 1)

    def test_permanent_run_deduplication_survives_operation_ledger_expiry(self):
        player, state = self.player()
        run = self.start(player)
        payload = self.score_payload(run)
        self.game.submit(player, state, payload)
        self.tables["players"].delete_item(Key={"pk": "player#" + player, "sk": "operation#" + payload["requestId"]})
        self.clock[0] += 31 * 86400
        self.assertTrue(self.game.submit(player, state, payload)["replayed"])
        with self.assertRaises(BossError):
            self.game.submit(player, state, {**payload, "requestId": str(uuid.uuid4())})
        with self.assertRaises(BossError) as used:
            self.game.start(player, {"seasonId": "season-01", "contentId": "season-01", "requestId": run["runId"]}, 10)
        self.assertEqual(used.exception.code, "BOSS_RUN_ALREADY_FINISHED")

    def test_game_ranking_batches_profiles_and_retries_unprocessed_keys(self):
        player, _ = self.player(score=100)
        self.player(2, score=99)
        original, calls = self.db.batch_get_item, []
        def throttled_once(**kwargs):
            calls.append(kwargs)
            if len(calls) == 1:
                return {"Responses": {}, "UnprocessedKeys": kwargs["RequestItems"]}
            return original(**kwargs)
        self.db.batch_get_item = throttled_once
        ranking = self.game.ranking(player)
        self.assertEqual(len(calls), 2)
        self.assertEqual(ranking["entries"][0]["displayName"], "Player 1")
        self.assertEqual(ranking["myEntry"]["rank"], 1)

    def test_ranking_uses_latest_profile_without_new_score(self):
        player, state = self.player(score=100)
        state["profile"].update(displayName="Renamed Player", countryCode="KR", languageCode="en", equippedProfileIconId="7")
        self.tables["players"].put_item(Item=state)
        ranking = self.game.ranking(player)
        for entry in (ranking["entries"][0], ranking["myEntry"]):
            self.assertEqual(entry["displayName"], "Renamed Player")
            self.assertEqual(entry["countryCode"], "KR")
            self.assertEqual(entry["profileIconId"], "7")
            self.assertEqual(entry["languageCode"], "en")
        state["profile"]["equippedProfileIconId"] = ""
        self.tables["players"].put_item(Item=state)
        self.assertEqual(self.game.ranking(player)["entries"][0]["profileIconId"], "0")

    def test_score_snapshot_keeps_country_for_temporarily_unavailable_profiles(self):
        player, state = self.player()
        state["profile"].update(countryCode="JP", languageCode="ko", equippedProfileIconId="5")
        self.game.submit(player, state, self.score_payload(self.start(player)))
        with patch.object(self.game, "profiles", return_value={}):
            entry = self.game.ranking(player)["myEntry"]
        self.assertEqual(entry["countryCode"], "JP")
        self.assertEqual(entry["profileIconId"], "5")

    def test_legacy_ranking_country_never_falls_back_to_language(self):
        player, _ = self.player(score=100)
        self.assertEqual(self.game.ranking(player)["myEntry"]["countryCode"], "")

    def test_http_roles_environment_routing_and_cursor_scope(self):
        import handler
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        for name in ("live-seasons", "live-players", "live-audit"):
            self.db.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
                AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
                KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        live = Seasons(resource.Table("live-seasons"), resource.Table("live-players"), resource.Table("live-audit"),
                       self.db, "live", lambda: self.clock[0])
        live.bootstrap(self.content, REWARDS, ends_at=self.clock[0] + 2000)
        def request(environment, suffix, role="viewer", method="GET", body=None):
            event = {"rawPath": f"/v1/environments/{environment}/boss-seasons/{suffix}",
                "requestContext": {"http": {"method": method}, "authorizer": {"jwt": {"claims": {
                    "sub": role, "email": "operator@example.com", "cognito:groups": role}}}}}
            if body is not None:
                event["body"] = json.dumps(body)
            return handler.lambda_handler(event, SimpleNamespace(aws_request_id="test-http"))
        with patch.object(handler, "_CONTEXT", None), patch.object(handler, "_CONTEXTS", {
                "dev": SimpleNamespace(boss_seasons=self.service), "live": SimpleNamespace(boss_seasons=live)}):
            response = request("live", "current")
            self.assertEqual(response["statusCode"], 200)
            self.assertEqual(json.loads(response["body"])["current"]["endsAt"], self.clock[0] + 2000)
            payload = self.request(endMode="CUSTOM_TIME", endsAt=self.clock[0] + 700)
            self.assertEqual(request("dev", "season-01/schedule", "operator", "PATCH", payload)["statusCode"], 403)
            self.assertEqual(request("dev", "season-01/schedule", "admin", "PATCH", payload)["statusCode"], 200)
            self.assertEqual(live.season("season-01")["endsAt"], self.clock[0] + 2000)
            self.assertEqual(request("staging", "current")["statusCode"], 404)
        cursor = self.service.list(limit=1)["nextCursor"]
        self.assertIsNotNone(cursor)
        with self.assertRaises(BossError):
            live.list(limit=1, cursor=cursor)


if __name__ == "__main__":
    unittest.main()
