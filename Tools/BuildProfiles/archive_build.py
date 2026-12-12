#!/usr/bin/env python3
"""Copy completed build artifacts to a configured Drive for desktop folder.

This queues files for Drive synchronization; it does not prove cloud upload or
remove local files. Run again with the same arguments to retry a failed copy.
"""
import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tarfile
import tempfile

ROOT = Path(__file__).resolve().parents[2]
CONFIG = Path.home() / "Library/Application Support/ProjectS/build-archive.json"


def sources_for(platform: str, phase: str, run: Path) -> list[Path]:
    """Return only build outputs that are safe to copy, never signing keys."""
    if platform == "GooglePlay" and phase == "build":
        names = ("ShootShootHero.aab", "ShootShootHeroDev.aab", "identity.txt",
                 "source-head.txt", "source-status.txt", "source-configuration.sha256",
                 "mobile-build-profiles.json", "mobile-build-profiles.sha256",
                 "android-live-ads.json", "android-live-ads.sha256", "aab.sha256",
                 "upload-certificate.pem", "unity.log", "project_s_languages.json",
                 "project_s_localized_defaults.json")
        required = [run / n for n in names[:2] if (run / n).is_file()]
        if len(required) != 1:
            raise ValueError("Expected exactly one signed AAB")
        # Unity labels these as required backups. Preserve their contents in
        # Drive before they are eligible for local cleanup.
        generated = sorted(p for p in run.iterdir() if p.is_dir() and not p.is_symlink()
                           and (p.name.endswith("_BackUpThisFolder_ButDontShipItWithYourGame")
                                or p.name.endswith("_BurstDebugInformation_DoNotShip")))
    elif platform == "TestFlight" and phase == "build":
        names = ("ProjectSDev.xcarchive", "identity.txt", "source-head.txt",
                 "source-status.txt", "source-configuration.sha256", "unity.log",
                 "mobile-build-profiles.json", "mobile-build-profiles.sha256",
                 "pinned-Podfile.lock", "Podfile.lock", "Package.resolved",
                 "refund-qa-source.swift", "refund-qa-source.sha256",
                 "ios-live-ads.json", "ios-live-ads.sha256",
                 "generated-GoogleMobileAdsSettings.asset", "generated-RewardedAdSettings.asset",
                 "project_s_languages.json", "project_s_localized_defaults.json")
        if not (run / names[0]).is_dir():
            raise ValueError("Completed Xcode archive is missing")
        generated = sorted(run.glob("archive.*/xcode.log"))
    elif platform == "TestFlight" and phase == "upload":
        # Xcode adds the distribution history to the archive after export.
        # Save the final Info.plist as well as the upload confirmation.
        names = ("uploaded.txt", "ProjectSDev.xcarchive/Info.plist")
        if not all((run / name).is_file() for name in names):
            raise ValueError("Upload confirmation or final archive metadata is missing")
        generated = sorted(run.glob("upload.*/xcode.log"))
    else:
        raise ValueError("Unsupported build or phase")

    sources = [run / name for name in names if (run / name).exists()] + generated
    if any(not p.resolve().is_relative_to(run) for p in sources):
        raise ValueError("A build artifact points outside the build directory")
    return sources


def archive(platform: str, phase: str, run: Path, destination: Path) -> Path:
    run = run.resolve(strict=True)
    base = (ROOT / "Builds" / platform).resolve(strict=True)
    relative = run.relative_to(base)
    if not relative.parts or platform not in ("GooglePlay", "TestFlight"):
        raise ValueError("Expected an individual build directory")
    if not destination.is_dir():
        raise ValueError("Drive archive folder is unavailable")

    sources = sources_for(platform, phase, run)

    out_dir = destination / platform / relative
    out_dir.mkdir(parents=True, exist_ok=True)
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    output = out_dir / f"{phase}-{stamp}.tar.gz"
    fd, temporary = tempfile.mkstemp(prefix=".incomplete-", dir=out_dir)
    os.close(fd)
    try:
        with tarfile.open(temporary, "w:gz", compresslevel=1, dereference=False) as tar:
            for source in sources:
                tar.add(source, arcname=str(source.relative_to(run)), recursive=True)
        os.replace(temporary, output)
        # Notify macOS File Provider after the hidden, partially written file
        # becomes visible. A completed copy is still not proof of cloud sync.
        os.utime(output, None)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)
    return output


def write_receipt(run: Path, phase: str, output: Path) -> None:
    """Record which exact local copy the Drive provider must finish uploading."""
    before = output.stat()
    digest = hashlib.sha256()
    with output.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    after = output.stat()
    if (before.st_dev, before.st_ino, before.st_size, before.st_mtime_ns) != (
            after.st_dev, after.st_ino, after.st_size, after.st_mtime_ns):
        raise ValueError("Drive copy changed while recording its checksum")
    receipt = {"schemaVersion": 1, "filename": output.name,
               "size": after.st_size, "sha256": digest.hexdigest()}
    target = run / f".drive-backup-{phase}.json"
    write_json_atomic(target, receipt)


def write_json_atomic(target: Path, data: dict) -> None:
    fd, name = tempfile.mkstemp(prefix=target.name + ".", dir=target.parent)
    try:
        with os.fdopen(fd, "w", encoding="utf-8") as stream:
            json.dump(data, stream, sort_keys=True)
            stream.write("\n")
        os.replace(name, target)
    finally:
        if os.path.exists(name):
            os.unlink(name)


def main() -> int:
    if len(sys.argv) != 4:
        print("Usage: archive_build.py GooglePlay|TestFlight build|upload RUN", file=sys.stderr)
        return 2
    try:
        config = json.loads(CONFIG.read_text())
        if subprocess.run(["pgrep", "-f", "/Google Drive.app/Contents/MacOS/Google Drive"],
                          stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode:
            raise RuntimeError("Google Drive for desktop is not running")
        output = archive(sys.argv[1], sys.argv[2], Path(sys.argv[3]), Path(config["destination"]))
        write_receipt(Path(sys.argv[3]), sys.argv[2], output)
        print(f"Drive copy queued: {output}")
        print("Check Drive synchronization before treating this as a cloud backup. Local files were retained.")
        return 0
    except (OSError, ValueError, KeyError, RuntimeError, tarfile.TarError) as error:
        print(f"Drive copy failed; local build retained: {error}", file=sys.stderr)
        print("Retry: python3 Tools/BuildProfiles/archive_build.py " + " ".join(sys.argv[1:]), file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
