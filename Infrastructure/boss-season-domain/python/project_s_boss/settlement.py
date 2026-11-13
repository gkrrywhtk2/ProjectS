from .domain import (BossError, MAIL_DAYS, SYSTEM_ACTOR, digest, event, mail_id,
                     player_rank_key, public, queue_key, result_key, reward_for,
                     score_key, season_key)
from .storage import action, cancelled, get, put, query

PAGE_SIZE = 25
LEASE_SECONDS = 180


def add_totals(totals, rewards):
    result = dict(totals)
    for reward in rewards:
        item = reward["itemId"]
        result[item] = result.get(item, 0) + reward["quantity"]
    return result


class Settlement:
    def __init__(self, seasons):
        self.seasons = seasons
        self.table, self.players, self.db, self.audit = seasons.table, seasons.players, seasons.db, seasons.audit

    def retired(self, player_id):
        return get(self.players, {"pk": "retired-player#" + player_id, "sk": "reset"}) is not None

    def account_guard(self, player_id):
        return action("ConditionCheck", self.players,
                      {"pk": "retired-player#" + player_id, "sk": "reset"}, "attribute_not_exists(pk)")

    def claim(self, season_id, owner):
        job = get(self.table, season_key(season_id, "JOB"))
        if job is None or job["phase"] in {"COMPLETED", "FAILED"}:
            return None
        now = self.seasons.now()
        if job["leaseUntil"] > now and job["leaseOwner"] != owner:
            raise BossError("BOSS_SETTLEMENT_BUSY")
        updated = {**job, "version": job["version"] + 1, "leaseOwner": owner,
                   "leaseUntil": now + LEASE_SECONDS,
                   "leaseGeneration": job["leaseGeneration"] + (job["leaseOwner"] != owner)}
        try:
            self.db.transact_write_items(TransactItems=[put(self.table, updated, job["version"])])
        except Exception as error:
            if not cancelled(error):
                raise
            raise BossError("BOSS_SETTLEMENT_BUSY")
        return updated

    def commit(self, job, changes, actions=None):
        now = self.seasons.now()
        updated = {**job, **changes, "version": job["version"] + 1, "lastProgressAt": now}
        guard = action("Put", self.table, updated,
            "#v = :v AND leaseOwner = :owner AND leaseGeneration = :generation AND leaseUntil > :now",
            {":v": job["version"], ":owner": job["leaseOwner"],
             ":generation": job["leaseGeneration"], ":now": now}, {"#v": "version"})
        self.db.transact_write_items(TransactItems=[*(actions or []), guard])
        return updated

    def step(self, season_id, owner):
        job = self.claim(season_id, owner)
        if not job:
            return False
        season = self.seasons.season(season_id)
        if season["status"] != "CLOSED":
            raise BossError("BOSS_SETTLEMENT_NOT_CLOSED")
        phase = job["phase"]
        if phase == "SNAPSHOTTING":
            self.snapshot(season, job)
        elif phase == "PLANNING":
            self.plan(season, job)
        elif phase == "DELIVERING":
            self.deliver(season, job)
        elif phase == "VERIFYING":
            self.verify(season, job)
        else:
            raise BossError("BOSS_SETTLEMENT_PHASE_INVALID")
        return get(self.table, season_key(season_id, "JOB"))["phase"] not in {"FAILED", "COMPLETED"}

    def snapshot(self, season, job):
        page = query(self.players, "boss#" + season["seasonId"], "score#", PAGE_SIZE, job["cursor"])
        actions, count = [], job["participantCount"]
        for row in page.get("Items", []):
            if self.retired(row["playerId"]):
                continue
            personal = get(self.players, player_rank_key(season["seasonId"], row["playerId"]))
            if (not personal or row.get("status") != "ACTIVE" or personal.get("status") != "ACTIVE"
                    or row.get("score", 0) <= 0 or row["score"] != personal["score"]
                    or row.get("version") != personal.get("version") or personal.get("rankKey") != row["sk"]
                    or score_key(season["seasonId"], row["playerId"], row["score"])["sk"] != row["sk"]):
                if self.retired(row["playerId"]):
                    continue
                raise BossError("BOSS_RANKING_SNAPSHOT_INCONSISTENT")
            count += 1
            record = {**public(row), **season_key(season["seasonId"], f"RANK#{count:012d}"),
                      "seasonId": season["seasonId"], "rank": count, "snapshotHash": digest(public(row))}
            actions.extend([put(self.table, record), self.account_guard(row["playerId"])])
        cursor = page.get("LastEvaluatedKey")
        try:
            self.commit(job, {"participantCount": count, "cursor": cursor,
                              "phase": "SNAPSHOTTING" if cursor else "PLANNING"}, actions)
        except Exception as error:
            if not cancelled(error) or not any(self.retired(row["playerId"]) for row in page.get("Items", [])):
                raise
            # Retry from the unchanged cursor after a concurrent account retirement.
            return

    def plan(self, season, job):
        page = query(self.table, "SEASON#" + season["seasonId"], "RANK#", PAGE_SIZE, job["cursor"])
        eligible, mails, totals, actions = job["eligibleCount"], job["expectedMailCount"], job["expectedTotals"], []
        for row in page.get("Items", []):
            tier = reward_for(season["rewardTiers"], row["rank"], job["participantCount"])
            retired = self.retired(row["playerId"])
            rewards = tier["rewards"] if tier and not retired else []
            plan = {**row, "tierOrder": tier["tierOrder"] if tier else None, "rewards": rewards,
                    "rewardTableHash": season["rewardTableHash"], "participantCount": job["participantCount"]}
            plan["planHash"] = digest(public(plan))
            actions.append(action("Put", self.table, plan,
                                  "attribute_exists(pk) AND attribute_not_exists(planHash)"))
            if not retired:
                actions += [put(self.table, {**plan, **result_key(season["seasonId"], row["playerId"])}),
                            self.account_guard(row["playerId"])]
            if rewards:
                eligible += 1
                mails += len(rewards)
                totals = add_totals(totals, rewards)
        cursor = page.get("LastEvaluatedKey")
        changes = {"eligibleCount": eligible, "expectedMailCount": mails, "expectedTotals": totals,
                   "cursor": cursor, "phase": "PLANNING" if cursor else "DELIVERING"}
        if not cursor:
            epoch = self.seasons.now()
            changes.update(deliveryEpoch=epoch, mailExpiresAt=epoch + MAIL_DAYS * 86400)
        try:
            self.commit(job, changes, actions)
        except Exception as error:
            if not cancelled(error) or not any(self.retired(row["playerId"]) for row in page.get("Items", [])):
                raise
            return

    def skip_retired_award(self, job, row, cursor):
        totals = dict(job["expectedTotals"])
        for reward in row["rewards"]:
            totals[reward["itemId"]] -= reward["quantity"]
            if totals[reward["itemId"]] == 0:
                del totals[reward["itemId"]]
        return self.commit(job, {"cursor": cursor, "eligibleCount": job["eligibleCount"] - 1,
            "expectedMailCount": job["expectedMailCount"] - len(row["rewards"]), "expectedTotals": totals})

    def deliver(self, season, job):
        page = query(self.table, "SEASON#" + season["seasonId"], "RANK#", PAGE_SIZE, job["cursor"])
        for row in page.get("Items", []):
            cursor = {"pk": row["pk"], "sk": row["sk"]}
            if not row["rewards"]:
                job = self.commit(job, {"cursor": cursor})
                continue
            if self.seasons.now() >= job["mailExpiresAt"]:
                raise BossError("BOSS_AWARD_WINDOW_EXPIRED")
            player_id = row["playerId"]
            if self.retired(player_id):
                job = self.skip_retired_award(job, row, cursor)
                continue
            award_key = season_key(season["seasonId"], "AWARD#" + player_id)
            existing = get(self.table, award_key)
            if existing:
                # Ledger, progress and counters are committed together. Seeing an
                # earlier award beyond this cursor indicates manual data damage.
                raise BossError("BOSS_AWARD_PROGRESS_INCONSISTENT")
            ids = [mail_id(self.seasons.environment, season["seasonId"], player_id, index, job["deliveryEpoch"])
                   for index in range(len(row["rewards"]))]
            award = {**award_key, "seasonId": season["seasonId"], "playerId": player_id,
                     "rank": row["rank"], "planHash": row["planHash"], "mailIds": ids,
                     "rewards": row["rewards"], "mailExpiresAt": job["mailExpiresAt"],
                     "issuedAt": self.seasons.now()}
            actions = [action("ConditionCheck", self.players, {"pk": "player#" + player_id, "sk": "state"}, "attribute_exists(pk)"),
                       put(self.table, award), self.account_guard(player_id)]
            for index, reward in enumerate(row["rewards"]):
                mail = {"pk": "player#" + player_id, "sk": "mail#" + ids[index],
                        "mailId": ids[index], "scope": "PLAYER", "playerId": player_id, **reward,
                        "sentAt": job["deliveryEpoch"], "expiresAt": job["mailExpiresAt"],
                        "sourceType": "BOSS_SEASON", "seasonId": season["seasonId"], "finalRank": row["rank"],
                        "seasonNumber": season["sequence"], "rewardTier": row["tierOrder"],
                        "awardId": f"{season['seasonId']}:{player_id}", "rewardTableHash": season["rewardTableHash"],
                        "title": {"ko": f"{season['displayName']} 보스 랭킹 보상", "en": f"{season['displayName']} boss ranking reward",
                                  "ja": f"{season['displayName']} ボスランキング報酬"},
                        "body": {"ko": f"최종 {row['rank']}위 · 보상 구간 {row['tierOrder']}입니다. 기간 내 수령해 주세요.",
                                 "en": f"Final rank {row['rank']}, reward tier {row['tierOrder']}. Claim before expiry.",
                                 "ja": f"最終順位 {row['rank']}、報酬区分 {row['tierOrder']}。期限内にお受け取りください。"}}
                index_row = {**mail, "pk": "mail#admin", "mailExpiresAt": mail["expiresAt"]}
                del index_row["expiresAt"]
                actions += [put(self.players, mail), put(self.players, index_row)]
            actions += [action("Put", self.table, {**row, **result_key(season["seasonId"], player_id),
                                "mailIds": ids, "issuedAt": award["issuedAt"]}, "planHash = :hash", {":hash": row["planHash"]}),
                        put(self.audit, event(SYSTEM_ACTOR, "BOSS_SEASON_REWARD_SENT",
                            {"type": "BOSS_SEASON_REWARD", "id": player_id, "seasonId": season["seasonId"]},
                            {}, public(award), self.seasons.now(), "Final ranking reward delivery"))]
            try:
                job = self.commit(job, {"cursor": cursor, "deliveredCount": job["deliveredCount"] + 1,
                    "deliveredMailCount": job["deliveredMailCount"] + len(ids),
                    "deliveredTotals": add_totals(job["deliveredTotals"], row["rewards"])}, actions)
            except Exception as error:
                if not cancelled(error) or not self.retired(player_id):
                    raise
                job = self.skip_retired_award(job, row, cursor)
        if not page.get("LastEvaluatedKey"):
            self.commit(job, {"phase": "VERIFYING", "cursor": None,
                              "verifiedCount": 0, "verifiedMailCount": 0, "verifiedTotals": {}})

    def verify(self, season, job):
        page = query(self.table, "SEASON#" + season["seasonId"], "AWARD#", PAGE_SIZE, job["cursor"])
        count, mails, totals = job["verifiedCount"], job["verifiedMailCount"], job["verifiedTotals"]
        for award in page.get("Items", []):
            count += 1
            mails += len(award["mailIds"])
            totals = add_totals(totals, award["rewards"])
        cursor = page.get("LastEvaluatedKey")
        changes = {"verifiedCount": count, "verifiedMailCount": mails, "verifiedTotals": totals, "cursor": cursor}
        actions = []
        if not cursor:
            if (count != job["eligibleCount"] or count != job["deliveredCount"]
                    or mails != job["expectedMailCount"] or mails != job["deliveredMailCount"]
                    or totals != job["expectedTotals"] or totals != job["deliveredTotals"]):
                raise BossError("BOSS_SETTLEMENT_TOTAL_MISMATCH")
            changes.update(phase="COMPLETED", completedAt=self.seasons.now(), leaseUntil=0)
            actions += [action("Delete", self.table, queue_key(season)),
                        put(self.audit, event(SYSTEM_ACTOR, "BOSS_SETTLEMENT_COMPLETED",
                            {"type": "BOSS_SEASON", "id": season["seasonId"]}, {},
                            {"participantCount": job["participantCount"], "awardedCount": count,
                             "mailCount": mails, "totals": totals}, self.seasons.now(), "Verified all season awards"))]
        self.commit(job, changes, actions)

    def fail(self, season_id, owner, error):
        job = get(self.table, season_key(season_id, "JOB"))
        if not job or job["phase"] in {"COMPLETED", "FAILED"} or job["leaseOwner"] != owner:
            return
        if job["leaseUntil"] <= self.seasons.now():
            return
        self.commit(job, {"phase": "FAILED", "resumePhase": job["phase"],
                          "error": str(error)[:500], "failedAt": self.seasons.now(), "leaseUntil": 0},
                    [action("Delete", self.table, queue_key(self.seasons.season(season_id)))])

    def release(self, season_id, owner):
        job = get(self.table, season_key(season_id, "JOB"))
        if job and job["leaseOwner"] == owner and job["leaseUntil"] > self.seasons.now() and job["phase"] not in {"FAILED", "COMPLETED"}:
            self.commit(job, {"leaseUntil": 0, "leaseOwner": ""})
