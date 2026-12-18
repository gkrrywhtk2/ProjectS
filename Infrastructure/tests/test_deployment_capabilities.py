"""Exercise the actual bash capability guard without touching AWS."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
HELPER = ROOT / "Infrastructure/scripts/deployment_capabilities.sh"
LIVE = {
    "PublicLiveApiEnabled": ("PROJECT_S_LIVE_PUBLIC_API", "true"),
    "GooglePlayLiveIapAllPlayers": ("PROJECT_S_LIVE_IAP_ALL_PLAYERS", "true"),
    "GooglePlayLiveIapRecoveryEnabled": ("PROJECT_S_LIVE_IAP_RECOVERY", "true"),
    "GooglePlayLiveIapCheckoutEnabled": ("PROJECT_S_LIVE_IAP_CHECKOUT", "true"),
    "GooglePlayLiveIapAllProductsEnabled": ("PROJECT_S_LIVE_IAP_ALL_PRODUCTS", "true"),
    "GooglePlayLiveNoAdsCheckoutEnabled": ("PROJECT_S_LIVE_NO_ADS_CHECKOUT", "true"),
    "GoogleUidNoAdsCheckoutEnabled": ("PROJECT_S_LIVE_GOOGLE_UID_NO_ADS_CHECKOUT", "false"),
    "AppleIapLiveSandboxEnabled": ("PROJECT_S_LIVE_APPLE_SANDBOX_ENABLED", "false"),
    "AppleIapLiveRecoveryEnabled": ("PROJECT_S_LIVE_APPLE_IAP_RECOVERY", "false"),
    "AppleIapLiveCheckoutEnabled": ("PROJECT_S_LIVE_APPLE_IAP_CHECKOUT", "false"),
    "AppleUidNoAdsCheckoutEnabled": ("PROJECT_S_LIVE_APPLE_UID_NO_ADS_CHECKOUT", "false"),
    "LiveSingleSessionEnabled": ("PROJECT_S_LIVE_SINGLE_SESSION", "false"),
    "GooglePlayServerOwnedGemTestEnabled": ("PROJECT_S_LIVE_SERVER_OWNED_GEM_TEST", "false"),
    "GooglePlayDevParityRecoveryEnabled": ("PROJECT_S_LIVE_DEV_PARITY_RECOVERY", "false"),
    "GooglePlayDevParityCheckoutEnabled": ("PROJECT_S_LIVE_DEV_PARITY_CHECKOUT", "false"),
    "GooglePlayDevParityAllProductsEnabled": ("PROJECT_S_LIVE_DEV_PARITY_ALL_PRODUCTS", "false"),
    "GooglePlayDevParityAllNewPlayersEnabled": ("PROJECT_S_LIVE_DEV_PARITY_ALL_NEW_PLAYERS", "false"),
    "GoogleLiveMultiTestEnabled": ("PROJECT_S_LIVE_MULTI_TEST", "false"),
    "EnableRestrictedLiveTest": ("PROJECT_S_LIVE_RESTRICTED_TEST", "false"),
    "ExposeRestrictedLiveTestEndpoint": ("PROJECT_S_LIVE_RESTRICTED_ENDPOINT", "false"),
    "RestrictedLiveTestAllowAllNetworks": ("PROJECT_S_LIVE_RESTRICTED_ALL_NETWORKS", "false"),
}
DEV = {
    "DevSingleSessionEnabled": ("PROJECT_S_DEV_SINGLE_SESSION", "false"),
    "GooglePlayDevNoAdsCheckoutEnabled": ("PROJECT_S_DEV_NO_ADS_CHECKOUT", "true"),
    "GoogleUidNoAdsCheckoutEnabled": ("PROJECT_S_DEV_GOOGLE_UID_NO_ADS_CHECKOUT", "false"),
    "AppleUidNoAdsCheckoutEnabled": ("PROJECT_S_DEV_APPLE_UID_NO_ADS_CHECKOUT", "false"),
    "GooglePlayServerOwnedGemTestEnabled": ("PROJECT_S_DEV_SERVER_OWNED_GEM_TEST", "false"),
    "GooglePlayDevParityRecoveryEnabled": ("PROJECT_S_DEV_PARITY_RECOVERY", "false"),
    "GooglePlayDevParityCheckoutEnabled": ("PROJECT_S_DEV_PARITY_CHECKOUT", "false"),
    "GooglePlayDevParityAllProductsEnabled": ("PROJECT_S_DEV_PARITY_ALL_PRODUCTS", "false"),
    "GooglePlayDevParityAllNewPlayersEnabled": ("PROJECT_S_DEV_PARITY_ALL_NEW_PLAYERS", "false"),
}
ADMIN = {
    "EnableLiveAdminReadOnly": ("PROJECT_S_ENABLE_LIVE_ADMIN_READ_ONLY", "true"),
    "EnableLiveTableCopy": ("PROJECT_S_ENABLE_LIVE_TABLE_COPY", "false"),
    "EnableLiveServiceToggle": ("PROJECT_S_ENABLE_LIVE_SERVICE_TOGGLE", "false"),
    "EnableLiveMail": ("PROJECT_S_ENABLE_LIVE_MAIL", "false"),
}


def call_guard(mapping, overrides=None, existing=True, parameters=None, validate_live=False, validate_dev=False):
    clean = {k: v for k, v in os.environ.items() if not k.startswith("PROJECT_S_")}
    clean.update(overrides or {})
    values = parameters if parameters is not None else [
        {"ParameterKey": key, "ParameterValue": value} for key, (_, value) in mapping.items()
    ]
    pairs = [item for key, (variable, _) in mapping.items() for item in (key, variable)]
    script = 'source "$1"; shift; prepare_capability_parameters "$@"; '
    if validate_live:
        script += 'validate_live_capabilities; '
    if validate_dev:
        script += 'validate_dev_capabilities; '
    script += 'printf "%s\\n" "${CAPABILITY_PARAMETERS[@]+${CAPABILITY_PARAMETERS[@]}}"'
    return subprocess.run(
        ["bash", "-eu", "-c", script, "guard", str(HELPER), str(existing).lower(), json.dumps(values), *pairs],
        env=clean, text=True, capture_output=True,
    )


class CapabilityGuardTests(unittest.TestCase):
    def test_uid_checkout_flags_are_off_on_upgrade_and_need_explicit_intent(self):
        for mapping in (LIVE, DEV):
            old = [{"ParameterKey": name, "ParameterValue": value}
                   for name, (_, value) in mapping.items()
                   if name not in ("AppleUidNoAdsCheckoutEnabled", "GoogleUidNoAdsCheckoutEnabled")]
            with self.subTest(environment=mapping):
                result = call_guard(mapping, parameters=old)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertNotIn("UidNoAdsCheckoutEnabled", result.stdout)
                for parameter in ("AppleUidNoAdsCheckoutEnabled", "GoogleUidNoAdsCheckoutEnabled"):
                    variable, _ = mapping[parameter]
                    self.assertNotEqual(call_guard(mapping, {variable: "true"}, parameters=old).returncode, 0)
                    intent = {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true",
                              "PROJECT_S_CAPABILITY_CHANGE_REASON": "scoped UID purchase test"}
                    changed = call_guard(mapping, {**intent, variable: "true"}, parameters=old)
                    self.assertEqual(changed.returncode, 0, changed.stderr)
                    self.assertIn(parameter + "=true", changed.stdout)

    def test_live_session_protection_is_preserved_and_requires_explicit_intent(self):
        old = [{"ParameterKey": name, "ParameterValue": value} for name, (_, value) in LIVE.items()
               if name != "LiveSingleSessionEnabled"]
        ordinary = call_guard(LIVE, parameters=old, validate_live=True)
        self.assertEqual(ordinary.returncode, 0, ordinary.stderr)
        self.assertNotIn("LiveSingleSessionEnabled", ordinary.stdout)
        change = {"PROJECT_S_LIVE_SINGLE_SESSION": "true"}
        self.assertNotEqual(call_guard(LIVE, change, parameters=old).returncode, 0)
        result = call_guard(LIVE, {**change, "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true",
                                  "PROJECT_S_CAPABILITY_CHANGE_REASON": "enable reviewed session protection"},
                            parameters=old, validate_live=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("LiveSingleSessionEnabled=true", result.stdout)

    def test_apple_recovery_and_checkout_are_preserved_and_require_explicit_changes(self):
        old = [{"ParameterKey": name, "ParameterValue": value} for name, (_, value) in LIVE.items()
               if name not in ("AppleIapLiveRecoveryEnabled", "AppleIapLiveCheckoutEnabled")]
        result = call_guard(LIVE, parameters=old, validate_live=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        changed = {"PROJECT_S_LIVE_APPLE_IAP_CHECKOUT": "true"}
        self.assertNotEqual(call_guard(LIVE, changed, parameters=old).returncode, 0)
        intent = {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "test"}
        self.assertNotEqual(call_guard(LIVE, {**intent, **changed}, parameters=old, validate_live=True).returncode, 0)
        both = call_guard(LIVE, {**intent, **changed, "PROJECT_S_LIVE_APPLE_IAP_RECOVERY": "true"},
                          parameters=old, validate_live=True)
        self.assertEqual(both.returncode, 0, both.stderr)

    def test_apple_live_secret_change_requires_explicit_intent(self):
        script = ('source "$1"; prepare_apple_live_iap_configuration true "$2"; '
                  'printf "%s\\n" "${APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS[@]+${APPLE_LIVE_IAP_CONFIGURATION_PARAMETERS[@]}}"')
        base = {k: v for k, v in os.environ.items() if not k.startswith("PROJECT_S_")}
        def run(extra):
            return subprocess.run(["bash", "-eu", "-c", script, "guard", str(HELPER), "[]"],
                                  env={**base, **extra}, text=True, capture_output=True)
        self.assertEqual(run({}).returncode, 0)
        arn = "arn:aws:secretsmanager:ap-northeast-2:123456789012:secret:project-s/live/apple-iap-123456"
        self.assertNotEqual(run({"PROJECT_S_LIVE_APPLE_IAP_SECRET_ARN": arn}).returncode, 0)
        intent = {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "release"}
        result = run({**intent, "PROJECT_S_LIVE_APPLE_IAP_SECRET_ARN": arn})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("AppleIapLiveSecretArn=" + arn, result.stdout)
        self.assertNotEqual(run({**intent, "PROJECT_S_LIVE_APPLE_IAP_SECRET_ARN": "invalid"}).returncode, 0)
    def test_live_apple_sandbox_switch_requires_explicit_intent(self):
        changed = {"PROJECT_S_LIVE_APPLE_SANDBOX_ENABLED": "true"}
        self.assertNotEqual(call_guard(LIVE, changed).returncode, 0)
        result = call_guard(LIVE, {**changed, "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true",
                                  "PROJECT_S_CAPABILITY_CHANGE_REASON": "scoped TestFlight testing"})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("AppleIapLiveSandboxEnabled=true", result.stdout)

    def test_ordinary_live_deploy_omits_all_capabilities_and_preserves_current_values(self):
        result = call_guard(LIVE, validate_live=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(result.stdout.strip())

    def test_dev_and_admin_ordinary_deploy_omit_current_flags(self):
        for mapping in (DEV, ADMIN):
            with self.subTest(mapping=mapping):
                result = call_guard(mapping)
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertFalse(result.stdout.strip())

    def test_new_parity_parameters_are_false_on_first_existing_stack_upgrade(self):
        old = [{"ParameterKey": name, "ParameterValue": value}
               for name, (_, value) in DEV.items() if "Parity" not in name]
        self.assertEqual(call_guard(DEV, parameters=old, validate_dev=True).returncode, 0)
        attempted = call_guard(DEV, {"PROJECT_S_DEV_PARITY_RECOVERY": "true"}, parameters=old)
        self.assertNotEqual(attempted.returncode, 0)
        self.assertIn("would change", attempted.stderr)

    def test_parity_requires_safe_flag_combinations_and_never_enables_on_live(self):
        intent = {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "test"}
        for override in ({"PROJECT_S_DEV_PARITY_CHECKOUT": "true"},
                         {"PROJECT_S_DEV_PARITY_ALL_PRODUCTS": "true"},
                         {"PROJECT_S_DEV_PARITY_ALL_NEW_PLAYERS": "true"},
                         {"PROJECT_S_DEV_PARITY_RECOVERY": "true", "PROJECT_S_DEV_SERVER_OWNED_GEM_TEST": "true"}):
            with self.subTest(override=override):
                self.assertNotEqual(call_guard(DEV, {**intent, **override}, validate_dev=True).returncode, 0)
        live = call_guard(LIVE, {**intent, "PROJECT_S_LIVE_DEV_PARITY_RECOVERY": "true"}, validate_live=True)
        self.assertNotEqual(live.returncode, 0)
        self.assertIn("cannot be enabled in live", live.stderr)

    def test_dev_parity_build_and_key_configuration_require_explicit_intent(self):
        script = ('source "$1"; prepare_dev_parity_configuration true "$2" '
                  'GooglePlayDevParityMinimumAndroidBuild PROJECT_S_DEV_PARITY_MINIMUM_BUILD 0 '
                  'GooglePlayDevParityKmsKeyArn PROJECT_S_DEV_PARITY_KMS_KEY_ARN ""; '
                  'printf "%s\\n" "${DEV_PARITY_CONFIGURATION_PARAMETERS[@]+${DEV_PARITY_CONFIGURATION_PARAMETERS[@]}}"')
        base = {k: v for k, v in os.environ.items() if not k.startswith("PROJECT_S_")}
        def run(extra):
            return subprocess.run(["bash", "-eu", "-c", script, "guard", str(HELPER), "[]"],
                                  env={**base, **extra}, text=True, capture_output=True)
        self.assertEqual(run({}).returncode, 0)
        self.assertNotEqual(run({"PROJECT_S_DEV_PARITY_MINIMUM_BUILD": "274"}).returncode, 0)
        intent = {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "new test"}
        result = run({**intent, "PROJECT_S_DEV_PARITY_MINIMUM_BUILD": "274"})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("GooglePlayDevParityMinimumAndroidBuild=274", result.stdout)
        self.assertNotEqual(run({**intent, "PROJECT_S_DEV_PARITY_MINIMUM_BUILD": "2100000001"}).returncode, 0)
        self.assertNotEqual(run({**intent, "PROJECT_S_DEV_PARITY_KMS_KEY_ARN": "invalid"}).returncode, 0)

    def test_explicit_same_value_is_allowed_but_change_requires_intent_and_reason(self):
        same = call_guard(LIVE, {"PROJECT_S_LIVE_NO_ADS_CHECKOUT": "true"}, validate_live=True)
        self.assertEqual(same.returncode, 0, same.stderr)
        self.assertIn("GooglePlayLiveNoAdsCheckoutEnabled=true", same.stdout)
        for extra in ({}, {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true"},
                      {"PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "  "}):
            with self.subTest(extra=extra):
                result = call_guard(LIVE, {"PROJECT_S_LIVE_NO_ADS_CHECKOUT": "false", **extra})
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("would change", result.stderr)

    def test_intentional_changes_are_explicit_and_reported(self):
        result = call_guard(LIVE, {"PROJECT_S_LIVE_NO_ADS_CHECKOUT": "false",
            "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "close sale"},
            validate_live=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("GooglePlayLiveNoAdsCheckoutEnabled=false", result.stdout)
        self.assertIn("true -> false", result.stderr)

    def test_first_live_stack_uses_false_defaults_without_silent_public_enablement(self):
        result = call_guard(LIVE, existing=False, validate_live=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertFalse(result.stdout.strip())
        result = call_guard(LIVE, {"PROJECT_S_LIVE_PUBLIC_API": "true"}, existing=False)
        self.assertNotEqual(result.returncode, 0)

    def test_missing_duplicate_invalid_or_unreadable_parameters_fail_closed(self):
        for params in ([], [{"ParameterKey": "EnableLiveMail", "ParameterValue": "true"}] * 2,
                       [{"ParameterKey": "EnableLiveMail", "ParameterValue": "unexpected"}]):
            with self.subTest(params=params):
                result = call_guard({"EnableLiveMail": ADMIN["EnableLiveMail"]}, parameters=params)
                self.assertNotEqual(result.returncode, 0)
        result = call_guard(DEV, {"PROJECT_S_DEV_NO_ADS_CHECKOUT": ""})
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("true or false", result.stderr)

    def test_restricted_live_test_cannot_be_silently_combined_with_public_api(self):
        result = call_guard(LIVE, {"PROJECT_S_LIVE_RESTRICTED_TEST": "true",
            "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "test"},
            validate_live=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("cannot be combined", result.stderr)

    def test_disabling_recovery_with_checkout_enabled_is_rejected(self):
        result = call_guard(LIVE, {"PROJECT_S_LIVE_IAP_RECOVERY": "false",
            "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "test"},
            validate_live=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("require", result.stderr)

    def test_dev_gem_test_cannot_be_enabled_on_live_even_with_change_intent(self):
        result = call_guard(LIVE, {"PROJECT_S_LIVE_SERVER_OWNED_GEM_TEST": "true",
            "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "test"},
            validate_live=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("cannot be enabled in live", result.stderr)

    def test_intentional_admin_change_is_not_replaced_by_other_defaults(self):
        result = call_guard(ADMIN, {"PROJECT_S_ENABLE_LIVE_MAIL": "true",
            "PROJECT_S_ALLOW_CAPABILITY_CHANGES": "true", "PROJECT_S_CAPABILITY_CHANGE_REASON": "mail"})
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stdout.strip(), "EnableLiveMail=true")


class GameDeployIntegrationTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        scripts = self.root / "Infrastructure/scripts"
        scripts.mkdir(parents=True)
        for name in ("deploy_game_environment.sh", "deployment_capabilities.sh"):
            (scripts / name).write_bytes((ROOT / "Infrastructure/scripts" / name).read_bytes())
        for name in ("seed_service_control.sh", "deploy_boss_season.sh", "deploy_country_lookup.sh"):
            (scripts / name).write_text('#!/bin/bash\nprintf "child %s\\n" "$0" >> "$TASK_CALL_LOG"\n')
        self.bin = self.root / "bin"
        self.bin.mkdir()
        (self.bin / "python3").write_text('#!/bin/bash\nexit 0\n')  # catalog checks
        (self.bin / "sleep").write_text('#!/bin/bash\nprintf "sleep %s\\n" "$1" >> "$TASK_CALL_LOG"\n')
        fake = r'''#!/usr/bin/python3
import json, os, sys
a = sys.argv[1:]
with open(os.environ["TASK_CALL_LOG"], "a") as f:
    f.write("aws " + json.dumps(a) + "\n")
if "sts" in a and "get-caller-identity" in a:
    print("123456789012")
elif "list-stacks" in a:
    print("UPDATE_COMPLETE")
elif "describe-stacks" in a:
    q = a[a.index("--query") + 1]
    if q == "Stacks[0].Parameters":
        print(os.environ["TASK_PARAMETERS_JSON"])
    else:
        values = {"ServiceControlTableName": "project-s-live-service-control",
                  "ServiceControlTableArn": "service-arn", "UserDirectoryTableName": "project-s-live-user-directory",
                  "UserDirectoryTableArn": "directory-arn", "CountryLookupLayerArn": "country-layer",
                  "BossSeasonDomainLayerArn": "boss-layer", "ApiEndpoint": "https://example.invalid/live",
                  "GuestIdentityPoolId": "pool", "PlayerStateTableName": "project-s-live-player-state",
                  "GuestCrudApiId": "api"}
        print(next((v for k, v in values.items() if "'" + k + "'" in q), "None"))
elif "get-item" in a:
    print("HARD_MAINTENANCE")
elif "get-function-configuration" in a:
    print("28")
else:
    print("{}")
'''
        (self.bin / "aws").write_text(fake)
        for path in self.bin.iterdir():
            path.chmod(0o755)
        self.log = self.root / "calls.log"

    def run_deploy(self, extra=None, check_only=False):
        env = {k: v for k, v in os.environ.items() if not k.startswith("PROJECT_S_")}
        env.update({"PATH": f"{self.bin}:/usr/bin:/bin", "TASK_CALL_LOG": str(self.log),
                    "TASK_PARAMETERS_JSON": json.dumps([{"ParameterKey": k, "ParameterValue": v}
                        for k, (_, v) in LIVE.items()]), "PROJECT_S_ENVIRONMENT": "live",
                    "PROJECT_S_EXPECTED_ACCOUNT_ID": "123456789012", "PROJECT_S_CLOUDFORMATION_BUCKET": "fixture"})
        env.update(extra or {})
        args = ["bash", str(self.root / "Infrastructure/scripts/deploy_game_environment.sh")]
        if check_only:
            args.append("--check")
        return subprocess.run(args,
                              env=env, text=True, capture_output=True)

    def test_existing_live_deploy_does_not_pass_unrequested_flags_and_waits_for_deployed_timeout(self):
        result = self.run_deploy()
        self.assertEqual(result.returncode, 0, result.stderr)
        lines = self.log.read_text().splitlines()
        game = [json.loads(x[4:]) for x in lines if x.startswith("aws ") and '"deploy"' in x
                and '"project-s-live-guest-crud"' in x]
        self.assertEqual(len(game), 1)
        self.assertFalse(any(arg.split("=")[0] in LIVE for arg in game[0]))
        self.assertIn("sleep 38", lines)
        self.assertIn("sleep 60", lines)

    def test_unapproved_capability_change_stops_before_any_write(self):
        result = self.run_deploy({"PROJECT_S_LIVE_NO_ADS_CHECKOUT": "false"})
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("would change", result.stderr)
        lines = self.log.read_text().splitlines()
        self.assertFalse(any(line.startswith("child ") or '"deploy"' in line
                             or '"put-item"' in line for line in lines))

    def test_incomplete_candidate_bundle_stops_before_any_write(self):
        result = self.run_deploy({"PROJECT_S_CANDIDATE_DOMAIN_ZIP": "/missing/candidate.zip"})
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("candidate archive", result.stderr)
        lines = self.log.read_text().splitlines()
        self.assertFalse(any(line.startswith("child ") or '"deploy"' in line
                             or '"put-item"' in line for line in lines))

    def test_read_only_check_exits_before_maintenance_or_writes(self):
        result = self.run_deploy(check_only=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("Read-only live deployment preflight passed", result.stdout)
        lines = self.log.read_text().splitlines()
        self.assertFalse(any(line.startswith("child ") or '"deploy"' in line
                             or '"get-item"' in line or '"put-item"' in line for line in lines))

    def test_admin_capability_change_stops_before_packaging_or_aws_writes(self):
        scripts = self.root / "Infrastructure/scripts"
        (scripts / "deploy_dev_admin_portal.sh").write_bytes(
            (ROOT / "Infrastructure/scripts/deploy_dev_admin_portal.sh").read_bytes())
        admin_aws = r'''#!/usr/bin/python3
import json, os, sys
a = sys.argv[1:]
with open(os.environ["TASK_CALL_LOG"], "a") as f:
    f.write(json.dumps(a) + "\n")
if "get-caller-identity" in a:
    print("123456789012")
elif "describe-stacks" in a and "Stacks[0].StackStatus" in a:
    print("UPDATE_COMPLETE")
elif "describe-stacks" in a and "Stacks[0].Parameters" in a:
    print(os.environ["TASK_PARAMETERS_JSON"])
else:
    raise SystemExit("unexpected AWS call")
'''
        (self.bin / "aws").write_text(admin_aws)
        env = {k: v for k, v in os.environ.items() if not k.startswith("PROJECT_S_")}
        env.update({"PATH": f"{self.bin}:/usr/bin:/bin", "TASK_CALL_LOG": str(self.log),
                    "TASK_PARAMETERS_JSON": json.dumps([{"ParameterKey": k, "ParameterValue": v}
                        for k, (_, v) in ADMIN.items()]), "PROJECT_S_EXPECTED_ACCOUNT_ID": "123456789012",
                    "PROJECT_S_ENABLE_LIVE_MAIL": "true"})
        result = subprocess.run(["bash", str(scripts / "deploy_dev_admin_portal.sh")],
                                env=env, text=True, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("would change", result.stderr)
        self.assertFalse(any('"deploy"' in line or '"put-item"' in line or '"cp"' in line
                             for line in self.log.read_text().splitlines()))


if __name__ == "__main__":
    unittest.main()
