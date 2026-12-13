"""Ensure the bundle manifest verifier catches dangerous profile swaps."""

import unittest

import profiles
import verify_android


class AndroidManifestTests(unittest.TestCase):
    def setUp(self):
        self.profile = profiles.load_profiles()["android-dev"]
        self.manifest = '''<manifest xmlns:android="http://schemas.android.com/apk/res/android"
          package="com.ninedragonsgames.shootshoothero.dev" android:versionName="0.1.0" android:versionCode="100">
          <uses-sdk android:targetSdkVersion="36"/>
          <uses-permission android:name="android.permission.INTERNET"/>
          <uses-permission android:name="com.android.vending.BILLING"/>
          <application><meta-data android:name="com.google.android.gms.ads.APPLICATION_ID"
            android:value="ca-app-pub-3940256099942544~3347511713"/></application></manifest>'''

    def test_valid_manifest_passes(self):
        verify_android.verify_manifest(self.manifest, self.profile, 100, "unused")

    def test_wrong_package_version_ads_or_permission_is_rejected(self):
        for broken in (
                self.manifest.replace("shootshoothero.dev", "shootshoothero"),
                self.manifest.replace('android:versionCode="100"', 'android:versionCode="101"'),
                self.manifest.replace("3940256099942544~3347511713", "1234567890123456~1234567890"),
                self.manifest.replace("com.android.vending.BILLING", "android.permission.ACCESS_NETWORK_STATE")):
            with self.subTest(manifest=broken):
                with self.assertRaises(profiles.ProfileError):
                    verify_android.verify_manifest(broken, self.profile, 100, "unused")


class AndroidLauncherNameTests(unittest.TestCase):
    def setUp(self):
        self.live = profiles.load_profiles()["android-live"]
        self.manifest = '''<manifest xmlns:android="http://schemas.android.com/apk/res/android">
          <application android:label="@string/app_name">
            <activity android:name=".Main">
              <intent-filter>
                <action android:name="android.intent.action.MAIN"/>
                <category android:name="android.intent.category.LAUNCHER"/>
              </intent-filter>
            </activity>
          </application></manifest>'''
        self.resources = '0x7f0f0023 - string/app_name\n\t(default) - [STR] "ShootShootHero"'

    def test_live_name_in_default_and_localized_resources(self):
        verify_android.verify_launcher_label(
            self.manifest, self.resources + '\n\t(ko) - [STR] "ShootShootHero"', self.live)

    def test_missing_placeholder_or_localized_override_is_rejected(self):
        for resources in (
                "", '(ko) - [STR] "ShootShootHero"',
                self.resources.replace("ShootShootHero", "Project_S"),
                self.resources.replace("ShootShootHero", "Project:S"),
                self.resources + '\n\t(ko) - [STR] "Project_S"'):
            with self.subTest(resources=resources), self.assertRaises(profiles.ProfileError):
                verify_android.verify_launcher_label(self.manifest, resources, self.live)

    def test_missing_launcher_and_label_overrides_are_rejected(self):
        for manifest in (
                self.manifest.replace("LAUNCHER", "DEFAULT"),
                self.manifest.replace("@string/app_name", "@string/old_name"),
                self.manifest.replace("<activity ", '<activity android:label="Project_S" '),
                self.manifest.replace("<intent-filter>", '<intent-filter android:label="Project_S">'),
                self.manifest.replace("activity", "activity-alias").replace(
                    "<activity-alias ", '<activity-alias android:label="Project_S" ')):
            with self.subTest(manifest=manifest), self.assertRaises(profiles.ProfileError):
                verify_android.verify_launcher_label(manifest, self.resources, self.live)

    def test_dev_and_live_names_are_distinct(self):
        dev = profiles.load_profiles()["android-dev"]
        dev_resources = self.resources.replace("ShootShootHero", "ShootShootHero Dev")
        verify_android.verify_launcher_label(self.manifest, dev_resources, dev)
        for profile, resources in ((dev, self.resources), (self.live, dev_resources)):
            with self.subTest(profile=profile["applicationIdentity"]), self.assertRaises(profiles.ProfileError):
                verify_android.verify_launcher_label(self.manifest, resources, profile)


if __name__ == "__main__":
    unittest.main()
