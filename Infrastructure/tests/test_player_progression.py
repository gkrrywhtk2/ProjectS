"""Battle settlement integration tests against transactional DynamoDB (Moto)."""
import copy
import os
from pathlib import Path
import sys
import types
import unittest
import uuid
from unittest.mock import patch

import boto3
from botocore.exceptions import ClientError
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
sys.path.insert(0, str(INFRA / "country-lookup/python"))
from project_s_progression import (ProgressionError, ProgressionGame, grant,
    level_rights, protect_snapshot, required_exp)


def inline_source():
    source = (INFRA / "cloudformation/project-s-dev-guest-crud.yml").read_text()
    code = source.split("      Code:\n        ZipFile: |\n", 1)[1].split("\n  GuestCrudFunctionLogGroup:", 1)[0]
    return "\n".join(line[10:] if line.startswith("          ") else line for line in code.splitlines())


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
