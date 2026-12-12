#!/usr/bin/env python3
"""Create explicit Xcode upload options for an internal or App Store candidate."""

import argparse
import plistlib
import re
from pathlib import Path


def export_options(distribution, team):
    if distribution not in {"testflight-internal-only", "app-store"}:
        raise ValueError("Unknown iOS distribution type.")
    if not re.fullmatch(r"[A-Z0-9]{10}", team):
        raise ValueError("Invalid Apple signing team.")
    return {
        "destination": "upload",
        "method": "app-store-connect",
        "signingStyle": "automatic",
        "teamID": team,
        "manageAppVersionAndBuildNumber": False,
        "testFlightInternalTestingOnly": distribution == "testflight-internal-only",
        "uploadSymbols": True,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("distribution", choices=("testflight-internal-only", "app-store"))
    parser.add_argument("team")
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    with args.output.open("wb") as output:
        plistlib.dump(export_options(args.distribution, args.team), output, sort_keys=True)


if __name__ == "__main__":
    main()
