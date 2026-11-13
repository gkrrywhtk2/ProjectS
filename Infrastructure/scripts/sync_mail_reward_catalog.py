#!/usr/bin/env python3
"""Sync every Unity-exported mail reward and its real localized names. No deployment or sending."""
import argparse
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Docs/BackendContent/mail-rewards.v1.json"
CONTENT = ROOT / "Docs/BackendContent/content.v1.json"
GAME = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"
ADMIN = ROOT / "Infrastructure/admin-api/src/mail_catalog.py"
SUPPORTED = {"Gold", "Gem", "Energe", "DungeonKey", "NormalKey", "EpicKey", "SkillPiece", "Rune", "HeroExp", "PlayerExp"}
# Stable admin-only labels retained for existing portal clients; game clients
# display item IDs using their own Unity Localization tables.
ADMIN_DISPLAY_CODES = ("en", "ko", "ja", "pt-PT", "pt-BR")


def build_catalog(document, content):
    heroes = {entry["heroId"] for entry in content["heroes"]}
    runes = {entry["runeId"] for entry in content["runes"]}
    skills = {entry["skillId"] for entry in content["skills"]}
    expected = {entry["itemId"] for entry in content["rewardItems"]}
    items, names = {}, {}
    for entry in document["items"]:
        identity, kind = entry["itemId"], entry["itemType"]
        if not identity or identity in items or kind not in SUPPORTED:
            raise ValueError("Invalid/unsupported/duplicate reward: " + identity)
        target = None
        if kind == "HeroExp":
            target = entry["heroId"]
            if target not in heroes: raise ValueError("Missing hero: " + identity)
        elif kind == "Rune":
            target = entry["runeId"]
            if target not in runes: raise ValueError("Missing rune: " + identity)
        elif kind == "SkillPiece":
            target = entry["skillId"]
            if target not in skills: raise ValueError("Missing skill: " + identity)
        translated = entry["names"]
        if not isinstance(translated, dict) or any(
                not isinstance(translated.get(code), str) or not translated[code].strip()
                for code in ADMIN_DISPLAY_CODES):
            raise ValueError("Missing actual game translation: " + identity)
        items[identity] = (kind, target)
        names[identity] = {code: translated[code] for code in ADMIN_DISPLAY_CODES}
    if set(items) != expected:
        raise ValueError("Mail/catalog export mismatch: " + repr(sorted(set(items) ^ expected)))
    if {target for kind, target in items.values() if kind == "Rune"} != runes:
        raise ValueError("Not every RuneData has a mail reward")
    return items, names


def mapping_block(name, items, indent):
    lines = [indent + name + " = {"]
    for identity, (kind, target) in sorted(items.items()):
        value = json.dumps(target, ensure_ascii=False) if isinstance(target, str) else repr(target)
        lines.append(indent + "    " + json.dumps(identity) + ': (' + json.dumps(kind) + ', ' + value + '),')
    return "\n".join(lines) + "\n" + indent + "}"


def projections(document, content, game, admin):
    items, names = build_catalog(document, content)
    for name, text, indent in (("MAIL_ITEM_CATALOG", game, "          "), ("MAIL_ITEMS", admin, "")):
        pattern = r"(?ms)^" + indent + name + r" = \{.*?^" + indent + r"\}"
        updated, count = re.subn(pattern, lambda _: mapping_block(name, items, indent), text)
        if count != 1: raise ValueError("Missing catalog block: " + name)
        if name == "MAIL_ITEM_CATALOG": game = updated
        else: admin = updated
    block = "MAIL_ITEM_NAMES = " + json.dumps(names, ensure_ascii=False, indent=4, sort_keys=True)
    admin, count = re.subn(r"(?ms)^MAIL_ITEM_NAMES = \{.*?^\}", lambda _: block, admin)
    if count != 1: raise ValueError("Missing localized mail name block")
    # Every logical item is also understood by the generic reward resolver.
    match = re.search(r"REWARD_ITEM_CATALOG = json.loads\(r'''(.*?)'''\)", game)
    rewards = json.loads(match[1])
    for identity, (kind, target) in items.items():
        rewards[identity] = [kind, target if kind in {"HeroExp", "SkillPiece"} else -1]
    game = game[:match.start(1)] + json.dumps(rewards, separators=(",", ":"), sort_keys=True) + game[match.end(1):]
    for name, key in (("CONTENT_VERSION", "contentVersion"), ("STAGE_CONTENT_VERSION", "stageContentVersion")):
        game = re.sub(r'(?m)^(          ' + name + r' = )"[^"]+"$', lambda m: m[1] + json.dumps(content[key]), game)
    return game, admin


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    current = GAME.read_text(), ADMIN.read_text()
    updated = projections(json.loads(SOURCE.read_text()), json.loads(CONTENT.read_text()), *current)
    stale = [p for p, old, new in zip((GAME, ADMIN), current, updated) if old != new]
    if args.check and stale: raise SystemExit("Mail reward catalog is stale: " + ", ".join(str(p.relative_to(ROOT)) for p in stale))
    if not args.check:
        for path, value in zip((GAME, ADMIN), updated): path.write_text(value)
    print("All mail reward targets and game names match the Unity export.")


if __name__ == "__main__": main()
