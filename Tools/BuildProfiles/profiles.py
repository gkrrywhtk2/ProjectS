#!/usr/bin/env python3
"""Read the saved mobile build profiles and reject inconsistent environments."""

import argparse
import json
import re
import sys
from pathlib import Path
from urllib.parse import urlparse

ROOT = Path(__file__).resolve().parents[2]
PROFILE_FILE = ROOT / "ProjectSettings/ProjectSMobileBuildProfiles.json"
BACKEND_SETTINGS = ROOT / "Assets/Resources/ProjectSBackendSettings.asset"
AD_SETTINGS = ROOT / "Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset"
REWARDED_SETTINGS = ROOT / "Assets/Resources/RewardedAdSettings.asset"
SAMPLE_PUBLISHER = "ca-app-pub-3940256099942544"

REQUIRED = {
    "id", "platform", "environment", "applicationIdentity", "applicationId", "version",
    "distribution", "flavor", "adMode", "developmentBuild", "backendEnabled",
}
EXPECTED = {
    "android-dev": ("android", "dev", "dev", "com.ninedragonsgames.shootshoothero.dev",
                    "google-play", "dev", "test"),
    "android-live": ("android", "live", "production", "com.komopirates.shootshoothero",
                     "google-play", "production-live", "production"),
    "ios-live": ("ios", "live", "production", "com.komopirates.shootshoothero",
                 "app-store", "app-store", "production"),
    "ios-dev": ("ios", "dev", "dev", "com.ninedragonsgames.shootshoothero.dev",
                "testflight-internal-only", "dev-internal", "test"),
    "ios-live-testflight": ("ios", "live", "production", "com.komopirates.shootshoothero",
                            "testflight-internal-only", "live-internal", "test"),
    "ios-live-refund-qa": ("ios", "live", "production", "com.komopirates.shootshoothero",
                           "testflight-internal-only", "live-refund-qa", "test"),
}


class ProfileError(ValueError):
    pass


def load_profiles(path=PROFILE_FILE):
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as error:
        raise ProfileError("Cannot read the mobile build profile file.") from error
    if not isinstance(data, dict) or set(data) != {"schemaVersion", "profiles"} or data["schemaVersion"] != 1:
        raise ProfileError("Unsupported mobile build profile schema.")
    entries = data["profiles"]
    if not isinstance(entries, list):
        raise ProfileError("Mobile build profiles must be a list.")
    result = {}
    for profile in entries:
        if not isinstance(profile, dict) or not REQUIRED.issubset(profile) or set(profile) - REQUIRED - {"appleTeamId"}:
            raise ProfileError("A mobile build profile has missing or unknown fields.")
        name = profile["id"]
        if not isinstance(name, str) or name in result or name not in EXPECTED:
            raise ProfileError("A mobile build profile has an unknown or duplicate ID.")
        fields = (profile["platform"], profile["environment"], profile["applicationIdentity"],
                  profile["applicationId"], profile["distribution"], profile["flavor"], profile["adMode"])
        expected = EXPECTED[name]
        if any(want is not None and got != want for got, want in zip(fields, expected)):
            raise ProfileError(f"The {name} platform, environment, identity, distribution or ad mode is inconsistent.")
        if type(profile["developmentBuild"]) is not bool or profile["developmentBuild"] != (name == "ios-dev"):
            raise ProfileError(f"The {name} profile has an unexpected development build setting.")
        if profile["backendEnabled"] is not True:
            raise ProfileError(f"The {name} profile must enable backend networking.")
        if not isinstance(profile["version"], str) or not re.fullmatch(r"\d+\.\d+\.\d+", profile["version"]):
            raise ProfileError(f"The {name} profile needs a three-part version.")
        if profile["platform"] == "ios":
            bundle = profile["applicationId"]
            if not isinstance(bundle, str) or (bundle and not re.fullmatch(r"[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+", bundle)):
                raise ProfileError("The iOS bundle ID is invalid.")
            if not re.fullmatch(r"[A-Z0-9]{10}", profile.get("appleTeamId", "")):
                raise ProfileError("The iOS signing team ID is invalid.")
        elif "appleTeamId" in profile:
            raise ProfileError("An Android profile must not contain an Apple signing team.")
        result[name] = profile
    if set(result) != set(EXPECTED):
        raise ProfileError("All saved mobile build profiles must be present.")
    return result


