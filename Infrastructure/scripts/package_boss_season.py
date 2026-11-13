#!/usr/bin/env python3
"""Deterministic Lambda archives, suitable for content-addressed S3 object keys."""
from pathlib import Path
import subprocess
import sys
from tempfile import TemporaryDirectory
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


def package(source, destination, prefix="", dependencies=None):
    destination.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(destination, "w", compression=ZIP_DEFLATED) as archive:
        roots = (source,) if dependencies is None else (source, dependencies)
        entries = [(str(item.relative_to(root)), item) for root in roots for item in root.rglob("*")
                   if item.is_file() and (item.suffix == ".py" or item.name.startswith("LICENSE")
                       or item.name in {"project_s_languages.json", "project_s_localized_defaults.json"})]
        for relative, item in sorted(entries):
            name = prefix + relative
            info = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    subprocess.run([sys.executable, str(root / "scripts/sync_stage_ids.py"), "--check"], check=True)
    subprocess.run([sys.executable, str(root / "scripts/sync_dev_iap_catalog.py"), "--check"], check=True)
    with TemporaryDirectory() as directory:
        subprocess.run([sys.executable, "-m", "pip", "install", "--disable-pip-version-check",
                        "--only-binary=:all:", "--no-deps", "--target", directory,
                        "rsa==4.9.1", "pyasn1==0.6.3"], check=True)
        package(root / "boss-season-domain/python", root / "boss-season-domain/dist/domain.zip",
                "python/", Path(directory))
    package(root / "boss-season-worker/src", root / "boss-season-worker/dist/worker.zip")
