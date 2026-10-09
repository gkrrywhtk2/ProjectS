import pathlib
import sys
import time
import unittest


SRC = pathlib.Path(__file__).resolve().parents[1] / "src"
sys.path.insert(0, str(SRC))

from player_reader import PlayerReader


PLAYER_ID = "c392e8b7-c03e-4374-a0db-c383230e0e5a"


class FakeTable:
    def __init__(self, items=None, query_page=None):
        self.items = items or {}
        self.query_page = query_page or {"Items": []}
        self.get_calls = []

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

    def test_resource_projection_materializes_energy_without_writes(self):
        rows = player_rows()
        rows["resource-state"]["energy"] = 20
        rows["resource-state"]["energyUpdatedAt"] = int(time.time()) - 620
        table = FakeTable(rows)
        detail = PlayerReader(table, FakeTable()).get_player_detail(PLAYER_ID)
        resources = detail["economy"]["resources"]
        self.assertEqual(resources["energy"], 22)
        self.assertGreater(resources["nextEnergyRecoveryAt"], int(time.time()))
        self.assertEqual(len(table.get_calls), 11)
        self.assertIn({"pk": f"player#{PLAYER_ID}", "sk": "player-snapshot"}, table.get_calls)
        self.assertIn({"pk": f"player#{PLAYER_ID}", "sk": "daily-login"}, table.get_calls)
        self.assertEqual(detail["dailyLogin"]["nextDay"], 1)
        self.assertTrue(detail["dailyLogin"]["claimable"])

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
