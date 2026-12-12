#!/usr/bin/env python3
"""Build the isolated Python 3.12/Linux ARM64 Google Play IAP layer."""
from hashlib import sha256
from pathlib import Path
import argparse
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, default=root / "google-iap/dist/google-play-iap-layer.zip")
parser.add_argument("--requirements", type=Path, default=root / "google-iap/requirements.txt")
args = parser.parse_args()
destination = args.output
destination.parent.mkdir(parents=True, exist_ok=True)
with TemporaryDirectory() as directory:
    python = Path(directory) / "python"
    subprocess.run([sys.executable, "-m", "pip", "install", "--disable-pip-version-check",
                    "--only-binary=:all:", "--platform", "manylinux2014_aarch64",
                    "--python-version", "3.12", "--implementation", "cp", "--ignore-requires-python",
                    "--target", str(python),
                    "-r", str(args.requirements)], check=True)
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_iap.py", python / "project_s_google_iap.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_limits.py", python / "project_s_google_live_limits.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_iap.py", python / "project_s_google_live_iap.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_no_ads.py", python / "project_s_google_no_ads.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_session.py", python / "project_s_google_live_session.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_consume.py", python / "project_s_google_live_consume.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_consume_worker.py", python / "project_s_google_live_consume_worker.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_dev_parity_consume_worker.py", python / "project_s_google_dev_parity_consume_worker.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_void_worker.py", python / "project_s_google_void_worker.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_dev_mixed_voids.py", python / "project_s_google_dev_mixed_voids.py")
    shutil.copyfile(root / "boss-season-domain/python/project_s_google_live_void_worker.py", python / "project_s_google_live_void_worker.py")
    with ZipFile(destination, "w", compression=ZIP_DEFLATED) as archive:
        for item in sorted(python.rglob("*")):
            if (not item.is_file() or "__pycache__" in item.parts
                    or item.relative_to(python).parts[0] == "bin"
                    # pip records temporary target paths in RECORD; the layer
                    # does not use them and they prevent reproducible archives.
                    or (item.name == "RECORD" and item.parent.name.endswith(".dist-info"))
                    or item.suffix in (".pyc", ".pyo")):
                continue
            info = ZipInfo("python/" + item.relative_to(python).as_posix(), (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())
print(f"Built {destination} sha256={sha256(destination.read_bytes()).hexdigest()}")
