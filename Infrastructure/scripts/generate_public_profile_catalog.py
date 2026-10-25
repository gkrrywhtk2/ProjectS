#!/usr/bin/env python3
"""Generate the public rune display catalogue from the Unity content export."""
import argparse
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TEMPLATE = ROOT / "Infrastructure/cloudformation/project-s-dev-guest-crud.yml"
START = "          # BEGIN GENERATED PUBLIC PROFILE CATALOG\n"
END = "          # END GENERATED PUBLIC PROFILE CATALOG\n"


def generated_block():
    content = json.loads((ROOT / "Docs/BackendContent/content.v1.json").read_text())
    catalog = {}
    for rune in content["runes"]:
        catalog[rune["runeId"]] = {
            "grade": int(rune["grade"].removeprefix("Grade")),
            "effects": rune["effects"],
        }
    payload = json.dumps(catalog, sort_keys=True, separators=(",", ":"))
    version = "sha256:" + hashlib.sha256(payload.encode()).hexdigest()
    return (START + f"          PUBLIC_PROFILE_CONTENT_VERSION = {version!r}\n"
            + f"          PUBLIC_RUNE_CATALOG = json.loads({payload!r})\n" + END)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    source = TEMPLATE.read_text()
    if START in source:
        start = source.index(START)
        end = source.index(END, start) + len(END)
        updated = source[:start] + generated_block() + source[end:]
    else:
        updated = source.replace("          RUNE_CATALOG = {\n", generated_block() + "          RUNE_CATALOG = {\n", 1)
    if args.check:
        if updated != source:
            raise SystemExit("Public profile catalogue is stale. Run generate_public_profile_catalog.py.")
    else:
        TEMPLATE.write_text(updated)
