#!/bin/bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

root=$PWD
base="$root/Builds/TestFlight"
support="$base/Support"
bundle=com.ninedragonsgames.shootshoothero.dev
team=YDGXWNJW5L
environment=dev
application_identity=dev
profile_id=
distribution=testflight-internal-only
test_ads=true
flavor=${3:-dev-profile}
case "$flavor" in
    dev) ;;
    dev-profile)
        profile_id=ios-dev
        python3 Tools/BuildProfiles/profiles.py check "$profile_id"
        bundle=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" applicationId)
        team=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" appleTeamId)
        ;;
    live)
        # This path uploads an internal-only TestFlight build, never an App
        # Store release. It uses the official app identity and LIVE backend.
        base="$root/Builds/TestFlight/Live"
        support="$base/Support"
        profile_id=ios-live-testflight
        environment=live
        application_identity=production
        python3 Tools/BuildProfiles/profiles.py check "$profile_id"
        bundle=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" applicationId)
        team=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" appleTeamId)
        ;;
    refund-qa)
        # Isolated internal-only build for real Apple Sandbox refund testing.
        # Never promote this binary to the App Store or a release candidate.
        base="$root/Builds/TestFlight/RefundQA"
        support="$root/Builds/TestFlight/Live/Support"
        profile_id=ios-live-refund-qa
        environment=live
        application_identity=production
        python3 Tools/BuildProfiles/profiles.py check "$profile_id"
        bundle=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" applicationId)
        team=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" appleTeamId)
        ;;
    release)
        # This is an App Store-eligible candidate. TestFlight and App Review
        # must use the same uploaded build; do not mark it internal-only.
        base="$root/Builds/TestFlight/Release"
        support="$root/Builds/TestFlight/Live/Support"
        profile_id=ios-live
        environment=live
        application_identity=production
        distribution=app-store
        test_ads=false
        python3 Tools/BuildProfiles/profiles.py check "$profile_id"
        bundle=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" applicationId)
        team=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" appleTeamId)
        ;;
    *) printf 'iOS flavor must be dev, dev-profile, live, refund-qa or release.\n' >&2; exit 1 ;;
esac
workbook=outputs/01a1876c-2ca9-75b1-837a-8a1a69469226/ShopPrices.xlsx
localization_inputs=(
    Infrastructure/boss-season-domain/python/project_s_languages.json
    Infrastructure/boss-season-domain/python/project_s_localized_defaults.json
)
die() { printf '%s\n' "$*" >&2; exit 1; }

usage() {
    printf '%s\n' 'bash Tools/TestFlight/build.sh build <last App Store Connect build number> [dev|dev-profile|live|refund-qa|release]' \
        'bash Tools/TestFlight/build.sh archive <version-build> [dev|dev-profile|live|refund-qa|release]' \
        'bash Tools/TestFlight/build.sh upload <version-build> [dev|dev-profile|live|refund-qa|release]'
}

verify_refund_qa_plist() {
    python3 Tools/TestFlight/verify_refund_qa_plist.py "$1" "$profile_id"
}

verify_refund_qa_source() {
    [[ "$profile_id" == ios-live-refund-qa ]] || return 0
    [[ -s "$run/refund-qa-source.swift" && -s Tools/TestFlight/RefundQA/ProjectSRefundQA.swift ]] \
        && cmp -s "$run/refund-qa-source.swift" Tools/TestFlight/RefundQA/ProjectSRefundQA.swift \
        && cmp -s "$run/refund-qa-source.swift" "$xcode/Libraries/RefundQA/ProjectSRefundQA.swift" \
        || die "Refund QA native source changed or was not staged correctly; build a fresh candidate."
}

