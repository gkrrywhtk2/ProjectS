#!/usr/bin/env python3
"""Verify a signed Android App Bundle against the selected saved profile."""

import argparse
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

import profiles

ANDROID = "{http://schemas.android.com/apk/res/android}"
TEST_APP_ID = "ca-app-pub-3940256099942544~3347511713"
APP_LABEL = "@string/app_name"


def verify_launcher_label(manifest, resources, profile):
    """Check what the launcher resolves, including localized app_name values."""
    app = ET.fromstring(manifest).find("application")
    if app is None or app.get(ANDROID + "label") != APP_LABEL:
        raise profiles.ProfileError("Expected the Android application label to use @string/app_name.")
    launchers = []
    for component in (*app.findall("activity"), *app.findall("activity-alias")):
        for intent in component.findall("intent-filter"):
            if any(c.get(ANDROID + "name") == "android.intent.category.LAUNCHER"
                   for c in intent.findall("category")):
                launchers.extend([component, intent])
    if not launchers or any(node.get(ANDROID + "label", APP_LABEL) != APP_LABEL for node in launchers):
        raise profiles.ProfileError("Missing Android launcher or unexpected launcher label override.")

    expected = "ShootShootHero Dev" if profile["applicationIdentity"] == "dev" else "ShootShootHero"
    values = [s.strip() for s in resources.splitlines() if s.strip().startswith("(")]
    if (f'(default) - [STR] "{expected}"' not in values
            or any(not re.fullmatch(r'\([^)]+\) - \[STR\] "' + re.escape(expected) + '"', v)
                   for v in values)):
        raise profiles.ProfileError(f"Android launcher name must be {expected} in every locale.")


def verify_manifest(text, profile, version_code, production_ad_app_id):
    try:
        root = ET.fromstring(text)
    except ET.ParseError as error:
        raise profiles.ProfileError("The Android bundle manifest is invalid.") from error
    sdk = root.find("uses-sdk")
    target = sdk.get(ANDROID + "targetSdkVersion", "") if sdk is not None else ""
    permissions = {item.get(ANDROID + "name") for item in root.findall("uses-permission")}
    ads = [item.get(ANDROID + "value") for item in root.findall("./application/meta-data")
           if item.get(ANDROID + "name") == "com.google.android.gms.ads.APPLICATION_ID"]
    expected_ads = TEST_APP_ID if profile["adMode"] == "test" else production_ad_app_id
    if (root.get("package") != profile["applicationId"]
            or root.get(ANDROID + "versionName") != profile["version"]
            or root.get(ANDROID + "versionCode") != str(version_code)
            or not target.isdigit() or int(target) < 36
            or not {"android.permission.INTERNET", "com.android.vending.BILLING"}.issubset(permissions)
            or ads != [expected_ads]):
        raise profiles.ProfileError("The Android bundle manifest does not match its saved profile.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", choices=("android-dev", "android-live"))
    parser.add_argument("bundle", type=Path)
    parser.add_argument("version_code", type=int)
    parser.add_argument("java", type=Path)
    parser.add_argument("bundletool", type=Path)
    args = parser.parse_args()
    try:
        profile = profiles.load_profiles()[args.profile]
        profiles.validate_project(profile)
        if not args.bundle.is_file() or not args.java.is_file() or not args.bundletool.is_file() or args.version_code <= 0:
            raise profiles.ProfileError("The Android bundle or verification tool is missing.")
        base = [str(args.java), "-jar", str(args.bundletool)]
        validation = subprocess.run(base + ["validate", "--bundle", str(args.bundle)],
                                    stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        if validation.returncode != 0:
            raise profiles.ProfileError("bundletool could not validate the Android bundle.")
        dump = subprocess.run(base + ["dump", "manifest", "--module", "base", "--bundle", str(args.bundle)],
                              capture_output=True, text=True)
        if dump.returncode != 0:
            raise profiles.ProfileError("bundletool could not read the Android manifest.")
        production_ad_app_id = profiles.asset_value(profiles.AD_SETTINGS, "adMobAndroidAppId")
        verify_manifest(dump.stdout, profile, args.version_code, production_ad_app_id)
        labels = subprocess.run(base + ["dump", "resources", "--bundle", str(args.bundle),
                                        "--resource=string/app_name", "--values"],
                                capture_output=True, text=True)
        if labels.returncode != 0:
            raise profiles.ProfileError("bundletool could not read the Android launcher name.")
        verify_launcher_label(dump.stdout, labels.stdout, profile)
        print(f"{args.profile}: bundle structure, package, launcher name, version, target API, permissions and ad App ID passed.")
        return 0
    except profiles.ProfileError as error:
        print(f"Android bundle verification failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
