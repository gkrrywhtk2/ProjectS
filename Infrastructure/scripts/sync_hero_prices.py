#!/usr/bin/env python3
"""Generate the hero price portion of the existing Unity export and game template.

Run on saved HeroData assets only. Never re-export stages, shop odds or hero stats.
--check performs the same projection without writing or contacting AWS.
"""
import argparse
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "Assets/Scripts/Hero/SO"
EXPORT = ROOT / "Docs/BackendContent/content.v1.json"
GAME = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"


def read_prices(directory):
    guid = re.search(r"^guid: ([0-9a-f]{32})$", (directory / "HeroData.cs.meta").read_text(), re.M)[1]
    prices = {}
    for path in sorted(directory.rglob("*.asset")):
        source = path.read_text(encoding="utf-8-sig")
        if not re.search(r"^  m_Script: .*guid: " + guid + r"[,}]", source, re.M):
            continue
        ids = re.findall(r"^  heroId: ([a-zA-Z0-9_]+)$", source, re.M)
        values = re.findall(r"^  price: ([0-9]+)$", source, re.M)
        if len(ids) != 1 or len(values) != 1:
            raise ValueError(f"Invalid HeroData heroId or gem price: {path.name}")
        if ids[0] in prices:
            raise ValueError(f"Duplicate HeroData ID: {ids[0]}")
        prices[ids[0]] = int(values[0])
    return prices


def version(data):
    # Same field order and compact representation as BackendContentExporter.
    compact = json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False)
    return "sha256:" + hashlib.sha256(compact.encode("utf-8")).hexdigest()


def replace_once(text, pattern, replacement):
    text, count = re.subn(pattern, lambda _: replacement, text, flags=re.M)
    if count != 1:
        raise ValueError(f"Expected one catalog block matching {pattern}")
    return text


def project(prices, content_text, game):
    content = json.loads(content_text)
    heroes = content["heroes"]
    if not prices or sorted(prices) != sorted(h["heroId"] for h in heroes):
        raise ValueError("HeroData IDs differ from the content export. Review additions/removals and export content first.")
    if any(type(price) is not int or not 0 <= price <= 2147483647 for price in prices.values()):
        raise ValueError("Expected a non-negative integer gem price for each hero.")
    starter = content["newPlayerBaseline"]["defaultSelectedHeroId"]
    if [key for key, price in prices.items() if price == 0] != [starter]:
        raise ValueError(f"Only the starter {starter} must have a zero price.")
    catalog = []
    for hero in heroes:
        hero_id = hero["heroId"]
        hero["purchaseGemPrice"] = prices[hero_id]
        row = {"rank": hero["rank"], "purchaseGemPrice": prices[hero_id]}
        catalog.append(f'              {json.dumps(hero_id)}: {json.dumps(row)},')
    game = replace_once(game, r"^          HERO_CATALOG = \{\n(?:              [^\n]+\n)+          \}$",
                        "          HERO_CATALOG = {\n" + "\n".join(catalog) + "\n          }")

    # A price change does not invalidate existing hero ownership or levels.
    old = re.search(r'^          HERO_CONTENT_VERSION = "(sha256:[0-9a-f]{64})"$', game, re.M)[1]
    current = version({"heroProgression": content["heroProgression"], "heroes": heroes})
    if old != current:
        pattern = r'^          LEGACY_HERO_CONTENT_VERSIONS = \{\n((?:              "sha256:[0-9a-f]{64}",?\n)+)          \}$'
        legacy = set(re.findall(r"sha256:[0-9a-f]{64}", re.search(pattern, game, re.M)[1]))
        versions = "".join(f'              "{v}",\n' for v in sorted((legacy | {old}) - {current}))
        game = replace_once(game, pattern, "          LEGACY_HERO_CONTENT_VERSIONS = {\n" + versions + "          }")
    content["heroContentVersion"] = current
    content["contentVersion"] = ""
    content["contentVersion"] = version(content)
    for name, key in (("CONTENT_VERSION", "contentVersion"), ("HERO_CONTENT_VERSION", "heroContentVersion")):
        game = replace_once(game, rf'^          {name} = "sha256:[0-9a-f]{{64}}"$', f'          {name} = "{content[key]}"')
    return json.dumps(content, ensure_ascii=False, indent=4), game


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    paths = (EXPORT, GAME)
    previous = [path.read_text(encoding="utf-8") for path in paths]
    try:
        updated = project(read_prices(ASSETS), *previous)
    except (ValueError, KeyError, TypeError) as error:
        raise SystemExit(f"Hero price generation stopped: {error}") from error
    changed = [path for path, before, after in zip(paths, previous, updated) if before != after]
    if args.check and changed:
        raise SystemExit("Stale hero prices or versions. Run python3 Infrastructure/scripts/sync_hero_prices.py: "
                         + ", ".join(str(path.relative_to(ROOT)) for path in changed))
    for path, value in zip(paths, updated):
        if path in changed:
            path.write_text(value, encoding="utf-8")
    print("Updated hero prices and versions." if changed else "Hero prices and versions match HeroData.")


if __name__ == "__main__":
    main()
