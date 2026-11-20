"""Business corrections exercised against transactional DynamoDB (Moto)."""
import copy
import os
from pathlib import Path
import sys
import unittest
import uuid
from unittest.mock import patch

import boto3
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(INFRA / "admin-api/src"))
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
sys.path.insert(0, str(INFRA / "country-lookup/python"))
from player_mutations import (CONTENT_LEVELS, SKILL_LEVELS, MAX_VALUE_BYTES,
    PlayerMutationService, _normalize_level, editable_data)
from project_s_progression import CONTENT_LEVELS as GAME_CONTENT_LEVELS, SKILL_LEVELS as GAME_SKILL_LEVELS, grant
from validation import ApiError

PLAYER = "c392e8b7-c03e-4374-a0db-c383230e0e5a"
ACTOR = {"sub": "admin-sub", "username": "admin@example.com", "role": "admin"}
NOW = 1_790_000_000


def game_namespace():
    source = (INFRA / "cloudformation/project-s-dev-guest-crud.yml").read_text()
    code = source.split("      Code:\n        ZipFile: |\n", 1)[1].split("\n  GuestCrudFunctionLogGroup:", 1)[0]
    namespace = {}
    exec(compile("\n".join(line[10:] if line.startswith("          ") else line for line in code.splitlines()), "guest-api", "exec"), namespace)
    return namespace


def cleared_stage(number=1, level=1):
    return {"stageNumber": number, "stageLevel": level, "cleared": True, "rewardBoxes": [
        {"boxIndex": index, "unlocked": index == 1, "claimed": False} for index in range(1, 4)]}


class RecordingClient:
    def __init__(self, client, before_write=None):
        self.client, self.before_write, self.transactions = client, before_write, []

    def transact_write_items(self, **kwargs):
        self.transactions.append(kwargs["TransactItems"])
        # AWS rejects multiple operations on one item. Assert this explicitly
        # because emulators have historically been more permissive here.
        identities = []
        for action in kwargs["TransactItems"]:
            operation = next(iter(action.values()))
            values = operation.get("Key") or operation["Item"]
            keys = ("playerId",) if operation["TableName"] == "directory" else ("pk", "sk")
            identities.append((operation["TableName"], *(str(values[key]) for key in keys)))
        assert len(identities) == len(set(identities)), "duplicate transaction item"
        if self.before_write:
            self.before_write()
        return self.client.transact_write_items(**kwargs)


