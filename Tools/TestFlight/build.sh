#!/bin/bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

root=$PWD
base="$root/Builds/TestFlight"
support="$base/Support"
bundle=com.ninedragonsgames.shootshoothero.dev
team=YDGXWNJW5L
workbook=outputs/01a1876c-2ca9-75b1-837a-8a1a69469226/ShopPrices.xlsx
localization_inputs=(
    Infrastructure/boss-season-domain/python/project_s_languages.json
    Infrastructure/boss-season-domain/python/project_s_localized_defaults.json
)
die() { printf '%s\n' "$*" >&2; exit 1; }

usage() {
    printf '%s\n' 'bash Tools/TestFlight/build.sh build <last App Store Connect build number>' \
        'bash Tools/TestFlight/build.sh archive <version-build>' \
        'bash Tools/TestFlight/build.sh upload <version-build>'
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
    [[ ! -e "$archive" ]] || die "Archive already exists: $archive"
    local project=(-project "$xcode/Unity-iPhone.xcodeproj")
    if [[ -f "$xcode/Podfile" ]]; then
        [[ -f "$xcode/Podfile.lock" && -d "$xcode/Unity-iPhone.xcworkspace" ]] || die "CocoaPods integration is incomplete: $xcode"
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
    if [[ -f "$xcode/Podfile.lock" ]]; then cp -p "$xcode/Podfile.lock" "$run/"; fi
    local spm_lock
    spm_lock=$(find "$xcode" -name Package.resolved -print -quit)
    if [[ -n "$spm_lock" ]]; then cp -p "$spm_lock" "$run/"; fi
    printf 'Archive: %s\n' "$archive"
}

upload_run() {
    [[ ! -e "$run/uploaded.txt" ]] || die "Already uploaded: $run"
    mkdir "$run/.uploading" || die "An upload may be active; check the log and App Store Connect before retrying."
    trap 'rmdir "$run/.uploading"' EXIT
    local props="$archive/Info.plist" app attempt
    [[ $(plutil -extract ApplicationProperties.CFBundleIdentifier raw "$props") == "$bundle" &&
       $(plutil -extract ApplicationProperties.CFBundleShortVersionString raw "$props") == "$version" &&
       $(plutil -extract ApplicationProperties.CFBundleVersion raw "$props") == "$build" &&
       $(plutil -extract ApplicationProperties.Team raw "$props") == "$team" ]] || die "Archive identity does not match $run"
    app="$archive/Products/$(plutil -extract ApplicationProperties.ApplicationPath raw "$props")"
    codesign --verify --deep --strict "$app"
    attempt=$(mktemp -d "$run/upload.XXXXXX")
    cat > "$attempt/ExportOptions.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>destination</key><string>upload</string>
<key>method</key><string>app-store-connect</string>
<key>signingStyle</key><string>automatic</string>
<key>teamID</key><string>$team</string>
<key>manageAppVersionAndBuildNumber</key><false/>
<key>testFlightInternalTestingOnly</key><true/>
<key>uploadSymbols</key><true/>
</dict></plist>
PLIST
    printf 'Upload log: %s\n' "$attempt/xcode.log"
    xcodebuild -exportArchive -archivePath "$archive" -exportOptionsPlist "$attempt/ExportOptions.plist" \
        -exportPath "$attempt/Delivery" -allowProvisioningUpdates > "$attempt/xcode.log" 2>&1
    grep -Fq '** EXPORT SUCCEEDED **' "$attempt/xcode.log" || die "Upload result needs checking in App Store Connect."
    printf '%s %s (%s) uploaded %s\n' "$bundle" "$version" "$build" "$(date -u '+%FT%TZ')" | tee "$run/uploaded.txt"
}

case ${1:-} in
    build)
        [[ ${2:-} =~ ^(0|[1-9][0-9]{0,9})$ ]] || die "Check the last uploaded build number in App Store Connect first."
        previous=$2
        build=$(($(date -u +%s) - 1577836800))
        if (( build <= previous )); then build=$((previous + 1)); fi
        (( build <= 2147483647 )) || die "Build number exceeds Unity's supported range."
        version=$(awk '$1 == "bundleVersion:" {print $2; exit}' ProjectSettings/ProjectSettings.asset)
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
        mkdir -p "$support"
        mkdir "$support/.building" || die "Another build is using the isolated Unity project; check the lock before clearing it."
        trap 'rmdir "$support/.building"' EXIT
        mkdir "$run"
        printf 'Run: %s\n' "$run"
        git rev-parse HEAD > "$run/source-head.txt"
        git status --short -- Assets Packages ProjectSettings "$workbook" "${localization_inputs[@]}" > "$run/source-status.txt"
        printf 'version=%s\nbuild=%s\nbundle=%s\nenvironment=dev\nunityDevelopmentBuild=true\nascPreviousBuild=%s\n' \
            "$version" "$build" "$bundle" "$previous" > "$run/identity.txt"
        work="$support/UnityProject"
        for folder in Assets Packages ProjectSettings; do
            mkdir -p "$work/$folder"
            rsync -a --delete --exclude='/Editor/ProjectSTestFlightBatch.cs*' "$folder/" "$work/$folder/"
        done
        mkdir -p "$work/$(dirname "$workbook")"
        cp -p "$workbook" "$work/$workbook"
        # The localization preflight verifies these generated server contracts against the client tables.
        for input in "${localization_inputs[@]}"; do
            mkdir -p "$work/$(dirname "$input")"
            cp -p "$input" "$work/$input"
        done
        cp -p "${localization_inputs[@]}" "$run/"
        cp Tools/TestFlight/ProjectSTestFlightBatch.cs "$work/Assets/Editor/"
        PROJECTS_ENVIRONMENT=dev PROJECTS_APP_VERSION="$version" PROJECTS_BUILD_NUMBER="$build" \
            PROJECTS_TESTFLIGHT_XCODE_PATH="$xcode" CP_HOME_DIR="$support/CocoaPods" \
            "$unity" -batchmode -quit -projectPath "$work" -buildTarget iOS \
            -executeMethod ProjectSTestFlightBatch.Export -logFile "$run/unity.log"
        archive_run
        ;;
    archive) select_run "${2:-}"; archive_run ;;
    upload) select_run "${2:-}"; upload_run ;;
    -h|--help) usage ;;
    *) usage >&2; exit 2 ;;
esac
