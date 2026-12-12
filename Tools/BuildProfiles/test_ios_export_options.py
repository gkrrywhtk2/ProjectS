"""Distribution boundaries that keep TestFlight and App Review candidates distinct."""

import importlib.util
import plistlib
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "Tools/TestFlight/export_options.py"
spec = importlib.util.spec_from_file_location("export_options", SCRIPT)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class IosExportOptionsTests(unittest.TestCase):
    def test_internal_and_app_store_uploads_have_opposite_testflight_restrictions(self):
        for distribution, internal in (("testflight-internal-only", True), ("app-store", False)):
            with self.subTest(distribution=distribution), tempfile.TemporaryDirectory() as temp:
                output = Path(temp) / "ExportOptions.plist"
                subprocess.run([sys.executable, str(SCRIPT), distribution, "YDGXWNJW5L", str(output)], check=True)
                with output.open("rb") as file:
                    options = plistlib.load(file)
                self.assertEqual(options["testFlightInternalTestingOnly"], internal)
                self.assertEqual(options["method"], "app-store-connect")
                self.assertEqual(options["destination"], "upload")
                self.assertFalse(options["manageAppVersionAndBuildNumber"])

    def test_unknown_distribution_and_invalid_team_fail_closed(self):
        for distribution, team in (("other", "YDGXWNJW5L"), ("app-store", "bad")):
            with self.subTest(distribution=distribution, team=team):
                with self.assertRaises(ValueError):
                    module.export_options(distribution, team)


if __name__ == "__main__":
    unittest.main()