@mock_aws
class PlayerMutationTests(unittest.TestCase):
    def setUp(self):
        self.env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2", TABLE_NAME="players",
            SERVICE_CONTROL_TABLE_NAME="control", USER_DIRECTORY_TABLE_NAME="directory", EXPECTED_CLIENT_ENVIRONMENT="dev")
        self.env.start()
        self.addCleanup(self.env.stop)
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        self.client = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.players, self.audit, self.boss = [resource.create_table(TableName=name, BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
            for name in ("players", "audit", "boss")]
        self.directory = resource.create_table(TableName="directory", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": "playerId", "AttributeType": "S"}],
            KeySchema=[{"AttributeName": "playerId", "KeyType": "HASH"}])
        self.ns = game_namespace()
        self.players.put_item(Item={"pk": "player#" + PLAYER, "sk": "state", "version": 1,
            "playerId": PLAYER, "storageMode": "SERVER_ONLY_V1", "profile": copy.deepcopy(self.ns["DEFAULT_PROFILE"]),
            "lastLoginAt": NOW - 10, "createdAt": NOW - 100, "updatedAt": NOW - 10})
        for item in self.ns["default_server_aggregate_items"](PLAYER, NOW, True):
            self.players.put_item(Item=item)
        self.db = RecordingClient(self.client)
        self.service = PlayerMutationService(self.players, self.audit, self.db, directory_table=self.directory,
            boss_table=self.boss, clock=lambda: NOW)

    def test_edit_without_reason_retains_transaction_and_audit(self):
        request = self.edit("wallet", gold=123)
        request.pop("reason")
        self.service.adjust(ACTOR, PLAYER, "wallet", request)
        self.assertEqual(self.row("wallet")["gold"], 123)
        events = [item for item in self.records() if item.get("eventType") == "PLAYER_DATA_ADJUSTED"]
        self.assertEqual(len(events), 1)
        self.assertEqual(events[0]["reason"], "")
        self.assertEqual(events[0]["actorSub"], ACTOR["sub"])

    def test_live_legacy_wallet_editor_cannot_report_a_fake_gem_adjustment(self):
        before = self.row("wallet")
        request = self.edit("wallet", gem=120)
        self.service.environment = "live"
        with self.assertRaises(ApiError) as caught:
            self.service.adjust(ACTOR, PLAYER, "wallet", request)
        self.assertEqual((caught.exception.status_code, caught.exception.code),
                         (409, "LIVE_GEM_WALLET_EDIT_UNAVAILABLE"))
        self.assertEqual(self.row("wallet"), before)
        self.assertFalse(any(item.get("eventType") == "PLAYER_DATA_ADJUSTED" for item in self.records()))

    def row(self, sk):
        return self.players.get_item(Key={"pk": "player#" + PLAYER, "sk": sk}, ConsistentRead=True).get("Item")

    def write(self, sk, **changes):
        row = self.row(sk) or {"pk": "player#" + PLAYER, "sk": sk}
        row.update(copy.deepcopy(changes))
        self.players.put_item(Item=row)
        return row

    def edit(self, section, **changes):
        current = editable_data(self.service._rows(PLAYER), NOW)[section]
        current["value"].update(copy.deepcopy(changes))
        return {"requestId": str(uuid.uuid4()), "reason": "Correct account after a support investigation",
            "expectedVersion": current["version"], "value": current["value"]}

    def adjust(self, section, **changes):
        return self.service.adjust(ACTOR, PLAYER, section, self.edit(section, **changes))

    def assert_code(self, code, action):
        with self.assertRaises(ApiError) as failure:
            action()
        self.assertEqual(failure.exception.code, code)

    def records(self):
        return self.audit.scan().get("Items", [])

    def snapshot(self, **sections):
        value = {"snapshotVersion": 3, "contentVersion": self.ns["CONTENT_VERSION"],
            "runeInstances": [], "dailyDeals": {"dayKey": "keep-me"}}
        for name, sk in {"wallet": "wallet", "heroes": "hero-state", "skills": "skill-state",
                         "stages": "stage-state", "box": "box-state", "runes": "rune-state"}.items():
            value[name] = {key: copy.deepcopy(item) for key, item in self.row(sk).items() if key not in ("pk", "sk")}
        value.update(copy.deepcopy(sections))
        self.write("player-snapshot", snapshotVersion=3, snapshot=value)
        return value

    def activate_policy(self, level=1, exp=0, **changes):
        content = [key for key, required in CONTENT_LEVELS.items() if level >= required]
        skills = [key for key, required in SKILL_LEVELS.items() if level >= required]
        self.write("player-progression", **{"version": 4, "policyVersion": "player-level-v1", "level": level, "exp": exp,
            "maxLevel": 30, "unlockedContentIds": content, "unlockedSkillIds": skills, "firstClearIds": [],
            "activeRunId": "", "lastBossBonusDay": "2026-10-22", "createdAt": NOW - 100, **changes})
        state = self.row("state")
        state["profile"].update(level=level, exp=exp, progressionVersion=4, unlockedContentIds=content)
        self.players.put_item(Item=state)

    def test_editor_matches_game_sources_and_retains_canonical_revisions(self):
        snapshot = self.snapshot()
        snapshot["wallet"].update(version=99, gold=777)
        snapshot["heroes"]["heroes"][0]["exp"] = 123
        self.write("player-snapshot", snapshot=snapshot)
        before = editable_data(self.service._rows(PLAYER), NOW)
        self.assertEqual(before["wallet"], {"version": 1, "value": {"gold": 777, "gem": snapshot["wallet"]["gem"]}})
        self.assertEqual(before["heroes"]["value"]["heroes"][0]["exp"], 123)
        self.assertEqual(before["progression"]["version"], 0)
        self.activate_policy()
        after = editable_data(self.service._rows(PLAYER), NOW)
        self.assertEqual(after["wallet"]["value"]["gold"], self.row("wallet")["gold"])
        self.assertEqual(after["heroes"]["value"]["heroes"][0]["exp"], 123)
        self.write("player-snapshot", snapshot=None)
        self.assertEqual(editable_data(self.service._rows(PLAYER), NOW)["wallet"]["version"], 1)

    def test_wallet_initializes_legacy_progression_snapshot_and_audit_atomically(self):
        snapshot = self.snapshot()
        snapshot["wallet"]["gold"] = 777
        snapshot["stages"]["stages"] = [cleared_stage(101)]
        self.write("player-snapshot", snapshot=snapshot)
        self.boss.put_item(Item={"pk": "PLAYER#" + PLAYER, "sk": "RUN#old", "status": "COMPLETED"})
        result = self.adjust("wallet", gold=900)
        self.assertEqual(result["version"], 2)
        self.assertEqual(self.row("wallet")["gold"], 900)
        progression = self.row("player-progression")
        self.assertIn("daily_gold", progression["unlockedContentIds"])
        self.assertIn("season_boss", progression["unlockedContentIds"])
        self.assertEqual(progression["firstClearIds"], ["101-1"])
        self.assertEqual(self.row("state")["profile"]["progressionVersion"], 1)
        self.assertEqual(self.row("state")["version"], 2)
        saved = self.row("player-snapshot")
        self.assertEqual(saved["snapshotVersion"], 4)
        self.assertEqual(saved["snapshot"]["wallet"]["gold"], 900)
        self.assertEqual(saved["snapshot"]["dailyDeals"]["dayKey"], "keep-me")
        events = [row for row in self.records() if row["pk"] == "GLOBAL"]
        self.assertEqual(len(events), 1)
        self.assertEqual(events[0]["eventType"], "PLAYER_DATA_ADJUSTED")
        self.assertEqual(events[0]["before"]["value"]["gold"], 777)
        self.assertEqual(events[0]["after"]["value"]["gold"], 900)
        self.assertEqual(len(self.db.transactions), 1)

    def test_progression_normalizes_residual_and_syncs_all_authority(self):
        self.activate_policy(firstClearIds=["1-1"])
        self.adjust("progression", level=1, exp=330)
        row = self.row("player-progression")
        self.assertEqual((row["level"], row["exp"], row["version"]), (3, 90, 5))
        self.assertIn("daily_gold", row["unlockedContentIds"])
        self.assertIn(9, row["unlockedSkillIds"])
        self.assertEqual(row["firstClearIds"], ["1-1"])
        self.assertEqual(row["lastBossBonusDay"], "2026-10-22")
        self.assertTrue(next(skill for skill in self.row("skill-state")["skills"] if skill["skillId"] == 9)["isOwned"])
        saved = self.row("player-snapshot")["snapshot"]
        self.assertEqual(saved["profileState"]["profile"]["exp"], 90)
        self.assertEqual(saved["profileState"]["profile"]["progressionVersion"], 5)
        self.assertEqual(saved["skills"]["skills"], self.row("skill-state")["skills"])

    def test_level_cap_and_legacy_above_cap_are_preserved(self):
        self.adjust("progression", level=29, exp=1_000_000)
        self.assertEqual((self.row("player-progression")["level"], self.row("player-progression")["exp"]), (30, 0))
        state = self.row("state")
        state["profile"].update(level=40, exp=100)
        self.players.put_item(Item=state)
        self.write("player-progression", level=40, exp=0)
        self.adjust("wallet", gold=900)
        self.assertEqual((self.row("player-progression")["level"], self.row("player-progression")["exp"]), (40, 0))

    def test_skill_admin_grant_persists_below_level_and_can_be_explicitly_revoked(self):
        skills = self.edit("skills")["value"]["skills"]
        next(skill for skill in skills if skill["skillId"] == 10)["isOwned"] = True
        self.adjust("skills", skills=skills)
        self.adjust("wallet", gold=900)
        self.assertIn(10, self.row("player-progression")["unlockedSkillIds"])
        next(skill for skill in skills if skill["skillId"] == 10)["isOwned"] = False
        self.adjust("skills", skills=skills)
        self.assertNotIn(10, self.row("player-progression")["unlockedSkillIds"])
        required = self.edit("skills")
        next(skill for skill in required["value"]["skills"] if skill["skillId"] == 0)["isOwned"] = False
        self.assert_code("INVALID_REQUEST", lambda: self.service.adjust(ACTOR, PLAYER, "skills", required))

    def test_idempotent_replay_and_payload_player_section_binding(self):
        payload = self.edit("wallet", gold=900)
        first = self.service.adjust(ACTOR, PLAYER, "wallet", payload)
        self.adjust("wallet", gold=1000)
        replay = self.service.adjust(ACTOR, PLAYER, "wallet", payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["auditEventId"], first["auditEventId"])
        self.assertEqual(self.row("wallet")["gold"], 1000)
        payload["value"]["gold"] = 999
        self.assert_code("REQUEST_ID_REUSE_MISMATCH", lambda: self.service.adjust(ACTOR, PLAYER, "wallet", payload))
        self.assert_code("REQUEST_ID_REUSE_MISMATCH", lambda: self.service.adjust(ACTOR, PLAYER, "resources", payload))
        self.assert_code("REQUEST_ID_REUSE_MISMATCH", lambda: self.service.adjust(ACTOR, str(uuid.uuid4()), "wallet", payload))

    def test_active_preparing_running_and_legacy_battles_block_edits(self):
        self.activate_policy(activeRunId="active")
        for status in ("PREPARING", "RUNNING"):
            self.write("battle-run#active", status=status, deadlineAt=NOW - 1)
            self.assert_code("PLAYER_DATA_ACTIVE_BATTLE", lambda: self.adjust("wallet", gold=900))
        self.write("player-progression", activeRunId="")
        self.write("stage-run", runId="old", status="ACTIVE", expiresAt=NOW + 100)
        self.assert_code("PLAYER_DATA_ACTIVE_BATTLE", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.records(), [])
        self.write("stage-run", expiresAt=NOW - 1)
        self.adjust("wallet", gold=900)  # An expired legacy row has no revision.

    def test_racing_target_update_rolls_back_snapshot_progression_and_audit(self):
        self.db.before_write = lambda: self.write("wallet", version=2, gold=456)
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.row("wallet")["gold"], 456)
        self.assertEqual(self.row("state")["version"], 1)
        self.assertIsNone(self.row("player-progression"))
        self.assertIsNone(self.row("player-snapshot"))
        self.assertEqual(self.records(), [])

    def test_unversioned_login_telemetry_cannot_be_overwritten_by_whole_state_put(self):
        self.db.before_write = lambda: self.write("state", lastLoginAt=NOW, lastDeviceModel="new-device")
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.row("wallet")["version"], 1)
        self.assertEqual(self.row("state")["lastLoginAt"], NOW)
        self.assertEqual(self.row("state")["lastDeviceModel"], "new-device")
        self.assertEqual(self.records(), [])

    def test_new_login_metadata_field_is_guarded_even_when_timestamps_do_not_change(self):
        self.db.before_write = lambda: self.write("state", firstLoginAt=NOW - 20)
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.row("state")["firstLoginAt"], NOW - 20)
        self.assertEqual(self.records(), [])

    def test_racing_battle_start_cannot_evade_active_run_guard(self):
        self.activate_policy()
        def race():
            self.write("player-progression", version=5, activeRunId="racing")
            self.write("battle-run#racing", status="PREPARING", deadlineAt=NOW + 100)
        self.db.before_write = race
        self.assert_code("PLAYER_DATA_ACTIVE_BATTLE", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.row("wallet")["version"], 1)
        self.assertEqual(self.records(), [])

    def test_profile_accepts_future_locale_without_server_catalog_update(self):
        self.adjust("profile", languageCode="zz-XA")
        self.assertEqual(self.row("state")["profile"]["languageCode"], "zz-XA")
        with self.assertRaises(ApiError):
            self.adjust("profile", languageCode="invalid/locale")

    def test_profile_edit_updates_existing_directory_and_preserves_login_metadata(self):
        self.directory.put_item(Item={"playerId": PLAYER, "displayName": "Previous", "updatedAt": NOW - 1,
            "recentSort": "2026#" + PLAYER, "lastLoginAt": NOW - 20, "lastDeviceModel": "iPhone", "totalLoginDays": 12})
        self.adjust("profile", displayName="지원 수정", languageCode="ko", countryCode="kr")
        directory = self.directory.get_item(Key={"playerId": PLAYER})["Item"]
        self.assertEqual(directory["displayName"], "지원 수정")
        self.assertEqual(directory["displayNameNormalized"], "지원 수정")
        self.assertEqual(directory["countryCode"], "KR")
        self.assertEqual(directory["lastDeviceModel"], "iPhone")
        self.assertEqual(directory["lastLoginAt"], NOW - 20)
        self.assertEqual(self.row("state")["lastLoginAt"], NOW - 10)

    def test_directory_concurrent_login_rolls_back_profile_and_audit(self):
        self.directory.put_item(Item={"playerId": PLAYER, "displayName": "Previous", "updatedAt": NOW - 1, "recentSort": "old"})
        self.db.before_write = lambda: self.directory.put_item(Item={"playerId": PLAYER, "displayName": "Previous", "updatedAt": NOW, "recentSort": "new"})
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.adjust("profile", displayName="Corrected"))
        self.assertNotEqual(self.row("state")["profile"]["displayName"], "Corrected")
        self.assertEqual(self.records(), [])

    def test_directory_metadata_changed_in_same_second_is_preserved(self):
        row = {"playerId": PLAYER, "displayName": "Previous", "updatedAt": NOW - 1, "recentSort": "same"}
        self.directory.put_item(Item=row)
        self.db.before_write = lambda: self.directory.put_item(Item={**row, "lastDeviceModel": "new-device"})
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.adjust("profile", displayName="Corrected"))
        self.assertEqual(self.directory.get_item(Key={"playerId": PLAYER})["Item"]["lastDeviceModel"], "new-device")
        self.assertEqual(self.records(), [])

    def test_resource_key_correction_preserves_recovery_remainder_without_double_recovery(self):
        self.write("resource-state", energy=20, energyUpdatedAt=NOW - 620)
        self.adjust("resources", normalKey=20)
        row = self.row("resource-state")
        self.assertEqual((row["energy"], row["energyUpdatedAt"]), (22, NOW - 20))
        projected = editable_data(self.service._rows(PLAYER), NOW)["resources"]["value"]
        self.assertEqual(projected["energy"], 22)
        self.assertEqual(self.row("player-snapshot")["snapshot"]["resources"]["nextEnergyRecoveryAt"], NOW + 280)
        self.adjust("resources", energy=10)
        self.assertEqual(self.row("resource-state")["energyUpdatedAt"], NOW)

    def test_resource_correction_preserves_purchased_energy_and_purchase_counter(self):
        self.write("resource-state", energy=50, energyUpdatedAt=NOW - 620,
                   energyPurchaseDayKey="2026-10-29", energyPurchasesToday=1)
        self.adjust("resources", normalKey=20)
        row = self.row("resource-state")
        self.assertEqual((row["energy"], row["energyPurchasesToday"]), (50, 1))
        snapshot = self.row("player-snapshot")["snapshot"]["resources"]
        self.assertEqual((snapshot["energy"], snapshot["energyPurchaseDayKey"], snapshot["energyPurchasesToday"]),
                         (50, "2026-10-29", 1))
        self.assertEqual(snapshot["nextEnergyRecoveryAt"], 0)

    def test_hero_correction_syncs_rune_eligibility_without_touching_instances(self):
        heroes = self.row("hero-state")["heroes"]
        owned = next(hero for hero in heroes if hero["isOwned"])
        owned["level"] = 5
        self.adjust("heroes", heroes=heroes)
        eligibility = next(hero for hero in self.row("rune-state")["heroEligibility"] if hero["heroId"] == owned["heroId"])
        self.assertEqual(eligibility["level"], 5)
        self.assertEqual(self.row("player-snapshot")["snapshot"]["runes"]["heroEligibility"], self.row("rune-state")["heroEligibility"])
        self.assertEqual(self.row("player-snapshot")["snapshot"]["runeInstances"], [])

    def equip_rune(self):
        heroes = self.row("hero-state")["heroes"]
        hero = next(item for item in heroes if item["isOwned"])
        hero["level"] = 10
        self.write("hero-state", heroes=heroes)
        self.write("rune-state", equipment=[{"heroId": hero["heroId"], "slots": ["", "", "", "rune-a", "", ""]}])
        self.write("rune#rune-a", ownedRuneId="rune-a", runeDefinitionId="rune-def", location="EQUIPPED",
            equippedHeroId=hero["heroId"], equippedSlotIndex=3)
        return hero["heroId"]

    def test_hero_slot_lock_and_instance_mismatch_are_rejected(self):
        identity = self.equip_rune()
        payload = self.edit("heroes")
        next(hero for hero in payload["value"]["heroes"] if hero["heroId"] == identity)["level"] = 4
        self.assert_code("INVALID_REQUEST", lambda: self.service.adjust(ACTOR, PLAYER, "heroes", payload))
        self.write("rune#rune-a", equippedSlotIndex=2)
        payload = self.edit("heroes")
        next(hero for hero in payload["value"]["heroes"] if hero["heroId"] == identity)["exp"] = 12
        self.assert_code("INVALID_REQUEST", lambda: self.service.adjust(ACTOR, PLAYER, "heroes", payload))
        self.assertEqual(self.records(), [])

    def test_stage_correction_keeps_first_clear_history_and_syncs_box_skins(self):
        self.write("stage-state", stages=[cleared_stage(101)])
        self.adjust("stages", stages=[cleared_stage(1, 5)])
        progression = self.row("player-progression")
        self.assertEqual(set(progression["firstClearIds"]), {"101-1", "1-5"})
        self.assertIn("daily_gold", progression["unlockedContentIds"])
        self.assertTrue(next(skin for skin in self.row("box-state")["skins"] if skin["skinId"] == "4001")["isUnlocked"])
        self.assertEqual(self.row("player-snapshot")["snapshot"]["stages"]["stages"], [cleared_stage(1, 5)])

    def test_admin_stage_correction_uses_the_shared_stage_catalog(self):
        from player_mutations import STAGE_IDS
        with patch("player_mutations.STAGE_IDS", STAGE_IDS | {(6, 10)}):
            self.adjust("stages", stages=[cleared_stage(6, 10)])
        self.assertEqual(self.row("stage-state")["stages"], [cleared_stage(6, 10)])

    def test_box_unlock_derivation_and_locked_selection_validation(self):
        self.assert_code("INVALID_REQUEST", lambda: self.adjust("box", selectedSkinId="4005"))
        self.adjust("box", level=10, selectedSkinId="4003")
        self.assertTrue(next(skin for skin in self.row("box-state")["skins"] if skin["skinId"] == "4003")["isUnlocked"])

    def test_validation_is_complete_strict_and_never_writes_partial_corrections(self):
        invalid = [
            ("wallet", {"gold": 1}),
            ("wallet", {"gold": 1, "gem": 0, "version": 999}),
            ("wallet", {"gold": -1, "gem": 0}),
            ("wallet", {"gold": True, "gem": 0}),
            ("wallet", {"gold": 1.5, "gem": 0}),
            ("heroes", {"selectedHeroId": "", "heroes": []}),
            ("skills", {"skills": []}),
            ("stages", {"stages": [{**cleared_stage(), "rewardBoxes": []}]}),
        ]
        for section, value in invalid:
            with self.subTest(section=section, value=value):
                payload = self.edit(section)
                payload["value"] = value
                self.assert_code("INVALID_REQUEST", lambda: self.service.adjust(ACTOR, PLAYER, section, payload))
        self.assert_code("ADMIN_ROLE_REQUIRED", lambda: self.service.adjust({**ACTOR, "role": "operator"}, PLAYER, "wallet", self.edit("wallet", gold=900)))
        payload = self.edit("wallet", gold=900)
        payload["expectedVersion"] += 1
        self.assert_code("PLAYER_DATA_VERSION_CONFLICT", lambda: self.service.adjust(ACTOR, PLAYER, "wallet", payload))
        self.assert_code("PLAYER_DATA_NO_CHANGES", lambda: self.service.adjust(ACTOR, PLAYER, "wallet", self.edit("wallet")))
        self.assertEqual(self.records(), [])
        self.assertEqual(self.db.transactions, [])

    def test_value_and_resulting_snapshot_size_limits_are_pretransaction(self):
        payload = self.edit("profile")
        payload["value"]["displayName"] = "x" * MAX_VALUE_BYTES
        self.assert_code("PLAYER_DATA_TOO_LARGE", lambda: self.service.adjust(ACTOR, PLAYER, "profile", payload))
        self.snapshot(unrelatedLegacyField="x" * (351 * 1024))
        self.assert_code("PLAYER_DATA_TOO_LARGE", lambda: self.adjust("wallet", gold=900))
        self.assertEqual(self.db.transactions, [])

    def test_contract_matches_game_policy_and_exp_normalization(self):
        self.assertEqual(CONTENT_LEVELS, GAME_CONTENT_LEVELS)
        self.assertEqual(SKILL_LEVELS, GAME_SKILL_LEVELS)
        for level in range(1, 42):
            for exp in (0, 99, 100, 330, 1_000_000):
                self.assertEqual(_normalize_level(level, exp), grant(level, exp, 0)[:2])


if __name__ == "__main__":
    unittest.main()
