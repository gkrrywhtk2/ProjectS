import time
from boto3.dynamodb.types import TypeDeserializer

from .domain import (BossError, MAX_SCORE, digest, integer, plain, player_rank_key,
                     public, request_id, score_key)
from .storage import action, cancelled, get, put, query, serialize


class BossGame:
    MAX_RECORD_SKILLS = 5
    MAX_RECORD_SKILL_LEVEL = 20

    def __init__(self, seasons, hero_ids=None, skill_ids=None):
        self.seasons = seasons
        self.players, self.table, self.db = seasons.players, seasons.table, seasons.db
        # Kept as optional arguments for older adapters. A public record is
        # display metadata and must not depend on the server's content release.

    def record_loadout(self, value):
        """Validate the optional public record and copy only its allowed fields."""
        try:
            if not isinstance(value, dict) or not {"schemaVersion", "heroId", "heroLevel", "skills"}.issubset(value):
                raise ValueError()
            integer(value["schemaVersion"], 1, 1)
            hero_id = value["heroId"]
            if not isinstance(hero_id, str) or not hero_id.strip() or len(hero_id) > 64 or not hero_id.isprintable():
                raise ValueError()
            hero_level = integer(value["heroLevel"], 1, 1000)
            skills = value["skills"]
            if not isinstance(skills, list) or not 1 <= len(skills) <= self.MAX_RECORD_SKILLS:
                raise ValueError()
            copied, seen = [], set()
            for skill in skills:
                if not isinstance(skill, dict) or not {"skillId", "level"}.issubset(skill):
                    raise ValueError()
                skill_id = integer(skill["skillId"], 0, 2_147_483_647)
                if skill_id in seen:
                    raise ValueError()
                seen.add(skill_id)
                copied.append({"skillId": skill_id,
                               "level": integer(skill["level"], 0, self.MAX_RECORD_SKILL_LEVEL)})
            return {"schemaVersion": 1, "heroId": hero_id, "heroLevel": hero_level, "skills": copied}
        except (BossError, ValueError):
            raise BossError("BOSS_RECORD_LOADOUT_INVALID", 422) from None

    @staticmethod
    def run_key(player_id, run_id):
        return {"pk": "PLAYER#" + player_id, "sk": "RUN#" + run_id}

    def start(self, player_id, payload, client_build):
        if not isinstance(payload, dict) or not {"seasonId", "contentId", "requestId"}.issubset(payload):
            raise BossError("BOSS_REQUEST_INVALID", 422)
        run_id = request_id(payload["requestId"])
        hashed = digest(payload)
        key = self.run_key(player_id, run_id)
        previous = get(self.table, key)
        if previous:
            if previous["startHash"] != hashed:
                raise BossError("REQUEST_ID_REUSE_MISMATCH")
            if previous["status"] == "FINISHED":
                raise BossError("BOSS_RUN_ALREADY_FINISHED")
            return {**previous["startResponse"], "serverNow": self.seasons.now(),
                    "endsAt": self.seasons.season(previous["seasonId"])["endsAt"], "replayed": True}
        season = self.seasons.active(payload["seasonId"])
        if payload["contentId"] != season["contentId"]:
            raise BossError("BOSS_CONTENT_MISMATCH", 422)
        if client_build < season["minimumClientBuild"]:
            raise BossError("UPDATE_REQUIRED", 426)
        now = self.seasons.now()
        if now + season["durationSeconds"] + 10 > season["endsAt"]:
            raise BossError("BOSS_SEASON_ENDING")
        personal = get(self.players, player_rank_key(season["seasonId"], player_id))
        if personal and personal.get("status") == "REMOVED":
            raise BossError("BOSS_RANKING_REMOVED", 403)
        response = {"seasonId": season["seasonId"], "contentId": season["contentId"],
                    "runId": run_id, "startsAt": now, "endsAt": season["endsAt"],
                    "serverNow": now, "replayed": False}
        row = {**key, **response, "playerId": player_id, "status": "RUNNING", "version": 1,
               "startHash": hashed, "startResponse": response}
        try:
            self.db.transact_write_items(TransactItems=[self.seasons.guard(season),
                action("ConditionCheck", self.players, {"pk": "player#" + player_id, "sk": "state"}, "attribute_exists(pk)"),
                put(self.table, row)])
        except Exception as error:
            if not cancelled(error):
                raise
            existing = get(self.table, key)
            if existing:
                if existing["startHash"] != hashed:
                    raise BossError("REQUEST_ID_REUSE_MISMATCH")
                if existing["status"] == "FINISHED":
                    raise BossError("BOSS_RUN_ALREADY_FINISHED")
                return {**existing["startResponse"], "serverNow": self.seasons.now(),
                        "endsAt": self.seasons.season(existing["seasonId"])["endsAt"], "replayed": True}
            self.seasons.active(payload["seasonId"])
            raise BossError("BOSS_RANKING_CONFLICT")
        return response

    def submit(self, player_id, state, payload):
        required = {"seasonId", "runId", "requestId", "score"}
        if not isinstance(payload, dict) or not required.issubset(payload):
            raise BossError("BOSS_REQUEST_INVALID", 422)
        req, run_id = request_id(payload["requestId"]), request_id(payload["runId"])
        score = integer(payload["score"], 0, MAX_SCORE)
        hashed = digest(payload)
        operation_key = {"pk": "player#" + player_id, "sk": "operation#" + req}
        previous = get(self.players, operation_key)
        if previous:
            return self.replay(previous, hashed)
        run = get(self.table, self.run_key(player_id, run_id))
        if run is None or run["seasonId"] != payload["seasonId"]:
            raise BossError("BOSS_RUN_INVALID")
        if run["status"] == "FINISHED":
            return self.replay(run, hashed)
        record_loadout = None
        if "recordLoadout" in payload:
            try:
                record_loadout = self.record_loadout(payload["recordLoadout"])
            except BossError as error:
                if error.code != "BOSS_RECORD_LOADOUT_INVALID":
                    raise
                # A malformed or newer display record cannot reject the score.
                # Store no record rather than exposing unbounded/unknown data.
        season = self.seasons.active(run["seasonId"])
        current = get(self.players, player_rank_key(season["seasonId"], player_id))
        if current and current.get("status") == "REMOVED":
            raise BossError("BOSS_RANKING_REMOVED", 403)
        now = self.seasons.now()
        best = max(score, int((current or {}).get("score", 0)))
        response = {"seasonId": season["seasonId"], "bestScore": best, "replayed": False}
        actions = [self.seasons.guard(season),
                   put(self.table, {**run, "status": "FINISHED", "version": run["version"] + 1,
                                    "finishedAt": now, "requestHash": hashed, "response": response}, run["version"]),
                   put(self.players, {**operation_key, "command": "SubmitBossScore", "requestHash": hashed,
                                      "response": response, "createdAt": now, "expiresAt": now + 30 * 86400})]
        personal_key = player_rank_key(season["seasonId"], player_id)
        if score > int((current or {}).get("score", 0)):
            profile = state.get("profile") or {}
            sorted_key = score_key(season["seasonId"], player_id, score)
            row = {**personal_key, "playerId": player_id, "seasonId": season["seasonId"],
                   "score": score, "rankKey": sorted_key["sk"], "status": "ACTIVE",
                   "recordId": run_id, "recordedAt": now, "recordLoadout": record_loadout,
                   "recordScore": score,
                   "version": (current or {}).get("version", 0) + 1,
                   "displayName": (profile.get("displayName") or "Player")[:24],
                   "languageCode": profile.get("languageCode") or "en",
                   "countryCode": profile.get("countryCode") or "",
                   "profileIconId": profile.get("equippedProfileIconId") or "0", "updatedAt": now}
            actions += [put(self.players, row, current["version"] if current else None),
                        put(self.players, {**row, **sorted_key})]
            if current and current.get("rankKey"):
                actions.append(action("Delete", self.players, {"pk": "boss#" + season["seasonId"],
                                      "sk": current["rankKey"]}, "attribute_exists(pk)"))
        else:
            actions.append(action("ConditionCheck", self.players, personal_key,
                "#v = :v AND #s = :active" if current else "attribute_not_exists(pk)",
                {":v": current["version"], ":active": "ACTIVE"} if current else None,
                {"#v": "version", "#s": "status"} if current else None))
        try:
            self.db.transact_write_items(TransactItems=actions)
        except Exception as error:
            if not cancelled(error):
                raise
            previous = get(self.players, operation_key)
            if previous:
                return self.replay(previous, hashed)
            latest_run = get(self.table, self.run_key(player_id, run_id))
            if latest_run and latest_run["status"] == "FINISHED":
                return self.replay(latest_run, hashed)
            self.seasons.active(run["seasonId"])
            latest = get(self.players, personal_key)
            if latest and latest.get("status") == "REMOVED":
                raise BossError("BOSS_RANKING_REMOVED", 403)
            raise BossError("BOSS_RANKING_CONFLICT")
        return response

    @staticmethod
    def replay(row, hashed):
        if row.get("requestHash") != hashed:
            raise BossError("REQUEST_ID_REUSE_MISMATCH")
        return {**row["response"], "replayed": True}

    def ranking(self, player_id):
        season = self.seasons.game_current()
        season_id = season["seasonId"]
        page = query(self.players, "boss#" + season_id, "score#", 50)
        rows = page.get("Items", [])
        personal = get(self.players, player_rank_key(season_id, player_id))
        profiles = self.profiles({row["playerId"] for row in rows} | ({player_id} if personal else set()))
        entries = [self.entry(row, rank + 1, profiles, season_id) for rank, row in enumerate(rows)]
        mine = None
        if personal and personal.get("status") == "ACTIVE" and personal.get("rankKey"):
            count, start = 0, None
            while True:
                args = {"KeyConditionExpression": "pk = :pk AND sk < :sk",
                        "ExpressionAttributeValues": {":pk": "boss#" + season_id, ":sk": personal["rankKey"]},
                        "Select": "COUNT", "ConsistentRead": True}
                if start:
                    args["ExclusiveStartKey"] = start
                part = self.players.query(**args)
                count += part.get("Count", 0)
                start = part.get("LastEvaluatedKey")
                if not start:
                    break
            mine = self.entry(personal, count + 1, profiles, season_id)
        return {**season, "entries": entries, "myEntry": mine, "hasMore": bool(page.get("LastEvaluatedKey"))}

    def profiles(self, player_ids):
        if not player_ids:
            return {}
        pending = {self.players.name: {
            "Keys": [serialize({"pk": "player#" + player_id, "sk": "state"}) for player_id in sorted(player_ids)],
            "ConsistentRead": True, "ProjectionExpression": "#pk, #profile",
            "ExpressionAttributeNames": {"#pk": "pk", "#profile": "profile"}}}
        profiles, deserializer = {}, TypeDeserializer()
        for attempt in range(4):
            response = self.db.batch_get_item(RequestItems=pending)
            for raw in response.get("Responses", {}).get(self.players.name, []):
                state = plain({key: deserializer.deserialize(value) for key, value in raw.items()})
                profiles[state["pk"].removeprefix("player#")] = state.get("profile") or {}
            pending = response.get("UnprocessedKeys")
            if not pending:
                break
            if attempt < 3:
                time.sleep(0.05 * 2 ** attempt)
        # Rank rows retain display data if a profile is temporarily unavailable.
        return profiles

    @staticmethod
    def entry(row, rank, profiles, season_id=None):
        profile = profiles.get(row["playerId"], {})
        # Existing moderation may change a personal score while preserving its
        # other fields, and its sorted rows omit seasonId. Never associate a
        # recorded build with an administrator-adjusted score.
        record_matches = row.get("recordScore") == row["score"]
        return {"playerId": row["playerId"], "rank": rank, "score": row["score"],
                "seasonId": season_id or row.get("seasonId"),
                "recordId": row.get("recordId") if record_matches else None,
                "recordedAt": row.get("recordedAt", 0) if record_matches else 0,
                "recordLoadout": row.get("recordLoadout") if record_matches else None,
                "displayName": profile.get("displayName") or row.get("displayName", "Player"),
                "languageCode": profile.get("languageCode") or row.get("languageCode", "en"),
                "countryCode": profile.get("countryCode", row.get("countryCode")) or "",
                "profileIconId": (profile.get("equippedProfileIconId") or "0")
                    if row["playerId"] in profiles else (row.get("profileIconId") or "0")}
