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


if __name__ == "__main__":
    unittest.main()
