"""Battle settlement integration tests against transactional DynamoDB (Moto)."""
import copy
import hashlib
import json
import os
import re
from pathlib import Path
import sys
import types
import unittest
import uuid
from datetime import datetime, timezone
from unittest.mock import patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
PRE_PRICE_CHECK_HERO_VERSION = "sha256:87beb5e4688d413b0eda80449bafdde2e073b72d2528f041a923e0bf004534e9"
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
sys.path.insert(0, str(INFRA / "country-lookup/python"))
from project_s_progression import (ProgressionError, ProgressionGame, grant,
    level_rights, protect_snapshot, required_exp)
from project_s_google_iap import (account_id_for_player, validate_google_test_consumable,
    commit_google_test_grant, commit_google_test_voided_purchase)


def inline_source():
    source = (INFRA / "cloudformation/project-s-dev-guest-crud.yml").read_text()
    code = source.split("      Code:\n        ZipFile: |\n", 1)[1].split("\n  GuestCrudFunctionLogGroup:", 1)[0]
    return "\n".join(line[10:] if line.startswith("          ") else line for line in code.splitlines())


def unity_hero_prices():
    prices = {}
    for path in (INFRA.parent / "Assets/Scripts/Hero/SO").glob("HeroData_*.asset"):
        source = path.read_text()
        hero_id = re.search(r"^  heroId: (\S+)\s*$", source, re.MULTILINE)
        price = re.search(r"^  price: (\d+)\s*$", source, re.MULTILINE)
        if not hero_id or not price or hero_id.group(1) in prices:
            raise ValueError(f"Missing or duplicate hero ID or invalid price in {path}")
        prices[hero_id.group(1)] = int(price.group(1))
    return prices


class ProgressionRulesTests(unittest.TestCase):
    def test_curve_and_cap_and_legacy_above_cap(self):
        self.assertEqual(sum(required_exp(level) for level in range(1, 30)), 55680)
        self.assertEqual(grant(1, 99, 1), (2, 0, 1))
        self.assertEqual(grant(1, 0, 330), (3, 90, 330))
        self.assertEqual(grant(29, 4999, 100), (30, 0, 1))
        self.assertEqual(grant(30, 4000, 100), (30, 0, 0))
        self.assertEqual(grant(40, 4000, 100), (40, 0, 0))
        self.assertEqual(grant(1, 330, 0), (3, 90, 0))

    def test_content_and_skill_boundaries(self):
        self.assertEqual(level_rights(1), (["main_stage"], [0, 1, 3, 4, 5, 6]))
        self.assertEqual(level_rights(2)[0], ["main_stage", "daily_gold", "daily_gem"])
        self.assertNotIn("season_boss", level_rights(4)[0])
        self.assertIn("season_boss", level_rights(5)[0])
        self.assertIn(9, level_rights(3)[1])
        self.assertIn(7, level_rights(5)[1])
        self.assertIn(8, level_rights(7)[1])
        self.assertEqual(set(level_rights(10)[0]), {"main_stage", "daily_gold", "daily_gem", "season_boss"})
        self.assertNotIn(2, level_rights(100)[1])


