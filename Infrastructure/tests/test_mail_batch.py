"""Combined runtime save + mailbox claims against transactional DynamoDB."""
import copy
import json
import os
import sys
import types
import unittest
import uuid
from pathlib import Path
from unittest.mock import patch

import boto3
from moto import mock_aws

INFRA = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(INFRA / "boss-season-domain/python"))
sys.path.insert(0, str(INFRA / "country-lookup/python"))
from test_player_progression import inline_source


@mock_aws
class MailBatchTests(unittest.TestCase):
    def setUp(self):
        self.now = 1_790_000_000
        env = patch.dict(os.environ, AWS_DEFAULT_REGION="ap-northeast-2", TABLE_NAME="players",
                         SERVICE_CONTROL_TABLE_NAME="control", USER_DIRECTORY_TABLE_NAME="directory",
                         EXPECTED_CLIENT_ENVIRONMENT="dev")
        env.start()
        self.addCleanup(env.stop)
        self.table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="players", BillingMode="PAY_PER_REQUEST",
            AttributeDefinitions=[{"AttributeName": key, "AttributeType": "S"} for key in ("pk", "sk")],
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}])
        self.ns = {}
        exec(compile(inline_source(), "guest-api", "exec"), self.ns)
        self.ns["time"] = types.SimpleNamespace(time=lambda: self.now)
        game = self.ns["ProgressionGame"](self.table, boto3.client("dynamodb", region_name="ap-northeast-2"),
            "dev", self.ns["STAGE_CATALOG"], self.ns["materialized_resource_values"],
            self.ns["apply_reward_grant"], clock=lambda: self.now)
        self.ns["progression_game"] = lambda: game
        self.player = "mail-batch-test"
        self.table.put_item(Item={"pk": "player#" + self.player, "sk": "state", "version": 1,
            "playerId": self.player, "createdAt": self.now - 1000, "storageMode": "SERVER_ONLY_V1",
            "profile": copy.deepcopy(self.ns["DEFAULT_PROFILE"])})
        for row in self.ns["default_server_aggregate_items"](self.player, self.now, True):
            self.table.put_item(Item=row)
        self.ns["progression_game"]().ensure(self.player)

    def row(self, sk):
        return self.table.get_item(Key={"pk": "player#" + self.player, "sk": sk}, ConsistentRead=True).get("Item")

    def mail(self, item="gold", quantity=1, **extra):
        mail_id = str(self.now) + "-" + uuid.uuid4().hex
        row = {"pk": "player#" + self.player, "sk": "mail#" + mail_id, "mailId": mail_id,
               "scope": "PLAYER", "itemId": item, "quantity": quantity,
               "title": {"ko": "보상"}, "body": {"ko": "보상"},
               "sentAt": self.now - 100, "expiresAt": self.now + 86400, **extra}
        self.table.put_item(Item=row)
        return mail_id

    def request(self, ids):
        snapshot = self.ns["economy_snapshot"](self.player, self.row("state"))
        snapshot.setdefault("snapshotVersion", 0)
        return {"requestId": uuid.uuid4().hex, "trigger": "ExplicitlyConfigured",
                "expectedSnapshotVersion": snapshot["snapshotVersion"], "snapshot": snapshot, "mailIds": ids}

    def claim(self, request):
        return self.ns["claim_all_mail"](self.player, self.row("state"), request)

    def test_catalog_29_items_preserves_runtime_and_skips_full_energy(self):
        catalog = json.loads((INFRA.parent / "Docs/BackendContent/mail-rewards.v1.json").read_text())["items"]
        rune_grades = {row["runeId"]: row["grade"] for row in json.loads(
            (INFRA.parent / "Docs/BackendContent/content.v1.json").read_text())["runes"]}
        items = [row for row in catalog if row["itemType"] != "Rune" or rune_grades[row["runeId"]] == "Grade1"]
        ids = [self.mail(item["itemId"]) for item in items]
        request = self.request(ids)
        request["snapshot"]["wallet"]["gold"] = 71  # Unsaved local gameplay must survive.
        result = self.claim(request)
        self.assertEqual(len(ids), 29)
        self.assertEqual(len(result["claimedMailIds"]), 28)
        self.assertEqual(result["skippedMails"], [{"mailId": ids[1], "error": "MAIL_REWARD_FULL"}])
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 72)
        self.assertEqual(len(result["snapshot"]["runeInstances"]), 4)
        heroes = result["snapshot"]["heroes"]["heroes"]
        self.assertTrue(all(row["exp"] == 1 for row in heroes))
        self.assertEqual(sum(bool(row["isOwned"]) for row in heroes), 1)
        self.assertEqual(result["snapshotVersion"], result["committedSnapshotVersion"])
        self.assertEqual(result["snapshotVersion"], 29)  # One upload, 28 grants.
        replay = self.claim(request)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["claimedMailIds"], result["claimedMailIds"])
        self.assertEqual(replay["snapshot"]["wallet"]["gold"], 72)
        self.assertEqual(replay["snapshotVersion"], 29)
        self.assertIsNone(self.row("mail-claim#" + ids[1]))

    def test_interrupted_batch_resumes_without_uploading_old_runtime_or_double_grant(self):
        ids = [self.mail("gold", 10), self.mail("gold", 20), self.mail("gem", 3)]
        request = self.request(ids)
        request["snapshot"]["wallet"]["gold"] = 41
        original = self.ns["claim_mail"]
        calls = []

        def interrupted(*args, **kwargs):
            calls.append(1)
            if len(calls) == 2:
                raise RuntimeError("Lambda stopped after first committed receipt")
            return original(*args, **kwargs)

        self.ns["claim_mail"] = interrupted
        with self.assertRaises(RuntimeError):
            self.claim(request)
        self.assertEqual(self.row("wallet")["gold"], 51)
        self.ns["claim_mail"] = original
        result = self.claim(request)
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 71)
        self.assertEqual(result["snapshot"]["wallet"]["gem"], 3)
        self.assertEqual(len(result["claimedMailIds"]), 3)
        self.assertEqual(result["snapshotVersion"], 4)

    def test_pending_dev_level_and_mail_are_saved_in_one_batch_request(self):
        ids = [self.mail("gold"), self.mail("player_exp"), self.mail("rune_100101")]
        payload = self.request(ids)
        payload["devProgression"] = True
        payload["snapshot"]["profileState"]["profile"].update(level=5, exp=1)
        result = self.claim(payload)
        self.assertTrue(result["devProgression"])
        self.assertEqual(result["claimedMailIds"], ids)
        self.assertEqual((result["snapshot"]["profileState"]["profile"]["level"],
                          result["snapshot"]["profileState"]["profile"]["exp"]), (5, 2))
        self.assertEqual(result["snapshotVersion"], 4)
        self.assertEqual(len(result["snapshot"]["runeInstances"]), 1)
        replay = self.claim(payload)
        self.assertTrue(replay["replayed"])
        self.assertEqual(replay["snapshot"]["profileState"]["profile"]["exp"], 2)

    def test_cumulative_energy_and_rune_capacity_leave_only_blocked_mail_unclaimed(self):
        ids = [self.mail("energe", 20), self.mail("energe", 20), self.mail("rune_100101"),
               self.mail("rune_101101"), self.mail("gold", 7)]
        request = self.request(ids)
        request["snapshot"]["resources"]["energy"] = 5
        request["snapshot"]["resources"]["nextEnergyRecoveryAt"] = self.now + 300
        self.ns["MAX_RUNE_COUNT"] = 1
        result = self.claim(request)
        self.assertEqual(result["claimedMailIds"], [ids[0], ids[2], ids[4]])
        self.assertEqual(result["skippedMails"], [{"mailId": ids[1], "error": "MAIL_REWARD_FULL"},
                                                {"mailId": ids[3], "error": "INVENTORY_FULL"}])
        self.assertEqual(result["snapshot"]["resources"]["energy"], 25)
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 7)
        self.assertEqual(len(result["snapshot"]["runeInstances"]), 1)

    def test_player_level_up_then_skill_pieces_preserves_unlock_and_all_grants(self):
        ids = [self.mail("skill_9_piece", 2), self.mail("player_exp", 1000), self.mail("skill_9_piece", 3)]
        result = self.claim(self.request(ids))
        self.assertEqual(result["claimedMailIds"], ids)
        progress = self.row("player-progression")
        self.assertGreaterEqual(progress["level"], 3)
        skill = next(row for row in result["snapshot"]["skills"]["skills"] if row["skillId"] == 9)
        self.assertEqual(skill["exp"], 5)
        self.assertTrue(skill["isOwned"])

    def test_expired_cancelled_unknown_and_global_ineligible_mail_are_skipped(self):
        ids = [self.mail(expiresAt=self.now), self.mail(cancelledAt=self.now),
               self.mail("not_an_item"), self.mail(scope="ALL", pk="mail#all", sentAt=self.now - 2000),
               self.mail("gold", 4)]
        result = self.claim(self.request(ids))
        self.assertEqual(result["claimedMailIds"], [ids[-1]])
        self.assertEqual([row["error"] for row in result["skippedMails"]],
                         ["MAIL_EXPIRED", "MAIL_CANCELLED", "MAIL_ITEM_UNSUPPORTED", "MAIL_NOT_FOUND"])
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 4)

    def test_completed_batch_does_not_retry_previously_skipped_mail(self):
        ids = [self.mail("energe"), self.mail("gold")]
        request = self.request(ids)
        first = self.claim(request)
        resources = self.row("resource-state")
        resources["energy"] = 0
        self.table.put_item(Item=resources)
        self.assertEqual(self.claim(request)["skippedMails"], first["skippedMails"])
        self.assertIsNone(self.row("mail-claim#" + ids[0]))

    def test_100_mail_limit_and_already_claimed_receipts(self):
        ids = [self.mail("gold") for _ in range(100)]
        self.ns["claim_mail"](self.player, self.row("state"), {
            "mailId": ids[0], "requestId": uuid.uuid4().hex, "expectedSnapshotVersion": 0})
        result = self.claim(self.request(ids))
        self.assertEqual(result["claimedMailIds"], ids)
        self.assertEqual(result["snapshot"]["wallet"]["gold"], 100)
        self.assertEqual(result["snapshotVersion"], 101)

    def test_invalid_input_and_reused_request_id_fail_closed(self):
        request = self.request([self.mail()])
        for ids in ([], [request["mailIds"][0]] * 2, ["invalid"], [None], [self.mail() for _ in range(101)]):
            invalid = {**request, "mailIds": ids}
            with self.assertRaises(self.ns["CommandError"]) as error:
                self.claim(invalid)
            self.assertEqual(error.exception.code, "MAIL_REQUEST_INVALID")
        self.claim(request)
        changed = copy.deepcopy(request)
        changed["snapshot"]["wallet"]["gold"] += 100
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.claim(changed)
        self.assertEqual(error.exception.code, "REQUEST_ID_REUSED")

    def test_live_claim_all_uses_the_live_save_boundary(self):
        # Live is open to the batch claim, but it goes through the live save
        # route, which refuses a request that omits the purchased-gem ack.
        request = self.request([self.mail()])
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "live"
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.claim(request)
        self.assertEqual(error.exception.code, "PURCHASED_GEM_ACK_REQUIRED")

    def test_unknown_environments_stay_closed_to_client_snapshot_uploads(self):
        request = self.request([self.mail()])
        self.ns["EXPECTED_CLIENT_ENVIRONMENT"] = "staging"
        with self.assertRaises(self.ns["CommandError"]) as error:
            self.claim(request)
        self.assertEqual(error.exception.code, "CLIENT_SNAPSHOT_WRITE_DISABLED")
        self.assertIsNone(self.row("mail-batch#" + request["requestId"]))


if __name__ == "__main__":
    unittest.main()
