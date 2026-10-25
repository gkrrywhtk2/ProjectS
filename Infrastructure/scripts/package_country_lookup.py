#!/usr/bin/env python3
"""Build a reproducible ARM64/Python 3.12 Lambda layer with a pinned offline database."""
import gzip
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


def build():
    root = Path(__file__).resolve().parents[1] / "country-lookup"
    manifest = json.loads((root / "database.json").read_text())
    dist = root / "dist"
    dist.mkdir(exist_ok=True)
    compressed = dist / ("dbip-country-" + manifest["release"] + ".mmdb.gz")
    if not compressed.exists() or hashlib.sha256(compressed.read_bytes()).hexdigest() != manifest["gzipSha256"]:
        subprocess.run(["curl", "--fail", "--silent", "--show-error", "--location", "--retry", "2",
                        "--max-time", "120", manifest["url"], "--output", str(compressed)], check=True)
    if hashlib.sha256(compressed.read_bytes()).hexdigest() != manifest["gzipSha256"]:
        raise ValueError("DB-IP download hash differs from the reviewed manifest")
    database = gzip.decompress(compressed.read_bytes())
    if hashlib.sha256(database).hexdigest() != manifest["databaseSha256"]:
        raise ValueError("DB-IP database hash differs from the reviewed manifest")
    stage = dist / "layer"
    if stage.exists():
        shutil.rmtree(stage)
    (stage / "geoip").mkdir(parents=True)
    shutil.copytree(root / "python", stage / "python", ignore=shutil.ignore_patterns("__pycache__", "*.pyc"))
    # The build host may be Python 3.9; the pinned wheel runs only on Lambda Python 3.12.
    # Older pip checks Requires-Python against the host despite --python-version.
    subprocess.run([sys.executable, "-m", "pip", "install", "--disable-pip-version-check", "--no-compile",
        "--ignore-requires-python",
        "--no-deps", "--require-hashes", "--only-binary=:all:", "--platform", "manylinux2014_aarch64",
        "--implementation", "cp", "--python-version", "3.12", "--target", str(stage / "python"),
        "-r", str(root / "requirements.txt")], check=True)
    (stage / "geoip/country.mmdb").write_bytes(database)
    (stage / "geoip/database.json").write_text(json.dumps(manifest, indent=2) + "\n")
    (stage / "geoip/NOTICE.txt").write_text(manifest["attribution"] + "\n"
        "DB-IP IP to Country Lite, " + manifest["release"] + "\n"
        "Creative Commons Attribution 4.0: https://creativecommons.org/licenses/by/4.0/\n"
        "Database distributed unchanged. MaxMind reader license is included in its dist-info directory.\n")
    archive_path = dist / "country-lookup.zip"
    with ZipFile(archive_path, "w", compression=ZIP_DEFLATED) as archive:
        for item in sorted(stage.rglob("*")):
            if not item.is_file() or item.suffix == ".pyc":
                continue
            info = ZipInfo(str(item.relative_to(stage)), (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())
    print(archive_path)


if __name__ == "__main__":
    build()