verify_release_ads() {
    [[ "$profile_id" == ios-live ]] || return 0
    [[ -f "$run/ios-live-ads.json" ]] && cmp -s ProjectSettings/ProjectSIosLiveAds.json "$run/ios-live-ads.json" \
        || die "The saved iOS LIVE ad settings changed after this build; build a fresh candidate."
    local expected_app expected_unit staged_app staged_unit
    expected_app=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["appId"])' "$run/ios-live-ads.json")
    expected_unit=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["rewardedAdUnitId"])' "$run/ios-live-ads.json")
    staged_app=$(python3 -c 'import sys; sys.path.insert(0,"Tools/BuildProfiles"); import profiles; from pathlib import Path; print(profiles.asset_value(Path(sys.argv[1]),"adMobIOSAppId"))' "$run/generated-GoogleMobileAdsSettings.asset")
    staged_unit=$(python3 -c 'import sys; sys.path.insert(0,"Tools/BuildProfiles"); import profiles; from pathlib import Path; print(profiles.asset_value(Path(sys.argv[1]),"iosAdUnitId"))' "$run/generated-RewardedAdSettings.asset")
    [[ "$staged_app" == "$expected_app" && "$staged_unit" == "$expected_unit" ]] \
        || die "The generated iOS LIVE ad settings do not match the saved production IDs."
    grep -Fq "[ProjectSIosAds] appId=$expected_app; rewardedAdUnitId=$expected_unit; production=true" "$run/unity.log" \
        || die "Unity did not confirm the production iOS ad settings."
}

verify_release_archive() {
    [[ "$profile_id" == ios-live ]] || return 0
    local app_path=$1 expected_app expected_unit
    [[ $(plutil -extract UIDeviceFamily json -o - "$app_path/Info.plist") == '[1]' ]] \
        || die "The App Store candidate must target iPhone only (UIDeviceFamily = [1])."
    expected_app=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["appId"])' "$run/ios-live-ads.json")
    expected_unit=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["rewardedAdUnitId"])' "$run/ios-live-ads.json")
    [[ $(plutil -extract GADApplicationIdentifier raw "$app_path/Info.plist") == "$expected_app" ]] \
        || die "The archived iOS app contains the wrong AdMob App ID."
    [[ -f "$app_path/Data/resources.assets" ]] \
        && LC_ALL=C grep -aFq "$expected_unit" "$app_path/Data/resources.assets" \
        && ! LC_ALL=C grep -aFq 'ca-app-pub-3940256099942544/1712485313' "$app_path/Data/resources.assets" \
        || die "The archived iOS resources do not contain the production rewarded unit."
}

select_run() {
    [[ $1 =~ ^([0-9]+\.[0-9]+\.[0-9]+)-([1-9][0-9]*)$ ]] || die "Expected version-build: $1"
    version=${BASH_REMATCH[1]} build=${BASH_REMATCH[2]}
    run="$base/$1"
    xcode="$run/Xcode"
    archive="$run/ProjectSDev.xcarchive"
}

