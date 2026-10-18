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
    parser.add_argument("--rewards", type=Path, default=Path(__file__).resolve().parents[1] / "boss-season-domain/catalog/boss-rank-v1.json")
    args = parser.parse_args()
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    prefix = f"project-s-{args.environment}-"
    service = Seasons(resource.Table(prefix + "boss-season"), resource.Table(prefix + "player-state"),
                      resource.Table(prefix + "admin-audit"), session.client("dynamodb"), args.environment)
    result = service.bootstrap({"contentId": "season-01", "bossId": "Boss04", "durationSeconds": 300,
                                "minimumClientBuild": args.minimum_client_build},
                               json.loads(args.rewards.read_text()), args.starts_at, args.ends_at,
                               actor={"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"})
    print(json.dumps(result, ensure_ascii=False, indent=2))
    print("Existing seasons are preserved. Enable automation in the administrator page after verification.")


if __name__ == "__main__":
    main()