def asset_value(path, key):
    try:
        data = path.read_text(encoding="utf-8")
    except OSError as error:
        raise ProfileError(f"Missing required settings file: {path.name}.") from error
    match = re.search(r"(?m)^\s*" + re.escape(key) + r":\s*([^\r\n]*)$", data)
    if not match:
        raise ProfileError(f"Missing {key} in {path.name}.")
    return match.group(1).strip()


def validate_project(profile, root=ROOT):
    if profile["id"] == "ios-live" and not profile["applicationId"]:
        raise ProfileError("iOS LIVE bundle ID is not yet verified in App Store Connect.")
    backend = root / BACKEND_SETTINGS.relative_to(ROOT)
    if (asset_value(backend, "enableForInternalTesters") != "1"
            or asset_value(backend, "blockGameplayEntryUntilHandshakeForInternalTesters") != "1"):
        raise ProfileError("The backend handshake and gameplay entry gate must both be enabled.")
    env = profile["environment"]
    prefix = "development" if env == "dev" else "live"
    region = asset_value(backend, prefix + "Region")
    pool = asset_value(backend, prefix + "IdentityPoolId")
    endpoint = asset_value(backend, prefix + "ApiEndpoint")
    parsed = urlparse(endpoint)
    if (not region or not pool.startswith(region + ":") or parsed.scheme != "https"
            or not parsed.netloc or parsed.path.rstrip("/").split("/")[-1] != env):
        raise ProfileError(f"The {env} backend region, identity pool or endpoint is invalid.")
    other = "live" if prefix == "development" else "development"
    if pool == asset_value(backend, other + "IdentityPoolId"):
        raise ProfileError("DEV and LIVE must not use the same identity pool.")
    settings_path = root / "ProjectSettings/ProjectSettings.asset"
    try:
        settings = settings_path.read_text(encoding="utf-8")
    except OSError as error:
        raise ProfileError("ProjectSettings.asset is missing.") from error
    target = "Android" if profile["platform"] == "android" else "iPhone"
    match = re.search(r"(?ms)^  scriptingDefineSymbols:\s*\n(.*?)(?=^  \S|\Z)", settings)
    symbols_match = re.search(r"(?m)^    " + target + r":\s*([^\r\n]*)$", match.group(1)) if match else None
    if not symbols_match:
        raise ProfileError(f"Scripting defines for {target} are missing.")
    symbols = {symbol.strip() for symbol in symbols_match.group(1).split(";")}
    # QA is passed to the isolated player build only, never as a persistent
    # project setting which could leak to a later App Store build.
    forbidden = {"PROJECTS_INTERNAL_BILLING_TEST", "PROJECTS_INTERNAL_GOOGLE_BILLING_TEST",
                 "PROJECTS_IOS_REFUND_QA"}
    if env == "live":
        forbidden.add("PROJECTS_CLOSED_TEST_BUILD")
    if symbols & forbidden:
        raise ProfileError(f"The {target} source settings contain incompatible test build symbols.")
    if profile["platform"] in ("android", "ios"):
        config_file = root / ("ProjectSettings/ProjectSGoogleOAuth.json" if env == "dev"
                              else "ProjectSettings/ProjectSLiveGoogleOAuth.json")
        try:
            config = json.loads(config_file.read_text(encoding="utf-8"))
        except (OSError, ValueError) as error:
            raise ProfileError(f"The saved {env} Google OAuth configuration is missing or invalid.") from error
        allowed = {"webClientId", "iosClientId", "iosServerClientId"}
        if (not isinstance(config, dict) or set(config) - allowed
                or not isinstance(config.get("webClientId"), str)
                or not re.fullmatch(r"[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com", config["webClientId"])):
            raise ProfileError(f"The saved {env} Google Web OAuth client ID is invalid.")
        if profile["platform"] == "ios":
            ios = config.get("iosClientId")
            ios_server = config.get("iosServerClientId") if env == "live" else config["webClientId"]
            if (not isinstance(ios, str)
                    or not re.fullmatch(r"[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com", ios)
                    or not isinstance(ios_server, str)
                    or not re.fullmatch(r"[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com", ios_server)
                    or ios == ios_server or ios.split("-", 1)[0] != ios_server.split("-", 1)[0]):
                raise ProfileError(f"The saved {env} Google iOS OAuth client ID is missing or invalid.")
    if profile["id"] == "android-live":
        app = asset_value(root / AD_SETTINGS.relative_to(ROOT), "adMobAndroidAppId")
        unit = asset_value(root / REWARDED_SETTINGS.relative_to(ROOT), "androidAdUnitId")
        try:
            ads = json.loads((root / "ProjectSettings/ProjectSAndroidLiveAds.json").read_text(encoding="utf-8"))
        except (OSError, ValueError) as error:
            raise ProfileError("Android LIVE AdMob settings are missing or invalid.") from error
        if (not re.fullmatch(r"ca-app-pub-\d{16}~\d+", app)
                or not re.fullmatch(r"ca-app-pub-\d{16}/\d+", unit)
                or app.startswith(SAMPLE_PUBLISHER) or unit.startswith(SAMPLE_PUBLISHER)
                or app.split("~")[0] != unit.split("/")[0]
                or not isinstance(ads, dict) or set(ads) != {"schemaVersion", "appId", "rewardedAdUnitId"}
                or ads.get("schemaVersion") != 1 or ads.get("appId") != app or ads.get("rewardedAdUnitId") != unit):
            raise ProfileError("Android LIVE needs matching non-test AdMob app and rewarded unit IDs.")
    if profile["id"] == "ios-live":
        try:
            ads = json.loads((root / "ProjectSettings/ProjectSIosLiveAds.json").read_text(encoding="utf-8"))
        except (OSError, ValueError) as error:
            raise ProfileError("iOS LIVE AdMob settings are missing or invalid.") from error
        if not isinstance(ads, dict) or set(ads) != {"schemaVersion", "appId", "rewardedAdUnitId"} or ads["schemaVersion"] != 1:
            raise ProfileError("iOS LIVE AdMob settings have an invalid schema.")
        app, unit = ads["appId"], ads["rewardedAdUnitId"]
        if (not isinstance(app, str) or not isinstance(unit, str)
                or not re.fullmatch(r"ca-app-pub-\d{16}~\d+", app)
                or not re.fullmatch(r"ca-app-pub-\d{16}/\d+", unit)
                or app.startswith(SAMPLE_PUBLISHER) or unit.startswith(SAMPLE_PUBLISHER)
                or app.split("~")[0] != unit.split("/")[0]):
            raise ProfileError("iOS LIVE needs matching non-test AdMob app and rewarded unit IDs.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("list", "check", "field"))
    parser.add_argument("profile", nargs="?")
    parser.add_argument("field", nargs="?")
    args = parser.parse_args(argv)
    try:
        profiles = load_profiles()
        if args.action == "list":
            if args.profile or args.field:
                raise ProfileError("list takes no profile or field.")
            for name, profile in profiles.items():
                note = " (bundle ID confirmation required)" if name == "ios-live" and not profile["applicationId"] else ""
                print(f"{name}: {profile['platform']} / {profile['environment']} / {profile['distribution']}{note}")
            return 0
        if args.profile not in profiles:
            raise ProfileError("Choose an existing mobile build profile.")
        profile = profiles[args.profile]
        if args.action == "check":
            if args.field:
                raise ProfileError("check takes no field.")
            validate_project(profile)
            print(f"{args.profile}: profile and local backend settings passed.")
        else:
            if args.field not in profile:
                raise ProfileError("Unknown profile field.")
            value = profile[args.field]
            print(str(value).lower() if isinstance(value, bool) else value)
        return 0
    except ProfileError as error:
        print(f"Build profile error: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
