#!/usr/bin/env python3
"""Explicit, conditional bootstrap. Never changes an existing season configuration."""
import argparse
import json
from pathlib import Path
import sys

import boto3

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "boss-season-domain/python"))
from project_s_boss.seasons import Seasons


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--environment", choices=["dev", "live"], required=True)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--minimum-client-build", required=True, type=int)
    parser.add_argument("--starts-at", type=int)
    parser.add_argument("--ends-at", type=int)
    parser.add_argument("--rewards", type=Path, help="Reward catalog JSON (default: v3 for live, v1 for dev)")
    args = parser.parse_args()
    if args.rewards is None:
        version = "v3" if args.environment == "live" else "v1"
        args.rewards = Path(__file__).resolve().parents[1] / f"boss-season-domain/catalog/boss-rank-{version}.json"
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    prefix = f"project-s-{args.environment}-"
    service = Seasons(resource.Table(prefix + "boss-season"), resource.Table(prefix + "player-state"),
                      resource.Table(prefix + "admin-audit"), session.client("dynamodb"), args.environment)
    content = {"contentId": "season-01-3min-v1", "bossId": "Boss04", "durationSeconds": 180,
               "minimumClientBuild": args.minimum_client_build}
    result = service.bootstrap(content,
                               json.loads(args.rewards.read_text()), args.starts_at, args.ends_at,
                               actor={"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"})
    print(json.dumps(result, ensure_ascii=False, indent=2))
    print("Existing seasons are preserved. Enable automation in the administrator page after verification.")
    if any(result["current"][key] != content[key] for key in ("contentId", "durationSeconds")):
        print("WARNING: The existing current season still uses "
              f"{result['current']['contentId']} / {result['current']['durationSeconds']} seconds. "
              "This seed does not migrate it to season-01-3min-v1 / 180 seconds. "
              "Review migrate_current_boss_duration.py for a versioned current-season migration, "
              "or configure a planned season before switching clients.",
              file=sys.stderr)


if __name__ == "__main__":
    main()
