#!/usr/bin/env bash
set -euo pipefail
umask 077
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

root=$PWD
base="$root/Builds/GooglePlay"
support="$base/Support"
work="$support/UnityProject"
dev_package=com.ninedragonsgames.shootshoothero.dev
production_package=com.komopirates.shootshoothero
key_alias=shootshoothero-dev-upload
keychain_service='ProjectS Google Play Upload'
keystore="$base/keys/upload-key.p12"
workbook=outputs/01a1876c-2ca9-75b1-837a-8a1a69469226/ShopPrices.xlsx
localization_inputs=(
    Infrastructure/boss-season-domain/python/project_s_languages.json
    Infrastructure/boss-season-domain/python/project_s_localized_defaults.json
)

die() { printf '%s\n' "$*" >&2; exit 1; }

[[ $# -ge 1 && $# -le 2 && ${1:-} =~ ^(0|[1-9][0-9]{0,9})$ ]] \
    || die "Usage: bash Tools/GooglePlay/build.sh <last uploaded Play version code; 0 for first release> [dev|closed-test|production-live]"
previous=$1
flavor=${2:-dev}
profile_id=
case $flavor in
    dev)
        profile_id=android-dev
        package=$dev_package
        environment=dev
        application_identity=dev
        closed_test_backend=true
        ;;
    closed-test)
        package=$production_package
        environment=dev
        application_identity=production
        closed_test_backend=true
        ;;
    production-live)
        profile_id=android-live
        package=$production_package
        environment=live
        application_identity=production
        closed_test_backend=false
        ;;
    *)
        die "Build flavor must be dev, closed-test, or production-live."
        ;;
esac
if [[ -n "$profile_id" ]]; then
    profile_tool=Tools/BuildProfiles/profiles.py
    python3 "$profile_tool" check "$profile_id"
    profile_package=$(python3 "$profile_tool" field "$profile_id" applicationId)
    profile_environment=$(python3 "$profile_tool" field "$profile_id" environment)
    profile_identity=$(python3 "$profile_tool" field "$profile_id" applicationIdentity)
    profile_flavor=$(python3 "$profile_tool" field "$profile_id" flavor)
    profile_version=$(python3 "$profile_tool" field "$profile_id" version)
    [[ "$package" == "$profile_package" && "$environment" == "$profile_environment" \
       && "$application_identity" == "$profile_identity" && "$flavor" == "$profile_flavor" ]] \
        || die "The saved profile does not match the selected Android build."
    [[ -z "${PROJECTS_APP_VERSION:-}" || "$PROJECTS_APP_VERSION" == "$profile_version" ]] \
        || die "PROJECTS_APP_VERSION differs from the saved $profile_id version; update the profile intentionally."
    [[ "$profile_id" != android-live || "${PROJECTS_KEEP_TEST_TOOLS:-0}" != 1 ]] \
        || die "The Android LIVE profile cannot include in-game test tools."
fi
if [[ "$environment" == dev ]]; then
    # Do not inherit the live audience when a shell previously built LIVE.
    # The iOS and Android development clients use the same dev Web audience.
    PROJECTS_GOOGLE_WEB_CLIENT_ID="${PROJECT_S_DEV_GOOGLE_WEB_CLIENT_ID:-}"
    if [[ -f ProjectSettings/ProjectSGoogleOAuth.json ]]; then
        saved_dev_audience="$(python3 -c 'import json; print(json.load(open("ProjectSettings/ProjectSGoogleOAuth.json")).get("webClientId", ""))')"
        [[ -z "$PROJECTS_GOOGLE_WEB_CLIENT_ID" || "$PROJECTS_GOOGLE_WEB_CLIENT_ID" == "$saved_dev_audience" ]] \
            || die "The DEV OAuth audience differs from the saved DEV configuration."
        PROJECTS_GOOGLE_WEB_CLIENT_ID="$saved_dev_audience"
    fi
elif [[ -f ProjectSettings/ProjectSLiveGoogleOAuth.json ]]; then
    # A Web OAuth client ID is public configuration, not the client secret.
    # Once verified, keep it here instead of re-entering it for every build.
    saved_live_audience="$(python3 -c 'import json; print(json.load(open("ProjectSettings/ProjectSLiveGoogleOAuth.json")).get("webClientId", ""))')"
    [[ -z "${PROJECTS_GOOGLE_WEB_CLIENT_ID:-}" || "$PROJECTS_GOOGLE_WEB_CLIENT_ID" == "$saved_live_audience" ]] \
        || die "The LIVE OAuth audience differs from the saved LIVE configuration."
    PROJECTS_GOOGLE_WEB_CLIENT_ID="$saved_live_audience"
