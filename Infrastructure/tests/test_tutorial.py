"""Completion-only onboarding, retry safety, and legacy-client compatibility."""
import copy
import os
from pathlib import Path
import sys
import unittest
import uuid
from unittest.mock import patch

import boto3
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
sys.path.insert(0, str(INFRA / "country-lookup/python"))
from project_s_boss.domain import BossError
from project_s_tutorial import TutorialGame, checkpoint
EXPERIENCE = ((1, 0), (1, 15), (2, 5), (3, 5), (4, 5), (4, 60))
FIRST_CHOICE = "trait:0:0:1"
from test_player_progression import inline_source


@mock_aws
class TutorialTests(unittest.TestCase):
    def setUp(self):
        self.env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2", TABLE_NAME="players",
            SERVICE_CONTROL_TABLE_NAME="control", USER_DIRECTORY_TABLE_NAME="directory", EXPECTED_CLIENT_ENVIRONMENT="dev")
        self.env.start()
        self.addCleanup(self.env.stop)
        self.db = boto3.client("dynamodb", region_name="ap-northeast-2")
        self.table = boto3.resource("dynamodb").create_table(TableName="players", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.ns = {}
        exec(compile(inline_source(), "guest-api", "exec"), self.ns)
        self.player = "p1"
        self.table.put_item(Item={"pk": "player#p1", "sk": "state", "playerId": "p1", "version": 1,
            "tutorialEligibleVersion": 1, "profile": {**self.ns["DEFAULT_PROFILE"], "level": 9, "exp": 31}})
        self.game = TutorialGame(self.table, self.db)

    def command(self, operation, checkpoint=None, **overrides):
        current = self.game.response(self.player)
        payload = {"requestId": str(uuid.uuid4()), "runId": current["runId"], "expectedRevision": current["revision"],
            "tutorialId": "first-battle", "contentVersion": 1, **overrides}
        if checkpoint is not None:
            payload["checkpoint"] = checkpoint
        return payload

    def progress(self, wave):
        level, exp = EXPERIENCE[wave]
        return {"completedWave": wave, "level": level, "exp": exp,
                "choices": [FIRST_CHOICE, "acquire:3", "trait:0:1:1"][:max(0, min(3, wave - 1))]}

    def start(self):
        return self.game.dispatch(self.player, "start", self.command("start"))

    def completion(self, **overrides):
        return {"requestId": str(uuid.uuid4()), "tutorialId": "first-battle", "contentVersion": 1, **overrides}

    def test_local_playthrough_completes_with_one_request_and_no_gameplay_snapshot(self):
        before = self.game.read(self.player, "state")
        payload = self.completion()
        with patch.object(self.db, "transact_write_items", wraps=self.db.transact_write_items) as transact:
            result = self.game.dispatch(self.player, "complete", payload)
            replay = self.game.dispatch(self.player, "complete", payload)
            self.assertEqual(transact.call_count, 1)
        self.assertTrue(replay.pop("replayed"))
        self.assertEqual(result, replay)
        self.assertEqual(result["status"], "COMPLETED")
        after = self.game.read(self.player, "state")
        expected_profile = {**before["profile"], "tutorialComplete": True}
        self.assertEqual(after["profile"], expected_profile)
        self.assertEqual(after["version"], before["version"] + 1)
        self.assertNotIn("checkpoint", self.game.read(self.player, "tutorial"))
        self.assertEqual(len(self.table.scan()["Items"]), 3)

    def test_future_completion_metadata_does_not_block_or_change_retry(self):
        payload = self.completion(clientDisplay={"locale": "future"})
        result = self.game.dispatch(self.player, "complete", payload)
        self.assertEqual(result["status"], "COMPLETED")
        self.assertTrue(self.game.dispatch(self.player, "complete", payload)["replayed"])
        with self.assertRaisesRegex(BossError, "TUTORIAL_REQUEST_MISMATCH"):
            self.game.dispatch(self.player, "complete", {**payload, "clientDisplay": {"locale": "different"}})

    def test_local_completion_replaces_an_abandoned_legacy_run_and_choices(self):
        self.start()
        for wave in (1, 2):
            self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", self.progress(wave)))
        result = self.game.dispatch(self.player, "complete", self.completion())
        self.assertEqual(result["status"], "COMPLETED")
        self.assertTrue(self.game.read(self.player, "state")["profile"]["tutorialComplete"])
        self.assertNotIn("checkpoint", self.game.read(self.player, "tutorial"))

    def test_second_device_completion_is_successful_without_rewriting_state(self):
        first = self.game.dispatch(self.player, "complete", self.completion())
        committed = self.game.read(self.player, "state")
        second = self.game.dispatch(self.player, "complete", self.completion())
        self.assertEqual(second, first)
        self.assertEqual(self.game.read(self.player, "state"), committed)
        self.assertEqual(len(self.table.scan()["Items"]), 3)

    def test_completion_transaction_failure_does_not_set_completion_or_leave_a_receipt(self):
        payload = self.completion()
        with patch.object(self.db, "transact_write_items", side_effect=RuntimeError("offline")):
            with self.assertRaisesRegex(RuntimeError, "offline"):
                self.game.dispatch(self.player, "complete", payload)
        self.assertFalse(self.game.read(self.player, "state")["profile"]["tutorialComplete"])
        self.assertIsNone(self.game.read(self.player, "tutorial"))
        self.assertIsNone(self.game.read(self.player, "tutorial-command#" + payload["requestId"]))
        self.assertEqual(self.game.dispatch(self.player, "complete", payload)["status"], "COMPLETED")

    def test_completion_still_requires_an_eligible_current_account_and_supported_version(self):
        with self.assertRaisesRegex(BossError, "TUTORIAL_VERSION_UNSUPPORTED"):
            self.game.dispatch(self.player, "complete", self.completion(contentVersion=2))
        with self.assertRaisesRegex(BossError, "TUTORIAL_REQUEST_INVALID"):
            self.game.dispatch(self.player, "complete", self.completion(requestId="invalid"))
        self.table.update_item(Key=self.game.key(self.player, "state"), UpdateExpression="REMOVE tutorialEligibleVersion")
        with self.assertRaisesRegex(BossError, "TUTORIAL_NOT_ELIGIBLE"):
            self.game.dispatch(self.player, "complete", self.completion())
        self.table.delete_item(Key=self.game.key(self.player, "state"))
        with self.assertRaisesRegex(BossError, "PLAYER_STATE_INCOMPLETE"):
            self.game.dispatch(self.player, "complete", self.completion())
        self.assertIsNone(self.game.read(self.player, "tutorial"))

    def test_five_waves_and_profile_commit_atomically_without_economy(self):
        self.start()
        for wave in range(1, 6):
            operation = "complete" if wave == 5 else "checkpoint"
            payload = self.command(operation, self.progress(wave))
            first = self.game.dispatch(self.player, operation, payload)
            replay = self.game.dispatch(self.player, operation, payload)
            self.assertTrue(replay.pop("replayed"))
            self.assertEqual(first, replay)
            profile = self.game.read(self.player, "state")["profile"]
            self.assertEqual(profile["tutorialComplete"], wave == 5)
            self.assertEqual((profile["level"], profile["exp"]), (9, 31))
        self.assertEqual(self.game.response(self.player)["status"], "COMPLETED")
        rows = self.table.scan()["Items"]
        self.assertEqual({x["sk"].split("#")[0] for x in rows}, {"state", "tutorial", "tutorial-command"})

    def test_start_lost_reply_replays_run_and_never_resets_checkpoint(self):
        payload = self.command("start")
        original = self.game.dispatch(self.player, "start", payload)
        self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", self.progress(1)))
        self.assertEqual(self.game.dispatch(self.player, "start", payload)["runId"], original["runId"])
        self.assertEqual(self.game.response(self.player)["checkpoint"]["completedWave"], 1)

    def test_legacy_account_is_exempt_even_with_false_completion(self):
        self.table.update_item(Key=self.game.key(self.player, "state"), UpdateExpression="REMOVE tutorialEligibleVersion")
        self.assertTrue(self.game.response(self.player)["exempt"])
        with self.assertRaisesRegex(BossError, "TUTORIAL_NOT_ELIGIBLE"):
            self.start()
        self.assertIsNone(self.game.read(self.player, "tutorial"))

    def test_new_account_marker_survives_next_bootstrap(self):
        player, state, created = self.ns["load_or_create_state"]("identity-new")
        self.assertTrue(created)
        self.assertEqual(state["tutorialEligibleVersion"], 1)
        _, again, created_again = self.ns["load_or_create_state"]("identity-new")
        self.assertFalse(created_again)
        self.assertEqual(self.ns["public_state"](again)["tutorialEligibleVersion"], 1)

    def test_revision_and_request_identity_and_skips_rejected(self):
        self.start()
        payload = self.command("checkpoint", self.progress(1))
        self.game.dispatch(self.player, "checkpoint", payload)
        altered = copy.deepcopy(payload)
        altered["checkpoint"]["exp"] = 0
        with self.assertRaisesRegex(BossError, "TUTORIAL_REQUEST_MISMATCH"):
            self.game.dispatch(self.player, "checkpoint", altered)
        stale = {**payload, "requestId": str(uuid.uuid4())}
        with self.assertRaisesRegex(BossError, "TUTORIAL_REVISION_CONFLICT"):
            self.game.dispatch(self.player, "checkpoint", stale)
        with self.assertRaisesRegex(BossError, "TUTORIAL_WAVE_CONFLICT"):
            self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", self.progress(3)))

    def test_storage_schema_rejects_malformed_choice_and_experience(self):
        self.start()
        self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", self.progress(1)))
        for field, value, error in [("choices", [""], "TUTORIAL_CHOICES_INVALID"),
                                    ("exp", -1, "TUTORIAL_REQUEST_INVALID")]:
            checkpoint = self.progress(2)
            checkpoint[field] = value
            with self.assertRaisesRegex(BossError, error):
                self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", checkpoint))
        self.assertEqual(self.game.response(self.player)["checkpoint"]["completedWave"], 1)

    def test_gameplay_catalog_and_balance_are_client_owned(self):
        # Unknown but well-formed skill/node IDs and changed EXP need no deployment.
        value = {"completedWave": 4, "choices": ["trait:72:9:12", "acquire:80", "trait:72:10:2"],
                 "level": 17, "exp": 777}
        self.assertEqual(checkpoint(value, 4), value)
        for field, invalid in [("choices", ["trait:0:4:1"] * 65), ("choices", ["new\nchoice"]),
                               ("choices", [{}]), ("choices", None), ("level", True),
                               ("exp", "100"), ("exp", 2147483648)]:
            with self.subTest(field=field, invalid=invalid):
                with self.assertRaises(BossError):
                    checkpoint({**value, field: invalid}, 4)

        future = {**value, "choices": ["new-choice-type:72"], "visualMetadata": {"skin": "new"}}
        self.assertEqual(checkpoint(future, 4)["choices"], ["new-choice-type:72"])
        self.assertNotIn("visualMetadata", checkpoint(future, 4))

    def test_expanded_choice_saved_resumed_and_completed(self):
        self.start()
        for wave in range(1, 6):
            value = self.progress(wave)
            value["choices"] = ["trait:0:4:1", "acquire:6", "trait:0:4:3"][:max(0, min(3, wave - 1))]
            operation = "complete" if wave == 5 else "checkpoint"
            self.game.dispatch(self.player, operation, self.command(operation, value))
            self.game = TutorialGame(self.table, self.db)
            self.assertEqual(self.game.response(self.player)["checkpoint"], value)

    def test_committed_choices_cannot_be_rewritten(self):
        self.start()
        for wave in (1, 2):
            self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", self.progress(wave)))
        value = self.progress(3)
        value["choices"][0] = "trait:0:3:3"
        with self.assertRaisesRegex(BossError, "TUTORIAL_CHOICES_CONFLICT"):
            self.game.dispatch(self.player, "checkpoint", self.command("checkpoint", value))
        self.assertEqual(self.game.response(self.player)["checkpoint"], self.progress(2))

    def test_stale_profile_cannot_revoke_or_forge_completion(self):
        state = self.game.read(self.player, "state")
        projection = {"displayName": "Player", "equippedProfileIconId": "", "tutorialComplete": True}
        self.assertFalse(self.ns["profile_with_projection"](state, projection)["tutorialComplete"])
        state["profile"]["tutorialComplete"] = True
        projection["tutorialComplete"] = False
        self.assertTrue(self.ns["profile_with_projection"](state, projection)["tutorialComplete"])


if __name__ == "__main__":
    unittest.main()
