"""Tests for environment and release-build boundaries of saved profiles."""

import copy
import tempfile
import unittest
from pathlib import Path

import profiles


class MobileBuildProfileTests(unittest.TestCase):
    def setUp(self):
        self.profiles = profiles.load_profiles()
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.backend = self.root / "Assets/Resources/ProjectSBackendSettings.asset"
        self.ads = self.root / "Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset"
        self.rewarded = self.root / "Assets/Resources/RewardedAdSettings.asset"
        for path in (self.backend, self.ads, self.rewarded):
            path.parent.mkdir(parents=True, exist_ok=True)
        (self.root / "ProjectSettings").mkdir(parents=True, exist_ok=True)
        (self.root / "ProjectSettings/ProjectSettings.asset").write_text(
            "  scriptingDefineSymbols:\n    Android: DOTWEEN\n    iPhone: DOTWEEN\n  additionalCompilerArguments: {}\n")
        for name, audience in (("ProjectSGoogleOAuth.json", "111-dev"),
                               ("ProjectSLiveGoogleOAuth.json", "222-live")):
            (self.root / "ProjectSettings" / name).write_text(
                '{"webClientId":"' + audience + '.apps.googleusercontent.com",'
                '"iosClientId":"' + audience + 'ios.apps.googleusercontent.com",'
                '"iosServerClientId":"' + audience + '.apps.googleusercontent.com"}')
        self.live_ads = self.root / "ProjectSettings/ProjectSIosLiveAds.json"
        self.live_ads.write_text('{"schemaVersion":1,"appId":"ca-app-pub-1234567890123456~1234567890",'
                                 '"rewardedAdUnitId":"ca-app-pub-1234567890123456/1234567890"}')
        self.android_live_ads = self.root / "ProjectSettings/ProjectSAndroidLiveAds.json"
        self.android_live_ads.write_text('{"schemaVersion":1,"appId":"ca-app-pub-1234567890123456~1234567890",'
                                        '"rewardedAdUnitId":"ca-app-pub-1234567890123456/1234567890"}')
        self.backend.write_text("""  enableForInternalTesters: 1
  blockGameplayEntryUntilHandshakeForInternalTesters: 1
  developmentRegion: ap-northeast-2
  developmentIdentityPoolId: ap-northeast-2:dev-pool
  developmentApiEndpoint: https://dev.example.com/dev
  liveRegion: ap-northeast-2
  liveIdentityPoolId: ap-northeast-2:live-pool
  liveApiEndpoint: https://live.example.com/live
""")
        self.ads.write_text("  adMobAndroidAppId: ca-app-pub-1234567890123456~1234567890\n"
                            "  adMobIOSAppId: ca-app-pub-1234567890123456~1234567890\n")
        self.rewarded.write_text("  androidAdUnitId: ca-app-pub-1234567890123456/1234567890\n"
                                 "  iosAdUnitId: ca-app-pub-1234567890123456/1234567890\n")

    def test_android_profiles_validate_against_separate_backend_settings(self):
        for name in ("android-dev", "android-live"):
            with self.subTest(profile=name):
                profiles.validate_project(self.profiles[name], self.root)

    def test_live_profile_rejects_dev_endpoint_or_shared_identity_pool(self):
        for changed in (
                self.backend.read_text().replace("https://live.example.com/live", "https://live.example.com/dev"),
                self.backend.read_text().replace("ap-northeast-2:live-pool", "ap-northeast-2:dev-pool")):
            with self.subTest(settings=changed):
                self.backend.write_text(changed)
                with self.assertRaises(profiles.ProfileError):
                    profiles.validate_project(self.profiles["android-live"], self.root)

    def test_live_android_rejects_google_sample_ad_units(self):
        self.ads.write_text("  adMobAndroidAppId: ca-app-pub-3940256099942544~3347511713\n")
        with self.assertRaisesRegex(profiles.ProfileError, "non-test"):
            profiles.validate_project(self.profiles["android-live"], self.root)

    def test_live_android_rejects_a_rewarded_unit_from_another_publisher(self):
        self.rewarded.write_text(self.rewarded.read_text().replace(
            "ca-app-pub-1234567890123456/", "ca-app-pub-9999999999999999/"))
        with self.assertRaisesRegex(profiles.ProfileError, "matching non-test"):
            profiles.validate_project(self.profiles["android-live"], self.root)

    def test_live_android_rejects_an_unapproved_unit_in_the_same_publisher_account(self):
        self.rewarded.write_text(self.rewarded.read_text().replace(
            "ca-app-pub-1234567890123456/1234567890", "ca-app-pub-1234567890123456/9876543210"))
        with self.assertRaisesRegex(profiles.ProfileError, "matching non-test"):
            profiles.validate_project(self.profiles["android-live"], self.root)

    def test_live_ios_rejects_google_sample_ad_units(self):
        self.live_ads.write_text(self.live_ads.read_text().replace(
            "ca-app-pub-1234567890123456~1234567890", "ca-app-pub-3940256099942544~1458002511"))
        with self.assertRaisesRegex(profiles.ProfileError, "non-test"):
            profiles.validate_project(self.profiles["ios-live"], self.root)

    def test_ios_profiles_keep_dev_ads_independent_of_live_settings(self):
        self.ads.write_text("  adMobIOSAppId: ca-app-pub-3940256099942544~1458002511\n")
        self.rewarded.write_text("  iosAdUnitId: ca-app-pub-3940256099942544/1712485313\n")
        profiles.validate_project(self.profiles["ios-live"], self.root)
        profiles.validate_project(self.profiles["ios-dev"], self.root)
        self.live_ads.write_text(self.live_ads.read_text().replace("1234567890123456/", "9999999999999999/"))
        with self.assertRaisesRegex(profiles.ProfileError, "matching non-test"):
            profiles.validate_project(self.profiles["ios-live"], self.root)

    def test_backend_cannot_silently_fall_back_to_offline_entry(self):
        self.backend.write_text(self.backend.read_text().replace(
            "blockGameplayEntryUntilHandshakeForInternalTesters: 1",
            "blockGameplayEntryUntilHandshakeForInternalTesters: 0"))
        with self.assertRaisesRegex(profiles.ProfileError, "handshake"):
            profiles.validate_project(self.profiles["android-live"], self.root)

    def test_missing_or_secret_bearing_live_oauth_config_is_rejected(self):
        path = self.root / "ProjectSettings/ProjectSLiveGoogleOAuth.json"
        for text in ('{}', '{"webClientId":"222-live.apps.googleusercontent.com","clientSecret":"not-allowed"}'):
            with self.subTest(config=text):
                path.write_text(text)
                with self.assertRaisesRegex(profiles.ProfileError, "OAuth"):
                    profiles.validate_project(self.profiles["android-live"], self.root)

    def test_live_build_rejects_stale_test_scripting_symbol(self):
        settings = self.root / "ProjectSettings/ProjectSettings.asset"
        settings.write_text(settings.read_text().replace("Android: DOTWEEN", "Android: DOTWEEN;PROJECTS_CLOSED_TEST_BUILD"))
        with self.assertRaisesRegex(profiles.ProfileError, "test build symbols"):
            profiles.validate_project(self.profiles["android-live"], self.root)

    def test_ios_live_fails_until_bundle_is_configured(self):
        profile = copy.deepcopy(self.profiles["ios-live"])
        profile["applicationId"] = ""
        with self.assertRaisesRegex(profiles.ProfileError, "not yet verified"):
            profiles.validate_project(profile, self.root)
        profile["applicationId"] = "com.komopirates.shootshoothero"
        profiles.validate_project(profile, self.root)

    def test_ios_dev_uses_the_dev_backend(self):
        profile = self.profiles["ios-dev"]
        profiles.validate_project(profile, self.root)
        self.backend.write_text(self.backend.read_text().replace(
            "https://dev.example.com/dev", "https://dev.example.com/live"))
        with self.assertRaises(profiles.ProfileError):
            profiles.validate_project(profile, self.root)

    def test_ios_live_requires_its_own_ios_oauth_client(self):
        path = self.root / "ProjectSettings/ProjectSLiveGoogleOAuth.json"
        path.write_text('{"webClientId":"222-live.apps.googleusercontent.com"}')
        with self.assertRaisesRegex(profiles.ProfileError, "iOS OAuth"):
            profiles.validate_project(self.profiles["ios-live"], self.root)
        # Android uses the web client and does not require the iOS client.
        profiles.validate_project(self.profiles["android-live"], self.root)

    def test_ios_live_requires_its_web_client_to_match_the_ios_project(self):
        path = self.root / "ProjectSettings/ProjectSLiveGoogleOAuth.json"
        path.write_text('{"webClientId":"111-android.apps.googleusercontent.com",'
                        '"iosClientId":"222-ios.apps.googleusercontent.com",'
                        '"iosServerClientId":"333-wrong.apps.googleusercontent.com"}')
        profiles.validate_project(self.profiles["android-live"], self.root)
        with self.assertRaisesRegex(profiles.ProfileError, "iOS OAuth"):
            profiles.validate_project(self.profiles["ios-live"], self.root)
        path.write_text(path.read_text().replace("333-wrong", "222-web"))
        profiles.validate_project(self.profiles["ios-live"], self.root)

    def test_ios_dev_profile_rejects_live_or_release_mixups(self):
        import json
        for field, value in (("environment", "live"), ("applicationIdentity", "production"),
                             ("applicationId", "com.komopirates.shootshoothero"),
                             ("adMode", "production"), ("developmentBuild", False)):
            with self.subTest(field=field):
                document = {"schemaVersion": 1, "profiles": list(copy.deepcopy(self.profiles).values())}
                next(p for p in document["profiles"] if p["id"] == "ios-dev")[field] = value
                file = self.root / "profiles.json"
                file.write_text(json.dumps(document))
                with self.assertRaises(profiles.ProfileError):
                    profiles.load_profiles(file)

    def test_official_internal_testflight_is_live_with_test_ads_only(self):
        import json
        profile = self.profiles["ios-live-testflight"]
        profiles.validate_project(profile, self.root)
        for field, value in (("environment", "dev"), ("applicationIdentity", "dev"),
                             ("applicationId", "com.ninedragonsgames.shootshoothero.dev"),
                             ("distribution", "app-store"), ("adMode", "production"),
                             ("developmentBuild", True)):
            with self.subTest(field=field):
                document = {"schemaVersion": 1, "profiles": list(copy.deepcopy(self.profiles).values())}
                next(p for p in document["profiles"] if p["id"] == "ios-live-testflight")[field] = value
                file = self.root / "profiles.json"
                file.write_text(json.dumps(document))
                with self.assertRaises(profiles.ProfileError):
                    profiles.load_profiles(file)

    def test_refund_qa_is_internal_and_cannot_become_a_release_profile(self):
        import json
        profile = self.profiles["ios-live-refund-qa"]
        profiles.validate_project(profile, self.root)
        for field, value in (("environment", "dev"), ("applicationIdentity", "dev"),
                             ("applicationId", "com.example.other"),
                             ("distribution", "app-store"), ("flavor", "app-store"),
                             ("adMode", "production"), ("developmentBuild", True)):
            with self.subTest(field=field):
                document = {"schemaVersion": 1, "profiles": list(copy.deepcopy(self.profiles).values())}
                next(p for p in document["profiles"] if p["id"] == "ios-live-refund-qa")[field] = value
                file = self.root / "profiles.json"
                file.write_text(json.dumps(document))
                with self.assertRaises(profiles.ProfileError):
                    profiles.load_profiles(file)

    def test_refund_qa_symbol_must_not_be_saved_in_project_settings(self):
        settings = self.root / "ProjectSettings/ProjectSettings.asset"
        settings.write_text(settings.read_text().replace("iPhone: DOTWEEN", "iPhone: DOTWEEN;PROJECTS_IOS_REFUND_QA"))
        for name in ("ios-live", "ios-dev", "ios-live-testflight", "ios-live-refund-qa"):
            with self.subTest(profile=name):
                with self.assertRaisesRegex(profiles.ProfileError, "test build symbols"):
                    profiles.validate_project(self.profiles[name], self.root)

    def test_profile_rejects_platform_environment_swaps(self):
        import json
        document = {"schemaVersion": 1, "profiles": list(copy.deepcopy(self.profiles).values())}
        document["profiles"][0]["environment"] = "live"
        file = self.root / "profiles.json"
        file.write_text(json.dumps(document))
        with self.assertRaises(profiles.ProfileError):
            profiles.load_profiles(file)

    def test_ios_live_profile_rejects_dev_bundle_and_internal_test_distribution(self):
        import json
        for field, value in (("applicationId", "com.example.game.dev"),
                             ("applicationId", "com.example.otherproduction"),
                             ("distribution", "testflight-internal-only"), ("adMode", "test")):
            with self.subTest(field=field):
                document = {"schemaVersion": 1, "profiles": list(copy.deepcopy(self.profiles).values())}
                document["profiles"][2][field] = value
                file = self.root / "profiles.json"
                file.write_text(json.dumps(document))
                with self.assertRaises(profiles.ProfileError):
                    profiles.load_profiles(file)


if __name__ == "__main__":
    unittest.main()
