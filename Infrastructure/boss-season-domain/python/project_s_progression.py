"""Server-owned account progression and idempotent battle settlements.

Included by the existing domain-layer packager. Elapsed time and kill telemetry
are bounded client reports, not authoritative combat simulation. Production
anti-cheat may replace validate_result without changing the reward contract.
"""
import copy
import time
import uuid

from project_s_boss.domain import BossError, digest
from project_s_boss.storage import action, cancelled, get, put, query

POLICY_VERSION = "player-level-v2"
MAX_LEVEL = 30
CONTENT_LEVELS = {"main_stage": 1, "daily_gold": 2, "daily_gem": 2, "season_boss": 5}
SKILL_LEVELS = {0: 1, 1: 1, 3: 1, 4: 1, 5: 1, 6: 1, 9: 3, 7: 5, 8: 7, 10: 10}
REQUEST_FIELDS = {"action", "requestId", "runId", "contentId", "stageNumber", "stageLevel",
                  "bossRunId", "seasonId", "finishReason", "elapsedSeconds", "completedWaves",
                  "healthPermille", "validDamageEvents", "receiptIds"}


class ProgressionError(BossError):
    pass


def integer(value, minimum=0, maximum=1_000_000_000):
    if isinstance(value, bool) or not isinstance(value, int) or not minimum <= value <= maximum:
        raise ProgressionError("BATTLE_REQUEST_INVALID", 422)
    return value


def identifier(value):
    try:
        return str(uuid.UUID(value))
    except (ValueError, TypeError, AttributeError):
        raise ProgressionError("BATTLE_REQUEST_INVALID", 422)


def required_exp(level):
    return 0 if level >= MAX_LEVEL else 5 * level * level + 25 * level + 70


def grant(level, exp, amount):
    level, exp, amount = max(1, int(level)), max(0, int(exp)), integer(amount)
    if level >= MAX_LEVEL:
        return level, 0, 0
    total = exp + amount
    capacity = max(0, sum(required_exp(value) for value in range(level, MAX_LEVEL)) - exp)
    while level < MAX_LEVEL and total >= required_exp(level):
        total -= required_exp(level)
        level += 1
    if level >= MAX_LEVEL:
        return level, 0, min(amount, capacity)
    return level, total, amount


def level_rights(level):
    return ([key for key, value in CONTENT_LEVELS.items() if level >= value],
            sorted(key for key, value in SKILL_LEVELS.items() if level >= value))


def public_progression(row):
    return {key: copy.deepcopy(row[key]) for key in (
        "version", "policyVersion", "level", "exp", "maxLevel", "unlockedContentIds", "unlockedSkillIds")}


def protect_snapshot(snapshot, profile, progression, current_stages=None):
    """Never accept account EXP, ownership, or stage-clear rights from /save-all."""
    protected = copy.deepcopy(snapshot)
    target = protected["profileState"]["profile"]
    for key in ("level", "exp", "progressionVersion", "unlockedContentIds"):
        target[key] = copy.deepcopy(profile.get(key, [] if key == "unlockedContentIds" else 0))
    target["tutorialComplete"] = bool(profile.get("tutorialComplete", False))
    rights = set(progression["unlockedSkillIds"])
    for skill in protected.get("skills", {}).get("skills", []):
        skill["isOwned"] = skill["skillId"] in rights
        if not skill["isOwned"]:
            skill["level"] = min(1, skill["level"])
    if current_stages is not None:
        # Dev still saves legacy reward-box claims with its wallet snapshot.
        # Keep those claims monotonic, while clear/unlock authority stays here.
        uploaded = {(s["stageNumber"], s["stageLevel"]): s for s in protected.get("stages", {}).get("stages", [])}
        canonical = copy.deepcopy(current_stages.get("stages", []))
        for stage in canonical:
            claims = {b["boxIndex"]: b for b in uploaded.get(
                (stage["stageNumber"], stage["stageLevel"]), {}).get("rewardBoxes", [])}
            for box in stage.get("rewardBoxes", []):
                box["claimed"] = bool(box.get("claimed")) or (bool(box.get("unlocked")) and
                    bool(claims.get(box["boxIndex"], {}).get("claimed")))
        protected["stages"]["stages"] = canonical
    return protected