fi
[[ -n "${PROJECTS_GOOGLE_WEB_CLIENT_ID:-}" ]] \
    || die "Set the $environment server's Web OAuth audience before building (PROJECT_S_DEV_GOOGLE_WEB_CLIENT_ID for dev; PROJECTS_GOOGLE_WEB_CLIENT_ID for live)."
[[ "$PROJECTS_GOOGLE_WEB_CLIENT_ID" =~ ^[0-9]+-[A-Za-z0-9_-]+\.apps\.googleusercontent\.com$ ]] \
    || die "The selected Web OAuth client ID is invalid."
export PROJECTS_GOOGLE_WEB_CLIENT_ID
play_max_version_code=2100000000
(( previous < play_max_version_code )) \
    || die "The previous Play version code has reached Google Play's maximum of $play_max_version_code."
build=$((previous + 1))
(( build <= play_max_version_code )) \
    || die "Generated version code exceeds Google Play's maximum of $play_max_version_code."

if [[ -n "$profile_id" ]]; then
    version=$profile_version
else
    version=${PROJECTS_APP_VERSION:-$(awk '$1 == "bundleVersion:" {print $2; exit}' ProjectSettings/ProjectSettings.asset)}
fi
[[ $version =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || die "Set PROJECTS_APP_VERSION to Major.Minor.Patch."
run="$base/$version-$build"
if [[ -e "$run" ]]; then
    attempt=2
    while [[ -e "$base/$version-$build-attempt-$attempt" ]]; do
        attempt=$((attempt + 1))
    done
    run="$base/$version-$build-attempt-$attempt"
fi
if [[ "$flavor" == dev ]]; then
    aab="$run/ShootShootHeroDev.aab"
else
    aab="$run/ShootShootHero.aab"
fi
burst_mode=enabled
case ${PROJECTS_GOOGLEPLAY_DISABLE_BURST:-0} in
    0) ;;
    1)
        burst_mode=disabled
        ;;
    *) die "PROJECTS_GOOGLEPLAY_DISABLE_BURST must be 0 or 1." ;;
esac

unity_version=$(awk '$1 == "m_EditorVersion:" {print $2; exit}' ProjectSettings/ProjectVersion.txt)
unity_home="/Applications/Unity/Hub/Editor/$unity_version"
unity="$unity_home/Unity.app/Contents/MacOS/Unity"
sdk="$unity_home/PlaybackEngines/AndroidPlayer/SDK"
[[ -x "$unity" && -d "$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK" ]] \
    || die "Install Unity $unity_version with Android Build Support."
[[ -d "$sdk/platforms/android-36" ]] || die "Install Android SDK Platform 36 for Unity $unity_version."
command -v rsync >/dev/null || die "Install rsync."
command -v security >/dev/null || die "macOS Keychain access is unavailable."
command -v zip >/dev/null || die "Install the zip utility."
[[ -s "$workbook" ]] || die "Missing build input: $workbook"
for input in "${localization_inputs[@]}"; do
    [[ -s "$input" ]] || die "Missing build input: $input"
done

[[ -s "$keystore" ]] || die "Missing Android upload keystore: $keystore"
keystore_password=$(security find-generic-password -s "$keychain_service" -a "$key_alias" -w 2>/dev/null) || {
    if [[ -t 0 ]]; then
        printf 'Upload-key password for %s (input hidden): ' "$key_alias" >&2
        IFS= read -r -s keystore_password || die "Could not read the upload-key password."
        printf '\n' >&2
    else
        die "The upload-key password is stored in Apple Passwords and is not available to the Keychain CLI; run this build from an interactive terminal to enter it securely."
    fi
}
[[ -n "$keystore_password" ]] || die "The Keychain upload-key password is empty."

mkdir -p "$support"
mkdir "$support/.building" 2>/dev/null || die "Another isolated Unity build is active: $support/.building"
gradle_launcher="$work/Library/Bee/Android/Prj/IL2CPP/Gradle/launcher/build.gradle"
cleanup() {
    local status=$?
    trap - EXIT
    if [[ -f "$gradle_launcher" ]]; then
        python3 - "$gradle_launcher" <<'PY' >/dev/null 2>&1 || true
import pathlib, re, sys
path = pathlib.Path(sys.argv[1])
text = path.read_text()
text = re.sub(r"(?m)^(\s*(?:storePassword|keyPassword)\s+)['\"][^'\"]*['\"](\s*)$", r"\1''\2", text)
path.write_text(text)
PY
        chmod 600 "$gradle_launcher" 2>/dev/null || true
    fi
    rmdir "$support/.building" 2>/dev/null || true
    exit "$status"
}
trap cleanup EXIT
[[ ! -e "$run" ]] || die "Build output already exists: $run"
mkdir -p "$run"

