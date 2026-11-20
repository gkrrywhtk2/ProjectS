import pathlib
import sys
import time
import unittest
from types import SimpleNamespace
from unittest.mock import patch

import boto3
from moto import mock_aws


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from player_reader import PlayerReader
from validation import ApiError


PLAYER_ID = "c392e8b7-c03e-4374-a0db-c383230e0e5a"


class FakeTable:
    def __init__(self, items=None, query_page=None):
        self.items = items or {}
        self.query_page = query_page or {"Items": []}
        self.get_calls = []
        self.name = "players"
        self.meta = SimpleNamespace(client=self)

    def batch_get_item(self, RequestItems):
        return {"Responses": {self.name: [
            {"pk": key["pk"]} for key in RequestItems[self.name]["Keys"] if key["pk"] in self.items
        ]}}

    def get_item(self, Key, **_kwargs):
        self.get_calls.append(Key)
        key = Key.get("sk") or Key.get("playerId")
        return {"Item": self.items.get(key)} if key in self.items else {}

    def query(self, **_kwargs):
        return self.query_page


def player_rows():
    raw = {"pk": f"player#{PLAYER_ID}"}
    return {
        "state": {
            **raw, "sk": "state", "playerId": PLAYER_ID,
            "profile": {"displayName": "Player", "languageCode": "ja"},
            "storageMode": "SERVER_ONLY_V1",
            "newPlayerBaselineVersion": 1, "createdAt": 1,
            "firstLoginPlatform": "iOS", "firstLoginAt": 2,
            "lastLoginPlatform": "Android", "lastLoginAt": 3,
            "lastClientVersion": "1.0.0", "lastClientBuild": 1,
            "lastClientEnvironment": "dev",
            "lastDeviceModel": "iPhone17,1", "lastRegion": "KR",
        },
        "wallet": {**raw, "sk": "wallet", "version": 1, "gold": 10, "gem": 2},
        "resource-state": {
            **raw, "sk": "resource-state", "version": 1,
            "normalKey": 1, "epicKey": 2, "dungeonKey": 3,
            "energy": 20, "energyUpdatedAt": int(time.time()),
        },
        "hero-state": {**raw, "sk": "hero-state", "version": 1, "heroes": []},
        "skill-state": {**raw, "sk": "skill-state", "version": 1, "skills": []},
        "stage-state": {**raw, "sk": "stage-state", "version": 1, "stages": []},
        "box-state": {**raw, "sk": "box-state", "version": 1, "level": 1},
        "rune-state": {
            **raw, "sk": "rune-state", "version": 1,
            "totalCount": 2, "inventoryStackCount": 1,
            "equipment": [{"heroId": "hero-1", "slots": ["rune-1", "", "", "rune-2", "", ""]}],
        },
    }


