import importlib.util
from pathlib import Path
import tempfile
import unittest
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("apple_candidate", ROOT / "Infrastructure/scripts/package_apple_live_candidate.py")
candidate = importlib.util.module_from_spec(spec)
spec.loader.exec_module(candidate)


class AppleCandidateTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.domain = self.root / "baseline-domain.zip"
        self.apple = self.root / "baseline-apple.zip"
        candidate.write_layer(self.domain, {"python/project_s_apple_iap.py": b"old", "python/unrelated.py": b"keep me"})
        candidate.write_layer(self.apple, {"python/project_s_apple_iap.py": b"old",
            "python/appstoreserverlibrary/signed_data_verifier.py": b"                    timeout=30,\n"})

    def test_candidate_is_reproducible_and_preserves_unrelated_files(self):
        first = candidate.package(self.domain, self.apple, self.root / "first")
        second = candidate.package(self.domain, self.apple, self.root / "second")
        self.assertEqual(first, second)
        with ZipFile(self.root / "first/domain.zip") as archive:
            self.assertEqual(archive.read("python/unrelated.py"), b"keep me")
            self.assertEqual(archive.read("python/project_s_apple_iap.py"), (candidate.SOURCE / "project_s_apple_iap.py").read_bytes())
        with ZipFile(self.root / "first/apple-iap-layer.zip") as archive:
            self.assertIn(b"timeout=(2.0, 4.0)", archive.read("python/appstoreserverlibrary/signed_data_verifier.py"))

    def test_inconsistent_baseline_or_unknown_sdk_version_fails_closed(self):
        candidate.write_layer(self.apple, {"python/project_s_apple_iap.py": b"different",
            "python/appstoreserverlibrary/signed_data_verifier.py": b"                    timeout=30,\n"})
        with self.assertRaises(ValueError):
            candidate.package(self.domain, self.apple, self.root / "different")
        candidate.write_layer(self.apple, {"python/project_s_apple_iap.py": b"old",
            "python/appstoreserverlibrary/signed_data_verifier.py": b"unexpected version"})
        with self.assertRaises(ValueError):
            candidate.package(self.domain, self.apple, self.root / "unexpected")


if __name__ == "__main__":
    unittest.main()