git rev-parse HEAD > "$run/source-head.txt"
git status --short -- Assets Packages ProjectSettings Tools/GooglePlay Tools/BuildProfiles "$workbook" "${localization_inputs[@]}" \
    > "$run/source-status.txt"
printf 'version=%s\nversionCode=%s\npackage=%s\nenvironment=%s\napplicationIdentity=%s\nbuildFlavor=%s\nbuildType=release\nunityDevelopmentBuild=false\nclosedTestBackend=%s\nburstCompilation=%s\npreviousPlayVersionCode=%s\n' \
    "$version" "$build" "$package" "$environment" "$application_identity" "$flavor" \
    "$closed_test_backend" "$burst_mode" "$previous" > "$run/identity.txt"
if [[ -n "$profile_id" ]]; then
    cp -p ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json"
    printf 'profile=%s\n' "$profile_id" >> "$run/identity.txt"
    shasum -a 256 "$run/mobile-build-profiles.json" > "$run/mobile-build-profiles.sha256"
    oauth_file=ProjectSettings/ProjectSGoogleOAuth.json
    [[ "$environment" != live ]] || oauth_file=ProjectSettings/ProjectSLiveGoogleOAuth.json
    shasum -a 256 Assets/Resources/ProjectSBackendSettings.asset \
        Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset \
        Assets/Resources/RewardedAdSettings.asset "$oauth_file" > "$run/source-configuration.sha256"
    if [[ "$profile_id" == android-live ]]; then
        cp -p ProjectSettings/ProjectSAndroidLiveAds.json "$run/android-live-ads.json"
        shasum -a 256 "$run/android-live-ads.json" > "$run/android-live-ads.sha256"
    fi
fi

run_unity_build() {
    PROJECTS_ENVIRONMENT="$environment" \
    PROJECTS_APPLICATION_IDENTITY="$application_identity" \
    PROJECTS_BUILD_PROFILE="$profile_id" \
    PROJECTS_GOOGLEPLAY_BUILD_FLAVOR="$flavor" \
    PROJECTS_GOOGLE_WEB_CLIENT_ID="${PROJECTS_GOOGLE_WEB_CLIENT_ID:-}" \
    PROJECTS_APP_VERSION="$version" \
    PROJECTS_BUILD_NUMBER="$build" \
    PROJECTS_GOOGLEPLAY_AAB_PATH="$aab" \
        "$unity" -batchmode -quit -projectPath "$work" -buildTarget Android "$@" \
            -executeMethod ProjectSGooglePlayBatch.Build -logFile "$run/unity.log"
}

for folder in Assets Packages ProjectSettings; do
    mkdir -p "$work/$folder"
    rsync -a --delete "$folder/" "$work/$folder/"
done
if [[ -n "$profile_id" ]]; then
    cmp -s ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json" \
        && cmp -s "$work/ProjectSettings/ProjectSMobileBuildProfiles.json" "$run/mobile-build-profiles.json" \
        || die "The saved mobile profile changed while preparing the isolated build."
    if [[ "$profile_id" == android-live ]]; then
        cmp -s ProjectSettings/ProjectSAndroidLiveAds.json "$run/android-live-ads.json" \
            && cmp -s "$work/ProjectSettings/ProjectSAndroidLiveAds.json" "$run/android-live-ads.json" \
            || die "Android LIVE ad settings changed while preparing the build."
    fi
fi
for input in "$workbook" "${localization_inputs[@]}"; do
    mkdir -p "$work/$(dirname "$input")"
    cp -p "$input" "$work/$input"
done
cp -p Tools/GooglePlay/ProjectSGooglePlayBatch.cs "$work/Assets/Editor/"
mkdir -p "$work/Tools/AndroidGoogleAuth"
rsync -a --delete Tools/AndroidGoogleAuth/ "$work/Tools/AndroidGoogleAuth/"

printf 'Build output: %s\n' "$aab"
if [[ "$burst_mode" == disabled ]]; then
    run_unity_build --burst-disable-compilation
else
    run_unity_build
fi
if [[ -n "$profile_id" ]]; then
    cmp -s ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json" \
        && cmp -s "$work/ProjectSettings/ProjectSMobileBuildProfiles.json" "$run/mobile-build-profiles.json" \
        || die "The saved mobile profile changed during the build."
    if [[ "$profile_id" == android-live ]]; then
        cmp -s ProjectSettings/ProjectSAndroidLiveAds.json "$run/android-live-ads.json" \
            && cmp -s "$work/ProjectSettings/ProjectSAndroidLiveAds.json" "$run/android-live-ads.json" \
            || die "Android LIVE ad settings changed during the build."
        python3 Tools/BuildProfiles/profiles.py check android-live
        python3 - "$work" <<'PY'