class PlayerReaderTests(unittest.TestCase):
    def test_detail_never_exposes_dynamodb_keys(self):
        reader = PlayerReader(FakeTable(player_rows()), FakeTable())
        detail = reader.get_player_detail(PLAYER_ID)
        rendered = repr(detail)
        self.assertNotIn("player#", rendered)
        self.assertNotIn("'pk'", rendered)
        self.assertNotIn("'sk'", rendered)
        self.assertEqual(detail["economy"]["wallet"]["gold"], 10)
        self.assertEqual(detail["economy"]["resources"]["maxEnergy"], 30)
        self.assertEqual(detail["economy"]["runeSummary"]["equippedCount"], 2)
        self.assertEqual(detail["player"]["lastLogin"]["deviceModel"], "iPhone17,1")
        self.assertEqual(detail["player"]["lastLogin"]["region"], "KR")
        self.assertEqual(detail["player"]["lastLogin"]["environment"], "dev")
        self.assertEqual(detail["player"]["languageCode"], "ja")
        self.assertEqual(detail["player"]["linkedProviders"], [])

    def test_live_detail_uses_gem_wallet_and_omits_legacy_wallet_editor(self):
        rows = player_rows()
        rows["gem-wallet"] = {"pk": f"player#{PLAYER_ID}", "sk": "gem-wallet", "gem": -100, "version": 3}
        detail = PlayerReader(FakeTable(rows), FakeTable(), environment="live").get_player_detail(PLAYER_ID)
        self.assertEqual((detail["economy"]["wallet"]["gold"], detail["economy"]["wallet"]["gem"],
                          detail["economy"]["wallet"]["gemVersion"]), (10, -100, 3))
        self.assertNotIn("wallet", detail["editableData"])
        self.assertIn("resources", detail["editableData"])
        # Development detail retains the existing editable wallet contract.
        dev = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        self.assertEqual(dev["economy"]["wallet"]["gem"], 2)
        self.assertIn("wallet", dev["editableData"])

    def test_live_detail_fails_closed_for_missing_or_invalid_gem_wallet(self):
        for value in (None, {"gem": True, "version": 1}, {"gem": 1, "version": 0},
                      {"gem": 1_000_000_001, "version": 1}, {"gem": "12", "version": 1}):
            with self.subTest(value=value):
                rows = player_rows()
                if value is not None: rows["gem-wallet"] = value
                with self.assertRaises(ApiError) as error:
                    PlayerReader(FakeTable(rows), FakeTable(), environment="live").get_player_detail(PLAYER_ID)
                self.assertEqual((error.exception.status_code, error.exception.code), (409, "LIVE_GEM_WALLET_INVALID"))

    @mock_aws
    def test_live_purchase_history_is_paginated_scoped_and_hides_sensitive_fields(self):
        table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="purchase-reader", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        table.put_item(Item={"pk": f"player#{PLAYER_ID}", "sk": "state"})
        for i in range(3):
            digest = f"{i:064x}"
            granted = 100 + i
            scope = "com.komopirates.shootshoothero#" if i == 1 else ""
            sk = f"google-purchase#{granted:020d}#{scope}{digest}"
            shared = {"tokenHash": digest, "productId": "projects.gems.handful", "gems": 120,
                      "grantedAt": granted, "testPurchase": i == 0, "orderId": f"GPA.{i}"}
            package = "com.komopirates.shootshoothero" if i == 1 else "com.ninedragonsgames.shootshoothero"
            package_field = {"packageName": package} if i == 1 else {}
            table.put_item(Item={"pk": f"player#{PLAYER_ID}", "sk": sk, **shared, **package_field, "status": "GRANTED"})
            table.put_item(Item={"pk": f"google-iap#live#{package}#{digest}",
                "sk": "receipt", **shared, **package_field, "playerId": PLAYER_ID, "historySk": sk,
                "status": "REVOKED" if i == 2 else "GRANTED", "consumeStatus": "CONSUMED",
                **({"revokedAt": 150} if i == 2 else {}), "sensitiveInternalField": "private-token"})
        reader = PlayerReader(table, FakeTable(), environment="live")
        first = reader.list_live_google_purchases(PLAYER_ID, 2)
        self.assertEqual([row["grantedAt"] for row in first["items"]], [102, 101])
        self.assertEqual([row["packageName"] for row in first["items"]],
                         ["com.ninedragonsgames.shootshoothero", "com.komopirates.shootshoothero"])
        self.assertEqual(first["items"][0]["status"], "REVOKED")
        self.assertNotIn("private-token", repr(first))
        self.assertNotIn("tokenHash", repr(first))
        second = reader.list_live_google_purchases(PLAYER_ID, 2, first["nextCursor"])
        self.assertEqual([row["grantedAt"] for row in second["items"]], [100])
        self.assertIsNone(second["nextCursor"])
        from validation import encode_cursor
        wrong = encode_cursor({"pk": "player#someone-else", "sk": f"google-purchase#{100:020d}#{0:064x}"})
        with self.assertRaises(ApiError) as caught: reader.list_live_google_purchases(PLAYER_ID, 2, wrong)
        self.assertEqual(caught.exception.code, "INVALID_CURSOR")
        table.delete_item(Key={"pk": f"google-iap#live#com.ninedragonsgames.shootshoothero#{2:064x}", "sk": "receipt"})
        with self.assertRaises(ApiError) as caught: reader.list_live_google_purchases(PLAYER_ID, 2)
        self.assertEqual(caught.exception.code, "PURCHASE_RECORD_INVALID")

    @mock_aws
    def test_live_history_reads_actual_purchase_consumption_and_refund_records(self):
        import project_s_google_live_iap as live
        from project_s_google_live_consume import claim_and_consume_live_purchase
        from player_reader import LIVE_GOOGLE_PACKAGE
        self.assertEqual(LIVE_GOOGLE_PACKAGE, live.LIVE_PACKAGE)
        resource = boto3.resource("dynamodb", region_name="ap-northeast-2")
        table = resource.create_table(TableName="purchase-integration", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}])
        db = boto3.client("dynamodb", region_name="ap-northeast-2")
        kms = boto3.client("kms", region_name="ap-northeast-2")
        key_id = kms.create_key()["KeyMetadata"]["KeyId"]
        table.put_item(Item={"pk": f"player#{PLAYER_ID}", "sk": "state"})
        table.put_item(Item={"pk": f"player#{PLAYER_ID}", "sk": "gem-wallet", "version": 1, "gem": 0})
        class Response:
            status_code = 200
            def json(self):
                return {"purchaseStateContext": {"purchaseState": "PURCHASED"}, "orderId": "GPA.111-222",
                    "obfuscatedExternalAccountId": live.account_id_for_live_player(PLAYER_ID),
                    "productLineItem": [{"productId": "projects.gems.handful", "productOfferDetails": {
                        "quantity": 1, "consumptionState": "CONSUMPTION_STATE_YET_TO_BE_CONSUMED"}}]}
        class Session:
            def get(self, *args, **kwargs): return Response()
            def post(self, *args, **kwargs): return Response()
        token = "private-integration-token"
        claim_and_consume_live_purchase(table, db, player_id=PLAYER_ID, purchase_token=token,
            credentials_config={"type": "external_account"}, kms=kms, kms_key_id=key_id, now=1000,
            session_factory=lambda _: Session())
        live.revoke_live_google_purchase(table, db,
            voided_purchase={"purchaseToken": token, "voidedTimeMillis": "1000100"}, now=1001)
        rows = PlayerReader(table, FakeTable(), environment="live").list_live_google_purchases(PLAYER_ID, 25)["items"]
        self.assertEqual(len(rows), 1)
        self.assertEqual((rows[0]["orderId"], rows[0]["gems"], rows[0]["status"], rows[0]["consumeStatus"]),
                         ("GPA.111-222", 120, "REVOKED", "CONSUMED"))
        self.assertNotIn(token, repr(rows))

    @mock_aws
    def test_linked_providers_use_current_player_records_in_list_and_detail(self):
        table = boto3.resource("dynamodb", region_name="ap-northeast-2").create_table(
            TableName="players", BillingMode="PAY_PER_REQUEST",
            KeySchema=[{"AttributeName": "pk", "KeyType": "HASH"}, {"AttributeName": "sk", "KeyType": "RANGE"}],
            AttributeDefinitions=[{"AttributeName": "pk", "AttributeType": "S"},
                                  {"AttributeName": "sk", "AttributeType": "S"}],
        )
        for row in player_rows().values():
            table.put_item(Item=row)
        directory = FakeTable(query_page={"Items": [{"playerId": PLAYER_ID}]})
        reader = PlayerReader(table, directory)
        self.assertEqual(reader.list_users(25)["items"][0]["linkedProviders"], [])

        table.put_item(Item={"pk": f"apple-player#{PLAYER_ID}", "sk": "auth", "subject": "private-apple-id"})
        detail = reader.get_player_detail(PLAYER_ID)
        self.assertEqual(detail["player"]["linkedProviders"], ["apple"])
        self.assertNotIn("private-apple-id", repr(detail))
        self.assertEqual(reader.list_users(25)["items"][0]["linkedProviders"], ["apple"])

        table.put_item(Item={"pk": f"google-player#{PLAYER_ID}", "sk": "auth"})
        self.assertEqual(reader.list_users(25)["items"][0]["linkedProviders"], ["apple", "google"])

    def test_unprocessed_provider_keys_do_not_mark_a_player_as_guest(self):
        table = FakeTable()
        directory = FakeTable(query_page={"Items": [{"playerId": PLAYER_ID}]})
        unprocessed = {"players": {"Keys": [{"pk": f"apple-player#{PLAYER_ID}", "sk": "auth"}]}}
        def respond(RequestItems):
            keys = RequestItems["players"]["Keys"]
            if all(key["pk"].startswith("account-withdrawal#") for key in keys):
                return {"Responses": {"players": []}}
            return {"UnprocessedKeys": unprocessed}

        with patch.object(table, "batch_get_item", side_effect=respond) as batch:
            result = PlayerReader(table, directory).list_users(25)
        self.assertIsNone(result["items"][0]["linkedProviders"])
        self.assertEqual(result["items"][0]["accountStatus"], "ACTIVE")
        self.assertEqual(batch.call_count, 4)
        for call in batch.call_args_list[1:3]:
            self.assertEqual(call.kwargs["RequestItems"], unprocessed)
        self.assertEqual(batch.call_args.kwargs["RequestItems"]["players"]["Keys"],
                         [{"pk": f"account-withdrawal#{PLAYER_ID}", "sk": "state"}])

    def test_unprocessed_withdrawal_keys_fail_closed_instead_of_showing_active(self):
        table = FakeTable()
        directory = FakeTable(query_page={"Items": [{"playerId": PLAYER_ID}]})
        pending = []
        def respond(RequestItems):
            if RequestItems["players"]["Keys"][0]["pk"].startswith("account-withdrawal#"):
                pending.append(RequestItems)
                return {"UnprocessedKeys": RequestItems}
            return {"Responses": {"players": []}}
        with patch.object(table, "batch_get_item", side_effect=respond), self.assertRaises(ApiError) as unavailable:
            PlayerReader(table, directory).list_users(25)
        self.assertEqual((unavailable.exception.status_code, unavailable.exception.code),
                         (503, "WITHDRAWAL_STATUS_UNAVAILABLE"))
        self.assertEqual(len(pending), 3)
        self.assertTrue(all(call["players"]["ConsistentRead"] for call in pending))

    def test_withdrawal_retry_requests_only_unprocessed_players_and_keeps_known_status(self):
        second = "00000000-0000-0000-0000-000000000002"
        table = FakeTable()
        directory = FakeTable(query_page={"Items": [{"playerId": PLAYER_ID}, {"playerId": second}]})
        remaining = {"players": {"Keys": [{"pk": f"account-withdrawal#{second}", "sk": "state"}],
                                  "ConsistentRead": True}}
        responses = [
            {"Responses": {"players": []}},
            {"Responses": {"players": [{"pk": f"account-withdrawal#{PLAYER_ID}",
                "withdrawalStatus": "PENDING_DELETION", "deletionDueAt": 1234}]}, "UnprocessedKeys": remaining},
            {"Responses": {"players": [{"pk": f"account-withdrawal#{second}", "withdrawalStatus": "ACTIVE"}]}},
        ]
        with patch.object(table, "batch_get_item", side_effect=responses) as batch:
            result = PlayerReader(table, directory).list_users(25)
        self.assertEqual(batch.call_args.kwargs["RequestItems"], remaining)
        self.assertEqual(result["items"][0]["accountStatus"], "PENDING_DELETION")
        self.assertEqual(result["items"][0]["deletionDueAt"], 1234)
        self.assertEqual(result["items"][1]["accountStatus"], "ACTIVE")

    def test_resource_projection_materializes_energy_without_writes(self):
        rows = player_rows()
        rows["resource-state"]["energy"] = 20
        rows["resource-state"]["energyUpdatedAt"] = int(time.time()) - 620
        table = FakeTable(rows)
        detail = PlayerReader(table, FakeTable()).get_player_detail(PLAYER_ID)
        resources = detail["economy"]["resources"]
        self.assertEqual(resources["energy"], 22)
        self.assertGreater(resources["nextEnergyRecoveryAt"], int(time.time()))
        self.assertEqual(len(table.get_calls), 12)
        self.assertIn({"pk": f"player#{PLAYER_ID}", "sk": "player-snapshot"}, table.get_calls)
        self.assertIn({"pk": f"player#{PLAYER_ID}", "sk": "daily-login"}, table.get_calls)
        self.assertEqual(detail["dailyLogin"]["nextDay"], 1)
        self.assertTrue(detail["dailyLogin"]["claimable"])

    def test_purchased_energy_above_recovery_cap_remains_visible(self):
        rows = player_rows()
        rows["resource-state"].update(energy=50, energyUpdatedAt=int(time.time()) - 3600)
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        self.assertEqual(detail["economy"]["resources"]["energy"], 50)
        self.assertEqual(detail["economy"]["resources"]["nextEnergyRecoveryAt"], 0)
        self.assertEqual(detail["editableData"]["resources"]["value"]["energy"], 50)

    def test_editable_data_contains_business_fields_and_canonical_revision(self):
        rows = player_rows()
        rows["state"]["version"] = 7
        rows["state"]["profile"].update(level=3, exp=22)
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        editable = detail["editableData"]
        self.assertEqual(editable["wallet"], {"version": 1, "value": {"gold": 10, "gem": 2}})
        self.assertEqual(editable["profile"]["version"], 7)
        self.assertEqual(editable["progression"]["value"], {"level": 3, "exp": 22})
        for section in editable.values():
            self.assertNotIn("version", section["value"])
            self.assertNotIn("pk", section["value"])
            self.assertNotIn("createdAt", section["value"])
        self.assertEqual(editable["resources"]["value"]["energy"],
                         detail["economy"]["resources"]["energy"])
        self.assertNotIn("runeSummary", editable)
        self.assertNotIn("activeStageRun", editable)

    def test_legacy_snapshot_values_match_game_reads_and_editor(self):
        rows = player_rows()
        rows["player-snapshot"] = {"snapshotVersion": 8, "snapshot": {
            "wallet": {"version": 3, "gold": 99, "gem": 8},
            "heroes": {"version": 4, "selectedHeroId": "hero-2", "heroes": []},
        }}
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        self.assertEqual(detail["economy"]["wallet"]["gold"], 99)
        self.assertEqual(detail["editableData"]["wallet"]["value"]["gold"], 99)
        self.assertEqual(detail["economy"]["heroes"]["selectedHeroId"], "hero-2")

    def test_progression_accounts_use_canonical_rewards_over_old_snapshot(self):
        rows = player_rows()
        rows["state"]["profile"]["progressionVersion"] = 5
        rows["player-progression"] = {
            "version": 5, "level": 4, "exp": 12,
            "unlockedContentIds": ["main_stage", "daily_gold"],
            "unlockedSkillIds": [0, 1, 3, 4, 5, 6, 9],
        }
        rows["player-snapshot"] = {"snapshotVersion": 8, "snapshot": {
            "wallet": {"version": 3, "gold": 99, "gem": 8},
        }}
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        self.assertEqual(detail["economy"]["wallet"]["gold"], 10)
        self.assertEqual(detail["editableData"]["progression"], {
            "version": 5, "value": {"level": 4, "exp": 12}})

    def test_rune_summary_uses_the_same_snapshot_source_as_rune_instances(self):
        rows = player_rows()
        rows["player-snapshot"] = {"snapshotVersion": 8, "snapshot": {"runes": {
            "totalCount": 5, "inventoryStackCount": 2,
            "equipment": [{"heroId": "hero-1", "slots": ["rune-1", "", "", "", "", ""]}],
        }}}
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        self.assertEqual(detail["economy"]["runeSummary"], {
            "version": 1, "totalCount": 5, "inventoryStackCount": 2, "equippedCount": 1})

    def test_detail_includes_existing_daily_login_state(self):
        rows = player_rows()
        rows["daily-login"] = {
            "pk": f"player#{PLAYER_ID}", "sk": "daily-login", "version": 4,
            "nextDay": 5, "lastClaimDayKey": "2026-10-06", "updatedAt": 10,
        }
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        daily_login = detail["dailyLogin"]
        self.assertEqual(daily_login["version"], 4)
        self.assertEqual(daily_login["nextDay"], 5)
        self.assertEqual(daily_login["lastClaimDayKey"], "2026-10-06")
        self.assertTrue(daily_login["hasRecord"])

    def test_active_run_includes_server_owned_progression_battle(self):
        rows = player_rows()
        rows["player-progression"] = {"version": 2, "level": 1, "exp": 0,
                                      "activeRunId": "running-battle"}
        rows["battle-run#running-battle"] = {
            "pk": f"player#{PLAYER_ID}", "sk": "battle-run#running-battle",
            "runId": "running-battle", "status": "RUNNING", "contentId": "main_stage",
            "stageNumber": 1, "stageLevel": 1, "deadlineAt": int(time.time()) + 60,
            "startHash": "private-server-hash", "stageDefinition": [123],
        }
        detail = PlayerReader(FakeTable(rows), FakeTable()).get_player_detail(PLAYER_ID)
        run = detail["economy"]["activeStageRun"]
        self.assertEqual(run["runId"], "running-battle")
        self.assertEqual(run["status"], "RUNNING")
        self.assertNotIn("startHash", run)
        self.assertNotIn("stageDefinition", run)

    def test_invalid_cursor_shape_is_rejected_before_query(self):
        import base64
        cursor = base64.urlsafe_b64encode(b'{"pk":"wrong"}').decode("ascii")
        with self.assertRaisesRegex(Exception, "Invalid pagination cursor"):
            PlayerReader(FakeTable(), FakeTable()).list_users(25, cursor)

    def test_recent_list_uses_directory_projection_and_counter(self):
        directory = FakeTable(
            items={"__META__": {"playerId": "__META__", "indexedPlayerCount": 9}},
            query_page={
                "Items": [{
                    "playerId": PLAYER_ID,
                    "displayName": "Player",
                    "languageCode": "ja",
                    "accountStatus": "ACTIVE",
                    "recentPartition": "PLAYER",
                    "recentSort": "0003#player",
                }]
            },
        )
        result = PlayerReader(FakeTable(), directory).list_users(25)
        self.assertEqual(result["indexedPlayerCount"], 9)
        self.assertNotIn("recentSort", result["items"][0])
        self.assertEqual(result["items"][0]["languageCode"], "ja")


if __name__ == "__main__":
    unittest.main()
