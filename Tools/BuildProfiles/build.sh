#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/../.."

usage() {
    printf '%s\n' \
        'bash Tools/BuildProfiles/build.sh list' \
        'bash Tools/BuildProfiles/build.sh check <android-dev|android-live|ios-dev|ios-live|ios-live-testflight|ios-live-refund-qa>' \
        'bash Tools/BuildProfiles/build.sh <android-dev|android-live|ios-dev|ios-live|ios-live-testflight|ios-live-refund-qa> <last uploaded build number>'
}

case "${1:-}" in
    list)
        [[ $# == 1 ]] || { usage >&2; exit 2; }
        exec python3 Tools/BuildProfiles/profiles.py list
        ;;
    check)
        [[ $# == 2 ]] || { usage >&2; exit 2; }
        exec python3 Tools/BuildProfiles/profiles.py check "$2"
        ;;
    android-dev|android-live|ios-dev|ios-live|ios-live-testflight|ios-live-refund-qa)
        [[ $# == 2 && $2 =~ ^(0|[1-9][0-9]{0,9})$ ]] || { usage >&2; exit 2; }
        profile=$1
        python3 Tools/BuildProfiles/profiles.py check "$profile"
        case "$profile" in
            android-dev) exec bash Tools/GooglePlay/build.sh "$2" dev ;;
            android-live) exec bash Tools/GooglePlay/build.sh "$2" production-live ;;
            ios-dev) exec bash Tools/TestFlight/build.sh build "$2" dev-profile ;;
            ios-live) exec bash Tools/TestFlight/build.sh build "$2" release ;;
            ios-live-testflight) exec bash Tools/TestFlight/build.sh build "$2" live ;;
            ios-live-refund-qa) exec bash Tools/TestFlight/build.sh build "$2" refund-qa ;;
        esac
        ;;
    *) usage >&2; exit 2 ;;
esac
