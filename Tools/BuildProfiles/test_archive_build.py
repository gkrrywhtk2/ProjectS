import importlib.util
from pathlib import Path
import tarfile
import tempfile
import unittest

spec = importlib.util.spec_from_file_location("archive_build", Path(__file__).with_name("archive_build.py"))
archive_build = importlib.util.module_from_spec(spec)
spec.loader.exec_module(archive_build)


class BuildArchiveTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.original_root = archive_build.ROOT
        archive_build.ROOT = self.root
        self.addCleanup(setattr, archive_build, "ROOT", self.original_root)
        self.destination = self.root / "drive"
        self.destination.mkdir()

    def test_android_excludes_working_files_and_signing_keys(self):
        run = self.root / "Builds/GooglePlay/1.0.9-18"
        run.mkdir(parents=True)
        for name in ("ShootShootHero.aab", "unity.log", "upload-key.p12", "random-secret.txt"):
            (run / name).write_text(name)
        output = archive_build.archive("GooglePlay", "build", run, self.destination)
        with tarfile.open(output) as tar:
            self.assertEqual(set(tar.getnames()), {"ShootShootHero.aab", "unity.log"})
        self.assertTrue((run / "ShootShootHero.aab").exists())

    def test_ios_keeps_archive_and_skips_generated_xcode(self):
        run = self.root / "Builds/TestFlight/Live/1.0.9-123"
        (run / "ProjectSDev.xcarchive").mkdir(parents=True)
        (run / "ProjectSDev.xcarchive/Info.plist").write_text("archive")
        (run / "Xcode").mkdir()
        (run / "Xcode/temp").write_text("cache")
        output = archive_build.archive("TestFlight", "build", run, self.destination)
        with tarfile.open(output) as tar:
            self.assertIn("ProjectSDev.xcarchive/Info.plist", tar.getnames())
            self.assertFalse(any(name.startswith("Xcode/") for name in tar.getnames()))

    def test_unavailable_destination_and_invalid_run_do_not_delete_source(self):
        run = self.root / "Builds/GooglePlay/1.0.9-18"
        run.mkdir(parents=True)
        (run / "ShootShootHero.aab").write_text("build")
        with self.assertRaises(ValueError):
            archive_build.archive("GooglePlay", "build", run, self.root / "missing")
        with self.assertRaises(ValueError):
            archive_build.archive("GooglePlay", "build", self.root, self.destination)
        self.assertTrue((run / "ShootShootHero.aab").exists())


if __name__ == "__main__":
    unittest.main()