@mock_aws
class BattleSettlementTests(unittest.TestCase):
    def setUp(self):
        self.clock = [1_790_000_000]
        self.env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2", TABLE_NAME="players",
            SERVICE_CONTROL_TABLE_NAME="control", USER_DIRECTORY_TABLE_NAME="directory",
            EXPECTED_CLIENT_ENVIRONMENT="dev")
        self.env.start()
        self.addCleanup(self.env.stop)
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        self.table = resource.create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.ns = {}
        exec(compile(inline_source(), "guest-api", "exec"), self.ns)
        self.ns["time"] = types.SimpleNamespace(time=lambda: self.clock[0])
        self.api_factory = self.ns["progression_game"]
        self.player = "player-a"
        self.seed(self.player)
        self.game = ProgressionGame(self.table, self.db, "dev", self.ns["STAGE_CATALOG"],
            self.ns["materialized_resource_values"], self.ns["apply_reward_grant"],
            boss_ticket=lambda *_: 180, clock=lambda: self.clock[0])
        self.ns["progression_game"] = lambda: self.game

    def seed(self, player, level=1, exp=0):
        state = {"pk": "player#" + player, "sk": "state", "version": 1, "playerId": player,
                 "storageMode": "SERVER_ONLY_V1", "profile": {**self.ns["DEFAULT_PROFILE"], "level": level, "exp": exp}}
        self.table.put_item(Item=state)
        for item in self.ns["default_server_aggregate_items"](player, self.clock[0], True):
            self.table.put_item(Item=item)

    def row(self, sk, player=None):
        return self.game.read(player or self.player, sk)

    def request(self, action, **values):
        return self.game.dispatch(self.player, {"action": action, "requestId": str(uuid.uuid4()), **values})

    def start(self, content="main_stage", region=1, stage=1, **extra):
        return self.request("start", contentId=content, stageNumber=region, stageLevel=stage, **extra)["run"]

    def finish(self, run, reason="Clear", seconds=None, waves=None, health=999, hits=1):
        seconds = run["durationSeconds"] if seconds is None else seconds
        self.request("begin", runId=run["runId"])
        self.clock[0] += (seconds + 1) // 2
        return self.request("settle", runId=run["runId"], finishReason=reason, elapsedSeconds=seconds,
            completedWaves=run["totalWaves"] if waves is None else waves, healthPermille=health, validDamageEvents=hits)

    def test_first_clear_repeat_and_unlock_are_atomic_and_replayable(self):
        run = self.start()
        self.assertEqual(self.row("resource-state")["energy"], 25)
        result = self.finish(run)
        receipt = result["receipt"]
        self.assertEqual((receipt["earnedExp"], receipt["afterLevel"], receipt["afterExp"]), (150, 2, 50))
        self.assertEqual(receipt["newContentIds"], ["daily_gem", "daily_gold"])
        self.assertEqual(self.row("wallet")["gold"], 100)
        self.assertTrue(self.row("stage-state")["stages"][0]["cleared"])
        self.assertEqual(self.row("state")["profile"]["level"], 2)
        self.assertNotIn("expiresAt", self.row("battle-run#" + run["runId"]))
        replay = self.request("settle", runId=run["runId"], finishReason="GiveUp")
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["receipt"], receipt)
        self.assertEqual(self.row("wallet")["gold"], 100)
        second = self.finish(self.start(stage=2))
        self.assertEqual(second["receipt"]["earnedExp"], 180)
        self.assertEqual(second["receipt"]["newContentIds"], [])
        self.assertEqual(second["receipt"]["newSkillIds"], [9])
        self.assertEqual(self.finish(self.start())["receipt"]["earnedExp"], 100)

    def test_start_duplicate_cost_and_prepare_cancel_refund_once(self):
        payload = {"action": "start", "requestId": str(uuid.uuid4()), "contentId": "main_stage", "stageNumber": 1, "stageLevel": 1}
        run = self.game.dispatch(self.player, payload)["run"]
        self.assertTrue(self.game.dispatch(self.player, payload)["replayed"])
        self.assertEqual(self.row("resource-state")["energy"], 25)
        self.request("cancel", runId=run["runId"])
        self.request("cancel", runId=run["runId"])
        self.assertEqual(self.row("resource-state")["energy"], 30)
        self.assertIsNone(self.game.response(self.player)["run"])

    def test_running_cannot_refund_and_get_recovers_active_run(self):
        run = self.start()
        self.request("begin", runId=run["runId"])
        self.assertEqual(self.game.response(self.player)["run"]["status"], "RUNNING")
        with self.assertRaisesRegex(ProgressionError, "BATTLE_RUN_NOT_PREPARING"):
            self.request("cancel", runId=run["runId"])
        self.assertEqual(self.row("resource-state")["energy"], 25)

    def test_defeat_time_wave_and_giveup_rules(self):
        result = self.finish(self.start(), "Defeat", seconds=200, waves=10)
        self.assertEqual(result["receipt"]["earnedExp"], 25)
        self.assertEqual(self.row("wallet")["gold"], 0)
        self.assertEqual(self.finish(self.start(), "Defeat", seconds=59, waves=2)["receipt"]["earnedExp"], 0)
        self.assertEqual(self.finish(self.start(), "GiveUp", seconds=200, waves=10)["receipt"]["earnedExp"], 0)
        self.assertEqual(self.row("player-progression")["firstClearIds"], [])

    def test_clear_does_not_require_server_wall_clock_to_catch_up(self):
        run = self.start()
        self.request("begin", runId=run["runId"])
        result = self.request("settle", runId=run["runId"], finishReason="Clear",
            elapsedSeconds=run["durationSeconds"], completedWaves=run["totalWaves"], healthPermille=999)
        self.assertEqual(result["receipt"]["earnedExp"], 150)
        self.assertEqual(self.row("wallet")["gold"], 100)
        replay = self.request("settle", runId=run["runId"], finishReason="Clear",
            elapsedSeconds=run["durationSeconds"], completedWaves=run["totalWaves"], healthPermille=999)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["receipt"], result["receipt"])
        self.assertEqual(self.row("wallet")["gold"], 100)

    def test_short_clear_settles_for_every_content_type(self):
        for content, region, expected_exp in (("main_stage", 1, 150), ("daily_gold", 101, 60),
                                              ("daily_gem", 102, 60), ("season_boss", 0, 0)):
            for seconds in (0, 1):
                with self.subTest(content=content, seconds=seconds):
                    self.player = f"short-{content}-{seconds}"
                    self.seed(self.player, level=10)
                    extra = {"bossRunId": str(uuid.uuid4()), "seasonId": "current"} if region == 0 else {}
                    run = self.start(content, region, **extra)
                    result = self.finish(run, seconds=seconds)
                    self.assertEqual(result["receipt"]["earnedExp"], expected_exp)
                    self.assertEqual(self.row("battle-run#" + run["runId"])["status"], "SETTLED")
                    self.assertIsNone(self.game.response(self.player)["run"])

    def test_short_defeat_and_giveup_accept_completed_waves_without_a_time_gate(self):
        for reason in ("Defeat", "GiveUp"):
            with self.subTest(reason=reason):
                self.player = "short-" + reason
                self.seed(self.player)
                result = self.finish(self.start(), reason, seconds=0, waves=10)
                self.assertEqual(result["receipt"]["finishReason"], reason)
                self.assertEqual(result["receipt"]["earnedExp"], 0)
                self.assertIsNone(self.game.response(self.player)["run"])

    def test_reject_invalid_result_fields_incomplete_clear_and_other_account(self):
        run = self.start()
        self.request("begin", runId=run["runId"])
        valid = {"finishReason": "Clear", "elapsedSeconds": 0,
                 "completedWaves": run["totalWaves"], "healthPermille": 999, "validDamageEvents": 1}
        for field, value in (("elapsedSeconds", -1), ("elapsedSeconds", 7201), ("elapsedSeconds", True),
                             ("completedWaves", -1), ("completedWaves", run["totalWaves"] + 1),
                             ("healthPermille", 1001), ("validDamageEvents", -1)):
            with self.subTest(field=field, value=value), self.assertRaisesRegex(ProgressionError, "BATTLE_REQUEST_INVALID"):
                self.request("settle", runId=run["runId"], **{**valid, field: value})
        with self.assertRaisesRegex(ProgressionError, "BATTLE_RESULT_INVALID"):
            self.request("settle", runId=run["runId"], **{**valid, "healthPermille": 0})
        with self.assertRaisesRegex(ProgressionError, "BATTLE_WAVES_INVALID"):
            self.request("settle", runId=run["runId"], **{**valid, "completedWaves": run["totalWaves"] - 1})
        self.assertEqual(self.row("battle-run#" + run["runId"])["status"], "RUNNING")
        self.assertEqual(self.row("wallet")["gold"], 0)
        self.seed("other")
        with self.assertRaisesRegex(ProgressionError, "BATTLE_RUN_INVALID"):
            self.game.dispatch("other", {"action": "settle", "requestId": str(uuid.uuid4()), "runId": run["runId"]})

    def test_level_and_preceding_stage_gates_fail_before_cost(self):
        with self.assertRaisesRegex(ProgressionError, "CONTENT_LEVEL_LOCKED"):
            self.start("daily_gold", 101)
        with self.assertRaisesRegex(ProgressionError, "STAGE_LOCKED"):
            self.start(stage=2)
        self.assertEqual(self.row("resource-state")["energy"], 30)

    def test_pending_receipts_and_account_scoped_acknowledgement(self):
        receipt = self.finish(self.start())["receipt"]
        self.assertEqual(self.game.response(self.player)["pendingReceipts"], [receipt])
        self.request("acknowledge", receiptIds=[receipt["receiptId"]])
        self.assertEqual(self.game.response(self.player)["pendingReceipts"], [])
        self.assertTrue(self.request("acknowledge", receiptIds=[receipt["receiptId"]])["replayed"])

    def test_daily_dungeons_open_together_at_two_and_boss_at_five(self):
        for level in (1, 2, 4, 5):
            player = f"boundary-{level}"
            self.seed(player, level=level)
            for content, region, required in (("daily_gold", 101, 2), ("daily_gem", 102, 2), ("season_boss", 0, 5)):
                payload = {"action": "start", "requestId": str(uuid.uuid4()), "contentId": content,
                           "stageNumber": region, "stageLevel": 1 if region else 0}
                if not region:
                    payload.update(bossRunId=str(uuid.uuid4()), seasonId="current")
                before = self.row("resource-state", player)
                if level < required:
                    with self.assertRaisesRegex(ProgressionError, "CONTENT_LEVEL_LOCKED"):
                        self.game.dispatch(player, payload)
                    self.assertEqual(self.row("resource-state", player), before)
                else:
                    run = self.game.dispatch(player, payload)["run"]
                    self.assertEqual(run["contentId"], content)
                    self.assertEqual(self.row("resource-state", player)["dungeonKey"],
                                     before["dungeonKey"] - (1 if region else 0))
                    self.game.dispatch(player, {"action": "cancel", "requestId": str(uuid.uuid4()), "runId": run["runId"]})

    def test_daily_dungeon_settlement_uses_the_published_reward_table(self):
        self.seed(self.player, level=2)
        self.game = ProgressionGame(self.table, self.db, "dev", self.ns["STAGE_CATALOG"],
            self.ns["materialized_resource_values"], self.ns["apply_reward_grant"],
            boss_ticket=lambda *_: 180, clock=lambda: self.clock[0], stage_rewards=self.ns["stage_reward_pairs"])
        self.table.put_item(Item={"pk": "system#table#gold_dungeon", "sk": "CURRENT", "version": 1,
                                  "values": {"gold_dungeon.clear.1": 640, "gold_dungeon.perfect.1": 1000}})
        self.ns["TABLE_CACHE"]["value"] = None
        gold = self.row("wallet")["gold"]
        perfect = self.finish(self.start(content="daily_gold", region=101, stage=1), health=1000)
        self.assertEqual(perfect["receipt"]["grantedRewards"], [{"itemId": "gold", "count": 1000}])
        self.assertEqual(self.row("wallet")["gold"], gold + 1000)
        self.table.update_item(Key={"pk": "player#" + self.player, "sk": "resource-state"},
                               UpdateExpression="SET dungeonKey = :keys", ExpressionAttributeValues={":keys": 5})
        cleared = self.finish(self.start(content="daily_gold", region=101, stage=1), health=999)
        self.assertEqual(cleared["receipt"]["grantedRewards"], [{"itemId": "gold", "count": 640}])
        self.assertEqual(self.row("wallet")["gold"], gold + 1640)

    def test_existing_v1_accounts_refresh_rights_without_changing_progress_or_rewards(self):
        for level in (2, 5):
            player = f"legacy-{level}"
            self.seed(player, level=level, exp=17)
            old = self.game.ensure(player)
            old.update(policyVersion="player-level-v1", unlockedContentIds=["main_stage", "legacy_content"],
                       activeRunId="existing-run", firstClearIds=["1-1"], lastBossBonusDay="2026-10-27")
            self.table.put_item(Item=old)
            preserved = {key: self.row(key, player) for key in ("resource-state", "wallet", "skill-state", "stage-state")}
            updated = self.game.ensure(player)
            self.assertEqual(set(updated["unlockedContentIds"]), set(level_rights(level)[0]) | {"legacy_content"})
            self.assertEqual(updated["policyVersion"], "player-level-v2")
            self.assertEqual(updated["version"], old["version"] + 1)
            for key in ("level", "exp", "activeRunId", "firstClearIds", "lastBossBonusDay", "unlockedSkillIds"):
                self.assertEqual(updated[key], old[key])
            self.assertEqual(self.row("state", player)["profile"]["unlockedContentIds"], updated["unlockedContentIds"])
            self.assertEqual({key: self.row(key, player) for key in preserved}, preserved)
            self.assertEqual(self.game.rows(player, "progression-receipt#"), [])
            self.assertEqual(self.game.ensure(player), updated)

    def test_rights_refresh_retries_using_latest_progression(self):
        self.seed(self.player, level=2)
        old = self.game.ensure(self.player)
        old.update(policyVersion="player-level-v1", unlockedContentIds=["main_stage"])
        self.table.put_item(Item=old)
        original = self.game.commit
        calls = [0]
        def collide_once(rows):
            calls[0] += 1
            if calls[0] == 1:
                concurrent = {**old, "version": old["version"] + 1, "level": 5, "exp": 9}
                self.table.put_item(Item=concurrent)
                raise ClientError({"Error": {"Code": "TransactionCanceledException"}}, "TransactWriteItems")
            return original(rows)
        with patch.object(self.game, "commit", side_effect=collide_once):
            updated = self.game.ensure(self.player)
        self.assertEqual((updated["level"], updated["exp"]), (5, 9))
        self.assertIn("season_boss", updated["unlockedContentIds"])
        self.assertEqual(updated["version"], old["version"] + 2)

    def test_existing_rights_and_first_clear_survive_migration_without_exp(self):
        skills = self.ns["get_skill_state"](self.player)
        next(s for s in skills["skills"] if s["skillId"] == 8)["isOwned"] = True
        self.table.put_item(Item=skills)
        stages = self.ns["get_stage_state"](self.player)
        stages["stages"] = [{"stageNumber": 101, "stageLevel": 1, "cleared": True, "rewardBoxes": []}]
        self.table.put_item(Item=stages)
        self.table.put_item(Item={**self.game.key(self.player, "boss-rank#old"), "version": 1})
        row = self.game.ensure(self.player)
        self.assertIn(8, row["unlockedSkillIds"])
        self.assertIn("daily_gold", row["unlockedContentIds"])
        self.assertIn("season_boss", row["unlockedContentIds"])
        self.assertEqual(row["exp"], 0)
        self.assertIn("101-1", row["firstClearIds"])

    def test_boss_never_grants_rewards_across_days_seasons_or_finish_reasons(self):
        self.seed(self.player, level=10, exp=123)
        self.game.ensure(self.player)  # Canonicalize existing level rights before the reward comparison.
        def boss(season):
            return self.start("season_boss", 0, 0, bossRunId=str(uuid.uuid4()), seasonId=season)
        economy_before = {key: copy.deepcopy(self.row(key)) for key in
                          ("wallet", "resource-state", "hero-state", "skill-state", "stage-state")}
        first = None
        for day in range(2):
            for season in ("season-a", "season-b"):
                for reason in ("Clear", "Defeat", "GiveUp"):
                    for hits in (0, 10):
                        run = boss(season)
                        first = first or run
                        result = self.finish(run, reason, hits=hits)
                        receipt = result["receipt"]
                        for field in ("earnedExp", "awardedExp", "basicExp", "firstClearExp", "appliedExp"):
                            self.assertEqual(receipt[field], 0, (day, season, reason, hits, field))
                        self.assertEqual(receipt["grantedRewards"], [])
                        self.assertEqual(receipt["bonusDayKey"], "")
                        self.assertEqual((receipt["afterLevel"], receipt["afterExp"]), (10, 123))
                        replay = self.request("settle", runId=run["runId"], finishReason=reason,
                            elapsedSeconds=180, completedWaves=0, healthPermille=999, validDamageEvents=hits)
                        self.assertTrue(replay["replayed"])
                        self.assertEqual(replay["receipt"], receipt)
                        self.assertIsNone(self.game.response(self.player)["run"])
            self.clock[0] += 86400
        for key, before in economy_before.items():
            after = self.row(key)
            # Starting a run can materialize resource recovery and version metadata.
            if key == "resource-state":
                for field in ("energy", "dungeonKey", "normalKey", "epicKey"):
                    self.assertEqual(after[field], before[field])
            else:
                self.assertEqual({k: v for k, v in after.items() if k not in ("version", "updatedAt")},
                                 {k: v for k, v in before.items() if k not in ("version", "updatedAt")})
        self.assertEqual(self.row("player-progression")["lastBossBonusDay"], "")
        with self.assertRaisesRegex(ProgressionError, "BOSS_RUN_ALREADY_BOUND"):
            self.start("season_boss", 0, 0, bossRunId=self.row("battle-run#" + first["runId"])["bossRunId"], seasonId="season-a")

    def test_conflict_retries_without_partial_grant(self):
        run = self.start()
        self.request("begin", runId=run["runId"])
        self.clock[0] += 200
        original = self.game.commit
        calls = [0]
        def collide_once(rows):
            calls[0] += 1
            if calls[0] == 1:
                raise ClientError({"Error": {"Code": "TransactionCanceledException"}}, "TransactWriteItems")
            return original(rows)
        with patch.object(self.game, "commit", side_effect=collide_once):
            result = self.request("settle", runId=run["runId"], finishReason="Clear", elapsedSeconds=400,
                                  completedWaves=20, healthPermille=999)
        self.assertEqual(result["receipt"]["earnedExp"], 150)
        self.assertEqual(self.row("wallet")["gold"], 100)

    def test_exhausted_transaction_conflict_is_retryable_503_and_preserves_run(self):
        run = self.start()
        self.request("begin", runId=run["runId"])
        self.clock[0] += 200
        collision = ClientError({"Error": {"Code": "TransactionCanceledException"}}, "TransactWriteItems")
        with patch.object(self.game, "commit", side_effect=collision), self.assertRaises(ProgressionError) as caught:
            self.request("settle", runId=run["runId"], finishReason="Clear", elapsedSeconds=400,
                         completedWaves=20, healthPermille=999)
        self.assertEqual(caught.exception.code, "PROGRESSION_CONFLICT")
        self.assertEqual(caught.exception.status_code, 503)
        self.assertEqual(self.row("battle-run#" + run["runId"])["status"], "RUNNING")
        self.assertEqual(self.row("wallet")["gold"], 0)
        self.assertEqual(self.row("player-progression")["exp"], 0)
        result = self.request("settle", runId=run["runId"], finishReason="Clear", elapsedSeconds=400,
                              completedWaves=20, healthPermille=999)
        self.assertEqual(result["receipt"]["grantedRewards"], [{"itemId": "gold", "count": 100}])

    def test_profile_and_snapshot_cannot_forge_progression_or_skill_ownership(self):
        progression = self.game.ensure(self.player)
        state = self.row("state")
        projected = self.ns["profile_with_projection"](state,
            {"displayName": "Player", "equippedProfileIconId": "", "level": 99, "exp": 99999})
        self.assertEqual(projected["level"], 1)
        snapshot = {"profileState": {"profile": {"level": 99, "exp": 99999, "progressionVersion": 999}},
            "skills": {"skills": [{"skillId": 8, "isOwned": True, "level": 10, "exp": 40}]},
            "stages": {"stages": [{"stageNumber": 5, "stageLevel": 9, "cleared": True}]}}
        protected = protect_snapshot(snapshot, state["profile"], progression, self.row("stage-state"))
        self.assertEqual(protected["profileState"]["profile"]["level"], 1)
        self.assertFalse(protected["skills"]["skills"][0]["isOwned"])
        self.assertEqual(protected["skills"]["skills"][0]["exp"], 40)
        self.assertEqual(protected["stages"]["stages"], [])

    def test_pieces_do_not_unlock_in_mail_or_generic_reward_grant(self):
        self.game.ensure(self.player)
        wallet, resources, skills = (self.row(key) for key in ("wallet", "resource-state", "skill-state"))
        next_skills = self.ns["apply_reward_grant"](wallet, resources, skills, [["skill_8_piece", 5]], self.clock[0])[2]
        target = next(s for s in next_skills["skills"] if s["skillId"] == 8)
        self.assertFalse(target["isOwned"])
        self.assertEqual(target["exp"], 5)

        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        changes = self.ns["mail_reward_changes"](self.player, "skill_8_piece", 5, snapshot, self.clock[0])
        target = next(s for s in snapshot["skills"]["skills"] if s["skillId"] == 8)
        self.assertFalse(target["isOwned"])
        self.assertEqual(target["exp"], 5)

    def test_hero_fragments_settle_atomically_preserve_ownership_and_replay_once(self):
        stage = self.game.stages["1-1"]
        stage[4] = [["gold", 100], ["hero_hook_exp", 7], ["hero_hook_exp", 3], ["hero_shuri_exp", 5]]
        before = self.row("hero-state")
        run = self.start()
        result = self.finish(run)
        after = self.row("hero-state")
        by_id = {hero["heroId"]: hero for hero in after["heroes"]}
        self.assertEqual(by_id["hero_hook"]["exp"], 10)
        self.assertFalse(by_id["hero_hook"]["isOwned"])
        self.assertEqual(by_id["hero_hook"]["level"], 1)
        self.assertEqual(by_id["hero_shuri"]["exp"], 5)
        self.assertEqual(after["selectedHeroId"], before["selectedHeroId"])
        self.assertEqual(after["version"], before["version"] + 1)
        self.assertEqual(result["receipt"]["grantedRewards"],
                         [{"itemId": item, "count": count} for item, count in stage[4]])
        self.assertTrue(self.request("settle", runId=run["runId"], finishReason="Clear")["replayed"])
        self.assertEqual(self.row("hero-state"), after)
        refreshed = self.ns["economy_snapshot"](self.player, self.row("state"))
        self.assertEqual(next(h for h in refreshed["heroes"]["heroes"] if h["heroId"] == "hero_hook")["exp"], 10)

    def test_hero_overflow_rolls_back_wallet_clear_and_receipt(self):
        self.game.stages["1-1"][4] = [["gold", 100], ["hero_hook_exp", 2]]
        heroes = self.row("hero-state")
        next(h for h in heroes["heroes"] if h["heroId"] == "hero_hook")["exp"] = 999999
        self.table.put_item(Item=heroes)
        run = self.start()
        self.request("begin", runId=run["runId"])
        with self.assertRaisesRegex(self.ns["CommandError"], "REWARD_OVERFLOW"):
            self.request("settle", runId=run["runId"], finishReason="Clear", elapsedSeconds=0,
                         completedWaves=run["totalWaves"], healthPermille=999)
        self.assertEqual(self.row("wallet")["gold"], 0)
        self.assertEqual(self.row("hero-state"), heroes)
        self.assertEqual(self.row("stage-state")["stages"], [])
        self.assertEqual(self.row("battle-run#" + run["runId"])["status"], "RUNNING")
        self.assertIsNone(self.row("progression-receipt#" + run["runId"]))

    def test_hero_conflict_retries_from_latest_exp_without_lost_update(self):
        self.game.stages["1-1"][4] = [["hero_hook_exp", 7]]
        run = self.start()
        self.request("begin", runId=run["runId"])
        original = self.game.commit
        collided = [False]
        def collide_once(rows):
            if not collided[0]:
                collided[0] = True
                heroes = self.row("hero-state")
                next(h for h in heroes["heroes"] if h["heroId"] == "hero_hook")["exp"] = 20
                heroes["version"] += 1
                self.table.put_item(Item=heroes)
            return original(rows)
        with patch.object(self.game, "commit", side_effect=collide_once):
            self.request("settle", runId=run["runId"], finishReason="Clear", elapsedSeconds=0,
                         completedWaves=run["totalWaves"], healthPermille=999)
        self.assertEqual(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_hook")["exp"], 27)

    def test_one_time_stage_box_grants_hero_fragments_once(self):
        self.finish(self.start())
        state = self.row("state")
        state["profileMigrationVersion"] = self.ns["LEGACY_PROFILE_MIGRATION_VERSION"]
        self.table.put_item(Item=state)
        stages = self.row("stage-state")
        stages["contentVersion"] = next(iter(self.ns["LEGACY_STAGE_CONTENT_VERSIONS"]))
        self.table.put_item(Item=stages)
        self.ns["STAGE_REWARD_BOX_CATALOG"]["1-1-1"] = [["hero_hook_exp", 9]]
        payload = {"requestId": str(uuid.uuid4()), "contentVersion": self.ns["STAGE_CONTENT_VERSION"],
                   "stageNumber": 1, "stageLevel": 1, "boxIndex": 1,
                   **{"expected" + name + "Version": int(self.row(key)["version"])
                      for name, key in (("Wallet", "wallet"), ("Skill", "skill-state"),
                                        ("Stage", "stage-state"), ("Resource", "resource-state"))}}
        result = self.ns["claim_stage_reward"](self.player, self.row("state"), payload)
        heroes = self.row("hero-state")
        target = next(h for h in heroes["heroes"] if h["heroId"] == "hero_hook")
        self.assertEqual(target["exp"], 9)
        self.assertFalse(target["isOwned"])
        self.assertTrue(self.row("stage-state")["stages"][0]["rewardBoxes"][0]["claimed"])
        self.assertTrue(self.ns["claim_stage_reward"](self.player, self.row("state"), payload)["replayed"])
        self.assertEqual(self.row("hero-state"), heroes)
        payload.update(requestId=str(uuid.uuid4()), expectedStageVersion=int(self.row("stage-state")["version"]))
        with self.assertRaisesRegex(self.ns["CommandError"], "REWARD_BOX_ALREADY_CLAIMED"):
            self.ns["claim_stage_reward"](self.player, self.row("state"), payload)

    def test_hero_reward_registration_preserves_legacy_stage_progress(self):
        self.finish(self.start())
        stages = self.row("stage-state")
        stages["contentVersion"] = next(iter(self.ns["LEGACY_STAGE_CONTENT_VERSIONS"]))
        self.table.put_item(Item=stages)
        self.ns["require_stage_progress_migration"](self.row("stage-state"))
        self.assertEqual(self.row("stage-state"), stages)
        self.assertTrue(self.row("stage-state")["stages"][0]["cleared"])

    def test_every_hero_fragment_targets_its_declared_hero_without_mutating_input(self):
        heroes = self.row("hero-state")
        wallet, resources, skills = (self.row(key) for key in ("wallet", "resource-state", "skill-state"))
        for hero_id in self.ns["HERO_CATALOG"]:
            rewards = [[hero_id + "_exp", 7]]
            result = self.ns["apply_reward_grant"](wallet, resources, skills, rewards, self.clock[0], heroes)
            next_heroes = result[6]
            for hero in next_heroes["heroes"]:
                original = next(h for h in heroes["heroes"] if h["heroId"] == hero["heroId"])
                self.assertEqual(hero, {**original, "exp": original["exp"] + (7 if hero["heroId"] == hero_id else 0)})
            self.assertEqual(self.row("hero-state"), heroes)

    def test_player_exp_mail_personal_and_all_level_up_atomically_and_replay_once(self):
        for scope in ("PLAYER", "ALL"):
            with self.subTest(scope=scope):
                self.player = "exp-mail-" + scope.lower()
                self.seed(self.player)
                state = self.row("state")
                state["createdAt"] = self.clock[0] - 100
                self.table.put_item(Item=state)
                self.game.ensure(self.player)
                mail_id = str(self.clock[0]) + "-" + uuid.uuid4().hex
                mail = {"pk": "mail#all" if scope == "ALL" else "player#" + self.player,
                        "sk": "mail#" + mail_id, "mailId": mail_id, "scope": scope,
                        "itemId": "player_exp", "quantity": 330, "sentAt": self.clock[0],
                        "expiresAt": self.clock[0] + 86400, "title": {"ko": "경험치"}, "body": {"ko": "보상"}}
                self.table.put_item(Item=mail)
                payload = {"mailId": mail_id, "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0}
                result = self.ns["claim_mail"](self.player, self.row("state"), payload)
                self.assertFalse(result["replayed"])
                progression = self.row("player-progression")
                self.assertEqual((progression["level"], progression["exp"]), (3, 90))
                self.assertEqual(result["snapshot"]["profileState"]["profile"]["level"], 3)
                self.assertTrue(next(s for s in self.row("skill-state")["skills"] if s["skillId"] == 9)["isOwned"])
                self.assertTrue(self.ns["claim_mail"](self.player, self.row("state"), payload)["replayed"])
                self.assertEqual(self.row("player-progression"), progression)

    def test_every_rune_grade_can_be_prepared_as_mail_reward(self):
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        for rune_id in self.ns["RUNE_CATALOG"]:
            updated = copy.deepcopy(snapshot)
            changes, rows = self.ns["mail_reward_changes"](self.player, "rune_" + rune_id, 2, updated, self.clock[0])
            self.assertEqual(len(rows), 2)
            self.assertEqual({row["runeDefinitionId"] for row in rows}, {rune_id})
            self.assertEqual(changes[0][0]["totalCount"], 2)

    def test_progression_endpoint_returns_latest_canonical_snapshot_and_receipt(self):
        self.game.ensure(self.player)
        response = self.ns["progression_response"](self.player)
        self.assertEqual(response["snapshot"]["profileState"]["profile"]["progressionVersion"], 1)
        # A previously saved dev snapshot must not hide later canonical battle
        # rewards or stage/skill changes when the endpoint reads the economy.
        self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": response["snapshot"]})
        run = self.start()
        self.finish(run)
        response = self.ns["progression_response"](self.player)
        self.assertEqual(response["snapshot"]["profileState"]["profile"]["level"], 2)
        self.assertEqual(response["snapshot"]["wallet"]["gold"], 100)
        self.assertEqual(len(response["pendingReceipts"]), 1)

    def test_batched_stage_box_claims_survive_next_battle_start_and_settlement(self):
        def boxes(snapshot):
            stage = next(s for s in snapshot["stages"]["stages"] if (s["stageNumber"], s["stageLevel"]) == (1, 1))
            return stage["rewardBoxes"]

        def skill(snapshot):
            return next(s for s in snapshot["skills"]["skills"] if s["skillId"] == 0)

        receipt = self.finish(self.start(), health=1000)["receipt"]
        self.request("acknowledge", receiptIds=[receipt["receiptId"]])
        progression = self.ns["progression_response"]
        pending = progression(self.player)["snapshot"]
        self.assertCountEqual([b["boxIndex"] for b in boxes(pending)], [1, 2, 3])
        self.assertTrue(all(b["unlocked"] and not b["claimed"] for b in boxes(pending)))

        # SERVER_ONLY_V1 sends the three local claims and their payouts in one snapshot.
        gold, pieces = pending["wallet"]["gold"], skill(pending)["exp"]
        for box in boxes(pending):
            box["claimed"] = True
            for item, amount in self.ns["STAGE_REWARD_BOX_CATALOG"][f"1-1-{box['boxIndex']}"]:
                if item == "gold":
                    pending["wallet"]["gold"] += amount
                elif item == "skill_0_piece":
                    skill(pending)["exp"] += amount
                else:
                    self.fail(f"Unexpected stage 1-1 reward: {item}")
        saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": pending})

        started = progression(self.player, {"action": "start", "requestId": uuid.uuid4().hex,
                              "contentId": "main_stage", "stageNumber": 1, "stageLevel": 2})
        run = started["run"]
        self.request("begin", runId=run["runId"])
        settled = progression(self.player, {"action": "settle", "requestId": uuid.uuid4().hex,
                              "runId": run["runId"], "finishReason": "Clear", "healthPermille": 1000,
                              "elapsedSeconds": run["durationSeconds"], "completedWaves": run["totalWaves"]})
        clear_gold = sum(r["count"] for r in settled["receipt"]["grantedRewards"] if r["itemId"] == "gold")
        for phase, response, extra in (("save", saved, 0), ("start", started, 0), ("settle", settled, clear_gold)):
            with self.subTest(phase=phase):
                snapshot = response["snapshot"]
                self.assertEqual(snapshot["snapshotVersion"], 1)
                self.assertCountEqual([b["boxIndex"] for b in boxes(snapshot) if b["unlocked"] and b["claimed"]], [1, 2, 3])
                self.assertEqual(snapshot["wallet"]["gold"], gold + 3000 + extra)
                self.assertEqual(skill(snapshot)["exp"], pieces + 50)

    def test_future_request_metadata_does_not_block_battle_and_remains_non_authoritative(self):
        run = self.start(futureMetadata={"locale": "future", "cosmetic": "new"})
        self.request("begin", runId=run["runId"], futureMetadata={"display": 1})
        result = self.request("settle", runId=run["runId"], finishReason="GiveUp",
                              elapsedSeconds=0, completedWaves=0, healthPermille=1000,
                              validDamageEvents=0, futureMetadata={"claimedGold": 999999})
        self.assertEqual(result["receipt"]["finishReason"], "GiveUp")
        self.assertEqual(self.row("wallet")["gold"], 0)

    def test_new_main_stage_is_driven_by_server_content_catalog(self):
        # New server-owned stage data is sufficient; no separate chapter/level
        # allow-list must be updated to admit the newly configured stage.
        self.game.stages["6-10"] = copy.deepcopy(self.game.stages["1-1"])
        run = self.start(region=6, stage=10)
        self.assertEqual((run["stageNumber"], run["stageLevel"]), (6, 10))

    def test_future_snapshot_reason_saves_and_replays_without_special_effects(self):
        self.game.ensure(self.player)
        state = self.row("state")
        snapshot = self.ns["economy_snapshot"](self.player, state)
        legacy_run = {**self.ns["stage_run_key"](self.player), "status": "RUNNING"}
        self.table.put_item(Item=legacy_run)
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "FutureDisplayReason", "snapshot": snapshot}
        saved = self.ns["save_all_snapshot"](self.player, state, payload)
        self.assertEqual(self.row("player-snapshot")["trigger"], "FutureDisplayReason")
        self.assertEqual(self.table.get_item(Key=self.ns["stage_run_key"](self.player))["Item"], legacy_run)
        replay = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshotVersion"], saved["snapshotVersion"])

    def test_expired_preparation_keeps_refundable_key_reservation_without_ttl_deletion(self):
        self.seed(self.player, level=3)
        run = self.start("daily_gold", 101)
        self.assertEqual(self.row("resource-state")["dungeonKey"], 0)
        stored = self.row("battle-run#" + run["runId"])
        self.assertNotIn("expiresAt", stored, "DynamoDB TTL must not erase an unrefunded preparation.")
        self.clock[0] += 7201
        self.assertEqual(self.game.response(self.player)["run"]["status"], "PREPARING")
        self.request("cancel", runId=run["runId"])
        self.request("cancel", runId=run["runId"])
        self.assertEqual(self.row("resource-state")["dungeonKey"], 1)

    def test_existing_boss_run_without_ranking_still_preserves_legacy_access(self):
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        boss_table = resource.create_table(TableName="boss-history", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        boss_table.put_item(Item={"pk": "PLAYER#" + self.player, "sk": "RUN#" + str(uuid.uuid4()),
                                 "version": 1, "status": "FINISHED", "seasonId": "old-season"})
        with patch.dict(os.environ, BOSS_SEASON_TABLE_NAME="boss-history"):
            row = self.api_factory().ensure(self.player)
        self.assertIn("season_boss", row["unlockedContentIds"])
        self.assertEqual(row["level"], 1)

    def test_dev_save_all_cannot_overwrite_level_or_restore_stale_battle_economy(self):
        self.game.ensure(self.player)
        state = self.row("state")
        snapshot = self.ns["economy_snapshot"](self.player, state)
        snapshot["profileState"]["profile"].update(level=99, exp=99999)
        for skill in snapshot["skills"]["skills"]:
            skill["isOwned"] = True
        result = self.ns["save_all_snapshot"](self.player, state, {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        self.assertEqual(result["snapshot"]["profileState"]["profile"]["level"], 1)
        self.assertFalse(next(s for s in result["snapshot"]["skills"]["skills"] if s["skillId"] == 8)["isOwned"])
        stale = copy.deepcopy(result["snapshot"])
        run = self.start()
        stale["wallet"]["gold"] = 99999
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 1,
                "trigger": "ExplicitlyConfigured", "snapshot": stale})
        self.assertEqual(caught.exception.code, "PROGRESSION_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gold"], 0)


    def test_negative_gem_snapshot_roundtrip_and_stale_snapshot_rejection(self):
        self.game.ensure(self.player)
        state = self.row("state")
        snapshot = self.ns["economy_snapshot"](self.player, state)
        stale = copy.deepcopy(snapshot)
        snapshot["wallet"]["gem"] = -120
        result = self.ns["save_all_snapshot"](self.player, state, {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        self.assertEqual(result["snapshot"]["wallet"]["gem"], -120)
        self.assertEqual(self.row("wallet")["gem"], -120)
        self.assertEqual(self.ns["economy_snapshot"](self.player)["wallet"]["gem"], -120)
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                "trigger": "ExplicitlyConfigured", "snapshot": stale})
        self.assertEqual(caught.exception.code, "STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gem"], -120)

    def test_server_owned_gem_is_opt_in_for_exact_development_test_player(self):
        enabled = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true",
                   "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true",
                   "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player}
        fn = self.ns["google_play_test_server_owned_gem"]
        with patch.dict(os.environ, enabled):
            with patch.dict(os.environ, {"GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "false"}):
                self.assertFalse(fn(self.player))
            self.assertTrue(fn(self.player))
            self.assertFalse(fn("another-player"))
            with patch.dict(os.environ, {"GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "false"}):
                self.assertTrue(fn(self.player))
            with patch.dict(os.environ, {"GOOGLE_PLAY_IAP_TEST_ENABLED": "false"}):
                self.assertTrue(fn(self.player))
            with patch.dict(os.environ, {"GOOGLE_PLAY_IAP_TEST_PLAYER_ID": "another-player"}):
                self.assertTrue(fn(self.player))
            with patch.dict(self.ns, {"EXPECTED_CLIENT_ENVIRONMENT": "live"}):
                self.assertFalse(fn(self.player))

    def test_server_owned_test_wallet_rejects_client_gem_change_without_losing_other_state(self):
        self.game.ensure(self.player)
        initial = self.ns["economy_snapshot"](self.player, self.row("state"))
        initial = json.loads(json.dumps(initial, default=int))
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags):
            altered = copy.deepcopy(initial)
            altered["wallet"].update(gem=120, gold=45)
            payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                       "trigger": "ExplicitlyConfigured", "snapshot": altered}
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual(error.exception.code, "SERVER_OWNED_GEM_CONFLICT")
            self.assertEqual((self.row("wallet")["gem"], self.row("wallet")["gold"]), (0, 0))
            self.assertIsNone(self.row("player-snapshot"))
            allowed = copy.deepcopy(initial)
            allowed["wallet"]["gold"] = 45
            payload.update(requestId=uuid.uuid4().hex, snapshot=allowed)
            result = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual((result["snapshot"]["wallet"]["gem"], result["snapshot"]["wallet"]["gold"]), (0, 45))
        # A later deployment disabling Play or changing the selected player
        # must not silently make an opted-in wallet client-authoritative again.
        flags.update(GOOGLE_PLAY_IAP_TEST_ENABLED="false", GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED="false",
                     GOOGLE_PLAY_IAP_TEST_PLAYER_ID="another-player")
        with patch.dict(os.environ, flags):
            current = json.loads(json.dumps(result["snapshot"], default=int))
            current["wallet"]["gem"] = 120
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": result["snapshotVersion"],
                    "trigger": "ExplicitlyConfigured", "snapshot": current})
            self.assertEqual(error.exception.code, "SERVER_OWNED_GEM_CONFLICT")
            self.assertEqual(self.row("wallet")["gem"], 0)

    def test_server_owned_test_snapshot_does_not_overwrite_independent_server_item(self):
        self.game.ensure(self.player)
        snapshot = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        # A server command grants an item without advancing snapshotVersion.
        heroes = self.row("hero-state")
        heroes["version"] += 1
        heroes["heroes"][0]["exp"] += 9
        self.table.put_item(Item=heroes)
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "ExplicitlyConfigured", "snapshot": snapshot}
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags), self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("hero-state")["heroes"][0]["exp"], heroes["heroes"][0]["exp"])
        self.assertIsNone(self.row("player-snapshot"))

    def test_activating_gem_authority_wins_race_against_old_client_snapshot(self):
        self.game.ensure(self.player)
        snapshot = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        snapshot["wallet"]["gem"] = 500
        original_db = self.ns["DYNAMODB"]
        table, player = self.table, self.player

        class RaceActivation:
            def transact_write_items(self, **kwargs):
                table.put_item(Item={"pk": "player#" + player, "sk": "gem-authority",
                                     "mode": "SERVER_OWNED_GEM_TEST_V1", "createdAt": 123})
                return original_db.transact_write_items(**kwargs)

        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "ExplicitlyConfigured", "snapshot": snapshot}
        with patch.dict(os.environ, {"GOOGLE_PLAY_IAP_TEST_ENABLED": "false",
                                     "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "false"}), \
                patch.dict(self.ns, {"DYNAMODB": RaceActivation()}), \
                self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(error.exception.code, "RETRY_LATER")
        self.assertEqual(self.row("wallet")["gem"], 0)
        self.assertIsNone(self.row("player-snapshot"))
        self.assertEqual(self.row("gem-authority")["mode"], "SERVER_OWNED_GEM_TEST_V1")

    def test_server_owned_test_wallet_keeps_pending_progress_during_refund_rebase(self):
        self.game.ensure(self.player)
        baseline = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": baseline})
        pending = json.loads(json.dumps(saved["snapshot"], default=int))
        pending["wallet"]["gold"] += 17
        wallet, row = self.row("wallet"), self.row("player-snapshot")
        previous_wallet_version = wallet["version"]
        wallet.update(gem=-120, version=previous_wallet_version + 1)
        row["snapshot"]["wallet"].update(gem=-120, version=previous_wallet_version + 1)
        row["snapshotVersion"] = row["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=row)
        self.table.put_item(Item={"pk": "player#" + self.player,
            "sk": "google-iap-refund#snapshot#00000000000000000002",
            "fromSnapshotVersion": 1, "toSnapshotVersion": 2,
            "fromWalletVersion": previous_wallet_version, "toWalletVersion": previous_wallet_version + 1,
            "fromGem": 0, "toGem": -120, "gemAdjustment": -120})
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 1,
                   "trigger": "ExplicitlyConfigured", "snapshot": pending, "allowRefundRebase": True}
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags):
            result = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual((result["snapshot"]["wallet"]["gem"], result["snapshot"]["wallet"]["gold"]), (-120, 17))
            self.assertTrue(self.ns["save_all_snapshot"](self.player, self.row("state"), payload)["replayed"])

    def prepare_server_owned_hero_purchase(self, gems=None, hero_id="hero_cozic"):
        self.game.ensure(self.player)
        price = unity_hero_prices()[hero_id]
        wallet = self.row("wallet")
        wallet["gem"] = price + 600 if gems is None else gems
        self.table.put_item(Item=wallet)
        initial = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags):
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                "trigger": "ExplicitlyConfigured", "snapshot": initial})
        snapshot = json.loads(json.dumps(saved["snapshot"], default=int))
        request = {"command": "PurchaseHeroTest", "requestId": uuid.uuid4().hex,
                   "heroId": hero_id, "expectedGemCost": price, "contentVersion": self.ns["HERO_CONTENT_VERSION"],
                   "expectedSnapshotVersion": snapshot["snapshotVersion"],
                   "expectedWalletVersion": snapshot["wallet"]["version"],
                   "expectedHeroVersion": snapshot["heroes"]["version"]}
        return flags, request

    def test_test_hero_purchase_commits_and_replays_one_server_priced_grant(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            result = self.ns["purchase_test_hero"](self.player, request)
            self.assertFalse(result["replayed"])
            self.assertEqual((result["gemCost"], result["snapshot"]["wallet"]["gem"]), (request["expectedGemCost"], 600))
            self.assertTrue(next(h for h in result["snapshot"]["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
            self.assertEqual(result["snapshot"]["snapshotVersion"], result["committedSnapshotVersion"])
            replay = self.ns["purchase_test_hero"](self.player, request)
            self.assertTrue(replay["replayed"])
            self.assertEqual((replay["gemCost"], replay["snapshot"]["wallet"]["gem"]), (request["expectedGemCost"], 600))
            changed = {**request, "heroId": "hero_dunk"}
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, changed)
            self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.row("wallet")["gem"], 600)
        self.assertEqual(self.row("player-snapshot")["snapshotVersion"], 2)

    def test_test_hero_ownership_cannot_be_forged_or_revoked_by_snapshot(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            initial = json.loads(json.dumps(self.row("player-snapshot")["snapshot"], default=int))
            forged = copy.deepcopy(initial)
            next(h for h in forged["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"] = True
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": initial["snapshotVersion"],
                    "trigger": "ExplicitlyConfigured", "snapshot": forged})
            self.assertEqual(error.exception.code, "SERVER_OWNED_HERO_CONFLICT")
            self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
            purchased = self.ns["purchase_test_hero"](self.player, request)
            snapshot = json.loads(json.dumps(purchased["snapshot"], default=int))
            revoked = copy.deepcopy(snapshot)
            next(h for h in revoked["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"] = False
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                    "trigger": "ExplicitlyConfigured", "snapshot": revoked})
            self.assertEqual(error.exception.code, "SERVER_OWNED_HERO_CONFLICT")
            valid = copy.deepcopy(snapshot)
            hero = next(h for h in valid["heroes"]["heroes"] if h["heroId"] == "hero_cozic")
            hero.update(level=2, exp=10)
            other = next(h for h in valid["heroes"]["heroes"] if h["heroId"] == "hero_shuri")
            other.update(level=2, exp=20)
            valid["wallet"]["gold"] += 7
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                "trigger": "ExplicitlyConfigured", "snapshot": valid})["snapshot"]
        actual = next(h for h in saved["heroes"]["heroes"] if h["heroId"] == "hero_cozic")
        other = next(h for h in saved["heroes"]["heroes"] if h["heroId"] == "hero_shuri")
        self.assertEqual((actual["isOwned"], actual["level"], actual["exp"]), (True, 2, 10))
        self.assertEqual((other["level"], other["exp"]), (2, 20))
        self.assertEqual(saved["wallet"]["gold"], snapshot["wallet"]["gold"] + 7)

    def test_test_hero_purchase_is_single_item_and_fails_closed_on_debt(self):
        flags, request = self.prepare_server_owned_hero_purchase(gems=-120)
        with patch.dict(os.environ, flags):
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, request)
            self.assertEqual(error.exception.code, "TEST_HERO_FINAL_INSUFFICIENT_CURRENCY")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, request)
            self.assertEqual(error.exception.code, "TEST_HERO_FINAL_INSUFFICIENT_CURRENCY")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, {**request, "requestId": uuid.uuid4().hex, "heroId": "hero_shuri"})
            self.assertEqual(error.exception.code, "TEST_HERO_NOT_SUPPORTED")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, {**request, "gemCost": 1})
            self.assertEqual(error.exception.code, "COMMAND_INVALID")
        self.assertEqual(self.row("wallet")["gem"], -120)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])

    def test_all_seven_hero_purchases_are_priced_replayable_and_protected(self):
        prices = {hero: price for hero, price in unity_hero_prices().items() if price > 0}
        self.assertTrue(prices)
        for index, (hero_id, price) in enumerate(prices.items()):
            with self.subTest(hero_id=hero_id):
                self.player = "hero-catalog-" + str(index)
                self.seed(self.player)
                flags, request = self.prepare_server_owned_hero_purchase(hero_id=hero_id)
                with patch.dict(os.environ, flags):
                    before = json.loads(json.dumps(self.row("player-snapshot")["snapshot"], default=int))
                    forged = copy.deepcopy(before)
                    next(h for h in forged["heroes"]["heroes"] if h["heroId"] == hero_id)["isOwned"] = True
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["save_all_snapshot"](self.player, self.row("state"), {
                            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": before["snapshotVersion"],
                            "trigger": "ExplicitlyConfigured", "snapshot": forged})
                    self.assertEqual(error.exception.code, "SERVER_OWNED_HERO_CONFLICT")
                    purchased = self.ns["purchase_test_hero"](self.player, request)
                    replayed = self.ns["purchase_test_hero"](self.player, request)
                    self.assertEqual((purchased["heroId"], purchased["gemCost"]), (hero_id, price))
                    self.assertEqual(purchased["snapshot"]["wallet"]["gem"], 600)
                    self.assertEqual(replayed["snapshot"]["wallet"]["gem"], 600)
                    self.assertTrue(replayed["replayed"])
                    self.assertTrue(next(h for h in replayed["snapshot"]["heroes"]["heroes"] if h["heroId"] == hero_id)["isOwned"])
                    revoked = json.loads(json.dumps(purchased["snapshot"], default=int))
                    next(h for h in revoked["heroes"]["heroes"] if h["heroId"] == hero_id)["isOwned"] = False
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["save_all_snapshot"](self.player, self.row("state"), {
                            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": revoked["snapshotVersion"],
                            "trigger": "ExplicitlyConfigured", "snapshot": revoked})
                    self.assertEqual(error.exception.code, "SERVER_OWNED_HERO_CONFLICT")
                    self.assertEqual(self.row("wallet")["gem"], 600)

    def test_other_hero_price_mismatch_cannot_charge(self):
        flags, request = self.prepare_server_owned_hero_purchase(hero_id="hero_firero")
        wrong = {**request, "expectedGemCost": request["expectedGemCost"] + 1}
        with patch.dict(os.environ, flags):
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_hero"](self.player, wrong)
                self.assertEqual(error.exception.code, "TEST_HERO_FINAL_PRICE_MISMATCH")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, request)
            self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_firero")["isOwned"])

    def test_hero_test_catalog_matches_unity_asset_prices(self):
        prices = unity_hero_prices()
        self.assertEqual(prices, {key: hero["purchaseGemPrice"] for key, hero in self.ns["HERO_CATALOG"].items()})
        self.assertEqual({key: price for key, price in prices.items() if price > 0}, self.ns["TEST_HERO_PURCHASE_PRICES"])

    def test_hero_purchase_rejects_invalid_expected_gem_cost_before_recording(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            for value in (-1, 2**31, True, False, None, str(request["expectedGemCost"]), 1.5):
                with self.subTest(value=value):
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["purchase_test_hero"](self.player, {**request, "expectedGemCost": value})
                    self.assertEqual(error.exception.code, "COMMAND_INVALID")
        self.assertIsNone(self.ns["get_operation"](self.player, request["requestId"]))
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)

    def test_legacy_hero_purchase_without_receipt_cannot_charge_at_new_price(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        price = request.pop("expectedGemCost")
        request["contentVersion"] = PRE_PRICE_CHECK_HERO_VERSION
        with patch.dict(os.environ, flags):
            for first, retry in (({}, {"expectedGemCost": 0}), ({"expectedGemCost": 0}, {})):
                request["requestId"] = uuid.uuid4().hex
                for fields in (first, retry):
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["purchase_test_hero"](self.player, {**request, **fields})
                    self.assertEqual(error.exception.code, "TEST_HERO_FINAL_PRICE_MISMATCH")
                operation = self.ns["get_operation"](self.player, request["requestId"])
                self.assertEqual(operation["rejectionCode"], "TEST_HERO_FINAL_PRICE_MISMATCH")
        self.assertEqual(self.row("wallet")["gem"], price + 600)
        self.assertEqual(self.row("player-snapshot")["snapshotVersion"], 1)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == request["heroId"])["isOwned"])

    def test_committed_legacy_hero_purchase_replays_original_price_with_missing_or_zero_cost(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            first = self.ns["purchase_test_hero"](self.player, request)
            # Preserve the actual grant and receipt, but give the operation the pre-upgrade request hash.
            price = request.pop("expectedGemCost")
            request["contentVersion"] = PRE_PRICE_CHECK_HERO_VERSION
            operation = self.ns["get_operation"](self.player, request["requestId"])
            legacy_body = json.dumps(request, sort_keys=True, separators=(",", ":")).encode()
            operation["requestHash"] = hashlib.sha256(legacy_body).hexdigest()
            self.table.put_item(Item=operation)
            hero = request["heroId"]
            with patch.dict(self.ns["HERO_CATALOG"][hero], {"purchaseGemPrice": price + 1}), \
                    patch.dict(self.ns["TEST_HERO_PURCHASE_PRICES"], {hero: price + 1}):
                for payload in (request, {**request, "expectedGemCost": 0}):
                    replay = self.ns["purchase_test_hero"](self.player, payload)
                    self.assertTrue(replay["replayed"])
                    self.assertEqual(replay["gemCost"], price)
                    self.assertEqual(replay["committedSnapshotVersion"], first["committedSnapshotVersion"])
        self.assertEqual(self.row("wallet")["gem"], 600)
        self.assertEqual(self.row("player-snapshot")["snapshotVersion"], 2)

    def test_test_hero_catalog_price_mismatch_cannot_charge_or_grant(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        catalog = self.ns["HERO_CATALOG"]["hero_cozic"]
        with patch.dict(os.environ, flags), patch.dict(catalog, {"purchaseGemPrice": request["expectedGemCost"] + 1}), \
                self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["purchase_test_hero"](self.player, request)
        self.assertEqual(error.exception.code, "TEST_HERO_FINAL_PRICE_MISMATCH")
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
        self.assertEqual(self.row("player-snapshot")["snapshotVersion"], 1)
        self.assertEqual(self.ns["get_operation"](self.player, request["requestId"])["rejectionCode"],
                         "TEST_HERO_FINAL_PRICE_MISMATCH")
        with patch.dict(os.environ, flags), self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["purchase_test_hero"](self.player, request)
        self.assertEqual(error.exception.code, "TEST_HERO_FINAL_PRICE_MISMATCH")

    def test_test_hero_final_owned_rejection_is_replayed_unchanged(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            result = self.ns["purchase_test_hero"](self.player, request)
            snapshot = json.loads(json.dumps(result["snapshot"], default=int))
            retry = {**request, "requestId": uuid.uuid4().hex,
                     "expectedSnapshotVersion": snapshot["snapshotVersion"],
                     "expectedWalletVersion": snapshot["wallet"]["version"],
                     "expectedHeroVersion": snapshot["heroes"]["version"]}
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_hero"](self.player, retry)
                self.assertEqual(error.exception.code, "TEST_HERO_FINAL_ALREADY_OWNED")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_hero"](self.player, {**retry, "heroId": "hero_dunk"})
            self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.row("wallet")["gem"], 600)

    def test_test_hero_success_wins_concurrent_price_rejection(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        catalog, original_db = self.ns["HERO_CATALOG"]["hero_cozic"], self.ns["DYNAMODB"]
        ns, player = self.ns, self.player
        price = request["expectedGemCost"]

        class SuccessWins:
            def transact_write_items(self, **kwargs):
                with patch.dict(ns, {"DYNAMODB": original_db}), patch.dict(catalog, {"purchaseGemPrice": price}):
                    inner = ns["purchase_test_hero"](player, request)
                    assert not inner["replayed"]
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(catalog, {"purchaseGemPrice": price + 1}), \
                patch.dict(ns, {"DYNAMODB": SuccessWins()}):
            result = ns["purchase_test_hero"](player, request)
        self.assertTrue(result["replayed"])
        self.assertEqual((result["gemCost"], result["snapshot"]["wallet"]["gem"]), (price, 600))
        self.assertTrue(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])

    def test_test_hero_rejection_wins_concurrent_success(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        catalog, original_db = self.ns["HERO_CATALOG"]["hero_cozic"], self.ns["DYNAMODB"]
        ns, player = self.ns, self.player
        price = request["expectedGemCost"]
        rejected = []

        class RejectionWins:
            def transact_write_items(self, **kwargs):
                with patch.dict(ns, {"DYNAMODB": original_db}), patch.dict(catalog, {"purchaseGemPrice": price + 1}):
                    try:
                        ns["purchase_test_hero"](player, request)
                    except ns["CommandError"] as error:
                        rejected.append(error.code)
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(ns, {"DYNAMODB": RejectionWins()}), \
                self.assertRaises(ns["CommandError"]) as error:
            ns["purchase_test_hero"](player, request)
        self.assertEqual(rejected, ["TEST_HERO_FINAL_PRICE_MISMATCH"])
        self.assertEqual(error.exception.code, "TEST_HERO_FINAL_PRICE_MISMATCH")
        self.assertEqual(self.row("wallet")["gem"], price + 600)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])

    def test_test_hero_rejection_not_final_if_other_state_changed_before_commit(self):
        flags, request = self.prepare_server_owned_hero_purchase(gems=-120)
        original_db, ns, table, player = self.ns["DYNAMODB"], self.ns, self.table, self.player

        class RewardWins:
            def transact_write_items(self, **kwargs):
                key = {"pk": "player#" + player, "sk": "skill-state"}
                skill = table.get_item(Key=key)["Item"]
                skill["version"] += 1
                table.put_item(Item=skill)
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(ns, {"DYNAMODB": RewardWins()}), \
                self.assertRaises(ns["CommandError"]) as error:
            ns["purchase_test_hero"](player, request)
        self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        self.assertIsNone(ns["get_operation"](player, request["requestId"]))
        self.assertEqual(self.row("wallet")["gem"], -120)

    def prepare_server_owned_energy_purchase(self, gems=120):
        flags, _ = self.prepare_server_owned_hero_purchase(gems=gems)
        snapshot = json.loads(json.dumps(self.row("player-snapshot")["snapshot"], default=int))
        request = {"command": "PurchaseEnergyTest", "requestId": uuid.uuid4().hex,
                   "expectedSnapshotVersion": snapshot["snapshotVersion"],
                   "expectedWalletVersion": snapshot["wallet"]["version"],
                   "expectedResourceVersion": snapshot["resources"]["version"]}
        return flags, request, snapshot

    def test_test_energy_purchase_charges_100_grants_20_and_replays_once(self):
        flags, request, before = self.prepare_server_owned_energy_purchase()
        with patch.dict(os.environ, flags):
            first = self.ns["purchase_test_energy"](self.player, request)
            self.assertFalse(first["replayed"])
            self.assertEqual((first["gemCost"], first["energyGranted"]), (100, 20))
            self.assertEqual(first["snapshot"]["wallet"]["gem"], 20)
            self.assertEqual(first["snapshot"]["resources"]["energy"], before["resources"]["energy"] + 20)
            self.assertEqual(first["energyPurchaseDayKey"], self.ns["korean_day_key"](self.clock[0]))
            self.assertEqual(first["energyPurchasesToday"], 1)
            replay = self.ns["purchase_test_energy"](self.player, request)
            self.assertTrue(replay["replayed"])
            self.assertEqual((replay["gemCost"], replay["energyGranted"], replay["snapshot"]["wallet"]["gem"]), (100, 20, 20))
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_energy"](self.player, {**request, "expectedWalletVersion": request["expectedWalletVersion"] + 1})
            self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.row("wallet")["gem"], 20)

    def test_test_energy_counter_cannot_be_forged_by_snapshot_but_other_progress_saves(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        with patch.dict(os.environ, flags):
            purchase = self.ns["purchase_test_energy"](self.player, request)
            snapshot = json.loads(json.dumps(purchase["snapshot"], default=int))
            server_day = purchase["energyPurchaseDayKey"]
            for field, value in (("energyPurchaseDayKey", ""), ("energyPurchasesToday", 0),
                                 ("energyPurchaseVersion", 0)):
                with self.subTest(field=field):
                    tampered = copy.deepcopy(snapshot)
                    tampered["resources"][field] = value
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["save_all_snapshot"](self.player, self.row("state"), {
                            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                            "trigger": "ExplicitlyConfigured", "snapshot": tampered})
                    self.assertEqual(error.exception.code, "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT")
                    self.assertEqual((self.row("resource-state")["energyPurchaseDayKey"],
                                      self.row("resource-state")["energyPurchasesToday"]), (server_day, 1))
            valid = copy.deepcopy(snapshot)
            valid["wallet"]["gold"] += 17
            valid["resources"].update(energy=20, normalKey=valid["resources"]["normalKey"] + 1,
                                      serverNow=self.clock[0], nextEnergyRecoveryAt=self.clock[0] + 120,
                                      energyAdDayKey=server_day, energyAdsClaimedToday=1)
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                "trigger": "ExplicitlyConfigured", "snapshot": valid})["snapshot"]
        self.assertEqual((saved["wallet"]["gold"], saved["resources"]["energy"]), (snapshot["wallet"]["gold"] + 17, 20))
        self.assertEqual(saved["resources"]["normalKey"], snapshot["resources"]["normalKey"] + 1)
        self.assertEqual((saved["resources"]["energyPurchaseDayKey"], saved["resources"]["energyPurchasesToday"]),
                         (server_day, 1))
        self.assertEqual((saved["resources"]["energyAdDayKey"], saved["resources"]["energyAdsClaimedToday"]),
                         (server_day, 1))
        self.assertEqual(saved["resources"]["nextEnergyRecoveryAt"], self.clock[0] + 120)

    def test_test_energy_counter_rollover_uses_kst_server_date(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        with patch.dict(os.environ, flags):
            purchase = self.ns["purchase_test_energy"](self.player, request)
            snapshot = json.loads(json.dumps(purchase["snapshot"], default=int))
            original_day = purchase["energyPurchaseDayKey"]
            # Changing to today's count zero on the same KST day is forbidden.
            reset = copy.deepcopy(snapshot)
            reset["resources"].update(energyPurchaseDayKey=original_day, energyPurchasesToday=0)
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                    "trigger": "ExplicitlyConfigured", "snapshot": reset})
            self.assertEqual(error.exception.code, "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT")
            self.clock[0] += 86400
            today = self.ns["korean_day_key"](self.clock[0])
            self.assertGreater(today, original_day)
            for day, count in (("2099-01-01", 0), (today, 1)):
                with self.subTest(day=day, count=count):
                    forged = copy.deepcopy(snapshot)
                    forged["resources"].update(energyPurchaseDayKey=day, energyPurchasesToday=count)
                    with self.assertRaises(self.ns["CommandError"]) as error:
                        self.ns["save_all_snapshot"](self.player, self.row("state"), {
                            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                            "trigger": "ExplicitlyConfigured", "snapshot": forged})
                    self.assertEqual(error.exception.code, "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT")
            rollover = copy.deepcopy(snapshot)
            rollover["resources"].update(energyPurchaseDayKey=today, energyPurchasesToday=0)
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                "trigger": "ExplicitlyConfigured", "snapshot": rollover})["snapshot"]
        self.assertEqual((saved["resources"]["energyPurchaseDayKey"], saved["resources"]["energyPurchasesToday"]), (today, 0))

    def test_test_energy_counter_rollover_waits_until_kst_midnight(self):
        # 14:59:59 UTC is 23:59:59 in Korea; a client cannot advance the
        # server-owned counter to tomorrow before the server's KST boundary.
        self.clock[0] = int(datetime(2026, 11, 16, 14, 59, 59, tzinfo=timezone.utc).timestamp())
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        with patch.dict(os.environ, flags):
            purchase = self.ns["purchase_test_energy"](self.player, request)
            self.assertEqual(purchase["energyPurchaseDayKey"], "2026-11-16")
            snapshot = json.loads(json.dumps(purchase["snapshot"], default=int))
            next_day = copy.deepcopy(snapshot)
            next_day["resources"].update(energyPurchaseDayKey="2026-11-17", energyPurchasesToday=0)
            payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snapshot["snapshotVersion"],
                       "trigger": "ExplicitlyConfigured", "snapshot": next_day}
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual(error.exception.code, "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT")
            self.clock[0] += 1
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)["snapshot"]
            self.assertEqual((saved["resources"]["energyPurchaseDayKey"], saved["resources"]["energyPurchasesToday"]),
                             ("2026-11-17", 0))

    def test_test_energy_purchase_materializes_recovery_before_adding_energy(self):
        self.game.ensure(self.player)
        wallet, resources = self.row("wallet"), self.row("resource-state")
        wallet["gem"] = 120
        resources.update(energy=0, energyUpdatedAt=self.clock[0])
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=resources)
        snapshot = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags):
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
            saved = json.loads(json.dumps(saved["snapshot"], default=int))
            request = {"command": "PurchaseEnergyTest", "requestId": uuid.uuid4().hex,
                       "expectedSnapshotVersion": saved["snapshotVersion"],
                       "expectedWalletVersion": saved["wallet"]["version"],
                       "expectedResourceVersion": saved["resources"]["version"]}
            self.clock[0] += 301
            result = self.ns["purchase_test_energy"](self.player, request)
        self.assertEqual(result["snapshot"]["resources"]["energy"], 21)
        self.assertEqual(result["energyGranted"], 20)

    def test_test_energy_purchase_daily_limit_resets_at_korean_midnight(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase(gems=1000)
        with patch.dict(os.environ, flags):
            result = None
            for _ in range(5):
                result = self.ns["purchase_test_energy"](self.player, request)
                self.assertEqual(result["energyPurchasesToday"], _ + 1)
                snap = json.loads(json.dumps(result["snapshot"], default=int))
                request = {"command": "PurchaseEnergyTest", "requestId": uuid.uuid4().hex,
                           "expectedSnapshotVersion": snap["snapshotVersion"],
                           "expectedWalletVersion": snap["wallet"]["version"],
                           "expectedResourceVersion": snap["resources"]["version"]}
            forged = copy.deepcopy(snap)
            forged["resources"]["energyPurchasesToday"] = 0
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": snap["snapshotVersion"],
                    "trigger": "ExplicitlyConfigured", "snapshot": forged})
            self.assertEqual(error.exception.code, "SERVER_OWNED_ENERGY_PURCHASE_CONFLICT")
            self.assertEqual(self.row("resource-state")["energyPurchasesToday"], 5)
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_energy"](self.player, request)
                self.assertEqual(error.exception.code, "TEST_ENERGY_FINAL_DAILY_LIMIT")
            self.assertEqual(self.row("wallet")["gem"], 500)
            self.clock[0] += 86400
            request["requestId"] = uuid.uuid4().hex
            after = self.ns["purchase_test_energy"](self.player, request)
            self.assertEqual(after["energyPurchasesToday"], 1)
            self.assertEqual(after["energyPurchaseDayKey"], self.ns["korean_day_key"](self.clock[0]))
            self.assertEqual(after["snapshot"]["wallet"]["gem"], 400)

    def test_test_energy_rejections_are_final_and_do_not_consume(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase(gems=-100)
        with patch.dict(os.environ, flags):
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_energy"](self.player, request)
                self.assertEqual(error.exception.code, "TEST_ENERGY_FINAL_INSUFFICIENT_CURRENCY")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_energy"](self.player, {**request, "gemCost": 1})
            self.assertEqual(error.exception.code, "COMMAND_INVALID")
        self.assertEqual(self.row("wallet")["gem"], -100)

    def test_test_energy_storage_limit_rejection_does_not_charge(self):
        self.game.ensure(self.player)
        wallet, resources = self.row("wallet"), self.row("resource-state")
        wallet["gem"] = 120
        resources.update(energy=999_999_981, energyUpdatedAt=self.clock[0])
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=resources)
        initial = json.loads(json.dumps(self.ns["economy_snapshot"](self.player, self.row("state")), default=int))
        flags = {"GOOGLE_PLAY_IAP_TEST_ENABLED": "true", "GOOGLE_PLAY_IAP_TEST_PLAYER_ID": self.player,
                 "GOOGLE_PLAY_SERVER_OWNED_GEM_TEST_ENABLED": "true"}
        with patch.dict(os.environ, flags):
            saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                "trigger": "ExplicitlyConfigured", "snapshot": initial})
            snap = json.loads(json.dumps(saved["snapshot"], default=int))
            request = {"command": "PurchaseEnergyTest", "requestId": uuid.uuid4().hex,
                       "expectedSnapshotVersion": snap["snapshotVersion"],
                       "expectedWalletVersion": snap["wallet"]["version"],
                       "expectedResourceVersion": snap["resources"]["version"]}
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_energy"](self.player, request)
                self.assertEqual(error.exception.code, "TEST_ENERGY_FINAL_STORAGE_LIMIT")
        self.assertEqual((self.row("wallet")["gem"], self.row("resource-state")["energy"]), (120, 999_999_981))

    def prepare_energy_daily_limit(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase(gems=1000)
        with patch.dict(os.environ, flags):
            for _ in range(5):
                result = self.ns["purchase_test_energy"](self.player, request)
                snapshot = json.loads(json.dumps(result["snapshot"], default=int))
                request = {"command": "PurchaseEnergyTest", "requestId": uuid.uuid4().hex,
                           "expectedSnapshotVersion": snapshot["snapshotVersion"],
                           "expectedWalletVersion": snapshot["wallet"]["version"],
                           "expectedResourceVersion": snapshot["resources"]["version"]}
        return flags, request

    def test_test_energy_next_day_success_wins_concurrent_prior_day_rejection(self):
        flags, request = self.prepare_energy_daily_limit()
        original_db, ns, player = self.ns["DYNAMODB"], self.ns, self.player
        clock = self.clock

        class NextDaySuccessWins:
            def transact_write_items(self, **kwargs):
                clock[0] += 86400
                with patch.dict(ns, {"DYNAMODB": original_db}):
                    inner = ns["purchase_test_energy"](player, request)
                    assert not inner["replayed"]
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(ns, {"DYNAMODB": NextDaySuccessWins()}):
            result = ns["purchase_test_energy"](player, request)
        self.assertTrue(result["replayed"])
        self.assertEqual((result["energyPurchasesToday"], result["snapshot"]["wallet"]["gem"]), (1, 400))

    def test_test_energy_prior_day_rejection_wins_concurrent_next_day_success(self):
        flags, request = self.prepare_energy_daily_limit()
        original_db, ns, player = self.ns["DYNAMODB"], self.ns, self.player
        clock, rejected = self.clock, []
        clock[0] += 86400

        class PriorDayRejectionWins:
            def transact_write_items(self, **kwargs):
                clock[0] -= 86400
                with patch.dict(ns, {"DYNAMODB": original_db}):
                    try:
                        ns["purchase_test_energy"](player, request)
                    except ns["CommandError"] as error:
                        rejected.append(error.code)
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(ns, {"DYNAMODB": PriorDayRejectionWins()}), \
                self.assertRaises(ns["CommandError"]) as error:
            ns["purchase_test_energy"](player, request)
        self.assertEqual(rejected, ["TEST_ENERGY_FINAL_DAILY_LIMIT"])
        self.assertEqual(error.exception.code, "TEST_ENERGY_FINAL_DAILY_LIMIT")
        self.assertEqual(self.row("wallet")["gem"], 500)

    def test_test_energy_purchase_fails_closed_if_refund_wins(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        wallet, item = self.row("wallet"), self.row("player-snapshot")
        wallet.update(gem=0, version=wallet["version"] + 1)
        item["snapshot"]["wallet"].update(gem=0, version=wallet["version"])
        item["snapshotVersion"] = item["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=item)
        with patch.dict(os.environ, flags):
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_energy"](self.player, request)
                self.assertEqual(error.exception.code, "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_energy"](self.player, {**request, "expectedWalletVersion": request["expectedWalletVersion"] + 1})
            self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        self.assertEqual(self.row("wallet")["gem"], 0)
        self.assertEqual(self.ns["get_operation"](self.player, request["requestId"])["rejectionCode"],
                         "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")

    def test_test_hero_replay_after_later_refund_returns_current_state_without_double_charge(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        with patch.dict(os.environ, flags):
            first = self.ns["purchase_test_hero"](self.player, request)
            wallet, item = self.row("wallet"), self.row("player-snapshot")
            wallet.update(gem=480, version=wallet["version"] + 1)
            item["snapshot"]["wallet"].update(gem=480, version=wallet["version"])
            item["snapshotVersion"] = item["snapshot"]["snapshotVersion"] = 3
            self.table.put_item(Item=wallet)
            self.table.put_item(Item=item)
            replay = self.ns["purchase_test_hero"](self.player, request)
        self.assertTrue(replay["replayed"])
        self.assertEqual((replay["committedSnapshotVersion"], replay["snapshot"]["snapshotVersion"]), (2, 3))
        self.assertEqual((replay["gemCost"], replay["snapshot"]["wallet"]["gem"]), (request["expectedGemCost"], 480))
        self.assertTrue(next(h for h in replay["snapshot"]["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
        self.assertEqual(self.row("wallet")["gem"], 480)
        self.assertFalse(first["replayed"])

    def test_test_hero_purchase_detects_refund_between_capture_and_commit(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        wallet, item = self.row("wallet"), self.row("player-snapshot")
        remaining = request["expectedGemCost"] + 480
        wallet.update(gem=remaining, version=wallet["version"] + 1)
        item["snapshot"]["wallet"].update(gem=remaining, version=wallet["version"])
        item["snapshotVersion"] = item["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=item)
        with patch.dict(os.environ, flags):
            for _ in range(2):
                with self.assertRaises(self.ns["CommandError"]) as error:
                    self.ns["purchase_test_hero"](self.player, request)
                self.assertEqual(error.exception.code, "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gem"], remaining)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
        self.assertEqual(self.ns["get_operation"](self.player, request["requestId"])["rejectionCode"],
                         "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")

    def assert_test_purchase_success_wins_stale_rejection_race(self, flags, request, function_name):
        ns, player, original_get = self.ns, self.player, self.ns["get_operation"]
        calls = []
        def racing_get(player_id, request_id):
            existing = original_get(player_id, request_id)
            if not calls:
                self.assertIsNone(existing)
                calls.append(True)
                # The first invocation observed no operation just before a
                # concurrent identical request committed its purchase.
                with patch.dict(ns, {"get_operation": original_get}):
                    first = ns[function_name](player, request)
                    self.assertFalse(first["replayed"])
                return None
            return existing
        with patch.dict(os.environ, flags), patch.dict(ns, {"get_operation": racing_get}):
            result = ns[function_name](player, request)
        self.assertTrue(result["replayed"])
        self.assertEqual(result["committedSnapshotVersion"], 2)
        self.assertNotIn("rejectionCode", original_get(player, request["requestId"]))
        return result

    def test_test_hero_success_wins_concurrent_stale_rejection(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        result = self.assert_test_purchase_success_wins_stale_rejection_race(flags, request, "purchase_test_hero")
        self.assertEqual(result["snapshot"]["wallet"]["gem"], 600)
        self.assertTrue(next(h for h in result["snapshot"]["heroes"]["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])

    def test_test_energy_success_wins_concurrent_stale_rejection(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        result = self.assert_test_purchase_success_wins_stale_rejection_race(flags, request, "purchase_test_energy")
        self.assertEqual((result["snapshot"]["wallet"]["gem"], result["energyGranted"]), (20, 20))

    def test_test_energy_future_or_aggregate_only_conflict_remains_nonfinal(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        with patch.dict(os.environ, flags):
            future = {**request, "expectedSnapshotVersion": request["expectedSnapshotVersion"] + 1}
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_energy"](self.player, future)
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
            self.assertIsNone(self.ns["get_operation"](self.player, request["requestId"]))
            resources = self.row("resource-state")
            resources["version"] += 1
            self.table.put_item(Item=resources)
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["purchase_test_energy"](self.player, request)
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
            self.assertIsNone(self.ns["get_operation"](self.player, request["requestId"]))

    def assert_test_final_stale_rejection_survives_lost_response(self, flags, request, function_name, final_code):
        ns, player, table, original_db = self.ns, self.player, self.table, self.ns["DYNAMODB"]
        item = self.row("player-snapshot")
        item["snapshotVersion"] = item["snapshot"]["snapshotVersion"] = request["expectedSnapshotVersion"] + 1
        table.put_item(Item=item)

        class LostResponse:
            def transact_write_items(self, **kwargs):
                original_db.transact_write_items(**kwargs)
                raise ConnectionError("response lost after server commit")

        with patch.dict(os.environ, flags):
            with patch.dict(ns, {"DYNAMODB": LostResponse()}), self.assertRaises(ConnectionError):
                ns[function_name](player, request)
            self.assertEqual(ns["get_operation"](player, request["requestId"])["rejectionCode"], final_code)
            for _ in range(2):
                with self.assertRaises(ns["CommandError"]) as error:
                    ns[function_name](player, request)
                self.assertEqual(error.exception.code, final_code)

    def test_test_hero_final_stale_rejection_survives_lost_response(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        self.assert_test_final_stale_rejection_survives_lost_response(
            flags, request, "purchase_test_hero", "TEST_HERO_FINAL_STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)

    def test_test_energy_final_stale_rejection_survives_lost_response(self):
        flags, request, _ = self.prepare_server_owned_energy_purchase()
        self.assert_test_final_stale_rejection_survives_lost_response(
            flags, request, "purchase_test_energy", "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gem"], 120)

    def test_test_hero_stale_rejection_not_final_if_snapshot_condition_no_longer_holds(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        original = copy.deepcopy(self.row("player-snapshot"))
        advanced = copy.deepcopy(original)
        advanced["snapshotVersion"] = advanced["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=advanced)
        original_db, ns, table = self.ns["DYNAMODB"], self.ns, self.table
        class SnapshotChanged:
            def transact_write_items(self, **kwargs):
                # Exercise the transaction guard: if its evidence no longer
                # holds, it must not record a supposedly final rejection.
                table.put_item(Item=original)
                return original_db.transact_write_items(**kwargs)
        with patch.dict(os.environ, flags), patch.dict(ns, {"DYNAMODB": SnapshotChanged()}), \
                self.assertRaises(ns["CommandError"]) as error:
            ns["purchase_test_hero"](self.player, request)
        self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        self.assertIsNone(ns["get_operation"](self.player, request["requestId"]))
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)

    def test_test_hero_purchase_does_not_overwrite_concurrent_server_reward(self):
        flags, request = self.prepare_server_owned_hero_purchase()
        original_db = self.ns["DYNAMODB"]
        table, player = self.table, self.player

        class RaceReward:
            def transact_write_items(self, **kwargs):
                key = {"pk": "player#" + player, "sk": "skill-state"}
                skills = table.get_item(Key=key)["Item"]
                skills["version"] += 1
                table.put_item(Item=skills)
                return original_db.transact_write_items(**kwargs)

        with patch.dict(os.environ, flags), patch.dict(self.ns, {"DYNAMODB": RaceReward()}), \
                self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["purchase_test_hero"](self.player, request)
        self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        self.assertEqual(self.row("wallet")["gem"], request["expectedGemCost"] + 600)
        self.assertFalse(next(h for h in self.row("hero-state")["heroes"] if h["heroId"] == "hero_cozic")["isOwned"])
    def test_refund_only_rebase_preserves_pending_changes_and_replays_once(self):
        self.game.ensure(self.player)
        baseline = self.ns["economy_snapshot"](self.player, self.row("state"))
        baseline["wallet"]["gem"] = 40
        saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": baseline})
        pending = copy.deepcopy(saved["snapshot"])
        pending["wallet"]["gem"] = 10  # 30 gems spent before the local save
        pending["wallet"]["gold"] += 17
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 1,
                   "trigger": "ExplicitlyConfigured", "snapshot": pending, "allowRefundRebase": True}
        payload = json.loads(json.dumps(payload, default=int))  # actual API JSON converts DynamoDB Decimal values
        wallet = self.row("wallet")
        row = self.row("player-snapshot")
        from_wallet = wallet["version"]
        wallet.update(gem=-80, version=from_wallet + 1)
        row["snapshot"]["wallet"].update(gem=-80, version=from_wallet + 1)
        row["snapshotVersion"] = row["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=row)
        self.table.put_item(Item={"pk": "player#" + self.player,
            "sk": "google-iap-refund#snapshot#00000000000000000002",
            "fromSnapshotVersion": 1, "toSnapshotVersion": 2,
            "fromWalletVersion": from_wallet, "toWalletVersion": from_wallet + 1,
            "fromGem": 40, "toGem": -80, "gemAdjustment": -120})
        # A command can change an aggregate without bumping snapshotVersion.
        # None of those changes may be overwritten by this rebase.
        for sk in ("state", "resource-state", "hero-state", "skill-state", "stage-state", "box-state", "rune-state"):
            current = self.row(sk)
            changed = copy.deepcopy(current)
            changed["version"] += 1
            self.table.put_item(Item=changed)
            with self.subTest(aggregate=sk), self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
            self.table.put_item(Item=current)
        result = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(result["snapshot"]["wallet"]["gem"], -110)
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 17)
        self.assertEqual((result["refundGemAdjustment"], result["committedSnapshotVersion"]), (-120, 3))
        replay = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual((replay["refundGemAdjustment"], replay["committedSnapshotVersion"]), (-120, 3))
        self.assertEqual(self.row("wallet")["gem"], -110)
        changed = copy.deepcopy(payload)
        changed["snapshot"]["wallet"]["gem"] += 1
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["save_all_snapshot"](self.player, self.row("state"), changed)
        self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")
        # A later aggregate-only mutation must not masquerade as the original
        # result, even when the snapshot version itself is unchanged.
        for sk in ("state", "wallet", "resource-state", "hero-state", "skill-state", "stage-state", "box-state", "rune-state"):
            current = self.row(sk)
            changed = copy.deepcopy(current)
            changed["version"] += 1
            self.table.put_item(Item=changed)
            with self.subTest(replay_aggregate=sk), self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
            self.table.put_item(Item=current)

    def test_refund_rebase_requires_a_known_chain_and_opt_in(self):
        self.game.ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": snapshot})
        for opt_in in (False, True):
            with self.subTest(opt_in=opt_in), self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {
                    "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                    "trigger": "ExplicitlyConfigured", "snapshot": snapshot, "allowRefundRebase": opt_in})
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")

    def test_two_refunds_rebase_as_one_adjustment_and_reject_side_effect_triggers(self):
        self.game.ensure(self.player)
        baseline = self.ns["economy_snapshot"](self.player, self.row("state"))
        baseline["wallet"]["gem"] = 40
        saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": baseline})
        pending = json.loads(json.dumps(saved["snapshot"], default=int))
        pending["wallet"]["gem"] = 10
        wallet = self.row("wallet")
        row = self.row("player-snapshot")
        old_wallet_version = int(wallet["version"])
        for version, gem in ((2, 40), (3, -80)):
            self.table.put_item(Item={"pk": "player#" + self.player,
                "sk": f"google-iap-refund#snapshot#{version:020d}",
                "fromSnapshotVersion": version - 1, "toSnapshotVersion": version,
                "fromWalletVersion": old_wallet_version + version - 2,
                "toWalletVersion": old_wallet_version + version - 1,
                "fromGem": gem, "toGem": gem - 120, "gemAdjustment": -120})
        wallet.update(gem=-200, version=old_wallet_version + 2)
        row["snapshot"]["wallet"].update(gem=-200, version=old_wallet_version + 2)
        row["snapshotVersion"] = row["snapshot"]["snapshotVersion"] = 3
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=row)
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 1,
                   "trigger": "ExplicitlyConfigured", "snapshot": pending, "allowRefundRebase": True}
        for changes in ({"devProgression": True}, {"mailIds": ["mail-a"]}):
            with self.subTest(changes=changes), self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), {**payload, **changes})
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        stage_payload = {**payload, "trigger": "StageEnded"}
        run = {**self.ns["stage_run_key"](self.player), "runId": "different-device", "status": "ACTIVE"}
        self.table.put_item(Item=run)
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.ns["save_all_snapshot"](self.player, self.row("state"), stage_payload)
        self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
        self.assertEqual(self.table.get_item(Key=self.ns["stage_run_key"](self.player))["Item"], run)
        self.table.delete_item(Key=self.ns["stage_run_key"](self.player))

        # A run may be created after the preflight read; the conditional
        # transaction must reject rather than delete that unrelated run.
        original_db = self.ns["DYNAMODB"]
        table = self.table
        class ConcurrentRun:
            def transact_write_items(self, **kwargs):
                table.put_item(Item=run)
                return original_db.transact_write_items(**kwargs)
        self.ns["DYNAMODB"] = ConcurrentRun()
        try:
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.ns["save_all_snapshot"](self.player, self.row("state"), stage_payload)
            self.assertEqual(error.exception.code, "STATE_REVISION_CONFLICT")
            self.assertEqual(self.table.get_item(Key=self.ns["stage_run_key"](self.player))["Item"], run)
            self.assertEqual(self.row("wallet")["gem"], -200)
        finally:
            self.ns["DYNAMODB"] = original_db
        self.table.delete_item(Key=self.ns["stage_run_key"](self.player))
        result = self.ns["save_all_snapshot"](self.player, self.row("state"), stage_payload)
        self.assertEqual((result["snapshot"]["wallet"]["gem"], result["refundGemAdjustment"]), (-230, -240))
        self.assertEqual(result["committedSnapshotVersion"], 4)

    def test_actual_google_void_then_save_rebases_uncommitted_spend(self):
        self.player = str(uuid.uuid4())
        self.seed(self.player)
        self.game.ensure(self.player)
        initial = self.ns["economy_snapshot"](self.player, self.row("state"))
        initial["wallet"]["gem"] = 40
        self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": initial})
        purchase = {"testPurchaseContext": {"fopType": "TEST"},
                    "purchaseStateContext": {"purchaseState": "PURCHASED"},
                    "obfuscatedExternalAccountId": account_id_for_player(self.player),
                    "productLineItem": [{"productId": "projects.gems.handful",
                        "productOfferDetails": {"quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        grant = validate_google_test_consumable(purchase, "test-token", player_id=self.player)
        commit_google_test_grant(self.table, self.db, player_id=self.player, grant=grant,
                                 expected_snapshot_version=1, now=self.clock[0])
        pending = self.ns["economy_snapshot"](self.player, self.row("state"))
        pending = json.loads(json.dumps(pending, default=int))
        pending["wallet"]["gem"] -= 30
        commit_google_test_voided_purchase(self.table, self.db,
            voided_purchase={"purchaseToken": "test-token", "voidedTimeMillis": "200000"}, now=self.clock[0] + 1)
        payload = {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 2,
            "trigger": "ItemPurchased", "snapshot": pending, "allowRefundRebase": True}
        original_db = self.ns["DYNAMODB"]
        class LostResponse:
            def transact_write_items(self, **kwargs):
                original_db.transact_write_items(**kwargs)
                raise TimeoutError("response lost")
        self.ns["DYNAMODB"] = LostResponse()
        try:
            with self.assertRaises(TimeoutError):
                self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        finally:
            self.ns["DYNAMODB"] = original_db
        result = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(result["replayed"])
        self.assertEqual((result["snapshot"]["wallet"]["gem"], result["refundGemAdjustment"]), (10, -120))

    def test_refund_rebase_preserves_rewarded_ad_counter(self):
        self.game.ensure(self.player)
        initial = self.ns["economy_snapshot"](self.player, self.row("state"))
        initial["wallet"]["gem"] = 40
        saved = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "ExplicitlyConfigured", "snapshot": initial})
        pending = json.loads(json.dumps(saved["snapshot"], default=int))
        pending["wallet"]["gem"] = 10
        pending["resources"].update(energyAdVersion=1, energyAdDayKey="2026-11-16", energyAdsClaimedToday=1)
        wallet, row = self.row("wallet"), self.row("player-snapshot")
        old_version = int(wallet["version"])
        self.table.put_item(Item={"pk": "player#" + self.player,
            "sk": "google-iap-refund#snapshot#00000000000000000002",
            "fromSnapshotVersion": 1, "toSnapshotVersion": 2,
            "fromWalletVersion": old_version, "toWalletVersion": old_version + 1,
            "fromGem": 40, "toGem": -80, "gemAdjustment": -120})
        wallet.update(gem=-80, version=old_version + 1)
        row["snapshot"]["wallet"].update(gem=-80, version=old_version + 1)
        row["snapshotVersion"] = row["snapshot"]["snapshotVersion"] = 2
        self.table.put_item(Item=wallet)
        self.table.put_item(Item=row)
        result = self.ns["save_all_snapshot"](self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 1,
            "trigger": "RewardedAd", "snapshot": pending, "allowRefundRebase": True})
        self.assertEqual(result["snapshot"]["wallet"]["gem"], -110)
        self.assertEqual(result["snapshot"]["resources"]["energyAdsClaimedToday"], 1)
    def test_negative_gem_bounds_do_not_relax_other_resources(self):
        self.game.ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        for section, field, value in (("wallet", "gem", -1_000_000_001),
                                      ("wallet", "gem", 1_000_000_001),
                                      ("wallet", "gem", True),
                                      ("wallet", "gold", -1),
                                      ("resources", "energy", -1)):
            invalid = copy.deepcopy(snapshot)
            invalid[section][field] = value
            with self.subTest(section=section, field=field, value=value):
                with self.assertRaises(self.ns["CommandError"]):
                    self.ns["normalize_player_snapshot"](invalid)
        snapshot["wallet"]["gem"] = -1_000_000_000
        self.assertEqual(self.ns["normalize_player_snapshot"](snapshot)["wallet"]["gem"], -1_000_000_000)

    def test_gem_rewards_offset_debt_but_other_negative_resources_remain_invalid(self):
        self.game.ensure(self.player)
        wallet, resources, skills = (self.row(key) for key in ("wallet", "resource-state", "skill-state"))
        wallet["gem"] = -120
        result = self.ns["apply_reward_grant"](wallet, resources, skills, [["gem", 50]], self.clock[0])
        self.assertEqual(result[0]["gem"], -70)
        result = self.ns["apply_reward_grant"](wallet, resources, skills, [["gem", 150]], self.clock[0])
        self.assertEqual(result[0]["gem"], 30)
        wallet["gold"] = -1
        with self.assertRaises(self.ns["CommandError"]):
            self.ns["apply_reward_grant"](wallet, resources, skills, [["gold", 50]], self.clock[0])

    def test_gem_mail_reward_offsets_debt(self):
        self.game.ensure(self.player)
        wallet = self.row("wallet")
        wallet["gem"] = -120
        self.table.put_item(Item=wallet)
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        changes, _ = self.ns["mail_reward_changes"](self.player, "gem", 50, snapshot, self.clock[0])
        self.assertEqual(snapshot["wallet"]["gem"], -70)
        self.assertEqual(changes[0][0]["gem"], -70)

    def test_negative_gems_cannot_buy_hero(self):
        self.game.ensure(self.player)
        wallet, heroes = self.row("wallet"), self.row("hero-state")
        state = self.row("state")
        state["profileMigrationVersion"] = self.ns["LEGACY_PROFILE_MIGRATION_VERSION"]
        wallet["gem"] = -120
        self.table.put_item(Item=wallet)
        with self.assertRaises(self.ns["CommandError"]) as caught:
            self.ns["purchase_hero"](self.player, state, {
                "requestId": uuid.uuid4().hex,
                "contentVersion": self.ns["HERO_CONTENT_VERSION"],
                "expectedWalletVersion": int(wallet["version"]),
                "expectedHeroVersion": int(heroes["version"]),
                "heroId": "hero_hook"})
        self.assertEqual(caught.exception.code, "INSUFFICIENT_CURRENCY")
        self.assertEqual(self.row("wallet")["gem"], -120)

    def test_energy_purchase_snapshot_and_replay_preserve_overflow_and_daily_count(self):
        self.game.ensure(self.player)
        state = self.row("state")
        snapshot = self.ns["economy_snapshot"](self.player, state)
        self.assertEqual(snapshot["resources"]["energyPurchaseVersion"], 1)
        snapshot["wallet"]["gem"] = 900
        snapshot["resources"].update(energy=50, energyPurchaseDayKey="2026-10-29", energyPurchasesToday=1)
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "ItemPurchased", "snapshot": snapshot}
        saved = self.ns["save_all_snapshot"](self.player, state, payload)
        replay = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshotVersion"], saved["snapshotVersion"])
        self.assertEqual(self.row("wallet")["gem"], 900)
        row = self.row("resource-state")
        self.assertEqual((row["energy"], row["energyPurchaseDayKey"], row["energyPurchasesToday"]),
                         (50, "2026-10-29", 1))
        self.clock[0] += 3600
        restored = self.ns["economy_snapshot"](self.player)["resources"]
        self.assertEqual((restored["energy"], restored["nextEnergyRecoveryAt"], restored["energyPurchasesToday"]), (50, 0, 1))

    def test_rewarded_energy_snapshot_replays_and_legacy_save_preserves_ad_count(self):
        self.game.ensure(self.player)
        state = self.row("state")
        snapshot = self.ns["economy_snapshot"](self.player, state)
        self.assertEqual(snapshot["resources"]["energyAdVersion"], 1)
        snapshot["resources"].update(energy=45, energyAdDayKey="2026-10-29", energyAdsClaimedToday=1)
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "RewardedAd", "snapshot": snapshot}
        save = self.ns["save_all_snapshot"]
        saved = save(self.player, state, payload)
        replay = save(self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshotVersion"], saved["snapshotVersion"])
        legacy = copy.deepcopy(replay["snapshot"])
        for field in ("energyAdVersion", "energyAdDayKey", "energyAdsClaimedToday"):
            legacy["resources"].pop(field)
        final = save(self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": saved["snapshotVersion"],
            "trigger": "ItemPurchased", "snapshot": legacy})
        resources = final["snapshot"]["resources"]
        self.assertEqual((resources["energy"], resources["energyAdDayKey"],
                          resources["energyAdsClaimedToday"], resources["energyPurchasesToday"]),
                         (45, "2026-10-29", 1, 0))
        self.assertEqual(final["snapshot"]["wallet"]["gem"], snapshot["wallet"]["gem"])

    def test_energy_above_recovery_cap_survives_battle_start_and_refund(self):
        row = self.row("resource-state")
        row.update(energy=50, energyPurchaseDayKey="2026-10-29", energyPurchasesToday=1)
        self.table.put_item(Item=row)
        run = self.start()
        self.assertEqual(self.row("resource-state")["energy"], 45)
        self.request("cancel", runId=run["runId"])
        self.request("cancel", runId=run["runId"])
        row = self.row("resource-state")
        self.assertEqual((row["energy"], row["energyPurchasesToday"]), (50, 1))

    def test_rewarded_placements_round_trip_and_old_clients_preserve_limits(self):
        self.game.ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        self.assertEqual(snapshot["resources"]["rewardedAdVersion"], 1)
        claims = [
            {"placementId": "free_gold", "dayKey": "2026-11-07", "claimedToday": 3},
            {"placementId": "event_reward", "dayKey": "2026-11-07", "claimedToday": 1},
        ]
        snapshot["resources"]["rewardedAdClaims"] = claims
        payload = {"requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
                   "trigger": "RewardedAd", "snapshot": snapshot}
        save = self.ns["save_all_snapshot"]
        saved = save(self.player, self.row("state"), payload)
        replay = save(self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(saved["snapshot"]["resources"]["rewardedAdClaims"], claims)
        legacy = copy.deepcopy(saved["snapshot"])
        legacy["resources"].pop("rewardedAdVersion")
        legacy["resources"].pop("rewardedAdClaims")
        final = save(self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": saved["snapshotVersion"],
            "trigger": "ItemPurchased", "snapshot": legacy})
        self.assertEqual(final["snapshot"]["resources"]["rewardedAdClaims"], claims)

    def test_rewarded_placement_cooldown_timestamp_round_trips_and_is_bounded(self):
        self.game.ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        claims = [
            {"placementId": "shop_box_normal", "dayKey": "2026-11-26", "claimedToday": 2, "lastClaimedAt": 1795689600},
            {"placementId": "shop_box_epic", "dayKey": "2026-11-26", "claimedToday": 1},
        ]
        snapshot["resources"]["rewardedAdClaims"] = copy.deepcopy(claims)
        save = self.ns["save_all_snapshot"]
        saved = save(self.player, self.row("state"), {
            "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0,
            "trigger": "RewardedAd", "snapshot": snapshot})
        self.assertEqual(saved["snapshot"]["resources"]["rewardedAdClaims"], claims)
        bad = copy.deepcopy(saved["snapshot"])
        bad["resources"]["rewardedAdClaims"][0]["lastClaimedAt"] = -1
        with self.assertRaises(self.ns["CommandError"]):
            save(self.player, self.row("state"), {
                "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": saved["snapshotVersion"],
                "trigger": "RewardedAd", "snapshot": bad})

    def test_rewarded_placements_reject_malformed_or_duplicate_counters(self):
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        normalize = self.ns["normalize_player_snapshot"]
        valid = {"placementId": "free_gold", "dayKey": "2026-11-07", "claimedToday": 1}
        invalid = [None, [valid, valid], [dict(valid, placementId="lobby_energy")],
                   [dict(valid, placementId="bad id")], [dict(valid, claimedToday=-1)],
                   [dict(valid, dayKey="2026-02-30")], [dict(valid, dayKey="")]]
        for claims in invalid:
            with self.subTest(claims=claims):
                snapshot["resources"]["rewardedAdClaims"] = claims
                with self.assertRaises(self.ns["CommandError"]):
                    normalize(snapshot)

    def test_non_energy_reward_does_not_trim_purchased_energy(self):
        row = self.row("resource-state")
        row.update(energy=50, energyPurchasesToday=1)
        result = self.ns["next_resource_state_after_grant"](row, row["version"], self.clock[0],
            {"energy": 0, "normalKey": 1, "epicKey": 0, "dungeonKey": 0})
        self.assertEqual((result["energy"], result["normalKey"], result["energyPurchasesToday"]), (50, 1, 1))

    def test_natural_recovery_still_caps_at_thirty(self):
        row = self.row("resource-state")
        row.update(energy=29, energyUpdatedAt=self.clock[0] - 3600)
        result = self.ns["materialized_resource_values"](row, self.clock[0])
        self.assertEqual((result["energy"], result["nextEnergyRecoveryAt"]), (30, 0))

    def test_dev_exp_button_unlocks_boss_and_skill_on_server_at_exact_boundary(self):
        self.seed(self.player, level=4, exp=241)
        with self.assertRaisesRegex(ProgressionError, "CONTENT_LEVEL_LOCKED"):
            self.start("season_boss", 0, 0, bossRunId=str(uuid.uuid4()), seasonId="current")
        result = self.ns["progression_response"](self.player,
            {"action": "dev-add-exp10", "requestId": uuid.uuid4().hex})
        self.assertEqual((result["progression"]["level"], result["progression"]["exp"]), (5, 1))
        self.assertIn("season_boss", result["progression"]["unlockedContentIds"])
        self.assertIn(7, result["progression"]["unlockedSkillIds"])
        self.assertEqual(result["snapshot"]["profileState"]["profile"]["level"], 5)
        skill = next(row for row in result["snapshot"]["skills"]["skills"] if row["skillId"] == 7)
        self.assertTrue(skill["isOwned"])
        self.assertEqual(self.start("season_boss", 0, 0,
            bossRunId=str(uuid.uuid4()), seasonId="current")["contentId"], "season_boss")

    def dev_snapshot(self, level=5, exp=1):
        self.game.ensure(self.player)
        snapshot = self.ns["economy_snapshot"](self.player)
        snapshot.setdefault("snapshotVersion", 0)
        snapshot["profileState"]["profile"].update(level=level, exp=exp, unlockedContentIds=["invented_content"])
        snapshot["wallet"]["gold"] = 73
        return {"requestId": uuid.uuid4().hex, "trigger": "ExplicitlyConfigured", "devProgression": True,
                "expectedSnapshotVersion": snapshot["snapshotVersion"], "snapshot": snapshot}

    def test_dev_level_up_single_save_commits_profile_wallet_rights_and_snapshot_once(self):
        self.seed(self.player, level=4, exp=241)
        payload = self.dev_snapshot()
        result = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(result["devProgression"])
        self.assertEqual(result["snapshotVersion"], 1)
        self.assertEqual((self.row("player-progression")["level"], self.row("player-progression")["exp"]), (5, 1))
        self.assertEqual(self.row("wallet")["gold"], 73)
        self.assertIn("season_boss", self.row("state")["profile"]["unlockedContentIds"])
        self.assertNotIn("invented_content", self.row("state")["profile"]["unlockedContentIds"])
        self.assertTrue(next(s for s in result["snapshot"]["skills"]["skills"] if s["skillId"] == 7)["isOwned"])
        version = self.row("player-progression")["version"]
        replay = self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(self.row("player-progression")["version"], version)
        self.assertEqual(replay["snapshotVersion"], 1)
        self.start("season_boss", 0, 0, bossRunId=str(uuid.uuid4()), seasonId="current")

    def test_regular_save_still_rejects_local_level_upload_without_dev_flag(self):
        self.seed(self.player, level=4, exp=241)
        payload = self.dev_snapshot()
        payload["devProgression"] = False
        self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(self.row("state")["profile"]["level"], 4)
        self.assertEqual(self.row("player-progression")["exp"], 241)
        self.assertNotIn("season_boss", self.row("player-progression")["unlockedContentIds"])

    def test_dev_level_snapshot_cannot_rewind_or_reuse_an_id_for_other_progress(self):
        self.seed(self.player, level=4, exp=241)
        payload = self.dev_snapshot(level=4, exp=200)
        with self.assertRaisesRegex(ProgressionError, "DEV_PROGRESSION_STALE"):
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(self.row("wallet")["gold"], 0)
        payload = self.dev_snapshot()
        self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        payload["snapshot"]["profileState"]["profile"]["level"] = 6
        with self.assertRaises(self.ns["CommandError"]) as failure:
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(failure.exception.code, "REQUEST_ID_REUSED")

    def test_dev_level_snapshot_keeps_live_and_active_battle_closed(self):
        payload = self.dev_snapshot()
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        with self.assertRaises(self.ns["CommandError"]) as failure:
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)
        self.assertEqual(failure.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "dev"
        self.start()
        payload = self.dev_snapshot()
        with self.assertRaisesRegex(ProgressionError, "BATTLE_ALREADY_ACTIVE"):
            self.ns["save_all_snapshot"](self.player, self.row("state"), payload)

    def test_dev_exp_retry_grants_once_and_binds_exact_payload(self):
        payload = {"action": "dev-add-exp10", "requestId": uuid.uuid4().hex}
        self.assertFalse(self.game.dispatch(self.player, payload)["replayed"])
        self.assertTrue(self.game.dispatch(self.player, payload)["replayed"])
        self.assertEqual(self.row("player-progression")["exp"], 10)
        ledger = self.row("dev-exp#" + str(uuid.UUID(payload["requestId"])))
        self.assertNotIn("expiresAt", ledger)
        with self.assertRaisesRegex(ProgressionError, "REQUEST_ID_REUSE_MISMATCH"):
            self.game.dispatch(self.player, {**payload, "contentId": "season_boss"})
        self.assertEqual(self.row("player-progression")["exp"], 10)

    def test_dev_exp_is_rejected_on_live_before_progression_is_created(self):
        self.game.environment = "live"
        with self.assertRaisesRegex(ProgressionError, "DEV_TOOLS_DISABLED"):
            self.request("dev-add-exp10")
        self.assertIsNone(self.row("player-progression"))

    def test_dev_exp_cannot_change_an_active_battle_and_obeys_level_cap(self):
        run = self.start()
        before = self.row("player-progression")
        with self.assertRaisesRegex(ProgressionError, "BATTLE_ALREADY_ACTIVE"):
            self.request("dev-add-exp10")
        self.assertEqual(self.row("player-progression"), before)
        self.request("cancel", runId=run["runId"])
        progression = self.row("player-progression")
        progression.update(level=30, exp=0)
        self.table.put_item(Item=progression)
        result = self.request("dev-add-exp10")
        self.assertEqual((result["progression"]["level"], result["progression"]["exp"]), (30, 0))

    def test_energy_purchase_metadata_rejects_malformed_day_and_negative_count(self):
        self.game.ensure(self.player)
        for fields in ({"energyPurchaseDayKey": "2026-99-29"}, {"energyPurchasesToday": -1}):
            snapshot = self.ns["economy_snapshot"](self.player)
            snapshot["resources"].update(fields)
            with self.assertRaises(self.ns["CommandError"]):
                self.ns["normalize_player_snapshot"](snapshot)


if __name__ == "__main__":
    unittest.main()
