"""Deployment preflight must reject stale, conflicting or wrong-architecture layers."""
import importlib.util
from pathlib import Path
import tempfile
import unittest
from zipfile import ZipFile

SCRIPT = Path(__file__).resolve().parents[1] / "scripts/verify_live_iap_layers.py"
spec = importlib.util.spec_from_file_location("verify_live_iap_layers", SCRIPT)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class LayerVerificationTests(unittest.TestCase):
    def setUp(self):
        self.work = tempfile.TemporaryDirectory()
        self.addCleanup(self.work.cleanup)
        self.path = Path(self.work.name)
        self.domain = self.path / "domain.zip"
        self.google = self.path / "google.zip"
        self.source = self.path / "source"
        self.source.mkdir()
        (self.source / "shared.py").write_bytes(b"same")
        self.elf = b"\x7fELF\x02\x01" + bytes(12) + (183).to_bytes(2, "little")

    def write(self, *, shared=b"same", native=None):
        with ZipFile(self.domain, "w") as archive:
            archive.writestr("python/shared.py", b"same")
        with ZipFile(self.google, "w") as archive:
            archive.writestr("python/shared.py", shared)
            for name in ("project_s_google_iap.py", "project_s_google_live_limits.py", "project_s_google_live_iap.py", "project_s_google_no_ads.py", "project_s_google_live_session.py",
                         "project_s_google_live_consume.py", "project_s_google_live_consume_worker.py",
                         "project_s_google_live_void_worker.py", "project_s_google_dev_mixed_voids.py",
                         "project_s_google_dev_parity_consume_worker.py"):
                archive.writestr("python/" + name, b"")
            archive.writestr("python/native.cpython-312-aarch64-linux-gnu.so", native or self.elf)

    def test_matches_current_domain_and_arm64(self):
        self.write()
        self.assertEqual(module.verify(self.domain, self.google, self.source)[0], 1)

    def test_stale_domain_rejected(self):
        self.write()
        (self.source / "shared.py").write_bytes(b"new")
        with self.assertRaisesRegex(ValueError, "stale or missing"):
            module.verify(self.domain, self.google, self.source)

    def test_conflicting_shared_library_rejected(self):
        self.write(shared=b"other")
        with self.assertRaisesRegex(ValueError, "Conflicting layer files"):
            module.verify(self.domain, self.google, self.source)

    def test_x86_native_binary_rejected(self):
        self.write(native=self.elf[:18] + (62).to_bytes(2, "little"))
        with self.assertRaisesRegex(ValueError, "Non-Linux ARM64"):
            module.verify(self.domain, self.google, self.source)

    def test_other_layers_must_match_each_other(self):
        self.write()
        other_a, other_b = self.path / "a.zip", self.path / "b.zip"
        with ZipFile(other_a, "w") as archive:
            archive.writestr("python/other.py", b"first")
        with ZipFile(other_b, "w") as archive:
            archive.writestr("python/other.py", b"second")
        with self.assertRaisesRegex(ValueError, "Conflicting layer files"):
            module.verify(self.domain, self.google, self.source, [other_a, other_b])

    def test_other_layers_must_also_use_arm64(self):
        self.write()
        other = self.path / "apple.zip"
        with ZipFile(other, "w") as archive:
            archive.writestr("python/native.abi3.so", self.elf[:18] + (62).to_bytes(2, "little"))
        with self.assertRaisesRegex(ValueError, "Non-Linux ARM64"):
            module.verify(self.domain, self.google, self.source, [other])


if __name__ == "__main__":
    unittest.main()
