#!/usr/bin/env python3
"""Preview or atomically correct an expired, unclosed live season before settlement."""
import argparse
import json
from pathlib import Path
import sys

import boto3

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "boss-season-domain/python"))
from project_s_boss.domain import (BossError, SERIES_KEY, digest, event, public, queue_key,
                                    request_id, season_index, season_key, validate_rewards)
from project_s_boss.seasons import Seasons
from project_s_boss.storage import action, cancelled, get, put, query


def recover(service, season_id, expected_pointer, expected_current, expected_next,
            expected_hash, rewards, actor, request, apply=False):
    if service.environment != "live" or actor.get("role") != "admin":
        raise BossError("BOSS_RECOVERY_NOT_AUTHORIZED", 403)
    req = request_id(request)
    if set(rewards) != {"rewardTableVersion", "rewardTableHash", "rewardTiers"}:
        raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
    tiers = validate_rewards(rewards["rewardTiers"])
    version, hashed = rewards["rewardTableVersion"], digest(tiers)
    if version != "boss-rank-v3" or hashed != rewards["rewardTableHash"]:
        raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
    config = {"rewardTableVersion": version, "rewardTableHash": hashed, "rewardTiers": tiers}
    request_hash = digest({"operation": "live-overdue-rewards-recovery", "seasonId": season_id,
                           "pointer": expected_pointer, "current": expected_current,
                           "next": expected_next, "oldHash": expected_hash, "rewards": config})
    ledger_key = {"pk": f"OPERATION#{actor['sub']}#{req}", "sk": "RESULT"}
    previous = get(service.audit, ledger_key)
    if previous:
        return service.replay(previous, request_hash)
    pointer = service.pointer()
    if (pointer["version"] != expected_pointer or pointer["currentSeasonId"] != season_id
            or pointer["automationEnabled"] or pointer["transitionStatus"] != "READY"):
        raise BossError("BOSS_SEASON_VERSION_CONFLICT")
    current = service.season(season_id)
    following = service.season(pointer["nextSeasonId"])
    now = service.now()
    if (current["version"] != expected_current or current["status"] != "ACTIVE"
            or now < current["endsAt"] or following["version"] != expected_next
            or following["status"] != "PLANNED" or following["startsAt"] != current["endsAt"]
            or now >= following["endsAt"]):
        raise BossError("BOSS_SEASON_VERSION_CONFLICT")
    for row in (current, following):
        if row["rewardTableHash"] != expected_hash or row["rewardTableVersion"] != "boss-rank-v1":
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        service.validate_snapshot(row)
    for key in (season_key(season_id, "JOB"), queue_key(current)):
        if get(service.table, key):
            raise BossError("BOSS_SETTLEMENT_ALREADY_STARTED")
    for prefix in ("RANK#", "AWARD#"):
        if query(service.table, "SEASON#" + season_id, prefix, limit=1).get("Items"):
            raise BossError("BOSS_SETTLEMENT_ALREADY_STARTED")
    after = {**current, **config, "version": expected_current + 1}
    next_after = {**following, **config, "version": expected_next + 1}
    catalog = [{"pk": "REWARD_TABLE#" + version, "sk": "META", **config},
               {"pk": "CATALOG", "sk": "REWARD_TABLE#" + version, "kind": "REWARD_TABLE",
                "rewardTableVersion": version, "rewardTableHash": hashed}]
    catalog_actions = []
    for row in catalog:
        key = {"pk": row["pk"], "sk": row["sk"]}
        existing = get(service.table, key)
        if existing is not None and existing != row:
            raise BossError("BOSS_CATALOG_VERSION_EXISTS")
        catalog_actions.append(put(service.table, row) if existing is None else
            action("ConditionCheck", service.table, key, "rewardTableHash = :h", {":h": hashed}))
    result = {"applied": bool(apply), "seasonId": season_id, "nextSeasonId": following["seasonId"],
              "oldRewardVersion": current["rewardTableVersion"], "newRewardVersion": version,
              "rewardTableHash": hashed, "currentVersion": after["version"],
              "nextVersion": next_after["version"], "requestId": req, "replayed": False}
    if not apply:
        return result
    actions = [action("ConditionCheck", service.table, SERIES_KEY,
                      "#v = :v AND currentSeasonId = :c AND nextSeasonId = :n AND automationEnabled = :off",
                      {":v": expected_pointer, ":c": season_id, ":n": following["seasonId"], ":off": False}, {"#v": "version"}),
               action("ConditionCheck", service.table, season_key(season_id, "JOB"), "attribute_not_exists(pk)"),
               action("ConditionCheck", service.table, queue_key(current), "attribute_not_exists(pk)"),
               put(service.table, after, expected_current), put(service.table, season_index(after), expected_current),
               put(service.table, next_after, expected_next), put(service.table, season_index(next_after), expected_next),
               *catalog_actions,
               put(service.audit, event(actor, "BOSS_LIVE_OVERDUE_REWARDS_RECOVERED",
                   {"type": "BOSS_SEASON", "id": season_id},
                   {"current": public(current), "next": public(following)},
                   {"current": public(after), "next": public(next_after)}, now,
                   "Apply gem-only reward policy before overdue settlement", req)),
               put(service.audit, {**ledger_key, "requestHash": request_hash, "response": result,
                                   "createdAt": now, "expiresAt": now + 30 * 86400})]
    try:
        service.db.transact_write_items(TransactItems=actions)
    except Exception as error:
        if not cancelled(error):
            raise
        previous = get(service.audit, ledger_key)
        if previous:
            return service.replay(previous, request_hash)
        raise BossError("BOSS_SEASON_VERSION_CONFLICT") from error
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--season-id", required=True)
    parser.add_argument("--pointer-version", required=True, type=int)
    parser.add_argument("--current-version", required=True, type=int)
    parser.add_argument("--next-version", required=True, type=int)
    parser.add_argument("--old-hash", required=True)
    parser.add_argument("--request-id", required=True)
    parser.add_argument("--apply", action="store_true")
    args = parser.parse_args()
    session = boto3.Session(profile_name=args.profile, region_name="ap-northeast-2")
    identity = session.client("sts").get_caller_identity()
    if identity["Account"] != args.expected_account:
        raise SystemExit("AWS account mismatch")
    resource = session.resource("dynamodb")
    service = Seasons(resource.Table("project-s-live-boss-season"), resource.Table("project-s-live-player-state"),
                      resource.Table("project-s-live-admin-audit"), session.client("dynamodb"), "live")
    rewards = json.loads((ROOT / "boss-season-domain/catalog/boss-rank-v3.json").read_text())
    actor = {"sub": identity["Arn"], "username": identity["Arn"], "role": "admin"}
    print(json.dumps(recover(service, args.season_id, args.pointer_version, args.current_version,
                             args.next_version, args.old_hash, rewards, actor, args.request_id, args.apply), indent=2))


if __name__ == "__main__":
    main()
