#!/usr/bin/env python3
"""Reject test-refund configuration in release and incomplete QA archives."""
import plistlib
import sys
from pathlib import Path

QA_PROFILE = "ios-live-refund-qa"
QA_SCHEME = "shootshoothero-refund-qa"
QA_MARKER = "ProjectSRefundQAEnabled"
HISTORY = "SKIncludeConsumableInAppPurchaseHistory"


def verify(plist, profile):
    if not isinstance(plist, dict) or not isinstance(plist.get("CFBundleURLTypes", []), list):
        raise ValueError("Invalid iOS app plist URL types.")
    schemes = []
    for item in plist.get("CFBundleURLTypes", []):
        if not isinstance(item, dict) or not isinstance(item.get("CFBundleURLSchemes", []), list):
            raise ValueError("Invalid iOS app plist URL scheme.")
        schemes.extend(item.get("CFBundleURLSchemes", []))
    if profile == QA_PROFILE:
        if schemes.count(QA_SCHEME) != 1 or plist.get(HISTORY) is not True or plist.get(QA_MARKER) is not True:
            raise ValueError("Refund QA requires exactly one test scheme and both test flags.")
    elif QA_SCHEME in schemes or HISTORY in plist or QA_MARKER in plist:
        raise ValueError("Refund QA configuration leaked into a non-QA build.")


def main():
    if len(sys.argv) != 3:
        raise SystemExit("Usage: verify_refund_qa_plist.py <Info.plist> <profile>")
    try:
        verify(plistlib.loads(Path(sys.argv[1]).read_bytes()), sys.argv[2])
    except (OSError, plistlib.InvalidFileException, ValueError, TypeError) as error:
        raise SystemExit(f"Refund QA archive verification failed: {error}") from error


if __name__ == "__main__":
    main()