class ProgressionGame:
    def __init__(self, table, db, environment, stages, materialize_resources, reward_grant,
                 box_after_clear=None, boss_ticket=None, clock=None, legacy_boss_rights=None,
                 stage_rewards=None):
        self.table, self.db, self.environment, self.stages = table, db, environment, stages
        self.materialize_resources, self.reward_grant = materialize_resources, reward_grant
        self.box_after_clear, self.boss_ticket = box_after_clear, boss_ticket
        self.legacy_boss_rights = legacy_boss_rights
        # Optional (stage_id, perfect) -> reward pairs, so operator-edited tables apply at settlement time.
        self.stage_rewards = stage_rewards
        self.clock = clock or time.time

    @staticmethod
    def key(player_id, sk):
        return {"pk": "player#" + player_id, "sk": sk}

    def read(self, player_id, sk):
        return get(self.table, self.key(player_id, sk))

    def rows(self, player_id, prefix):
        rows, cursor = [], None
        while True:
            page = query(self.table, "player#" + player_id, prefix, 100, cursor)
            rows.extend(page.get("Items", []))
            cursor = page.get("LastEvaluatedKey")
            if not cursor:
                return rows

    def commit(self, rows):
        self.db.transact_write_items(TransactItems=[put(self.table, after, before.get("version") if before else None)
                                                   for before, after in rows])

    def state_projection(self, state, progression, now):
        result = copy.deepcopy(state)
        result["profile"].update(level=progression["level"], exp=progression["exp"],
            progressionVersion=progression["version"], unlockedContentIds=progression["unlockedContentIds"])
        result["version"] = int(state.get("version", 1)) + 1
        result["updatedAt"] = now
        return result

    def ensure(self, player_id):
        current = self.read(player_id, "player-progression")
        if current:
            return self.refresh_content_rights(player_id, current)
        for _ in range(3):
            now = int(self.clock())
            state = self.read(player_id, "state")
            skills = self.read(player_id, "skill-state")
            stages = self.read(player_id, "stage-state")
            if not state or not skills or not stages:
                raise ProgressionError("PLAYER_STATE_INCOMPLETE")
            profile = state.get("profile") or {}
            level, exp, _ = grant(profile.get("level", 1), profile.get("exp", 0), 0)
            contents, skill_ids = level_rights(level)
            skill_ids = sorted(set(skill_ids) | {int(s["skillId"]) for s in skills.get("skills", []) if s.get("isOwned")})
            cleared = {f'{s["stageNumber"]}-{s["stageLevel"]}' for s in stages.get("stages", []) if s.get("cleared")}
            for skey in cleared:
                if skey.startswith("101-"):
                    contents.append("daily_gold")
                elif skey.startswith("102-"):
                    contents.append("daily_gem")
            # Existing ranking rows are server evidence of prior boss use.
            if self.rows(player_id, "boss-rank#") or (self.legacy_boss_rights and self.legacy_boss_rights(player_id)):
                contents.append("season_boss")
            row = {**self.key(player_id, "player-progression"), "version": 1,
                   "policyVersion": POLICY_VERSION, "maxLevel": MAX_LEVEL, "level": level, "exp": exp,
                   "unlockedContentIds": sorted(set(contents)), "unlockedSkillIds": skill_ids,
                   "firstClearIds": sorted(cleared), "lastBossBonusDay": "", "activeRunId": "",
                   "createdAt": now, "updatedAt": now}
            next_skills = self.unlock_skills(skills, row, now)
            try:
                self.commit([(None, row), (state, self.state_projection(state, row, now)), (skills, next_skills)])
                return row
            except Exception as error:
                if not cancelled(error):
                    raise
                current = self.read(player_id, "player-progression")
                if current:
                    return self.refresh_content_rights(player_id, current)
        raise ProgressionError("PROGRESSION_CONFLICT", 503)

    def refresh_content_rights(self, player_id, current):
        """Apply earlier content thresholds to existing accounts without replaying rewards."""
        for _ in range(3):
            eligible, _ = level_rights(int(current["level"]))
            contents = sorted(set(current.get("unlockedContentIds", [])) | set(eligible))
            if (contents == sorted(current.get("unlockedContentIds", []))
                    and current.get("policyVersion") == POLICY_VERSION):
                return current
            state = self.read(player_id, "state")
            if not state:
                raise ProgressionError("PLAYER_STATE_INCOMPLETE")
            now = int(self.clock())
            updated = copy.deepcopy(current)
            updated.update(unlockedContentIds=contents, policyVersion=POLICY_VERSION,
                           version=int(current["version"]) + 1, updatedAt=now)
            try:
                # Keep granted legacy rights, EXP, skills, active runs and receipts.
                self.commit([(current, updated), (state, self.state_projection(state, updated, now))])
                return updated
            except Exception as error:
                if not cancelled(error):
                    raise
                current = self.read(player_id, "player-progression")
                if not current:
                    raise ProgressionError("PROGRESSION_CONFLICT", 503)
        raise ProgressionError("PROGRESSION_CONFLICT", 503)

    @staticmethod
    def unlock_skills(skills, progression, now):
        result = copy.deepcopy(skills)
        for skill in result.get("skills", []):
            if int(skill["skillId"]) in progression["unlockedSkillIds"]:
                skill["isOwned"] = True
                skill["level"] = max(1, int(skill.get("level", 0)))
        result.update(version=int(skills.get("version", 0)) + 1, updatedAt=now)
        return result

    def response(self, player_id, **fields):
        progression = self.ensure(player_id)
        receipts = [r["receipt"] for r in self.rows(player_id, "progression-receipt#") if not r.get("acknowledged")]
        receipts.sort(key=lambda r: r["progressionVersion"])
        active = self.read(player_id, "battle-run#" + progression.get("activeRunId", ""))
        active = self.public_run(active) if active and active["status"] in ("PREPARING", "RUNNING") else None
        return {"progression": public_progression(progression), "pendingReceipts": receipts, "run": active, **fields}

    def prepare_external_exp(self, player_id, amount, now, progression=None):
        """Prepare an EXP grant for an enclosing atomic source transaction (e.g. mail).

        Does not commit or create a battle receipt. The caller commits these rows
        together with its own unique claim so retries cannot award EXP twice.
        """
        progression = progression or self.ensure(player_id)
        state = self.read(player_id, "state")
        skills = self.read(player_id, "skill-state")
        if state is None or skills is None:
            raise ProgressionError("PLAYER_STATE_INCOMPLETE")
        level, exp, _ = grant(progression["level"], progression["exp"], amount)
        contents, skill_ids = level_rights(level)
        updated = copy.deepcopy(progression)
        updated.update(level=level, exp=exp, version=progression["version"] + 1, updatedAt=now,
            unlockedContentIds=sorted(set(progression["unlockedContentIds"]) | set(contents)),
            unlockedSkillIds=sorted(set(progression["unlockedSkillIds"]) | set(skill_ids)))
        next_state = self.state_projection(state, updated, now)
        next_skills = self.unlock_skills(skills, updated, now)
        return [(updated, progression), (next_state, state), (next_skills, skills)]

    def prepare_dev_snapshot(self, player_id, profile, now, progression):
        """DEV test EXP is uploaded at a level/save boundary, with server-derived rights."""
        if self.environment != "dev":
            raise ProgressionError("DEV_TOOLS_DISABLED", 403)
        if progression.get("activeRunId"):
            raise ProgressionError("BATTLE_ALREADY_ACTIVE", 409)
        level = integer(profile.get("level"), 1, max(MAX_LEVEL, int(progression["level"])))
        exp = integer(profile.get("exp"))
        level, exp, _ = grant(level, exp, 0)
        current_total = sum(required_exp(value) for value in range(1, int(progression["level"]))) + int(progression["exp"])
        target_total = sum(required_exp(value) for value in range(1, level)) + exp
        if target_total < current_total:
            raise ProgressionError("DEV_PROGRESSION_STALE", 409)
        return self.prepare_external_exp(player_id, target_total - current_total, now, progression)

    def dispatch(self, player_id, payload):
        # Extra client fields have no authority: the selected action reads only
        # its known inputs. This permits forwards-compatible display/diagnostic
        # metadata while the command, IDs, amounts and rewards remain validated.
        if not isinstance(payload, dict):
            raise ProgressionError("BATTLE_REQUEST_INVALID", 422)
        identifier(payload.get("requestId"))
        if payload.get("action") == "dev-add-exp10" and self.environment != "dev":
            raise ProgressionError("DEV_TOOLS_DISABLED", 403)
        method = {"start": self.start, "begin": self.begin, "settle": self.settle,
                  "cancel": self.cancel, "acknowledge": self.acknowledge,
                  "dev-add-exp10": self.dev_add_exp10}.get(payload.get("action"))
        if method is None:
            raise ProgressionError("BATTLE_ACTION_INVALID", 422)
        self.ensure(player_id)
        for _ in range(3):
            try:
                return method(player_id, payload)
            except Exception as error:
                if not cancelled(error):
                    raise
        raise ProgressionError("PROGRESSION_CONFLICT", 503)

    def dev_add_exp10(self, player_id, payload):
        """DEV test button: a fixed server-owned grant, never a client level upload."""
        if self.environment != "dev":
            raise ProgressionError("DEV_TOOLS_DISABLED", 403)
        request = identifier(payload["requestId"])
        key = "dev-exp#" + request
        existing = self.read(player_id, key)
        request_hash = digest(payload)
        if existing:
            if existing["requestHash"] != request_hash:
                raise ProgressionError("REQUEST_ID_REUSE_MISMATCH")
            return self.response(player_id, replayed=True)
        if self.ensure(player_id).get("activeRunId"):
            raise ProgressionError("BATTLE_ALREADY_ACTIVE", 409)
        now = int(self.clock())
        changes = self.prepare_external_exp(player_id, 10, now)
        ledger = {**self.key(player_id, key), "version": 1, "requestHash": request_hash,
                  "awardedExp": 10, "progressionVersion": changes[0][0]["version"], "createdAt": now}
        # Permanent request tombstone: an uncertain response or app restart can
        # replay this exact command without granting its ten EXP again.
        self.commit([(before, after) for after, before in changes] + [(None, ledger)])
        return self.response(player_id, replayed=False)

    def start(self, player_id, payload):
        request = identifier(payload["requestId"])
        run_id = request
        existing = self.read(player_id, "battle-run#" + run_id)
        start_hash = digest({k: payload.get(k) for k in ("contentId", "stageNumber", "stageLevel", "bossRunId", "seasonId")})
        if existing:
            if existing["startHash"] != start_hash:
                raise ProgressionError("REQUEST_ID_REUSE_MISMATCH")
            return self.response(player_id, run=self.public_run(existing), replayed=True)
        progression = self.ensure(player_id)
        content_id = payload.get("contentId")
        if content_id not in CONTENT_LEVELS or content_id not in progression["unlockedContentIds"]:
            raise ProgressionError("CONTENT_LEVEL_LOCKED", 403)
        stage_number = integer(payload.get("stageNumber", 0), 0, 999)
        stage_level = integer(payload.get("stageLevel", 0), 0, 99)
        state = self.read(player_id, "state")
        resources = self.read(player_id, "resource-state")
        stages = self.read(player_id, "stage-state")
        now = int(self.clock())
        boss = content_id == "season_boss"
        if boss:
            if not self.boss_ticket:
                raise ProgressionError("BOSS_SEASON_NOT_CONFIGURED")
            duration = self.boss_ticket(player_id, payload, now)
            total_waves, cost_type, cost = 0, "", 0
            stage_number, stage_level = 0, 0
        else:
            expected_region = {"daily_gold": 101, "daily_gem": 102}.get(content_id)
            if (expected_region and stage_number != expected_region) or (content_id == "main_stage" and stage_number in (101, 102)):
                raise ProgressionError("BATTLE_CONTENT_MISMATCH", 422)
            stage_key = f"{stage_number}-{stage_level}"
            definition = self.stages.get(stage_key)
            if not definition or not definition[1]:
                raise ProgressionError("CONTENT_NOT_FOUND", 404)
            cleared = {(s["stageNumber"], s["stageLevel"]) for s in stages.get("stages", []) if s.get("cleared")}
            if any(tuple(requirement) not in cleared for requirement in definition[2]):
                raise ProgressionError("STAGE_LOCKED", 403)
            duration, total_waves = int(definition[0]), 20 if content_id == "main_stage" else 10
            cost_type, cost = ("energy", 5) if content_id == "main_stage" else ("dungeonKey", 1)
        values = self.materialize_resources(resources, now)
        if cost and values[cost_type] < cost:
            raise ProgressionError("NOT_ENOUGH_" + cost_type.upper())
        # One active account battle prevents parallel cost-free ticket farming.
        old_run = self.read(player_id, "battle-run#" + progression.get("activeRunId", ""))
        if old_run and old_run["status"] in ("PREPARING", "RUNNING") and old_run["deadlineAt"] > now:
            raise ProgressionError("BATTLE_RUN_ALREADY_ACTIVE")
        next_resources = copy.deepcopy(resources)
        next_resources.update({k: v for k, v in values.items() if k != "nextEnergyRecoveryAt"})
        if cost:
            next_resources[cost_type] -= cost
        next_resources.update(version=resources["version"] + 1, updatedAt=now)
        run = {**self.key(player_id, "battle-run#" + run_id), "runId": run_id, "version": 1,
               "contentId": content_id, "stageNumber": stage_number, "stageLevel": stage_level,
               "policyVersion": POLICY_VERSION, "durationSeconds": duration, "totalWaves": total_waves,
               "costType": cost_type, "costAmount": cost, "status": "PREPARING",
               # Do not use the table's expiresAt TTL field: preparation
               # refunds and interrupted-run recovery must survive that date.
               "createdAt": now, "deadlineAt": now + 7200, "startHash": start_hash,
               "bossRunId": payload.get("bossRunId") or "", "seasonId": payload.get("seasonId") or ""}
        if not boss:
            run["stageDefinition"] = copy.deepcopy(definition)
        next_progression = {**progression, "version": progression["version"] + 1, "activeRunId": run_id, "updatedAt": now}
        rows = [(None, run), (progression, next_progression), (resources, next_resources),
                     (state, self.state_projection(state, next_progression, now)),
                     # Prevent a concurrent snapshot from changing stage eligibility.
                     (stages, {**stages, "version": stages["version"] + 1})]
        if boss:
            # A score ticket is usable for progression once, even with a new
            # requestId tomorrow or after the score API marked it FINISHED.
            binding = {**self.key(player_id, "battle-boss-binding#" + identifier(payload.get("bossRunId"))),
                       "version": 1, "runId": run_id}
            if self.read(player_id, binding["sk"]):
                raise ProgressionError("BOSS_RUN_ALREADY_BOUND")
            rows.append((None, binding))
        self.commit(rows)
        return self.response(player_id, run=self.public_run(run), replayed=False)

    @staticmethod
    def public_run(run):
        return {**{key: run.get(key, 0) for key in ("runId", "contentId", "stageNumber", "stageLevel", "status",
            "durationSeconds", "totalWaves", "costType", "costAmount", "createdAt", "startedAt")},
            "expiresAt": run.get("deadlineAt", 0)}

    def require_run(self, player_id, payload):
        run = self.read(player_id, "battle-run#" + identifier(payload.get("runId")))
        if not run:
            raise ProgressionError("BATTLE_RUN_INVALID", 404)
        return run

    def begin(self, player_id, payload):
        run = self.require_run(player_id, payload)
        if run["status"] in ("RUNNING", "SETTLED"):
            return self.response(player_id, run=self.public_run(run), replayed=True)
        if run["status"] != "PREPARING" or run["deadlineAt"] <= int(self.clock()):
            raise ProgressionError("BATTLE_RUN_NOT_PREPARING")
        updated = {**run, "version": run["version"] + 1, "status": "RUNNING", "startedAt": int(self.clock())}
        self.commit([(run, updated)])
        return self.response(player_id, run=self.public_run(updated), replayed=False)

    def validate_result(self, run, payload):
        reason = payload.get("finishReason")
        if reason not in ("Clear", "Defeat", "GiveUp"):
            raise ProgressionError("BATTLE_RESULT_INVALID", 422)
        elapsed = integer(payload.get("elapsedSeconds"), 0, 7200)
        waves = integer(payload.get("completedWaves", 0), 0, run["totalWaves"])
        health = integer(payload.get("healthPermille", 0), 0, 1000)
        hits = integer(payload.get("validDamageEvents", 0))
        # Combat duration and speed are client-owned. Keep bounded telemetry
        # for reward calculation, but never use time to reject a battle result.
        if reason == "Clear" and health == 0:
            raise ProgressionError("BATTLE_RESULT_INVALID", 422)
        if reason == "Clear" and run["totalWaves"] and waves != run["totalWaves"]:
            raise ProgressionError("BATTLE_WAVES_INVALID")
        return reason, elapsed, waves, health, hits

    def settle(self, player_id, payload):
        run = self.require_run(player_id, payload)
        if run["status"] == "SETTLED":
            return self.response(player_id, receipt=run["receipt"], replayed=True)
        now = int(self.clock())
        if run["status"] != "RUNNING" or (run["deadlineAt"] <= now and payload.get("finishReason") != "GiveUp"):
            raise ProgressionError("BATTLE_RUN_NOT_ACTIVE")
        reason, elapsed, waves, health, hits = self.validate_result(run, payload)
        progression = self.ensure(player_id)
        state = self.read(player_id, "state")
        skills = self.read(player_id, "skill-state")
        stages = self.read(player_id, "stage-state")
        wallet = self.read(player_id, "wallet")
        resources = self.read(player_id, "resource-state")
        heroes = self.read(player_id, "hero-state")
        next_progression = copy.deepcopy(progression)
        contents_before, skills_before = set(progression["unlockedContentIds"]), set(progression["unlockedSkillIds"])
        base = first_bonus = 0
        day = ""
        stage_key = f'{run["stageNumber"]}-{run["stageLevel"]}'
        clear = reason == "Clear"
        if run["contentId"] == "main_stage":
            value = 100 + 20 * (9 * (run["stageNumber"] - 1) + run["stageLevel"] - 1)
            if clear:
                base = value
                if stage_key not in progression["firstClearIds"]:
                    first_bonus = value // 2
            elif reason == "Defeat" and elapsed >= 60 and waves >= 1:
                base = value * min(waves, run["totalWaves"] - 1) // (2 * run["totalWaves"])
        elif run["contentId"] in ("daily_gold", "daily_gem") and clear:
            base = 60 + 10 * (run["stageLevel"] - 1)
        # Season boss attempts record scores only, including the first clear of a day.
        # Do not award player EXP, items, or update the retired daily bonus marker.
        if clear and run["contentId"] != "season_boss":
            next_progression["firstClearIds"] = sorted(set(progression["firstClearIds"]) | {stage_key})
        earned = base + first_bonus
        level, exp, applied = grant(progression["level"], progression["exp"], earned)
        content_rights, skill_rights = level_rights(level)
        next_progression.update(level=level, exp=exp, version=progression["version"] + 1, updatedAt=now,
            unlockedContentIds=sorted(contents_before | set(content_rights)),
            unlockedSkillIds=sorted(skills_before | set(skill_rights)))
        if progression.get("activeRunId") == run["runId"]:
            next_progression["activeRunId"] = ""
        receipt = {"receiptId": run["runId"], "runId": run["runId"], "contentId": run["contentId"],
            "earnedExp": earned, "awardedExp": earned, "appliedExp": applied, "basicExp": base,
            "firstClearExp": first_bonus, "beforeLevel": progression["level"], "beforeExp": progression["exp"],
            "afterLevel": level, "afterExp": exp, "progressionVersion": next_progression["version"],
            "newContentIds": sorted(set(content_rights) - contents_before),
            "newSkillIds": sorted(set(skill_rights) - skills_before), "bonusDayKey": day,
            "finishReason": reason, "settledAt": now, "grantedRewards": []}
        next_run = {**run, "status": "SETTLED", "version": run["version"] + 1, "receipt": receipt}
        # DynamoDB TTL must not delete a settled run: its permanent tombstone
        # prevents re-granting after the short-lived request ledger expires.
        next_run.pop("deadlineAt", None)
        receipt_row = {**self.key(player_id, "progression-receipt#" + run["runId"]), "version": 1,
                       "receipt": receipt, "acknowledged": False}
        next_skills = self.unlock_skills(skills, next_progression, now)
        rows = [(run, next_run), (progression, next_progression),
                (state, self.state_projection(state, next_progression, now)), (None, receipt_row)]
        if clear and run["contentId"] != "season_boss":
            reward_pairs = (self.stage_rewards(f'{run["stageNumber"]}-{run["stageLevel"]}', health == 1000)
                            if self.stage_rewards else run["stageDefinition"][3 if health == 1000 else 4])
            next_wallet, next_resources, next_skills, wc, rc, sc, next_heroes, hc = self.reward_grant(
                wallet, resources, next_skills, reward_pairs, now, heroes)
            if hc:
                rows.append((heroes, next_heroes))
            receipt["grantedRewards"] = [{"itemId": item, "count": count} for item, count in reward_pairs]
            if wc:
                next_wallet.update(version=wallet["version"] + 1, updatedAt=now)
                rows.append((wallet, next_wallet))
            if rc:
                rows.append((resources, next_resources))
            next_stages = copy.deepcopy(stages)
            item = next((s for s in next_stages["stages"] if f'{s["stageNumber"]}-{s["stageLevel"]}' == stage_key), None)
            if item is None:
                item = {"stageNumber": run["stageNumber"], "stageLevel": run["stageLevel"], "rewardBoxes": [
                    {"boxIndex": i, "unlocked": False, "claimed": False} for i in (1, 2, 3)]}
                next_stages["stages"].append(item)
            item["cleared"] = True
            for box in item["rewardBoxes"]:
                box["unlocked"] = bool(box.get("unlocked")) or health >= (0, 500, 1000)[box["boxIndex"] - 1]
            next_stages.update(version=stages["version"] + 1, updatedAt=now)
            rows.append((stages, next_stages))
            if self.box_after_clear:
                box_before, box_after = self.box_after_clear(player_id, next_stages, now)
                rows.append((box_before, box_after))
        rows.append((skills, next_skills))
        self.commit(rows)
        return self.response(player_id, receipt=receipt, replayed=False)

    def cancel(self, player_id, payload):
        run = self.require_run(player_id, payload)
        if run["status"] == "CANCELLED":
            return self.response(player_id, run=self.public_run(run), replayed=True)
        # A begun run can never claim a preparation refund, even after expiry.
        if run["status"] != "PREPARING":
            raise ProgressionError("BATTLE_RUN_NOT_PREPARING")
        now = int(self.clock())
        resources = self.read(player_id, "resource-state")
        next_resources = copy.deepcopy(resources)
        values = self.materialize_resources(resources, now)
        next_resources.update({k: v for k, v in values.items() if k != "nextEnergyRecoveryAt"})
        if run["costAmount"]:
            field = run["costType"]
            next_resources[field] = min(1_000_000_000,
                next_resources[field] + run["costAmount"])
        next_resources.update(version=resources["version"] + 1, updatedAt=now)
        progression = self.ensure(player_id)
        next_progression = {**progression, "version": progression["version"] + 1, "updatedAt": now}
        if progression.get("activeRunId") == run["runId"]:
            next_progression["activeRunId"] = ""
        state = self.read(player_id, "state")
        updated = {**run, "status": "CANCELLED", "version": run["version"] + 1}
        updated.pop("deadlineAt", None)
        self.commit([(run, updated), (resources, next_resources), (progression, next_progression),
                     (state, self.state_projection(state, next_progression, now))])
        return self.response(player_id, run=self.public_run(updated), replayed=False)

    def acknowledge(self, player_id, payload):
        receipt_ids = payload.get("receiptIds")
        if not isinstance(receipt_ids, list) or not 1 <= len(receipt_ids) <= 90:
            raise ProgressionError("BATTLE_REQUEST_INVALID", 422)
        rows = []
        for receipt_id in sorted({identifier(value) for value in receipt_ids}):
            row = self.read(player_id, "progression-receipt#" + receipt_id)
            if row and not row.get("acknowledged"):
                rows.append((row, {**row, "acknowledged": True, "version": row["version"] + 1}))
        if rows:
            self.commit(rows)
        return self.response(player_id, replayed=not rows)
