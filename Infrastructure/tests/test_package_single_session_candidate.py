"""Session releases must preserve unrelated deployed modules."""
import hashlib
import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest
from zipfile import ZipFile

scripts = Path(__file__).resolve().parents[1] / "scripts"
sys.path.insert(0, str(scripts))
spec = importlib.util.spec_from_file_location("package_session", scripts / "package_single_session_candidate.py")
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class PackageSessionCandidateTests(unittest.TestCase):
    def test_only_session_modules_change_and_wrong_baseline_fails(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            baseline = root / "baseline.zip"
            with ZipFile(baseline, "w") as archive:
                archive.writestr("python/project_s_apple_auth.py", b"old auth")
                archive.writestr("python/project_s_single_session.py", b"old session")
                archive.writestr("python/project_s_google_live_iap.py", b"unchanged payment")
            expected = hashlib.sha256(baseline.read_bytes()).hexdigest()
            with self.assertRaises(ValueError):
                module.package(baseline, "0" * 64, root / "wrong")
            result = module.package(baseline, expected, root / "candidate")
            with ZipFile(root / "candidate/domain.zip") as archive:
                self.assertEqual(archive.read("python/project_s_google_live_iap.py"), b"unchanged payment")
                for name in module.MODULES:
                    self.assertEqual(archive.read("python/" + name), (module.SOURCE / name).read_bytes())
            self.assertEqual(result["baselineSha256"], expected)


if __name__ == "__main__":
    unittest.main()
