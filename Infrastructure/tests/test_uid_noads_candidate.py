"""Verify that the UID no-ads release candidate preserves deployed layer contents."""
import hashlib
from pathlib import Path
import struct
import sys
import tempfile
import unittest
from unittest.mock import patch


SCRIPTS = Path(__file__).resolve().parents[1] / "scripts"
sys.path.insert(0, str(SCRIPTS))
import package_uid_noads_candidate as candidate
import package_uid_noads_google_void_candidate as void_candidate
from package_apple_live_candidate import read_layer, write_layer


GOOGLE_REQUIRED = (
    "project_s_google_iap.py", "project_s_google_live_limits.py", "project_s_google_live_iap.py",
    "project_s_google_no_ads.py", "project_s_google_live_session.py", "project_s_google_live_consume.py",
    "project_s_google_live_consume_worker.py", "project_s_google_live_void_worker.py",
    "project_s_google_dev_mixed_voids.py", "project_s_google_dev_parity_consume_worker.py",
)


class UidNoAdsCandidateTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        self.source = self.root / "source"
        self.source.mkdir()
        for name in candidate.MODULES:
            (self.source / name).write_bytes(("candidate " + name).encode())
        # This unrelated local change must not replace the deployed version.
        (self.source / "project_s_apple_notification_history.py").write_bytes(b"local unrelated history")
        domain = {"python/" + name: ("deployed " + name).encode()
                  for name in set(candidate.MODULES) | set(GOOGLE_REQUIRED)}
        domain["python/project_s_apple_notification_history.py"] = b"deployed history"
        google = {"python/" + name: domain["python/" + name] for name in GOOGLE_REQUIRED}
        native = bytearray(20)
        native[:6] = b"\x7fELF\x02\x01"
        struct.pack_into("<H", native, 18, 183)
        google["python/_fake.abi3.so"] = bytes(native)
        apple = {"python/project_s_apple_iap.py": domain["python/project_s_apple_iap.py"]}
        country = {"python/country.py": b"country baseline"}
        self.baselines = {}
        for name, files in (("domain", domain), ("google", google), ("apple", apple), ("country", country)):
            path = self.root / (name + "-baseline.zip")
            write_layer(path, files)
            self.baselines[name] = path
        self.hashes = {name: hashlib.sha256(path.read_bytes()).hexdigest()
                       for name, path in self.baselines.items()}
        self.output = self.root / "candidate"

    def build(self, hashes=None):
        with patch.object(candidate, "SOURCE", self.source):
            return candidate.package(domain_baseline=self.baselines["domain"],
                                     google_baseline=self.baselines["google"],
                                     apple_baseline=self.baselines["apple"],
                                     country_baseline=self.baselines["country"],
                                     expected_hashes=hashes or self.hashes, output=self.output)

    def test_only_reviewed_purchase_modules_are_replaced_in_their_layers(self):
        result = self.build()
        for name, filename, expected in (
            ("domain", "domain.zip", {"python/" + module for module in candidate.MODULES}),
            ("google", "google-iap-layer.zip", {"python/project_s_google_no_ads.py"}),
            ("apple", "apple-iap-layer.zip", {"python/project_s_apple_iap.py"}),
        ):
            with self.subTest(layer=name):
                before = read_layer(self.baselines[name])
                after = read_layer(self.output / filename)
                self.assertEqual(set(before), set(after))
                self.assertEqual({key for key in before if before[key] != after[key]}, expected)
        domain = read_layer(self.output / "domain.zip")
        self.assertEqual(domain["python/project_s_apple_notification_history.py"], b"deployed history")
        self.assertEqual(result["baselineSha256"], self.hashes)
        self.assertEqual((self.output / "domain-source/project_s_google_no_ads.py").read_bytes(),
                         (self.source / "project_s_google_no_ads.py").read_bytes())

    def test_wrong_baseline_hash_or_conflicting_deployed_layers_fail_before_packaging(self):
        with self.assertRaisesRegex(ValueError, "baseline hash changed"):
            self.build({**self.hashes, "domain": "0" * 64})
        self.assertFalse(self.output.exists())

        google = read_layer(self.baselines["google"])
        google["python/project_s_google_no_ads.py"] = b"conflicting deployed file"
        write_layer(self.baselines["google"], google)
        self.hashes["google"] = hashlib.sha256(self.baselines["google"].read_bytes()).hexdigest()
        with self.assertRaisesRegex(ValueError, "Conflicting layer files"):
            self.build()
        self.assertFalse(self.output.exists())

    def test_google_void_worker_keeps_its_own_baseline(self):
        baseline = self.baselines["google"]
        before = read_layer(baseline)
        # The deployed worker layer has its own earlier code and dependencies.
        before["python/project_s_google_void_worker.py"] = b"older worker code"
        before["python/project_s_google_live_iap.py"] = b"older live iap code"
        write_layer(baseline, before)
        baseline_hash = hashlib.sha256(baseline.read_bytes()).hexdigest()
        with patch.object(void_candidate, "SOURCE", self.source / "project_s_google_no_ads.py"):
            result = void_candidate.package(baseline, baseline_hash, self.output)
        after = read_layer(self.output / "google-void-layer.zip")
        self.assertEqual(set(before), set(after))
        self.assertEqual({name for name in before if before[name] != after[name]}, {void_candidate.MODULE})
        self.assertEqual(result["baselineSha256"], baseline_hash)
        self.assertEqual(after["python/project_s_google_live_iap.py"], b"older live iap code")

    def test_google_void_worker_rejects_changed_or_incomplete_baseline(self):
        baseline = self.baselines["google"]
        with self.assertRaisesRegex(ValueError, "baseline hash changed"):
            void_candidate.package(baseline, "0" * 64, self.output)
        self.assertFalse(self.output.exists())
        files = read_layer(baseline)
        files.pop("python/project_s_google_live_void_worker.py")
        write_layer(baseline, files)
        with self.assertRaisesRegex(ValueError, "missing required modules"):
            void_candidate.package(baseline, hashlib.sha256(baseline.read_bytes()).hexdigest(), self.output)
        self.assertFalse(self.output.exists())


if __name__ == "__main__":
    unittest.main()
