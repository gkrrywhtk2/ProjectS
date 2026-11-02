#!/usr/bin/env python3
"""Project Unity-exported HeroExp targets into game/admin catalogs; --check is read-only.

This deliberately leaves stage rewards, shop odds, and non-hero reward entries alone.
Run Unity's content export first. Deployment remains a separate action.
"""
import argparse
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
GAME = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"
ADMIN = ROOT / "Infrastructure/admin-api/src/mail_catalog.py"
CONTENT = ROOT / "Docs/BackendContent/content.v1.json"


def projections(content, game, admin):
    hero_ids = {hero["heroId"] for hero in content["heroes"]}
    rewards = {}
    for item in content["rewardItems"]:
        if item["itemType"] != "HeroExp":
            continue
        if item.get("heroId") not in hero_ids or item["itemId"] in rewards:
            raise ValueError("Invalid HeroExp target or duplicate ID: " + item["itemId"])
        rewards[item["itemId"]] = ["HeroExp", item["heroId"]]
    if not rewards:
        raise ValueError("No hero fragment rewards in the Unity export")
    match = re.search(r"REWARD_ITEM_CATALOG = json.loads\(r'''(.*?)'''\)", game)
    catalog = json.loads(match[1])
    catalog = {key: value for key, value in catalog.items() if value[0] != "HeroExp"}
    catalog.update(rewards)
    game = game[:match.start(1)] + json.dumps(catalog, sort_keys=True, separators=(",", ":")) + game[match.end(1):]
    for name, key in (("CONTENT_VERSION", "contentVersion"), ("STAGE_CONTENT_VERSION", "stageContentVersion")):
        game, count = re.subn(r'(?m)^(          ' + name + r' = )"[^"]+"$',
                             lambda m: m[1] + json.dumps(content[key]), game)
        if count != 1:
            raise ValueError("Missing version constant: " + name)
    results = []
    for text, indent in ((game, "              "), (admin, "    ")):
        pattern = r'(?m)^' + indent + r'"[^"]+": \("HeroExp", "[^"]+"\),\n'
        matches = list(re.finditer(pattern, text))
        if not matches:
            raise ValueError("HeroExp mailbox catalog block is missing")
        first = matches[0].start()
        text = re.sub(pattern, "", text)
        block = "".join(indent + json.dumps(item) + ': ("HeroExp", ' + json.dumps(target[1]) + '),\n'
                        for item, target in sorted(rewards.items()))
        results.append(text[:first] + block + text[first:])
    return results


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    current = [GAME.read_text(), ADMIN.read_text()]
    updated = projections(json.loads(CONTENT.read_text()), *current)
    stale = [path for path, old, new in zip((GAME, ADMIN), current, updated) if old != new]
    if args.check and stale:
        raise SystemExit("Hero reward projections are stale: " + ", ".join(str(p.relative_to(ROOT)) for p in stale))
    if not args.check:
        for path, value in zip((GAME, ADMIN), updated):
            path.write_text(value)
    print("Hero reward catalogs and export versions match." if not stale or args.check else "Updated hero reward catalog projections.")


if __name__ == "__main__":
    main()
