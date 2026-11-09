#!/usr/bin/env python3
"""Preview a dev reward migration; --apply atomically updates the reviewed current/next snapshots."""
import argparse
import json
from pathlib import Path
import sys

import boto3

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "boss-season-domain/python"))
from project_s_boss.seasons import Seasons
from project_s_boss.reward_migration import migrate_current_rewards


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--environment", choices=["dev"], required=True)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--season-id", required=True)
    parser.add_argument("--expected-version", type=int, required=True)
    parser.add_argument("--expected-reward-version", required=True)
    parser.add_argument("--expected-reward-hash", required=True)
    parser.add_argument("--expected-next-version", type=int,
                        help="Also update the matching planned successor at this version.")
    parser.add_argument("--rewards", type=Path, required=True, help="JSON exported from the reward workbook")
    parser.add_argument("--request-id", required=True, help="Reuse the UUID and identical arguments after a lost response")
    parser.add_argument("--reason", required=True)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    prefix = "project-s-dev-"
    service = Seasons(resource.Table(prefix + "boss-season"), resource.Table(prefix + "player-state"),
                      resource.Table(prefix + "admin-audit"), session.client("dynamodb"), "dev")
    result = migrate_current_rewards(service, args.season_id, {
        "requestId": args.request_id, "expectedVersion": args.expected_version,
        "expectedRewardTableVersion": args.expected_reward_version,
        "expectedRewardTableHash": args.expected_reward_hash,
        "expectedNextVersion": args.expected_next_version,
        "rewards": json.loads(args.rewards.read_text()), "reason": args.reason,
    }, {"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"}, apply=args.apply)
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if not args.apply:
        print("DRY RUN: no records changed. Review before adding --apply.", file=sys.stderr)


if __name__ == "__main__":
    main()