archive_run() {
    grep -Fq '[ProjectSTestFlight] export=Succeeded; errors=0' "$run/unity.log" || die "Unity export is incomplete: $run"
    if [[ -n "$profile_id" ]]; then
        [[ -f "$run/mobile-build-profiles.json" ]] \
            && cmp -s ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json" \
            || die "The saved profile changed after this export; build a fresh archive."
        local development_build=false
        [[ "$environment" != dev ]] || development_build=true
        grep -Fq "[ProjectSTestFlight] profile=$profile_id; environment=$environment; applicationId=$bundle; developmentBuild=$development_build; backendEnabled=true; testAds=$test_ads" "$run/unity.log" \
            || die "Unity did not confirm the selected iOS profile."
        verify_release_ads
        verify_refund_qa_source
    fi
    [[ ! -e "$archive" ]] || die "Archive already exists: $archive"
    local project=(-project "$xcode/Unity-iPhone.xcodeproj")
    [[ -z "$profile_id" || -f "$xcode/Podfile" ]] \
        || die "The iOS TestFlight Podfile is missing; build a fresh Xcode export."
    if [[ -f "$xcode/Podfile" ]]; then
        [[ -f "$xcode/Podfile.lock" && -d "$xcode/Unity-iPhone.xcworkspace" ]] || die "CocoaPods integration is incomplete: $xcode"
        if [[ -n "$profile_id" ]]; then
            [[ -f "$run/pinned-Podfile.lock" ]] \
                && cmp -s "$run/pinned-Podfile.lock" "$xcode/Podfile.lock" \
                && cmp -s "$run/pinned-Podfile.lock" Tools/TestFlight/Podfile.lock \
                || die "The iOS TestFlight CocoaPods lock changed; review and intentionally update it before rebuilding."
        fi
        project=(-workspace "$xcode/Unity-iPhone.xcworkspace")
        # Xcode 27.2 rejects the GMA pods' generated 12.0 targets. The app uses 15.0.
        sed -i '' 's/IPHONEOS_DEPLOYMENT_TARGET = 12\.0;/IPHONEOS_DEPLOYMENT_TARGET = 15.0;/g' \
            "$xcode/Pods/Pods.xcodeproj/project.pbxproj"
    fi

    local iconset="$xcode/Unity-iPhone/Images.xcassets/AppIcon.appiconset"
    python3 - "$iconset" "$root/Assets/OriginSprite/Logo/ShootShootHero_Logo.png" <<'PY'
import json
import subprocess
import sys
from pathlib import Path

iconset, source = map(Path, sys.argv[1:])
catalog = iconset / "Contents.json"
data = json.loads(catalog.read_text())

def image_info(path):
    info = subprocess.check_output(["sips", "-g", "pixelWidth", "-g", "pixelHeight", "-g", "hasAlpha", path], text=True)
    return {line.strip().split(": ", 1)[0]: line.strip().split(": ", 1)[1]
            for line in info.splitlines() if ": " in line}

if not source.is_file():
    sys.exit(f"Missing approved distribution icon: {source}")
source_info = image_info(str(source))
if (source_info.get("pixelWidth") != source_info.get("pixelHeight") or
        source_info.get("hasAlpha") != "no"):
    sys.exit(f"Distribution icon must be square and opaque: {source}")

icon_name = "ShootShootHero-1024.png"
icon_path = iconset / icon_name
subprocess.check_call(["sips", "-s", "format", "png", "-z", "1024", "1024", str(source), "--out", str(icon_path)],
                      stdout=subprocess.DEVNULL)
icon_info = image_info(str(icon_path))
if (icon_info.get("pixelWidth") != "1024" or icon_info.get("pixelHeight") != "1024" or
        icon_info.get("hasAlpha") != "no"):
    sys.exit(f"Could not create an opaque 1024px distribution icon: {icon_path}")

data["images"] = [{"filename": icon_name, "idiom": "universal", "platform": "ios", "size": "1024x1024"}]
catalog.write_text(json.dumps(data, indent=2) + "\n")
PY

    local attempt
    attempt=$(mktemp -d "$run/archive.XXXXXX")
    printf 'Archive log: %s\n' "$attempt/xcode.log"
    xcodebuild archive "${project[@]}" -scheme Unity-iPhone -configuration Release \
        -destination 'generic/platform=iOS' -archivePath "$attempt/ProjectSDev.xcarchive" \
        -derivedDataPath "$run/DerivedData" -clonedSourcePackagesDirPath "$support/SwiftPackages" \
        -allowProvisioningUpdates DEVELOPMENT_TEAM="$team" CODE_SIGN_STYLE=Automatic > "$attempt/xcode.log" 2>&1
    mv "$attempt/ProjectSDev.xcarchive" "$archive"
    if [[ -n "$profile_id" ]]; then
        local properties="$archive/Info.plist" app_path app_plist
        [[ $(plutil -extract ApplicationProperties.CFBundleIdentifier raw "$properties") == "$bundle" &&
           $(plutil -extract ApplicationProperties.CFBundleShortVersionString raw "$properties") == "$version" &&
           $(plutil -extract ApplicationProperties.CFBundleVersion raw "$properties") == "$build" &&
           $(plutil -extract ApplicationProperties.Team raw "$properties") == "$team" ]] \
            || die "The archived iOS app does not match the saved profile."
        app_path="$archive/Products/$(plutil -extract ApplicationProperties.ApplicationPath raw "$properties")"
        app_plist="$app_path/Info.plist"
        if [[ "$environment" == live ]]; then
            [[ $(plutil -extract CFBundleDisplayName raw "$app_plist") == 'ShootShootHero' ]] \
                || die "The official iOS app display name is not ShootShootHero."
            python3 - "$app_path" <<'PY'
import pathlib, plistlib, sys
app = pathlib.Path(sys.argv[1])
for path in app.glob('*.lproj/InfoPlist.strings'):
    try:
        values = plistlib.loads(path.read_bytes())
    except Exception as error:
        raise SystemExit(f"Cannot verify localized app display name in {path}: {type(error).__name__}")
    name = values.get('CFBundleDisplayName')
    if name is not None and name != 'ShootShootHero':
        raise SystemExit(f"Localized app display name differs in {path}")
PY
        fi
        local expected_ad_app='ca-app-pub-3940256099942544~1458002511'
        if [[ "$profile_id" == ios-live ]]; then
            expected_ad_app=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))["appId"])' "$run/ios-live-ads.json")
        fi
        [[ $(plutil -extract GADApplicationIdentifier raw "$app_plist") == "$expected_ad_app" ]] \
            || die "The archived iOS ad App ID does not match its profile."
        verify_refund_qa_plist "$app_plist"
        codesign --verify --deep --strict "$app_path"
        verify_release_archive "$app_path"
    fi
    if [[ -f "$xcode/Podfile.lock" ]]; then cp -p "$xcode/Podfile.lock" "$run/"; fi
    local spm_lock
    spm_lock=$(find "$xcode" -name Package.resolved -print -quit)
    if [[ -n "$spm_lock" ]]; then cp -p "$spm_lock" "$run/"; fi
    printf 'Archive: %s\n' "$archive"
    if ! python3 Tools/BuildProfiles/archive_build.py TestFlight build "$run"; then
        printf '%s\n' 'Archive succeeded, but the Drive copy was not prepared. Keep local files and retry the Drive copy; do not rebuild.' >&2
        return 1
    fi
}

