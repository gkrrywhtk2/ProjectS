#!/usr/bin/env bash
set -euo pipefail
umask 077
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

root=$PWD
base="$root/Builds/GooglePlay"
dev_package=com.ninedragonsgames.shootshoothero.dev
key_alias=shootshoothero-dev-upload
keychain_service='ProjectS Google Play Upload'
keystore="$base/keys/upload-key.p12"

die() { printf '%s\n' "$*" >&2; exit 1; }

[[ $# -eq 1 ]] || die "Usage: bash Tools/GooglePlay/sign-existing-dev-aab.sh <built ShootShootHeroDev.aab>"
input=$1
if [[ "$input" = /* ]]; then
    run=$(cd "$(dirname "$input")" && pwd) || die "AAB directory does not exist: $input"
else
    run=$(cd "$(dirname "$root/$input")" && pwd) || die "AAB directory does not exist: $input"
fi
aab="$run/$(basename "$input")"
case "$aab" in
    "$base"/*/ShootShootHeroDev.aab) ;;
    *) die "Only a Google Play dev AAB under $base can be signed by this recovery script." ;;
esac
[[ -s "$aab" ]] || die "Missing or empty AAB: $aab"
identity="$run/identity.txt"
log="$run/unity.log"
[[ -s "$identity" && -s "$log" ]] || die "Build identity or Unity log is missing beside the AAB."
for expected in \
    "package=$dev_package" \
    "environment=dev" \
    "applicationIdentity=dev" \
    "buildFlavor=dev" \
    "buildType=release" \
    "unityDevelopmentBuild=false" \
    "closedTestBackend=true"; do
    grep -Fxq "$expected" "$identity" || die "Build metadata does not match this dev signing flow: $expected"
done
version=$(awk -F= '$1 == "version" {print $2; exit}' "$identity")
build=$(awk -F= '$1 == "versionCode" {print $2; exit}' "$identity")
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ && "$build" =~ ^[1-9][0-9]*$ ]] \
    || die "Build identity contains an invalid version or version code."
grep -Fq "[ProjectSGooglePlay] export=Succeeded; errors=0; package=$dev_package; version=$version; versionCode=$build; targetApi=36; closedTestBackend=" "$log" \
    || die "Unity did not report a successful API 36 build for the expected dev app."
grep -Fq "output=$aab" "$log" || die "The Unity success log does not point to this AAB."

unity_version=$(awk '$1 == "m_EditorVersion:" {print $2; exit}' ProjectSettings/ProjectVersion.txt)
unity_home="/Applications/Unity/Hub/Editor/$unity_version"
keytool="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool"
jarsigner="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/jarsigner"
jar="$unity_home/PlaybackEngines/AndroidPlayer/OpenJDK/bin/jar"
for tool in "$keytool" "$jarsigner" "$jar"; do
    [[ -x "$tool" ]] || die "Unity Android signing tool is missing: $tool"
done
[[ -s "$keystore" ]] || die "Missing Android upload keystore: $keystore"
command -v security >/dev/null || die "macOS Keychain access is unavailable."
command -v zip >/dev/null || die "The zip utility is unavailable."

keystore_password=$(security find-generic-password -s "$keychain_service" -a "$key_alias" -w 2>/dev/null) || {
    if [[ -t 0 ]]; then
        printf 'Upload-key password for %s (input hidden): ' "$key_alias" >&2
        IFS= read -r -s keystore_password || die "Could not read the upload-key password."
        printf '\n' >&2
    else
        die "Run this command from an interactive terminal to enter the upload-key password securely."
    fi
}
[[ -n "$keystore_password" ]] || die "The Keychain upload-key password is empty."

unsigned_candidate=$(mktemp "$run/ShootShootHeroDev.signing.XXXXXX") \
    || die "Could not create a temporary signing file beside the AAB."
cleanup() {
    local status=$?
    trap - EXIT
    unset keystore_password
    [[ ! -e "$unsigned_candidate" ]] || rm -f "$unsigned_candidate"
    exit "$status"
}
trap cleanup EXIT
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
verify_output=$("$jarsigner" -verify "$unsigned_candidate" 2>&1 || true)
[[ "$verify_output" == *"jar verified."* ]] || die "AAB is not signed; keep the original and inspect the Unity log."
certificate="$run/upload-certificate.pem"
env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD="$keystore_password" \
    "$keytool" -exportcert -rfc -keystore "$keystore" -storetype PKCS12 \
        -alias "$key_alias" -storepass:env PROJECTS_ANDROID_UPLOAD_KEYSTORE_PASSWORD \
        -file "$certificate" >/dev/null 2>&1
expected_fingerprint=$("$keytool" -printcert -file "$certificate" | awk '/SHA256:/ {gsub(":", "", $2); print $2; exit}')
actual_fingerprint=$("$keytool" -printcert -jarfile "$unsigned_candidate" | awk '/SHA256:/ {gsub(":", "", $2); print $2; exit}')
[[ -n "$expected_fingerprint" && "$actual_fingerprint" == "$expected_fingerprint" ]] \
    || die "AAB signer does not match the configured upload key."
mv -f "$unsigned_candidate" "$aab"
chmod 600 "$aab"
unset keystore_password
printf 'Signed dev AAB ready: %s\n' "$aab"
