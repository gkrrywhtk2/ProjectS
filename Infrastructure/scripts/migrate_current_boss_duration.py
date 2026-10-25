#!/usr/bin/env python3
"""Preview or atomically migrate an active boss season to a new duration/content version.

The default is read-only. --apply preserves the season ID, rankings, rewards and schedule.
"""
import argparse
import json
from pathlib import Path
import sys

import boto3

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "boss-season-domain/python"))
from project_s_boss.seasons import Seasons


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--environment", choices=["dev", "live"], required=True)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--season-id", required=True)
    parser.add_argument("--expected-version", type=int, required=True)
    parser.add_argument("--expected-content-id", required=True)
    parser.add_argument("--expected-duration-seconds", type=int, required=True)
    parser.add_argument("--content-id", default="season-01-3min-v1")
    parser.add_argument("--duration-seconds", type=int, choices=[180], default=180)
    parser.add_argument("--include-next", action="store_true",
                        help="Also update the matching planned successor without changing its rewards or schedule.")
    parser.add_argument("--expected-next-version", type=int)
    parser.add_argument("--request-id", required=True, help="Reuse this UUID with the same arguments after a lost response.")
    parser.add_argument("--reason", required=True)
    parser.add_argument("--apply", action="store_true", help="Write the reviewed migration; omission is a read-only preview.")
    args = parser.parse_args()
    if args.include_next != (args.expected_next_version is not None):
        parser.error("--include-next and --expected-next-version must be provided together")

    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    prefix = f"project-s-{args.environment}-"
    service = Seasons(resource.Table(prefix + "boss-season"), resource.Table(prefix + "player-state"),
                      resource.Table(prefix + "admin-audit"), session.client("dynamodb"), args.environment)
    result = service.migrate_current_duration(args.season_id, {
        "requestId": args.request_id, "expectedVersion": args.expected_version,
        "reason": args.reason, "expectedContentId": args.expected_content_id,
        "expectedDurationSeconds": args.expected_duration_seconds,
        "contentId": args.content_id, "durationSeconds": args.duration_seconds,
        "expectedNextVersion": args.expected_next_version,
    }, {"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"}, apply=args.apply)
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if not result["nextCompatible"]:
        print("WARNING: The planned next season still uses a different content ID or duration.", file=sys.stderr)
    if not args.apply:
        print("DRY RUN: no records were changed. Reuse these arguments with --apply after reviewing the plan.",
              file=sys.stderr)


if __name__ == "__main__":
    main()