upload_run() {
    [[ ! -e "$run/uploaded.txt" ]] || die "Already uploaded: $run"
    if [[ -n "$profile_id" ]]; then
        [[ -f "$run/mobile-build-profiles.json" ]] \
            && cmp -s ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json" \
            || die "The saved profile changed after this archive; build a fresh archive."
        if [[ -n "$profile_id" ]]; then
            [[ -f "$run/pinned-Podfile.lock" ]] \
                && cmp -s "$run/pinned-Podfile.lock" "$xcode/Podfile.lock" \
                && cmp -s "$run/pinned-Podfile.lock" Tools/TestFlight/Podfile.lock \
                || die "The iOS TestFlight CocoaPods lock changed after this archive; build a fresh archive."
        fi
        verify_release_ads
        verify_refund_qa_source
    fi
    mkdir "$run/.uploading" || die "An upload may be active; check the log and App Store Connect before retrying."
    trap 'rmdir "$run/.uploading"' EXIT
    local props="$archive/Info.plist" app attempt
    [[ $(plutil -extract ApplicationProperties.CFBundleIdentifier raw "$props") == "$bundle" &&
       $(plutil -extract ApplicationProperties.CFBundleShortVersionString raw "$props") == "$version" &&
       $(plutil -extract ApplicationProperties.CFBundleVersion raw "$props") == "$build" &&
       $(plutil -extract ApplicationProperties.Team raw "$props") == "$team" ]] || die "Archive identity does not match $run"
    app="$archive/Products/$(plutil -extract ApplicationProperties.ApplicationPath raw "$props")"
    codesign --verify --deep --strict "$app"
    [[ -z "$profile_id" ]] || verify_refund_qa_plist "$app/Info.plist"
    verify_release_archive "$app"
    attempt=$(mktemp -d "$run/upload.XXXXXX")
    python3 Tools/TestFlight/export_options.py "$distribution" "$team" "$attempt/ExportOptions.plist"
    printf 'Upload log: %s\n' "$attempt/xcode.log"
    xcodebuild -exportArchive -archivePath "$archive" -exportOptionsPlist "$attempt/ExportOptions.plist" \
        -exportPath "$attempt/Delivery" -allowProvisioningUpdates > "$attempt/xcode.log" 2>&1
    grep -Fq '** EXPORT SUCCEEDED **' "$attempt/xcode.log" || die "Upload result needs checking in App Store Connect."
    printf '%s %s (%s) uploaded %s\n' "$bundle" "$version" "$build" "$(date -u '+%FT%TZ')" | tee "$run/uploaded.txt"
    if ! python3 Tools/BuildProfiles/archive_build.py TestFlight upload "$run"; then
        printf '%s\n' 'TestFlight upload succeeded, but the Drive copy is incomplete. Keep local files; do not upload this build again.' >&2
        return 1
    fi
    rmdir "$run/.uploading"
    trap - EXIT
    if ! python3 Tools/BuildProfiles/archive_finalize.py TestFlight "$run"; then
        printf '%s\n' 'TestFlight upload succeeded; Drive verification or local cleanup is pending. Do not upload this build again.' >&2
        return 1
    fi
}

