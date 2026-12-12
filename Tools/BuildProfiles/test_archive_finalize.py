import hashlib
import plistlib
import subprocess
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).parent))
import archive_build
import archive_finalize


class ArchiveFinalizeTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.old_root = archive_build.ROOT
        archive_build.ROOT = self.root
        self.addCleanup(setattr, archive_build, "ROOT", self.old_root)
        self.drive = self.root / "drive"
        self.drive.mkdir()

    def ios(self, profile="ios-live-testflight", build=123):
        run = self.root / f"Builds/TestFlight/Live/1.0.9-{build}"
        (run / "ProjectSDev.xcarchive/Products").mkdir(parents=True)
        (run / "ProjectSDev.xcarchive/Products/game").write_bytes(b"signed archive")
        (run / "ProjectSDev.xcarchive/Info.plist").write_bytes(plistlib.dumps({"version": "1.0.9"}))
        (run / "identity.txt").write_text(f"version=1.0.9\nbuild={build}\nbundle=example.game\nprofile={profile}\n")
        (run / "unity.log").write_text("successful export")
        (run / "Xcode").mkdir()
        (run / "Xcode/Podfile.lock").write_text("locked")
        (run / "pinned-Podfile.lock").write_text("locked")
        (run / "Xcode/generated").mkdir()
        (run / "Xcode/generated/object").write_text("rebuildable")
        (run / "DerivedData").mkdir()
        (run / "DerivedData/temp").write_text("rebuildable")
        (run / "uploaded.txt").write_text(f"example.game 1.0.9 ({build}) uploaded 2026-01-01\n")
        (run / "upload.attempt").mkdir()
        (run / "upload.attempt/xcode.log").write_text("** EXPORT SUCCEEDED **")
        if profile == "ios-live-refund-qa":
            staged = run / "Xcode/Libraries/RefundQA/ProjectSRefundQA.swift"
            staged.parent.mkdir(parents=True)
            staged.write_text("staged code")
            (run / "refund-qa-source.swift").write_text("staged code")
        return run

    def backup(self, platform, phase, run):
        path = archive_build.archive(platform, phase, run, self.drive)
        archive_build.write_receipt(run, phase, path)
        return path

    def finalize(self, platform, run, check=lambda _: "uploaded", dry_run=False):
        archive_finalize.finalize(platform, run, self.drive, 0, dry_run, check, lambda _: None)

    def test_ios_verified_backup_cleans_intermediates_and_keeps_retry_files(self):
        run = self.ios("ios-live-refund-qa")
        self.backup("TestFlight", "build", run)
        self.backup("TestFlight", "upload", run)
        self.finalize("TestFlight", run)
        self.assertFalse((run / "Xcode/generated").exists())
        self.assertFalse((run / "DerivedData").exists())
        self.assertTrue((run / "Xcode/Podfile.lock").is_file())
        self.assertTrue((run / "Xcode/Libraries/RefundQA/ProjectSRefundQA.swift").is_file())
        self.assertTrue((run / "ProjectSDev.xcarchive/Products/game").is_file())
        self.assertTrue((run / "uploaded.txt").is_file())
        self.finalize("TestFlight", run)  # Repeating cleanup is safe.

    def test_pending_upload_or_missing_upload_backup_never_deletes(self):
        run = self.ios()
        self.backup("TestFlight", "build", run)
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run)
        self.backup("TestFlight", "upload", run)
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run, lambda path: "pending" if path.name.startswith("upload-") else "uploaded")
        self.assertTrue((run / "Xcode/generated/object").exists())
        self.assertTrue((run / "DerivedData/temp").exists())

    def test_xcode_distribution_history_is_backed_up_after_upload(self):
        run = self.ios()
        build_backup = self.backup("TestFlight", "build", run)
        info = run / "ProjectSDev.xcarchive/Info.plist"
        info.write_bytes(plistlib.dumps({"version": "1.0.9", "Distributions": [{"state": "uploaded"}]}))
        upload_backup = self.backup("TestFlight", "upload", run)
        self.finalize("TestFlight", run)
        self.assertFalse((run / "DerivedData").exists())
        restore = self.root / "restore"
        restore.mkdir()
        for backup in (build_backup, upload_backup):
            with tarfile.open(backup) as archive:
                archive.extractall(restore)
        self.assertEqual((restore / "ProjectSDev.xcarchive/Info.plist").read_bytes(), info.read_bytes())

    def test_tampered_backup_and_changed_source_never_delete(self):
        run = self.ios()
        backup = self.backup("TestFlight", "build", run)
        self.backup("TestFlight", "upload", run)
        (run / "ProjectSDev.xcarchive/Products/game").write_bytes(b"changed")
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run)
        (run / "ProjectSDev.xcarchive/Products/game").write_bytes(b"signed archive")
        with backup.open("ab") as stream:
            stream.write(b"tampered")
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run)
        self.assertTrue((run / "Xcode/generated/object").exists())
        self.assertTrue((run / "DerivedData/temp").exists())

    def test_invalid_upload_lock_or_changed_retry_lock_prevents_cleanup(self):
        run = self.ios()
        self.backup("TestFlight", "build", run)
        self.backup("TestFlight", "upload", run)
        (run / ".uploading").mkdir()
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run)
        (run / ".uploading").rmdir()
        (run / "Xcode/Podfile.lock").write_text("changed")
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("TestFlight", run)
        self.assertTrue((run / "DerivedData/temp").exists())

    def test_android_archives_debug_data_then_cleans_only_backed_up_intermediates(self):
        run = self.root / "Builds/GooglePlay/1.0.9-18"
        symbols = run / "ShootShootHero_BackUpThisFolder_ButDontShipItWithYourGame"
        symbols.mkdir(parents=True)
        (symbols / "symbols").write_bytes(b"debug data")
        bundle = run / "ShootShootHero.aab"
        bundle.write_bytes(b"signed bundle")
        (run / "aab.sha256").write_text(hashlib.sha256(bundle.read_bytes()).hexdigest() + "  bundle\n")
        self.backup("GooglePlay", "build", run)
        self.finalize("GooglePlay", run)
        self.assertFalse(symbols.exists())
        self.assertEqual(bundle.read_bytes(), b"signed bundle")
        self.assertTrue((run / "aab.sha256").is_file())

    def test_dry_run_and_unverified_android_bundle_leave_everything(self):
        run = self.root / "Builds/GooglePlay/1.0.9-18"
        symbols = run / "Project_S_BurstDebugInformation_DoNotShip"
        symbols.mkdir(parents=True)
        (symbols / "symbols").write_bytes(b"debug")
        bundle = run / "ShootShootHero.aab"
        bundle.write_bytes(b"bundle")
        checksum = run / "aab.sha256"
        checksum.write_text(hashlib.sha256(bundle.read_bytes()).hexdigest() + "  bundle\n")
        self.backup("GooglePlay", "build", run)
        self.finalize("GooglePlay", run, dry_run=True)
        self.assertTrue(symbols.exists())
        checksum.write_text("0" * 64 + "  bundle\n")
        with self.assertRaises(archive_finalize.FinalizeError):
            self.finalize("GooglePlay", run)
        self.assertTrue(symbols.exists())

    def test_previous_unambiguous_backups_can_be_verified_without_receipts(self):
        run = self.ios()
        archive_build.archive("TestFlight", "build", run, self.drive)
        archive_build.archive("TestFlight", "upload", run, self.drive)
        self.finalize("TestFlight", run)
        self.assertTrue((run / "ProjectSDev.xcarchive/Products/game").is_file())
        self.assertFalse((run / "DerivedData").exists())

    def test_failed_cache_eviction_can_be_retried_without_rebuilding(self):
        run = self.ios()
        self.backup("TestFlight", "build", run)
        self.backup("TestFlight", "upload", run)

        def fail(_):
            raise archive_finalize.FinalizeError("cache busy")

        with self.assertRaises(archive_finalize.FinalizeError):
            archive_finalize.finalize("TestFlight", run, self.drive, 0, False, lambda _: "uploaded", fail)
        self.assertTrue((run / ".drive-cleanup-complete.json").exists())
        self.assertTrue((run / "ProjectSDev.xcarchive/Products/game").exists())
        calls = []
        archive_finalize.finalize("TestFlight", run, self.drive, 0, False, lambda _: "uploaded", calls.append)
        self.assertEqual(len(calls), 2)

    def test_provider_status_fails_closed_when_identity_or_state_is_unknown(self):
        path = self.root / "backup.tar.gz"
        path.write_bytes(b"backup")
        missing_id = subprocess.CompletedProcess([], 1, b"", b"")
        with mock.patch.object(archive_finalize.subprocess, "run", return_value=missing_id):
            self.assertEqual(archive_finalize.drive_status(path), "pending")
        item_id = subprocess.CompletedProcess([], 0, b"google-id", b"")
        unknown = subprocess.CompletedProcess([], 1, "unknown\n", "")
        with mock.patch.object(archive_finalize.subprocess, "run", side_effect=[item_id, unknown]):
            self.assertEqual(archive_finalize.drive_status(path), "pending")
        failure = subprocess.CompletedProcess([], 1, "error\n", "")
        with mock.patch.object(archive_finalize.subprocess, "run", side_effect=[item_id, failure]):
            with self.assertRaises(archive_finalize.FinalizeError):
                archive_finalize.drive_status(path)

    def test_only_verified_older_archive_is_offloaded_and_two_newest_remain(self):
        runs = [self.ios(build=build) for build in (121, 122, 123)]
        for run in runs:
            self.backup("TestFlight", "build", run)
            self.backup("TestFlight", "upload", run)
        (runs[0] / ".drive-cleanup-complete.json").write_text("{}")
        self.finalize("TestFlight", runs[2])
        self.assertFalse((runs[0] / "ProjectSDev.xcarchive").exists())
        self.assertTrue((runs[0] / ".drive-archive-offloaded.json").exists())
        self.assertTrue((runs[1] / "ProjectSDev.xcarchive").exists())
        self.assertTrue((runs[2] / "ProjectSDev.xcarchive").exists())

    def test_unverified_older_archive_is_never_offloaded(self):
        runs = [self.ios(build=build) for build in (121, 122, 123)]
        for run in runs:
            build_backup = self.backup("TestFlight", "build", run)
            self.backup("TestFlight", "upload", run)
            if run == runs[0]:
                with build_backup.open("ab") as stream:
                    stream.write(b"corrupt")
        (runs[0] / ".drive-cleanup-complete.json").write_text("{}")
        self.finalize("TestFlight", runs[2])
        self.assertTrue((runs[0] / "ProjectSDev.xcarchive").exists())


if __name__ == "__main__":
    unittest.main()
