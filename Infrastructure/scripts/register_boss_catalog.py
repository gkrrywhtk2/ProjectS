#!/usr/bin/env python3
"""Register new immutable content/reward versions for selection in the admin page."""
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
    parser.add_argument("--content", type=Path, help="JSON: contentId, bossId, durationSeconds, minimumClientBuild")
    parser.add_argument("--rewards", type=Path, help="JSON from export_boss_rewards.py")
    parser.add_argument("--reason", required=True)
    args = parser.parse_args()
    if args.content is None and args.rewards is None:
        parser.error("Supply --content and/or --rewards")
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    prefix = f"project-s-{args.environment}-"
    service = Seasons(resource.Table(prefix + "boss-season"), resource.Table(prefix + "player-state"),
                      resource.Table(prefix + "admin-audit"), session.client("dynamodb"), args.environment)
    result = service.register_catalog(
        json.loads(args.content.read_text()) if args.content else None,
        json.loads(args.rewards.read_text()) if args.rewards else None,
        {"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"}, args.reason)
    print(json.dumps(result, ensure_ascii=False, indent=2))
    print("Select the registered version for the planned season in the administrator page.")


if __name__ == "__main__":
    main()
