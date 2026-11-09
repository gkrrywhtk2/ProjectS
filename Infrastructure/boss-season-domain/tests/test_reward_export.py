"""Exercise authoring-only zero values without changing the real workbook or server contract."""
from pathlib import Path
import sys
import tempfile
import unittest
from xml.etree import ElementTree as ET
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "scripts"))
from export_boss_rewards import export
from project_s_boss.domain import BossError, digest


class RewardExportTests(unittest.TestCase):
    def export_rewards(self, rewards):
        ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
        sheet = ET.Element("worksheet", xmlns=ns)
        data = ET.SubElement(sheet, "sheetData")
        rows = [(2, {"B": "season-01"}), (5, dict(zip("ABCDEF",
            ["tierOrder", "rankMin", "rankMax", "topPercent", "rewardItemId", "quantity"])))]
        for index, (item, quantity) in enumerate(rewards, 6):
            rows.append((index, dict(zip("ABCDEF", [1,1,1,0,item,quantity]))))
        for number, values in rows:
            row = ET.SubElement(data, "row", r=str(number))
            for column, value in values.items():
                cell = ET.SubElement(row, "c", r=f"{column}{number}", t="inlineStr")
                ET.SubElement(ET.SubElement(cell, "is"), "t").text = str(value)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "rewards.xlsx"
            with ZipFile(path, "w") as archive:
                archive.writestr("xl/worksheets/sheet1.xml", ET.tostring(sheet))
                archive.writestr("xl/tables/table1.xml", f'<table xmlns="{ns}" ref="A5:F{5+len(rewards)}"/>')
            return export(path, "zero-fixture-v1")

    def test_zero_epic_key_is_absent_from_payout_and_hash_uses_filtered_rewards(self):
        result = self.export_rewards([("epic_key",0),("gem",1000)])
        self.assertEqual(result["rewardTiers"][0]["rewards"], [{"itemId":"gem","quantity":1000}])
        self.assertEqual(result["rewardTableHash"], digest(result["rewardTiers"]))

    def test_positive_epic_key_still_exports_normally(self):
        rewards = self.export_rewards([("epic_key",5),("gem",1000)])["rewardTiers"][0]["rewards"]
        self.assertEqual(rewards, [{"itemId":"epic_key","quantity":5},{"itemId":"gem","quantity":1000}])

    def test_zero_last_item_is_omitted_without_losing_first_item(self):
        rewards = self.export_rewards([("gem",1000),("epic_key",0)])["rewardTiers"][0]["rewards"]
        self.assertEqual(rewards, [{"itemId":"gem","quantity":1000}])

    def test_zero_does_not_hide_invalid_source_rows(self):
        for rewards in [[("epic_key",-1),("gem",1000)], [("unknown",0),("gem",1000)],
                        [("epic_key",0),("epic_key",5)], [("gem",0),("epic_key",0)]]:
            with self.subTest(rewards=rewards), self.assertRaises((ValueError, BossError)):
                self.export_rewards(rewards)


if __name__ == "__main__":
    unittest.main()
