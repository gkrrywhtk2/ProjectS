#!/usr/bin/env python3
"""Verify Drive backups and remove only completed builds' disposable output."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import stat
import subprocess
import sys
import tarfile
import time

import archive_build


class FinalizeError(RuntimeError):
    pass


def fingerprint(path: Path):
    value = path.lstat()
    return value.st_dev, value.st_ino, value.st_mode, value.st_size, value.st_mtime_ns


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def backup_path(platform: str, phase: str, run: Path, destination: Path) -> tuple[Path, dict | None]:
    relative = run.relative_to((archive_build.ROOT / "Builds" / platform).resolve(strict=True))
    directory = destination / platform / relative
    if not directory.is_dir() or not directory.resolve().is_relative_to(destination.resolve(strict=True)):
        raise FinalizeError(f"Drive backup directory is unavailable for {phase}")
    receipt_path = run / f".drive-backup-{phase}.json"
    if receipt_path.exists():
        receipt = json.loads(receipt_path.read_text(encoding="utf-8"))
        name = receipt.get("filename")
        if (receipt.get("schemaVersion") != 1 or not isinstance(name, str)
                or Path(name).name != name or not name.startswith(phase + "-")
                or not name.endswith(".tar.gz")):
            raise FinalizeError(f"Invalid Drive {phase} receipt")
        path = directory / name
    else:
        # Earlier builds have no receipt; use only an unambiguous backup and
        # compare its entire contents with the retained local outputs below.
        candidates = list(directory.glob(f"{phase}-*.tar.gz"))
        if len(candidates) != 1:
            raise FinalizeError(f"Cannot identify one Drive {phase} backup")
        path, receipt = candidates[0], None
    if path.is_symlink() or not path.is_file() or not path.resolve().is_relative_to(directory.resolve()):
        raise FinalizeError(f"Invalid Drive {phase} backup path")
    return path, receipt


def drive_status(path: Path) -> str:
    # The configured destination could be a normal local directory or a
    # different File Provider. Require Google Drive's own item identifier.
    try:
        item = subprocess.run(["/usr/bin/xattr", "-p", "com.google.drivefs.item-id#S", str(path)],
                              capture_output=True, timeout=15, check=False)
        if item.returncode or not item.stdout.strip():
            return "pending"
        script = Path(__file__).with_name("drive_sync_status.swift")
        result = subprocess.run(["/usr/bin/xcrun", "swift", str(script), str(path)],
                                capture_output=True, text=True, timeout=30, check=False)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise FinalizeError(f"Cannot check Google Drive status: {error}") from error
    status = result.stdout.strip()
    if result.returncode == 0 and status == "uploaded":
        return status
    if result.returncode == 2 and status == "pending":
        return status
    if status == "unknown":
        return "pending"
    raise FinalizeError("Google Drive could not confirm upload or reported a conflict/error")


def wait_for_uploads(paths: list[Path], timeout: int, check=drive_status) -> None:
    deadline = time.monotonic() + timeout
    while True:
        pending = [path for path in paths if check(path) != "uploaded"]
        if not pending:
            return
        if time.monotonic() >= deadline:
            raise FinalizeError("Drive upload is not confirmed; all local files were retained")
        print(f"Waiting for Google Drive: {len(pending)} backup(s)", flush=True)
        time.sleep(min(15, max(0, deadline - time.monotonic())))


def evict_cache(path: Path) -> None:
    """Ask File Provider to discard only the uploaded local cache, not Drive data."""
    script = Path(__file__).with_name("drive_sync_status.swift")
    try:
        result = subprocess.run(["/usr/bin/xcrun", "swift", str(script), str(path), "--evict"],
                                capture_output=True, text=True, timeout=60, check=False)
    except (OSError, subprocess.TimeoutExpired) as error:
        raise FinalizeError(f"Cannot remove Drive's local cache: {error}") from error
    if result.returncode != 0 or result.stdout.strip() != "evicted":
        raise FinalizeError("Drive backup is retained, but its local cache could not be evicted")


def evict_backups(platform: str, run: Path, destination: Path, timeout: int,
                  check=drive_status, evict=evict_cache) -> None:
    phases = ["build", "upload"] if platform == "TestFlight" else ["build"]
    paths = [backup_path(platform, phase, run, destination)[0] for phase in phases]
    wait_for_uploads(paths, timeout, check)
    for path in paths:
        evict(path)
        print(f"Drive backup kept online; local cache evicted: {path.name}", flush=True)


def expected_paths(sources: list[Path], run: Path) -> dict[str, Path]:
    expected = {}

    def visit(path: Path):
        name = path.relative_to(run).as_posix()
        if name in expected:
            raise FinalizeError(f"Duplicate backup source: {name}")
        expected[name] = path
        mode = path.lstat().st_mode
        if stat.S_ISDIR(mode):
            for child in sorted(path.iterdir(), key=lambda item: item.name):
                visit(child)
        elif not stat.S_ISREG(mode) and not stat.S_ISLNK(mode):
            raise FinalizeError(f"Unsupported file in backup: {name}")

    for source in sources:
        visit(source)
    return expected


def verify_contents(path: Path, sources: list[Path], run: Path,
                    allow_distribution_history: bool = False) -> dict[Path, tuple]:
    expected = expected_paths(sources, run)
    snapshots = {source: fingerprint(source) for source in expected.values()}
    with tarfile.open(path, "r:gz") as archive:
        members = archive.getmembers()
        names = [member.name.rstrip("/") for member in members]
        if len(names) != len(set(names)) or set(names) != set(expected):
            raise FinalizeError("Drive backup contents differ from local build outputs")
        for member, name in zip(members, names):
            source = expected[name]
            mode = source.lstat().st_mode
            if stat.S_ISLNK(mode):
                if not member.issym() or os.readlink(source) != member.linkname:
                    raise FinalizeError(f"Backup link differs: {name}")
            elif stat.S_ISDIR(mode):
                if not member.isdir():
                    raise FinalizeError(f"Backup directory differs: {name}")
            elif stat.S_ISREG(mode):
                if not (member.isfile() or member.islnk()):
                    raise FinalizeError(f"Backup file differs: {name}")
                data = archive.extractfile(member)
                if data is None:
                    raise FinalizeError(f"Backup file cannot be read: {name}")
                with data, source.open("rb") as local:
                    if allow_distribution_history and name == "ProjectSDev.xcarchive/Info.plist":
                        try:
                            before, after = plistlib.loads(data.read()), plistlib.loads(local.read())
                            before.pop("Distributions", None)
                            after.pop("Distributions", None)
                        except (ValueError, TypeError, AttributeError) as error:
                            raise FinalizeError("Cannot compare archive metadata") from error
                        if before != after:
                            raise FinalizeError(f"Backup file contents differ: {name}")
                    else:
                        while True:
                            left, right = data.read(1024 * 1024), local.read(1024 * 1024)
                            if left != right:
                                raise FinalizeError(f"Backup file contents differ: {name}")
                            if not left:
                                break
            if fingerprint(source) != snapshots[source]:
                raise FinalizeError(f"Local source changed while checking backup: {name}")
    return snapshots


def verify_backups(platform: str, run: Path, destination: Path, timeout: int, check=drive_status) -> None:
    phases = ["build", "upload"] if platform == "TestFlight" else ["build"]
    backups = [(phase, *backup_path(platform, phase, run, destination)) for phase in phases]
    wait_for_uploads([path for _, path, _ in backups], timeout, check)
    snapshots = {}
    for phase, path, receipt in backups:
        before = fingerprint(path)
        if receipt and (before[3] != receipt.get("size") or sha256(path) != receipt.get("sha256")):
            raise FinalizeError(f"Drive {phase} backup differs from its original receipt")
        sources = archive_build.sources_for(platform, phase, run)
        snapshots.update(verify_contents(path, sources, run,
                                         allow_distribution_history=(platform == "TestFlight" and phase == "build")))
        if fingerprint(path) != before or check(path) != "uploaded":
            raise FinalizeError(f"Drive {phase} backup changed or is no longer uploaded")
    if any(fingerprint(path) != before for path, before in snapshots.items()):
        raise FinalizeError("Local build files changed after backup verification")


def validate_run(platform: str, run: Path) -> None:
    if (run / ".uploading").exists():
        raise FinalizeError("A TestFlight upload may still be running")
    if platform == "TestFlight":
        info = {}
        for line in (run / "identity.txt").read_text(encoding="utf-8").splitlines():
            if "=" in line:
                key, value = line.split("=", 1)
                info[key] = value
        marker = (run / "uploaded.txt").read_text(encoding="utf-8")
        expected = f"{info.get('bundle')} {info.get('version')} ({info.get('build')}) uploaded "
        logs = list(run.glob("upload.*/xcode.log"))
        if (not all(info.get(key) for key in ("bundle", "version", "build"))
                or not marker.startswith(expected)
                or not any("** EXPORT SUCCEEDED **" in log.read_text(errors="replace") for log in logs)):
            raise FinalizeError("TestFlight upload success is not verified")
        xcode = run / "Xcode"
        if info.get("profile"):
            staged = xcode / "Podfile.lock"
            pinned = run / "pinned-Podfile.lock"
            if not staged.is_file() or not pinned.is_file() or staged.read_bytes() != pinned.read_bytes():
                raise FinalizeError("Keep the verified CocoaPods lock for upload retries")
        if info.get("profile") == "ios-live-refund-qa":
            staged = xcode / "Libraries/RefundQA/ProjectSRefundQA.swift"
            saved = run / "refund-qa-source.swift"
            if not staged.is_file() or not saved.is_file() or staged.read_bytes() != saved.read_bytes():
                raise FinalizeError("Keep the verified refund QA source for upload retries")
    elif platform == "GooglePlay":
        bundles = [p for p in (run / "ShootShootHero.aab", run / "ShootShootHeroDev.aab") if p.is_file()]
        checksum = (run / "aab.sha256").read_text(encoding="utf-8").split()
        if len(bundles) != 1 or not checksum or sha256(bundles[0]) != checksum[0].lower():
            raise FinalizeError("Android AAB checksum is missing or differs")
    else:
        raise FinalizeError("Unsupported platform")


def ios_identity(run: Path) -> dict:
    result = {}
    for line in (run / "identity.txt").read_text(encoding="utf-8").splitlines():
        if "=" in line:
            key, value = line.split("=", 1)
            result[key] = value
    return result


def prune_old_ios_archives(run: Path, destination: Path, timeout: int,
                           check=drive_status, evict=evict_cache) -> None:
    """Keep two uploaded archives per app/profile; offload only verified older ones."""
    current = ios_identity(run)
    if not current.get("profile") or not current.get("bundle"):
        return  # Legacy runs lack enough identity to group safely.
    base = (archive_build.ROOT / "Builds/TestFlight").resolve(strict=True)
    candidates = []
    for identity_path in list(base.glob("*/identity.txt")) + list(base.glob("*/*/identity.txt")):
        candidate = identity_path.parent
        if candidate.is_symlink() or not re.fullmatch(r"\d+\.\d+\.\d+-[1-9]\d*", candidate.name):
            continue
        try:
            if candidate.resolve(strict=True) != candidate or not candidate.is_relative_to(base):
                continue
            info = ios_identity(candidate)
            archive = candidate / "ProjectSDev.xcarchive"
            marker = (candidate / "uploaded.txt").read_text(encoding="utf-8")
            expected = f"{info.get('bundle')} {info.get('version')} ({info.get('build')}) uploaded "
            if (info.get("bundle") != current["bundle"] or info.get("profile") != current["profile"]
                    or not str(info.get("build", "")).isdigit() or not marker.startswith(expected)
                    or candidate.name != f"{info.get('version')}-{info.get('build')}"
                    or archive.is_symlink() or not archive.is_dir()):
                continue
            candidates.append((int(info["build"]), candidate))
        except (OSError, ValueError):
            continue
    candidates.sort(key=lambda item: item[0], reverse=True)
    for _, candidate in candidates[2:]:
        if not (candidate / ".drive-cleanup-complete.json").is_file():
            continue
        try:
            validate_run("TestFlight", candidate)
            verify_backups("TestFlight", candidate, destination, timeout, check)
            archive = candidate / "ProjectSDev.xcarchive"
            print(f"Offloading older verified archive: {candidate.name}", flush=True)
            shutil.rmtree(archive)
            archive_build.write_json_atomic(candidate / ".drive-archive-offloaded.json",
                                            {"schemaVersion": 1, "profile": current["profile"]})
            evict_backups("TestFlight", candidate, destination, timeout, check, evict)
        except (OSError, ValueError, KeyError, EOFError, tarfile.TarError, FinalizeError) as error:
            print(f"Older archive retained or offload incomplete for {candidate.name}: {error}",
                  file=sys.stderr, flush=True)


def plan_prune_tree(root: Path, keep: set[Path]) -> list[Path]:
    if not root.exists():
        return []
    if root.is_symlink() or not root.is_dir():
        raise FinalizeError(f"Refusing to clean a non-directory or symlink: {root}")
    plan = []

    def visit(directory: Path):
        for item in directory.iterdir():
            relative = item.relative_to(root)
            if relative in keep:
                continue
            if any(relative in kept.parents for kept in keep):
                if item.is_symlink() or not item.is_dir():
                    raise FinalizeError(f"Cannot preserve retry files beneath {item}")
                visit(item)
            else:
                plan.append(item)

    visit(root)
    return plan


def finalize(platform: str, run: Path, destination: Path, timeout: int,
             dry_run: bool = False, check=drive_status, evict=evict_cache) -> None:
    if run.is_symlink():
        raise FinalizeError("Refusing a symlinked run directory")
    run = run.resolve(strict=True)
    base = (archive_build.ROOT / "Builds" / platform).resolve(strict=True)
    if run == base or not run.is_relative_to(base):
        raise FinalizeError("Expected an individual build directory")
    if (run / ".drive-cleanup-complete.json").exists():
        print("This build's local intermediates were already cleaned.")
        if not dry_run:
            evict_backups(platform, run, destination, timeout, check, evict)
            if platform == "TestFlight":
                prune_old_ios_archives(run, destination, timeout, check, evict)
        return
    validate_run(platform, run)
    verify_backups(platform, run, destination, timeout, check)
    removals = []
    if platform == "TestFlight":
        # upload_run checks these staged files even when reusing an archive.
        keep = {Path("Podfile.lock"), Path("Libraries/RefundQA/ProjectSRefundQA.swift")}
        removals.extend(plan_prune_tree(run / "Xcode", keep))
        derived = run / "DerivedData"
        if derived.is_symlink() or (derived.exists() and not derived.is_dir()):
            raise FinalizeError("Refusing a non-directory or symlinked DerivedData")
        if derived.exists():
            removals.append(derived)
    else:
        for source in archive_build.sources_for(platform, "build", run):
            if (source.name.endswith("_BackUpThisFolder_ButDontShipItWithYourGame")
                    or source.name.endswith("_BurstDebugInformation_DoNotShip")):
                if source.is_symlink() or not source.is_dir():
                    raise FinalizeError(f"Refusing to clean {source}")
                removals.append(source)
    for item in removals:
        print(f"{'Would remove' if dry_run else 'Removing'}: {item}", flush=True)
        if not dry_run:
            if item.is_dir() and not item.is_symlink():
                shutil.rmtree(item)
            else:
                item.unlink()
    if not dry_run:
        marker = run / ".drive-cleanup-complete.json"
        archive_build.write_json_atomic(marker, {"schemaVersion": 1, "platform": platform})
        evict_backups(platform, run, destination, timeout, check, evict)
        if platform == "TestFlight":
            prune_old_ios_archives(run, destination, timeout, check, evict)
    print("Cloud backup verified; local retry artifacts retained.", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=("TestFlight", "GooglePlay"))
    parser.add_argument("run", type=Path)
    parser.add_argument("--dry-run", action="store_true")
    args = parser.parse_args()
    try:
        timeout = int(os.environ.get("PROJECTS_DRIVE_SYNC_TIMEOUT_SECONDS", "900"))
        if timeout < 0:
            raise ValueError("Drive sync timeout must not be negative")
        config = json.loads(archive_build.CONFIG.read_text(encoding="utf-8"))
        finalize(args.platform, args.run, Path(config["destination"]), timeout, args.dry_run)
        return 0
    except (OSError, ValueError, KeyError, EOFError, tarfile.TarError, FinalizeError) as error:
        print(f"Drive verification/cleanup incomplete: {error}", file=sys.stderr)
        print("Cleanup may be incomplete; check local files and rerun after resolving the issue.", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
