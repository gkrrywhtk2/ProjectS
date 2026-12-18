#!/usr/bin/env python3
"""Patch only the no-ads module in the deployed LIVE Google void worker layer."""
import argparse
import hashlib
import json
import re
from pathlib import Path

from package_apple_live_candidate import read_layer, write_layer


SOURCE = Path(__file__).resolve().parents[1] / "boss-season-domain/python/project_s_google_no_ads.py"
MODULE = "python/project_s_google_no_ads.py"
REQUIRED = {"python/" + name for name in (
    "project_s_google_iap.py", "project_s_google_live_iap.py", "project_s_google_live_limits.py",
    "project_s_google_live_void_worker.py", "project_s_google_void_worker.py",
)} | {MODULE}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def package(baseline, expected_hash, output):
    if output.exists() and any(output.iterdir()):
        raise ValueError("Candidate output must be an empty directory")
    if not re.fullmatch(r"[0-9a-f]{64}", expected_hash or "") or digest(baseline.read_bytes()) != expected_hash:
        raise ValueError("Deployed worker baseline hash changed")
    files = read_layer(baseline)
    if not REQUIRED.issubset(files):
        raise ValueError("Deployed worker is missing required modules")
    previous_hash = digest(files[MODULE])
    files[MODULE] = SOURCE.read_bytes()
    output.mkdir(parents=True, exist_ok=True)
    archive = output / "google-void-layer.zip"
    write_layer(archive, files)
    source_root = output / "source"
    source_root.mkdir()
    for name, data in files.items():
        if name.startswith("python/project_s_") and name.endswith(".py"):
            (source_root / Path(name).name).write_bytes(data)
    manifest = {"baselineSha256": expected_hash, "candidateSha256": digest(archive.read_bytes()),
                "overlaidSource": {"path": MODULE, "deployed": previous_hash,
                                   "candidate": digest(files[MODULE])}}
    (output / "manifest.json").write_text(json.dumps(manifest, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--baseline", type=Path, required=True)
    parser.add_argument("--sha256", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    print(json.dumps(package(args.baseline, args.sha256, args.output), indent=2, sort_keys=True))
