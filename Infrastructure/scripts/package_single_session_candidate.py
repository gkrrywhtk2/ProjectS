#!/usr/bin/env python3
"""Build a session-protection layer from a verified deployed baseline."""
import argparse
import hashlib
import json
from pathlib import Path

from package_apple_live_candidate import read_layer, write_layer

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / "boss-season-domain/python"
TEMPLATE = ROOT / "cloudformation/project-s-dev-guest-crud.yml"
MODULES = ("project_s_apple_auth.py", "project_s_single_session.py")


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def package(baseline, expected, output):
    if output.exists() and any(output.iterdir()):
        raise ValueError("Candidate output must be an empty directory.")
    if sha256(baseline.read_bytes()) != expected:
        raise ValueError("The deployed baseline archive does not match its expected hash.")
    files = read_layer(baseline)
    replacement = {}
    for module in MODULES:
        name = "python/" + module
        if name not in files:
            raise ValueError("The deployed baseline lacks " + name)
        replacement[name] = (SOURCE / module).read_bytes()
    files.update(replacement)
    output.mkdir(parents=True, exist_ok=True)
    candidate = output / "domain.zip"
    write_layer(candidate, files)
    source_root = output / "domain-source"
    source_root.mkdir()
    for name, data in files.items():
        if name.startswith("python/") and name.endswith(".py"):
            destination = source_root / name.removeprefix("python/")
            destination.parent.mkdir(parents=True, exist_ok=True)
            destination.write_bytes(data)
    manifest = {"baselineSha256": expected, "domainSha256": sha256(candidate.read_bytes()),
                "gameTemplateSha256": sha256(TEMPLATE.read_bytes()),
                "overlaidSources": {name: sha256(data) for name, data in sorted(replacement.items())}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, required=True)
    parser.add_argument("--expected-baseline-sha256", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    print(json.dumps(package(args.baseline, args.expected_baseline_sha256, args.output), indent=2, sort_keys=True))
