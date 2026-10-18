#!/usr/bin/env python3
"""Deterministic Lambda archives, suitable for content-addressed S3 object keys."""
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED


def package(source, destination, prefix=""):
    destination.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(destination, "w", compression=ZIP_DEFLATED) as archive:
        for item in sorted(source.rglob("*.py")):
            name = prefix + str(item.relative_to(source))
            info = ZipInfo(name, (2026, 1, 1, 0, 0, 0))
            info.compress_type = ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            archive.writestr(info, item.read_bytes())


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    package(root / "boss-season-domain/python", root / "boss-season-domain/dist/domain.zip", "python/")
    package(root / "boss-season-worker/src", root / "boss-season-worker/dist/worker.zip")
