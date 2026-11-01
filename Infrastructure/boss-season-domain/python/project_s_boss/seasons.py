import time

from .domain import (BossError, SERIES_KEY, SYSTEM_ACTOR, digest, encode_cursor, event,
                     identifier, integer, month_end, public, queue_key, request_id,
                     result_key, season_index, season_key, validate_rewards)
from .storage import action, cancelled, get, put, query


def _audit_reason(value):
    if value is None:
        return ""
    if not isinstance(value, str) or len(value.strip()) > 500:
        raise BossError("BOSS_REQUEST_INVALID", 422)
    return value.strip()


class Seasons:
    def __init__(self, table, players, audit, dynamodb, environment, clock=None):
        if environment not in {"dev", "live"}:
            raise ValueError("Unknown boss environment")
        self.table, self.players, self.audit, self.db = table, players, audit, dynamodb
        self.environment, self.clock = environment, clock or time.time

    def now(self):
        return int(self.clock())

    def pointer(self):
        row = get(self.table, SERIES_KEY)
        if row is None:
            raise BossError("BOSS_SEASON_NOT_CONFIGURED", 503)
        return row

    def season(self, season_id):
        row = get(self.table, season_key(season_id))
        if row is None:
            raise BossError("BOSS_SEASON_NOT_FOUND", 404)
        return row

    def current(self):
        pointer = self.pointer()
        season = self.season(pointer["currentSeasonId"])
        return {"current": public(season), "next": public(get(self.table, season_key(pointer["nextSeasonId"]))),
                "serverNow": self.now(), "automationEnabled": pointer["automationEnabled"],
                "version": pointer["version"], "transitionStatus": pointer["transitionStatus"]}

    def game_current(self):
        state = self.current()
        return {**state["current"], "serverNow": state["serverNow"],
                "nextSeason": state["next"], "transitionStatus": state["transitionStatus"]}

    def active(self, season_id=None):
        pointer = self.pointer()
        if season_id and season_id != pointer["currentSeasonId"]:
            raise BossError("BOSS_SEASON_CLOSED")
        season = self.season(pointer["currentSeasonId"])
        self.check_active(season)
        return season

    def check_active(self, season):
        if season["status"] != "ACTIVE" or not season["startsAt"] <= self.now() < season["endsAt"]:
            raise BossError("BOSS_SEASON_CLOSED")

    def guard(self, season):
        self.check_active(season)
        return action("ConditionCheck", self.table, season_key(season["seasonId"]),
                      "#s = :active AND #v = :v AND startsAt <= :now AND endsAt > :now",
                      {":active": "ACTIVE", ":v": season["version"], ":now": self.now()},
                      {"#s": "status", "#v": "version"})

    def list(self, limit=25, cursor=None):
        page = query(self.table, "SEASONS#boss-main", "SEASON#", limit, cursor, reverse=True, environment=self.environment)
        return {"items": [{**public(row), "settlement": self.settlement(row["seasonId"])}
                          for row in page.get("Items", [])],
                "nextCursor": encode_cursor(page.get("LastEvaluatedKey"), self.environment), "serverNow": self.now()}

    def catalog(self, limit=50, cursor=None):
        page = query(self.table, "CATALOG", limit=limit, cursor=cursor, environment=self.environment)
        return {"items": [public(row) for row in page.get("Items", [])],
                "nextCursor": encode_cursor(page.get("LastEvaluatedKey"), self.environment)}

    def configuration(self, content_id, reward_version):
        content = get(self.table, {"pk": "CATALOG", "sk": "CONTENT#" + identifier(content_id)})
        rewards = get(self.table, {"pk": "REWARD_TABLE#" + identifier(reward_version), "sk": "META"})
        if content is None or rewards is None:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        tiers = validate_rewards(rewards["rewardTiers"])
        if digest(tiers) != rewards.get("rewardTableHash"):
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        return {"contentId": content_id, "bossId": content["bossId"],
                "durationSeconds": integer(content["durationSeconds"], 1, 3600),
                "minimumClientBuild": integer(content["minimumClientBuild"], 1, 2147483647),
                "rewardTableVersion": reward_version, "rewardTableHash": digest(tiers),
                "rewardTiers": tiers}

    @staticmethod
    def content_configuration(content):
        if not isinstance(content, dict) or set(content) != {"contentId", "bossId", "durationSeconds", "minimumClientBuild"}:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        if not isinstance(content["bossId"], str) or not 1 <= len(content["bossId"]) <= 64:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        return {"contentId": identifier(content["contentId"]), "bossId": content["bossId"],
                "durationSeconds": integer(content["durationSeconds"], 1, 3600),
                "minimumClientBuild": integer(content["minimumClientBuild"], 1, 2147483647)}

    def register_catalog(self, content, rewards, actor, reason):
        """Publish immutable versions; an identical rerun is safe after a lost response."""
        if actor.get("role") != "admin":
            raise BossError("ADMIN_ROLE_REQUIRED", 403)
        reason = _audit_reason(reason)
        if content is None and rewards is None:
            raise BossError("BOSS_REQUEST_INVALID", 422)
        rows = []
        if content is not None:
            content = self.content_configuration(content)
            rows.append({"pk": "CATALOG", "sk": "CONTENT#" + content["contentId"], "kind": "CONTENT", **content})
        if rewards is not None:
            if not isinstance(rewards, dict) or set(rewards) != {"rewardTableVersion", "rewardTableHash", "rewardTiers"}:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
            tiers = validate_rewards(rewards["rewardTiers"])
            version, hashed = identifier(rewards["rewardTableVersion"]), digest(tiers)
            if rewards["rewardTableHash"] != hashed:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
            rows += [{"pk": "REWARD_TABLE#" + version, "sk": "META", "rewardTableVersion": version,
                      "rewardTiers": tiers, "rewardTableHash": hashed},
                     {"pk": "CATALOG", "sk": "REWARD_TABLE#" + version, "kind": "REWARD_TABLE",
                      "rewardTableVersion": version, "rewardTableHash": hashed}]
        actions, added = [], []
        for row in rows:
            previous = get(self.table, {"pk": row["pk"], "sk": row["sk"]})
            if previous is not None and previous != row:
                raise BossError("BOSS_CATALOG_VERSION_EXISTS")
            if previous is None:
                actions.append(put(self.table, row))
                added.append(public(row))
        if not actions:
            return {"registered": False, "replayed": True}
        actions.append(put(self.audit, event(actor, "BOSS_CATALOG_REGISTERED",
            {"type": "BOSS_CATALOG", "id": "boss-main"}, {}, {"entries": added}, self.now(), reason.strip())))
        try:
            self.db.transact_write_items(TransactItems=actions)
        except Exception as error:
            if not cancelled(error):
                raise
            if all(get(self.table, {"pk": row["pk"], "sk": row["sk"]}) == row for row in rows):
                return {"registered": False, "replayed": True}
            raise BossError("BOSS_CATALOG_VERSION_EXISTS")
        return {"registered": True, "replayed": False}

    def validate_snapshot(self, season):
        config = self.configuration(season["contentId"], season["rewardTableVersion"])
        if any(season.get(key) != value for key, value in config.items()):
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        if season["endsAt"] <= season["startsAt"]:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)

    @staticmethod
    def new_season(sequence, starts_at, config, status="PLANNED", ends_at=None):
        season_id = f"season-{sequence:02d}"
        return {**season_key(season_id), "seasonId": season_id, "sequence": sequence,
                "displayName": f"SEASON {sequence:02d}", "status": status,
                "startsAt": starts_at, "endsAt": ends_at or month_end(starts_at),
                "timezone": "Asia/Seoul", "endMode": "MONTH_END", "version": 1,
                "nextSeasonId": f"season-{sequence + 1:02d}", **config}

    def bootstrap(self, content, rewards, starts_at=None, ends_at=None, enabled=False, actor=None):
        """All-or-nothing seed. A rerun never overwrites schedules or rankings."""
        if get(self.table, SERIES_KEY):
            return self.current()
        tiers = validate_rewards(rewards["rewardTiers"])
        version = identifier(rewards["rewardTableVersion"])
        content = self.content_configuration(content)
        if rewards.get("rewardTableHash") != digest(tiers):
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        config = {**content,
                  "rewardTableVersion": version, "rewardTableHash": digest(tiers), "rewardTiers": tiers}
        start = integer(starts_at if starts_at is not None else self.now(), 1)
        end = integer(ends_at if ends_at is not None else month_end(self.now()), 1)
        if not start <= self.now() < end:
            raise BossError("BOSS_SEASON_END_INVALID", 422)
        first = self.new_season(1, start, config, "ACTIVE", end)
        first["endMode"] = "MONTH_END" if end == month_end(start) else "CUSTOM_TIME"
        following = self.new_season(2, end, config)
        rows = [first, season_index(first), following, season_index(following),
                {**SERIES_KEY, "currentSeasonId": first["seasonId"],
                 "nextSeasonId": following["seasonId"], "version": 1,
                 "automationEnabled": bool(enabled), "transitionStatus": "READY"},
                {"pk": "CATALOG", "sk": "CONTENT#" + config["contentId"], "kind": "CONTENT", **content},
                {"pk": "REWARD_TABLE#" + version, "sk": "META", "rewardTableVersion": version,
                 "rewardTiers": tiers, "rewardTableHash": digest(tiers)},
                {"pk": "CATALOG", "sk": "REWARD_TABLE#" + version, "kind": "REWARD_TABLE",
                 "rewardTableVersion": version, "rewardTableHash": digest(tiers)}]
        try:
            self.db.transact_write_items(TransactItems=[*[put(self.table, row) for row in rows],
                put(self.audit, event(actor or SYSTEM_ACTOR, "BOSS_SEASON_INITIALIZED",
                    {"type": "BOSS_SEASON", "id": first["seasonId"]}, {},
                    {"current": public(first), "next": public(following), "automationEnabled": bool(enabled)},
                    self.now(), "Conditional first season initialization"))])
        except Exception as error:
            if not cancelled(error) or get(self.table, SERIES_KEY) is None:
                raise
        return self.current()

    def mutate(self, season_id, operation, payload, actor):
        if actor.get("role") != "admin":
            raise BossError("ADMIN_ROLE_REQUIRED", 403)
        fields = {"schedule": {"endMode", "endsAt"},
                  "configuration": {"contentId", "rewardTableVersion"},
                  "retry": set(), "automation": {"enabled"}}
        if operation not in fields or not isinstance(payload, dict) or set(payload) - {"reason"} != fields[operation] | {"requestId", "expectedVersion"}:
            raise BossError("BOSS_REQUEST_INVALID", 422)
        req = request_id(payload["requestId"])
        expected = integer(payload["expectedVersion"], 1)
        reason = _audit_reason(payload.get("reason"))
        payload = {"reason": "", **payload}
        hashed = digest({"action": "boss-season-" + operation, "seasonId": season_id, **payload})
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{req}", "sk": "RESULT"}
        existing = get(self.audit, ledger_key)
        if existing:
            return self.replay(existing, hashed)
        now = self.now()
        before = self.pointer() if operation == "automation" else self.season(season_id)
        actions = []
        if operation == "retry":
            before = get(self.table, season_key(season_id, "JOB"))
            if not before:
                raise BossError("BOSS_SETTLEMENT_NOT_STARTED")
        if before["version"] != expected:
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        after = {**before, "version": expected + 1}
        if operation == "schedule":
            self.check_active(before)
            mode = payload["endMode"]
            if mode not in {"MONTH_END", "CUSTOM_TIME"} or (mode == "MONTH_END" and payload["endsAt"] is not None):
                raise BossError("BOSS_SEASON_END_INVALID", 422)
            end = month_end(now) if mode == "MONTH_END" else integer(payload["endsAt"], 1)
            if end < now + 300:
                raise BossError("BOSS_SEASON_END_INVALID", 422)
            following = self.season(before["nextSeasonId"])
            if following["status"] != "PLANNED":
                raise BossError("BOSS_SEASON_VERSION_CONFLICT")
            updated = {**following, "version": following["version"] + 1,
                       "startsAt": end, "endsAt": month_end(end)}
            after.update(endsAt=end, endMode=mode)
            actions += [put(self.table, updated, following["version"]),
                        put(self.table, season_index(updated), following["version"])]
        elif operation == "configuration":
            if before["status"] != "PLANNED":
                raise BossError("BOSS_SEASON_CONFIGURATION_LOCKED")
            after.update(self.configuration(payload["contentId"], payload["rewardTableVersion"]))
        elif operation == "retry":
            if before["phase"] == "COMPLETED":
                raise BossError("BOSS_SETTLEMENT_ALREADY_COMPLETE")
            if before["phase"] != "FAILED":
                raise BossError("BOSS_SETTLEMENT_BUSY")
            after.update(phase=before["resumePhase"], error=None, leaseOwner="", leaseUntil=0,
                         leaseGeneration=before.get("leaseGeneration", 0) + 1, lastProgressAt=now)
            actions.append(put(self.table, {**queue_key(self.season(season_id)), "seasonId": season_id}))
        else:
            if not isinstance(payload["enabled"], bool):
                raise BossError("BOSS_REQUEST_INVALID", 422)
            after["automationEnabled"] = payload["enabled"]
        actions.append(put(self.table, after, before["version"]))
        if operation in {"schedule", "configuration"}:
            actions.append(put(self.table, season_index(after), before["version"]))
        response = {"value": public(after), "replayed": False, "serverNow": now}
        actions += [put(self.audit, event(actor, "BOSS_SEASON_" + operation.upper(),
                    {"type": "BOSS_SEASON", "id": season_id or "boss-main"},
                    public(before), public(after), now, reason.strip(), req)),
                    put(self.audit, {**ledger_key, "requestHash": hashed, "response": response,
                                     "createdAt": now, "expiresAt": now + 30 * 86400})]
        try:
            self.db.transact_write_items(TransactItems=actions)
            return response
        except Exception as error:
            if not cancelled(error):
                raise
            existing = get(self.audit, ledger_key)
            if existing:
                return self.replay(existing, hashed)
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")

    def migrate_current_duration(self, season_id, payload, actor, apply=False):
        """Audited CLI-only correction; retain the season, ranking, rewards and schedule."""
        if actor.get("role") != "admin":
            raise BossError("ADMIN_ROLE_REQUIRED", 403)
        fields = {"requestId", "expectedVersion", "reason", "expectedContentId",
                  "expectedDurationSeconds", "contentId", "durationSeconds", "expectedNextVersion"}
        if not isinstance(payload, dict) or set(payload) - {"reason"} != fields - {"reason"}:
            raise BossError("BOSS_REQUEST_INVALID", 422)
        season_id = identifier(season_id)
        req = request_id(payload["requestId"])
        expected = integer(payload["expectedVersion"], 1)
        old_id, new_id = identifier(payload["expectedContentId"]), identifier(payload["contentId"])
        old_duration = integer(payload["expectedDurationSeconds"], 1, 3600)
        duration = integer(payload["durationSeconds"], 1, 3600)
        next_version = payload["expectedNextVersion"]
        if next_version is not None:
            next_version = integer(next_version, 1)
        reason = _audit_reason(payload.get("reason"))
        payload = {"reason": "", **payload}
        if old_id == new_id or old_duration == duration:
            raise BossError("BOSS_REQUEST_INVALID", 422)
        hashed = digest({"action": "boss-season-duration-migration", "environment": self.environment,
                         "seasonId": season_id, **payload})
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{req}", "sk": "RESULT"}
        previous = get(self.audit, ledger_key)
        if previous:
            return self.replay(previous, hashed)

        pointer = self.pointer()
        if pointer["currentSeasonId"] != season_id:
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        before = self.season(season_id)
        self.check_active(before)
        if (before["version"] != expected or before["contentId"] != old_id
                or before["durationSeconds"] != old_duration):
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        self.validate_snapshot(before)
        content = self.content_configuration({"contentId": new_id, "bossId": before["bossId"],
            "durationSeconds": duration, "minimumClientBuild": before["minimumClientBuild"]})
        catalog = {"pk": "CATALOG", "sk": "CONTENT#" + new_id, "kind": "CONTENT", **content}
        existing_catalog = get(self.table, {"pk": catalog["pk"], "sk": catalog["sk"]})
        if existing_catalog is not None and existing_catalog != catalog:
            raise BossError("BOSS_CATALOG_VERSION_EXISTS")
        after = {**before, **content, "version": expected + 1}
        following = get(self.table, season_key(pointer["nextSeasonId"]))
        updated_next = following
        if next_version is not None:
            if (following is None or following["status"] != "PLANNED"
                    or following["version"] != next_version or following["contentId"] != old_id
                    or following["bossId"] != before["bossId"]
                    or following["durationSeconds"] != old_duration):
                raise BossError("BOSS_SEASON_VERSION_CONFLICT")
            self.validate_snapshot(following)
            updated_next = {**following, **content, "version": next_version + 1,
                            "minimumClientBuild": following["minimumClientBuild"]}
            # The same immutable content ID cannot carry a different minimum build.
            if following["minimumClientBuild"] != content["minimumClientBuild"]:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)

        now = self.now()
        plan = {"environment": self.environment, "requestId": req, "seasonId": season_id,
                "currentBefore": public(before), "currentAfter": public(after),
                "nextBefore": public(following), "nextAfter": public(updated_next),
                "content": public(catalog), "updatesNext": next_version is not None,
                "nextCompatible": updated_next is not None and updated_next.get("contentId") == new_id
                    and updated_next.get("durationSeconds") == duration,
                "serverNow": now, "replayed": False}
        if not apply:
            return {**plan, "dryRun": True, "applied": False}

        actions = [action("ConditionCheck", self.table, SERIES_KEY,
            "#v = :v AND currentSeasonId = :current", {":v": pointer["version"], ":current": season_id}, {"#v": "version"}),
            action("Put", self.table, after,
                "#v = :v AND #s = :active AND startsAt <= :now AND endsAt > :now",
                {":v": expected, ":active": "ACTIVE", ":now": now}, {"#v": "version", "#s": "status"}),
            put(self.table, season_index(after), expected)]
        if existing_catalog is None:
            actions.append(put(self.table, catalog))
        else:
            actions.append(action("ConditionCheck", self.table, {"pk": catalog["pk"], "sk": catalog["sk"]},
                                  "attribute_exists(pk)"))
        if next_version is not None:
            actions += [put(self.table, updated_next, next_version),
                        put(self.table, season_index(updated_next), next_version)]
        response = {**plan, "dryRun": False, "applied": True}
        actions += [put(self.audit, event(actor, "BOSS_SEASON_DURATION_MIGRATED",
                {"type": "BOSS_SEASON", "id": season_id},
                {"current": public(before), "next": public(following)},
                {"current": public(after), "next": public(updated_next), "content": public(catalog)},
                now, reason.strip(), req)),
            put(self.audit, {**ledger_key, "requestHash": hashed, "response": response,
                            "createdAt": now, "expiresAt": now + 30 * 86400})]
        try:
            self.db.transact_write_items(TransactItems=actions)
        except Exception as error:
            if not cancelled(error):
                raise
            previous = get(self.audit, ledger_key)
            if previous:
                return self.replay(previous, hashed)
            raise BossError("BOSS_SEASON_VERSION_CONFLICT")
        return response

    @staticmethod
    def replay(ledger, hashed):
        if ledger.get("requestHash") != hashed:
            raise BossError("REQUEST_ID_REUSE_MISMATCH")
        return {**ledger["response"], "replayed": True}

    def settlement(self, season_id):
        self.season(season_id)
        return public(get(self.table, season_key(season_id, "JOB"))) or {
            "phase": "NOT_CLOSED", "version": 0, "seasonId": season_id}

    def award(self, season_id, player_id):
        self.season(season_id)
        row = get(self.table, result_key(season_id, player_id))
        if row is None:
            raise BossError("BOSS_RANKING_ENTRY_NOT_FOUND", 404)
        return self.with_delivery(row)

    def awards(self, season_id, limit=25, cursor=None):
        job = self.settlement(season_id)
        if job["phase"] in {"NOT_CLOSED", "PENDING", "SNAPSHOTTING", "PLANNING"} or job.get("resumePhase") in {"PENDING", "SNAPSHOTTING", "PLANNING"} and job["phase"] == "FAILED":
            return {"items": [], "nextCursor": None, "phase": job["phase"]}
        page = query(self.table, "SEASON#" + season_id, "RANK#", limit, cursor, environment=self.environment)
        return {"items": [self.with_delivery(row) for row in page.get("Items", [])],
                "nextCursor": encode_cursor(page.get("LastEvaluatedKey"), self.environment), "phase": job["phase"]}

    def with_delivery(self, row):
        award = get(self.table, season_key(row["seasonId"], "AWARD#" + row["playerId"]))
        result = {**public(row), "deliveryStatus": "SENT" if award else "PENDING" if row.get("rewards") else "NO_REWARD", "mails": []}
        if award:
            for mail_id in award["mailIds"]:
                receipt = get(self.players, {"pk": "player#" + row["playerId"], "sk": "mail-claim#" + mail_id})
                expired = self.now() >= award["mailExpiresAt"]
                status = "CLAIMED" if receipt else "HISTORY_EXPIRED" if self.now() >= award["mailExpiresAt"] + 30 * 86400 else "EXPIRED" if expired else "UNCLAIMED"
                result["mails"].append({"mailId": mail_id, "status": status,
                                        "claimedAt": receipt.get("claimedAt") if receipt else None})
        return result

    def advance(self):
        """Close a due season and open its successor in one transaction when valid."""
        pointer = self.pointer()
        if not pointer["automationEnabled"]:
            return False
        current = self.season(pointer["currentSeasonId"])
        if current["status"] == "ACTIVE" and self.now() < current["endsAt"]:
            return False
        following = get(self.table, season_key(pointer["nextSeasonId"]))
        valid = following is not None and following.get("status") == "PLANNED" and following.get("startsAt") == current["endsAt"]
        try:
            if valid:
                self.validate_snapshot(following)
        except (BossError, KeyError, TypeError):
            valid = False
        if current["status"] == "CLOSED" and not valid:
            return False
        now, actions = self.now(), []
        closed = {**current, "status": "CLOSED", "version": current["version"] + 1, "closedAt": now}
        if current["status"] == "ACTIVE":
            job = {**season_key(current["seasonId"], "JOB"), "seasonId": current["seasonId"],
                   "phase": "SNAPSHOTTING", "version": 1, "participantCount": 0,
                   "eligibleCount": 0, "expectedMailCount": 0, "expectedTotals": {},
                   "deliveredCount": 0, "deliveredMailCount": 0, "deliveredTotals": {},
                   "cursor": None, "leaseOwner": "", "leaseUntil": 0, "leaseGeneration": 0,
                   "lastProgressAt": now, "createdAt": now}
            actions += [put(self.table, closed, current["version"]),
                        put(self.table, season_index(closed), current["version"]),
                        put(self.table, job),
                        put(self.table, {**queue_key(current), "seasonId": current["seasonId"]})]
        updated_pointer = {**pointer, "version": pointer["version"] + 1,
                           "transitionStatus": "READY" if valid else "WAITING_NEXT"}
        if valid:
            activated = {**following, "status": "ACTIVE", "version": following["version"] + 1}
            config = {key: following[key] for key in ("contentId", "bossId", "durationSeconds",
                      "minimumClientBuild", "rewardTableVersion", "rewardTableHash", "rewardTiers")}
            planned = self.new_season(following["sequence"] + 1, following["endsAt"], config)
            updated_pointer.update(currentSeasonId=following["seasonId"], nextSeasonId=planned["seasonId"])
            actions += [put(self.table, activated, following["version"]),
                        put(self.table, season_index(activated), following["version"]),
                        put(self.table, planned), put(self.table, season_index(planned))]
        actions += [put(self.table, updated_pointer, pointer["version"]),
                    put(self.audit, event(SYSTEM_ACTOR, "BOSS_SEASON_TRANSITION", {"type": "BOSS_SEASON", "id": current["seasonId"]},
                        public(pointer), public(updated_pointer), now, "Scheduled season boundary"))]
        try:
            self.db.transact_write_items(TransactItems=actions)
            return valid
        except Exception as error:
            if not cancelled(error):
                raise
            return False