import sys
from pathlib import Path
sys.path.insert(0, "Tools/BuildProfiles")
import profiles
root = Path(sys.argv[1])
profile = profiles.load_profiles(root / "ProjectSettings/ProjectSMobileBuildProfiles.json")["android-live"]
profiles.validate_project(profile, root)
PY
    fi
fi

expected_google_auth=true
grep -F "[ProjectSGooglePlay] export=Succeeded; errors=0; package=$package; version=$version; versionCode=$build; targetApi=36; closedTestBackend=$closed_test_backend; " \
    "$run/unity.log" | grep -Fq "googleAuth=$expected_google_auth; output=" \
    && grep -Fq "; output=$aab" "$run/unity.log" || die "Unity did not confirm a successful API 36 AAB build; inspect $run/unity.log"
if [[ "$environment" == dev ]]; then
    grep -Fq '[ProjectSGooglePlay] development Android test ad IDs configured' "$run/unity.log" \
        || die "Unity did not confirm the DEV test ad configuration; inspect $run/unity.log."
fi
[[ -s "$aab" ]] || die "AAB is missing or empty: $aab"
keytool="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool"
jarsigner="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/jarsigner"
jar="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/jar"
if [[ "$flavor" == dev ]]; then
    unsigned_candidate="$run/ShootShootHeroDev.unsigned.aab"
else
    unsigned_candidate="$run/ShootShootHero.unsigned.aab"
fi
cp -p "$aab" "$unsigned_candidate"
signature_entries=$("$jar" tf "$unsigned_candidate" | grep -E \
    '^META-INF/[^/]+\.(SF|RSA|DSA|EC)$|^META-INF/MANIFEST\.MF$' || true)
if [[ -n "$signature_entries" ]]; then
    zip -d "$unsigned_candidate" 'META-INF/MANIFEST.MF' 'META-INF/*.SF' \
        'META-INF/*.RSA' 'META-INF/*.DSA' 'META-INF/*.EC' >/dev/null \
        || die "Could not remove Unity's generated AAB signature."
fi
env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD="$keystore_password" \
    PROJECTS_ANDROID_UPLOAD_KEY_PASSWORD="$keystore_password" \
    "$jarsigner" -keystore "$keystore" -storetype PKCS12 \
        -storepass:env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD \
        -keypass:env PROJECTS_ANDROID_UPLOAD_KEY_PASSWORD \
        "$unsigned_candidate" "$key_alias" >/dev/null
mv -f "$unsigned_candidate" "$aab"
verify_output=$("$jarsigner" -verify "$aab" 2>&1 || true)
[[ "$verify_output" == *"jar verified."* ]] || die "AAB is not signed; inspect $run/unity.log."
certificate="$run/upload-certificate.pem"
env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD="$keystore_password" \
    "$keytool" -exportcert -rfc -keystore "$keystore" -storetype PKCS12 \
        -alias "$key_alias" -storepass:env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD \
        -file "$certificate" >/dev/null 2>&1
expected_fingerprint=$("$keytool" -printcert -file "$certificate" | awk '/SHA256:/ {gsub(":", "", $2); print $2; exit}')
actual_fingerprint=$("$keytool" -printcert -jarfile "$aab" | awk '/SHA256:/ {gsub(":", "", $2); print $2; exit}')
[[ -n "$expected_fingerprint" && "$actual_fingerprint" == "$expected_fingerprint" ]] \
    || die "AAB signer does not match the configured upload key."
if [[ -n "$profile_id" ]]; then
    java="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/java"
    bundletool="$unity_home/PlaybackEngines/AndroidPlayer/Tools/bundletool-all-1.17.2.jar"
    python3 Tools/BuildProfiles/verify_android.py "$profile_id" "$aab" "$build" "$java" "$bundletool" \
        || die "The signed AAB did not pass saved-profile verification."
    shasum -a 256 "$aab" > "$run/aab.sha256"
fi
[[ -s "$run/aab.sha256" ]] || shasum -a 256 "$aab" > "$run/aab.sha256"
unset keystore_password
printf 'AAB created: %s\n' "$aab"
if ! python3 Tools/BuildProfiles/archive_build.py GooglePlay build "$run"; then
    die 'AAB created, but the Drive copy is incomplete. Keep local files and retry the Drive copy; do not rebuild.'
fi
if ! python3 Tools/BuildProfiles/archive_finalize.py GooglePlay "$run"; then
    die 'AAB created; Drive verification or local cleanup is pending. The AAB is retained for Google Play.'
fi
