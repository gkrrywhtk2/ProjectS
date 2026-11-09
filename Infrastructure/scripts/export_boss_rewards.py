#!/usr/bin/env python3
"""Export the same Excel table used by Unity, without a spreadsheet dependency."""
import argparse
import json
from pathlib import Path
import re
import sys
from xml.etree import ElementTree as ET
from zipfile import ZipFile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "boss-season-domain/python"))
from project_s_boss.domain import REWARD_LIMITS, digest, identifier, validate_rewards

NS = {"s": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}


def export(workbook, version):
    with ZipFile(workbook) as archive:
        shared = []
        if "xl/sharedStrings.xml" in archive.namelist():
            root = ET.fromstring(archive.read("xl/sharedStrings.xml"))
            shared = ["".join(item.itertext()) for item in root.findall("s:si", NS)]
        sheet = ET.fromstring(archive.read("xl/worksheets/sheet1.xml"))
        cells = {}
        for cell in sheet.findall(".//s:c", NS):
            if cell.find("s:f", NS) is not None:
                raise ValueError("Reward values must be literal values, not formulas")
            value = cell.findtext("s:v", "", NS)
            if cell.get("t") == "s":
                value = shared[int(value)]
            elif cell.get("t") == "inlineStr":
                value = "".join(cell.find("s:is", NS).itertext())
            cells[cell.attrib["r"]] = value.strip()
        tables = [name for name in archive.namelist() if re.fullmatch(r"xl/tables/table[0-9]+\.xml", name)]
        refs = [ET.fromstring(archive.read(name)).get("ref", "") for name in tables]
        refs = [ref for ref in refs if re.fullmatch(r"A5:F[0-9]+", ref)]
        if len(refs) != 1:
            raise ValueError("Expected one rewards table starting at A5:F5")
        last = int(refs[0].split("F")[1])
    headers = ["tierOrder", "rankMin", "rankMax", "topPercent", "rewardItemId", "quantity"]
    if [cells.get(f"{column}5") for column in "ABCDEF"] != headers:
        raise ValueError("Unexpected reward table headers")
    identifier(cells.get("B2"))
    grouped = {}
    for row in range(6, last + 1):
        values = [cells.get(f"{column}{row}", "") for column in "ABCDEF"]
        if not any(values):
            continue
        order, low, high, percent = [int(value or "0") for value in values[:4]]
        tier = {"tierOrder": order, "rankMin": low, "rankMax": high, "topPercent": percent}
        if order not in grouped:
            grouped[order] = {**tier, "rewards": []}
        if any(grouped[order][key] != value for key, value in tier.items()):
            raise ValueError("Rows in a tier must use identical rank bounds")
        grouped[order]["rewards"].append({"itemId": values[4], "quantity": int(values[5])})
    for tier in grouped.values():
        rewards, seen = tier["rewards"], set()
        if not 1 <= len(rewards) <= 2:
            raise ValueError("A reward tier must contain one or two item rows")
        for reward in rewards:
            item = reward["itemId"]
            if item not in REWARD_LIMITS or item in seen:
                raise ValueError("Reward item IDs must be supported and unique within a tier")
            seen.add(item)
            if reward["quantity"] < 0:
                raise ValueError("Reward quantities must be zero or greater")
        # Zero is an authoring switch, not a zero-value server payout.
        tier["rewards"] = [reward for reward in rewards if reward["quantity"] > 0]
    tiers = validate_rewards([grouped[key] for key in sorted(grouped)])
    return {"rewardTableVersion": identifier(version), "rewardTableHash": digest(tiers), "rewardTiers": tiers}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("workbook", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(export(args.workbook, args.version), ensure_ascii=False, indent=2) + "\n")
