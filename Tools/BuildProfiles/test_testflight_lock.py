"""Regression checks for refusing a changed iOS DEV CocoaPods lock."""

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[2]


class TestFlightLockTests(unittest.TestCase):
    def test_live_flavors_reject_invalid_build_numbers_before_running_a_build(self):
        # Never pass a valid number to a real build command from a test.
        for flavor in ("live", "refund-qa", "release"):
            for command in ("build", "archive", "upload"):
                with self.subTest(command=command, flavor=flavor):
                    result = subprocess.run(
                        ["bash", "Tools/TestFlight/build.sh", command, "not-a-build", flavor],
                        cwd=ROOT, capture_output=True, text=True)
                    self.assertNotEqual(result.returncode, 0)
                    self.assertTrue("build number" in result.stderr or "version-build" in result.stderr)

    def test_archive_refuses_resolved_or_saved_lock_drift(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for name in ("Tools/TestFlight/build.sh", "Tools/TestFlight/Podfile.lock",
                         "Tools/BuildProfiles/profiles.py", "ProjectSettings/ProjectSMobileBuildProfiles.json",
                         "ProjectSettings/ProjectSettings.asset", "Assets/Resources/ProjectSBackendSettings.asset"):
                destination = root / name
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(ROOT / name, destination)
            (root / "ProjectSettings/ProjectSGoogleOAuth.json").write_text(
                '{"webClientId":"111-dev.apps.googleusercontent.com",'
                '"iosClientId":"111-ios.apps.googleusercontent.com"}')

            run = root / "Builds/TestFlight/0.1.0-123"
            xcode = run / "Xcode"
            (xcode / "Unity-iPhone.xcworkspace").mkdir(parents=True)
            (xcode / "Podfile").write_text("platform :ios, '15.0'\n")
            (run / "unity.log").write_text(
                "[ProjectSTestFlight] export=Succeeded; errors=0\n"
                "[ProjectSTestFlight] profile=ios-dev; environment=dev; "
                "applicationId=com.ninedragonsgames.shootshoothero.dev; developmentBuild=true; "
                "backendEnabled=true; testAds=true\n")
            shutil.copy2(root / "ProjectSettings/ProjectSMobileBuildProfiles.json", run / "mobile-build-profiles.json")
            lock = (root / "Tools/TestFlight/Podfile.lock").read_bytes()
            (run / "pinned-Podfile.lock").write_bytes(lock)
            (xcode / "Podfile.lock").write_bytes(lock)

            # Even a broken guard must not launch a real Xcode archive in this test.
            fake_bin = root / "bin"
            fake_bin.mkdir()
            fake_xcode = fake_bin / "xcodebuild"
            fake_xcode.write_text("#!/bin/sh\nexit 99\n")
            fake_xcode.chmod(0o755)
            environment = dict(os.environ, PATH=str(fake_bin) + os.pathsep + os.environ["PATH"])
            for target in (xcode / "Podfile.lock", root / "Tools/TestFlight/Podfile.lock"):
                with self.subTest(changed=target.name, location=str(target.parent)):
                    target.write_bytes(lock + b"# unexpected change\n")
                    result = subprocess.run(
                        ["bash", "Tools/TestFlight/build.sh", "archive", "0.1.0-123", "dev-profile"],
                        cwd=root, env=environment, capture_output=True, text=True)
                    self.assertNotEqual(result.returncode, 0)
                    self.assertIn("CocoaPods lock changed", result.stderr)
                    target.write_bytes(lock)

            (xcode / "Podfile").unlink()
            result = subprocess.run(
                ["bash", "Tools/TestFlight/build.sh", "archive", "0.1.0-123", "dev-profile"],
                cwd=root, env=environment, capture_output=True, text=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("Podfile is missing", result.stderr)

    def test_release_archive_refuses_changed_production_ad_settings(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for name in ("Tools/TestFlight/build.sh", "Tools/TestFlight/Podfile.lock",
                         "Tools/BuildProfiles/profiles.py", "ProjectSettings/ProjectSMobileBuildProfiles.json",
                         "ProjectSettings/ProjectSettings.asset", "ProjectSettings/ProjectSIosLiveAds.json",
                         "Assets/Resources/ProjectSBackendSettings.asset"):
                destination = root / name
                destination.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(ROOT / name, destination)
            (root / "ProjectSettings/ProjectSLiveGoogleOAuth.json").write_text(
                '{"webClientId":"111-web.apps.googleusercontent.com",'
                '"iosClientId":"111-ios.apps.googleusercontent.com",'
                '"iosServerClientId":"111-web.apps.googleusercontent.com"}')
            run = root / "Builds/TestFlight/Release/1.0.9-123"
            run.mkdir(parents=True)
            shutil.copy2(root / "ProjectSettings/ProjectSMobileBuildProfiles.json", run / "mobile-build-profiles.json")
            shutil.copy2(root / "ProjectSettings/ProjectSIosLiveAds.json", run / "ios-live-ads.json")
            (run / "unity.log").write_text(
                "[ProjectSTestFlight] export=Succeeded; errors=0\n"
                "[ProjectSTestFlight] profile=ios-live; environment=live; "
                "applicationId=com.komopirates.shootshoothero; developmentBuild=false; "
                "backendEnabled=true; testAds=false\n")
            # A changed saved file must be rejected before archiving or invoking Xcode.
            ads = root / "ProjectSettings/ProjectSIosLiveAds.json"
            data = json.loads(ads.read_text())
            publisher = data["rewardedAdUnitId"].split("/")[0]
            data["rewardedAdUnitId"] = publisher + "/" + ("1" if data["rewardedAdUnitId"].endswith("/2") else "2")
            ads.write_text(json.dumps(data))
            result = subprocess.run(["bash", "Tools/TestFlight/build.sh", "archive", "1.0.9-123", "release"],
                                    cwd=root, capture_output=True, text=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("ad settings changed", result.stderr)

            shutil.copy2(run / "ios-live-ads.json", ads)
            original = json.loads(ads.read_text())
            (run / "generated-GoogleMobileAdsSettings.asset").write_text(
                "  adMobIOSAppId: " + original["appId"] + "\n")
            (run / "generated-RewardedAdSettings.asset").write_text(
                "  iosAdUnitId: ca-app-pub-3940256099942544/1712485313\n")
            result = subprocess.run(["bash", "Tools/TestFlight/build.sh", "archive", "1.0.9-123", "release"],
                                    cwd=root, capture_output=True, text=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("generated iOS LIVE ad settings", result.stderr)


if __name__ == "__main__":
    unittest.main()
