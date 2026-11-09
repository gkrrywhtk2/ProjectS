"""CLI-only, audited development-season reward correction. No player records are written."""
from .domain import (BossError, SERIES_KEY, digest, event, identifier, integer,
                     public, request_id, season_index, season_key, validate_rewards)
from .seasons import _audit_reason
from .storage import action, cancelled, get, put


def migrate_current_rewards(service, season_id, payload, actor, apply=False):
    if service.environment != "dev":
        raise BossError("BOSS_DEV_ENVIRONMENT_REQUIRED", 403)
    if actor.get("role") != "admin":
        raise BossError("ADMIN_ROLE_REQUIRED", 403)
    fields = {"requestId", "expectedVersion", "expectedRewardTableVersion", "expectedRewardTableHash",
              "expectedNextVersion", "rewards", "reason"}
    if not isinstance(payload, dict) or set(payload) != fields:
        raise BossError("BOSS_REQUEST_INVALID", 422)
    season_id = identifier(season_id)
    req = request_id(payload["requestId"])
    expected = integer(payload["expectedVersion"], 1)
    old_version = identifier(payload["expectedRewardTableVersion"])
    next_version = payload["expectedNextVersion"]
    if next_version is not None:
        next_version = integer(next_version, 1)
    reason = _audit_reason(payload["reason"])
    rewards = payload["rewards"]
    if not isinstance(rewards, dict) or set(rewards) != {"rewardTableVersion", "rewardTableHash", "rewardTiers"}:
        raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
    tiers = validate_rewards(rewards["rewardTiers"])
    version, table_hash = identifier(rewards["rewardTableVersion"]), digest(tiers)
    if version == old_version or table_hash != rewards["rewardTableHash"]:
        raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
    config = {"rewardTableVersion": version, "rewardTableHash": table_hash, "rewardTiers": tiers}
    hashed = digest({"action": "boss-season-rewards-migration", "environment": service.environment,
                     "seasonId": season_id, **payload})
    ledger_key = {"pk": f"OPERATION#{actor['sub']}#{req}", "sk": "RESULT"}
    previous = get(service.audit, ledger_key)
    if previous:
        return service.replay(previous, hashed)

    pointer = service.pointer()
    if pointer["currentSeasonId"] != season_id:
        raise BossError("BOSS_SEASON_VERSION_CONFLICT")
    before = service.season(season_id)
    service.check_active(before)

    def check_reward_snapshot(row, expected_version, status):
        if (row is None or row["version"] != expected_version or row["status"] != status
                or row["rewardTableVersion"] != old_version
                or row["rewardTableHash"] != payload["expectedRewardTableHash"]):
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        service.validate_snapshot(row)

    check_reward_snapshot(before, expected, "ACTIVE")
    after = {**before, **config, "version": expected + 1}
    following = get(service.table, season_key(pointer["nextSeasonId"]))
    updated_next = following
    if next_version is not None:
        check_reward_snapshot(following, next_version, "PLANNED")
        updated_next = {**following, **config, "version": next_version + 1}
    catalog = [{"pk": "REWARD_TABLE#" + version, "sk": "META", **config},
               {"pk": "CATALOG", "sk": "REWARD_TABLE#" + version, "kind": "REWARD_TABLE",
                "rewardTableVersion": version, "rewardTableHash": table_hash}]
    catalog_actions = []
    for row in catalog:
        key = {"pk": row["pk"], "sk": row["sk"]}
        existing = get(service.table, key)
        if existing is not None and existing != row:
            raise BossError("BOSS_CATALOG_VERSION_EXISTS")
        catalog_actions.append(put(service.table, row) if existing is None else
            action("ConditionCheck", service.table, key, "rewardTableHash = :hash", {":hash": table_hash}))

    now = service.now()
    plan = {"environment": service.environment, "requestId": req, "seasonId": season_id,
            "currentBefore": public(before), "currentAfter": public(after),
            "nextBefore": public(following), "nextAfter": public(updated_next),
            "rewards": config, "updatesNext": next_version is not None,
            "nextCompatible": updated_next is not None and updated_next.get("rewardTableHash") == table_hash,
            "serverNow": now, "replayed": False}
    if not apply:
        return {**plan, "dryRun": True, "applied": False}
    actions = [action("ConditionCheck", service.table, SERIES_KEY,
        "#v = :v AND currentSeasonId = :current AND nextSeasonId = :next",
        {":v": pointer["version"], ":current": season_id, ":next": pointer["nextSeasonId"]}, {"#v": "version"}),
        action("Put", service.table, after,
            "#v = :v AND #s = :active AND startsAt <= :now AND endsAt > :now",
            {":v": expected, ":active": "ACTIVE", ":now": now}, {"#v": "version", "#s": "status"}),
        put(service.table, season_index(after), expected), *catalog_actions]
    if next_version is not None:
        actions += [put(service.table, updated_next, next_version),
                    put(service.table, season_index(updated_next), next_version)]
    response = {**plan, "dryRun": False, "applied": True}
    actions += [put(service.audit, event(actor, "BOSS_SEASON_REWARDS_MIGRATED",
        {"type": "BOSS_SEASON", "id": season_id},
        {"current": public(before), "next": public(following)},
        {"current": public(after), "next": public(updated_next), "rewards": config}, now, reason, req)),
        put(service.audit, {**ledger_key, "requestHash": hashed, "response": response,
                            "createdAt": now, "expiresAt": now + 30 * 86400})]
    try:
        service.db.transact_write_items(TransactItems=actions)
    except Exception as error:
        if not cancelled(error):
            raise
        previous = get(service.audit, ledger_key)
        if previous:
            return service.replay(previous, hashed)
        raise BossError("BOSS_SEASON_VERSION_CONFLICT")
    return response