case ${1:-} in
    build)
        [[ ${2:-} =~ ^(0|[1-9][0-9]{0,9})$ ]] || die "Check the last uploaded build number in App Store Connect first."
        previous=$2
        build=$(($(date -u +%s) - 1577836800))
        if (( build <= previous )); then build=$((previous + 1)); fi
        (( build <= 2147483647 )) || die "Build number exceeds Unity's supported range."
        if [[ -n "$profile_id" ]]; then
            version=$(python3 Tools/BuildProfiles/profiles.py field "$profile_id" version)
            [[ -z "${PROJECTS_APP_VERSION:-}" || "$PROJECTS_APP_VERSION" == "$version" ]] \
                || die "PROJECTS_APP_VERSION differs from the saved $profile_id version; update the profile intentionally."
            if [[ "$environment" == live ]]; then
                [[ "${PROJECTS_KEEP_TEST_TOOLS:-0}" != 1 ]] || die "The iOS LIVE profile cannot include test tools."
            fi
        else
            version=$(awk '$1 == "bundleVersion:" {print $2; exit}' ProjectSettings/ProjectSettings.asset)
        fi
        select_run "$version-$build"
        unity_version=$(awk '$1 == "m_EditorVersion:" {print $2; exit}' ProjectSettings/ProjectVersion.txt)
        unity_home="/Applications/Unity/Hub/Editor/$unity_version"
        unity="$unity_home/Unity.app/Contents/MacOS/Unity"
        [[ -x "$unity" && -d "$unity_home/PlaybackEngines/iOSSupport" ]] || die "Install Unity $unity_version with iOS Build Support."
        xcodebuild -version
        command -v pod >/dev/null || die "Install CocoaPods."
        [[ -s "$workbook" ]] || die "Missing build input: $workbook"
        for input in "${localization_inputs[@]}"; do
            [[ -s "$input" ]] || die "Missing build input: $input"
        done
        mkdir -p "$support" "$base"
        mkdir "$support/.building" || die "Another build is using the isolated Unity project; check the lock before clearing it."
        trap 'rmdir "$support/.building"' EXIT
        mkdir "$run"
        printf 'Run: %s\n' "$run"
        git rev-parse HEAD > "$run/source-head.txt"
        git status --short -- Assets Packages ProjectSettings Tools/TestFlight Tools/BuildProfiles "$workbook" "${localization_inputs[@]}" > "$run/source-status.txt"
        if [[ -n "$profile_id" ]]; then
            development_build=false
            [[ "$environment" != dev ]] || development_build=true
            ad_mode=test
            [[ "$test_ads" == true ]] || ad_mode=production
            printf 'version=%s\nbuild=%s\nbundle=%s\nenvironment=%s\nunityDevelopmentBuild=%s\nprofile=%s\ndistribution=%s\nads=%s\nascPreviousBuild=%s\n' \
                "$version" "$build" "$bundle" "$environment" "$development_build" "$profile_id" "$distribution" "$ad_mode" "$previous" > "$run/identity.txt"
            cp -p ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json"
            if [[ "$profile_id" == ios-live-refund-qa ]]; then
                [[ -s Tools/TestFlight/RefundQA/ProjectSRefundQA.swift ]] || die "The refund QA StoreKit source is missing."
                cp -p Tools/TestFlight/RefundQA/ProjectSRefundQA.swift "$run/refund-qa-source.swift"
                shasum -a 256 "$run/refund-qa-source.swift" > "$run/refund-qa-source.sha256"
            fi
            if [[ "$profile_id" == ios-live ]]; then
                cp -p ProjectSettings/ProjectSIosLiveAds.json "$run/ios-live-ads.json"
                shasum -a 256 "$run/ios-live-ads.json" > "$run/ios-live-ads.sha256"
            fi
            [[ -s Tools/TestFlight/Podfile.lock ]] || die "The pinned iOS TestFlight CocoaPods lock is missing."
            cp -p Tools/TestFlight/Podfile.lock "$run/pinned-Podfile.lock"
            shasum -a 256 "$run/mobile-build-profiles.json" > "$run/mobile-build-profiles.sha256"
            shasum -a 256 Assets/Resources/ProjectSBackendSettings.asset \
                Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset \
                Assets/Resources/RewardedAdSettings.asset > "$run/source-configuration.sha256"
        else
            printf 'version=%s\nbuild=%s\nbundle=%s\nenvironment=dev\nunityDevelopmentBuild=true\nascPreviousBuild=%s\n' \
                "$version" "$build" "$bundle" "$previous" > "$run/identity.txt"
        fi
        work="$support/UnityProject"
        for folder in Assets Packages ProjectSettings; do
            mkdir -p "$work/$folder"
            rsync -a --delete --exclude='/Editor/ProjectSTestFlightBatch.cs*' "$folder/" "$work/$folder/"
        done
        if [[ -n "$profile_id" ]]; then
            cmp -s ProjectSettings/ProjectSMobileBuildProfiles.json "$run/mobile-build-profiles.json" \
                && cmp -s "$work/ProjectSettings/ProjectSMobileBuildProfiles.json" "$run/mobile-build-profiles.json" \
                || die "The saved mobile profile changed while preparing the isolated build."
            if [[ "$profile_id" == ios-live ]]; then
                cmp -s ProjectSettings/ProjectSIosLiveAds.json "$run/ios-live-ads.json" \
                    && cmp -s "$work/ProjectSettings/ProjectSIosLiveAds.json" "$run/ios-live-ads.json" \
                    || die "The saved iOS LIVE ad settings changed while preparing the build."
            fi
        fi
        mkdir -p "$work/$(dirname "$workbook")"
        cp -p "$workbook" "$work/$workbook"
        # The localization preflight verifies these generated server contracts against the client tables.
        for input in "${localization_inputs[@]}"; do
            mkdir -p "$work/$(dirname "$input")"
            cp -p "$input" "$work/$input"
        done
        cp -p "${localization_inputs[@]}" "$run/"
        cp Tools/TestFlight/ProjectSTestFlightBatch.cs "$work/Assets/Editor/"
        if [[ "$profile_id" == ios-live-refund-qa ]]; then
            cmp -s Tools/TestFlight/RefundQA/ProjectSRefundQA.swift "$run/refund-qa-source.swift" \
                || die "The refund QA StoreKit source changed while preparing the build."
            mkdir -p "$work/Tools/TestFlight/RefundQA"
            cp -p "$run/refund-qa-source.swift" "$work/Tools/TestFlight/RefundQA/ProjectSRefundQA.swift"
        fi
        if [[ -n "$profile_id" ]]; then
            mkdir -p "$work/Tools/TestFlight"
            cp -p "$run/pinned-Podfile.lock" "$work/Tools/TestFlight/Podfile.lock"
        fi
        PROJECTS_ENVIRONMENT="$environment" PROJECTS_APPLICATION_IDENTITY="$application_identity" \
            PROJECTS_APP_VERSION="$version" PROJECTS_BUILD_NUMBER="$build" \
            PROJECTS_BUILD_PROFILE="$profile_id" PROJECTS_IOS_APPLICATION_ID="$bundle" \
            PROJECTS_TESTFLIGHT_XCODE_PATH="$xcode" CP_HOME_DIR="$support/CocoaPods" \
            "$unity" -batchmode -quit -projectPath "$work" -buildTarget iOS \
            -executeMethod ProjectSTestFlightBatch.Export -logFile "$run/unity.log"
        if [[ "$profile_id" == ios-live ]]; then
            cp -p "$work/Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset" "$run/generated-GoogleMobileAdsSettings.asset"
            cp -p "$work/Assets/Resources/RewardedAdSettings.asset" "$run/generated-RewardedAdSettings.asset"
        fi
        archive_run
        ;;
    archive) select_run "${2:-}"; archive_run ;;
    upload) select_run "${2:-}"; upload_run ;;
    -h|--help) usage ;;
    *) usage >&2; exit 2 ;;
esac
