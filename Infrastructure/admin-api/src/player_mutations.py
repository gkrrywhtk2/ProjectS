from project_s_localization import is_supported_language
"""Audited, versioned business-data corrections; never a raw DynamoDB editor."""
import copy
import json
import time
import uuid

from account_guard import withdrawal_guard
from service_control import LEDGER_TTL_SECONDS, _aws_error_code, _ddb_map, _request_hash
from validation import ApiError, _integer, _plain_text, _uuid_field, json_compatible, validate_player_id, optional_reason


SECTIONS = {"profile": "state", "progression": "player-progression", "wallet": "wallet",
            "resources": "resource-state", "heroes": "hero-state", "skills": "skill-state",
            "stages": "stage-state", "box": "box-state"}
FIELDS = {
    "profile": ("displayName", "languageCode", "countryCode", "equippedProfileIconId", "tutorialComplete",
                "highestCombatPower", "unlockedProfileIconIds"),
    "progression": ("level", "exp"), "wallet": ("gold", "gem"),
    "resources": ("normalKey", "epicKey", "dungeonKey", "energy"),
    "heroes": ("selectedHeroId", "heroes"), "skills": ("skills",), "stages": ("stages",),
    "box": ("level", "selectedSkinId", "skins"),
}
# Kept in parity with the versioned player-level-v2 game contract. This module
# has no Lambda-layer import so existing admin stacks can load read projections.
CONTENT_LEVELS = {"main_stage": 1, "daily_gold": 2, "daily_gem": 2, "season_boss": 5}
SKILL_LEVELS = {0: 1, 1: 1, 3: 1, 4: 1, 5: 1, 6: 1, 9: 3, 7: 5, 8: 7, 10: 10}
MAX_VALUE_BYTES = 100 * 1024
MAX_ITEM_BYTES = 350 * 1024  # Headroom below DynamoDB's attribute-size 400 KiB limit.
REQUIRED = {"state", "wallet", "resource-state", "hero-state", "skill-state", "stage-state", "box-state", "rune-state"}
LOGIN_FIELDS = {"firstLoginAt", "firstLoginPlatform", "lastLoginAt", "lastLoginPlatform", "lastClientVersion",
    "lastClientBuild", "lastClientEnvironment", "lastDeviceModel", "lastRegion"}
DEFAULT_PROFILE = {"displayName": "Player", "languageCode": None, "countryCode": "",
    "equippedProfileIconId": "", "tutorialComplete": False, "highestCombatPower": 0, "unlockedProfileIconIds": []}


def _invalid(message):
    raise ApiError(422, "INVALID_REQUEST", message)


def _object(value, keys, label):
    if not isinstance(value, dict) or set(value) != set(keys):
        _invalid(f"{label} must contain exactly: {', '.join(keys)}. Metadata is read-only.")
    return value


def _boolean(value, label):
    if not isinstance(value, bool):
        _invalid(f"{label} must be a boolean.")
    return value


def _number(value, label, maximum=1_000_000_000, minimum=0):
    return _integer(value, label, minimum=minimum, maximum=maximum)


def _text(value, label, maximum=128, empty=False):
    result = _plain_text(value, label, maximum, required=not empty)
    return result or ""


def _size(value, maximum, label):
    try:
        size = len(json.dumps(json_compatible(value), ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode())
    except (ValueError, TypeError):
        _invalid(f"{label} must be finite JSON data.")
    if size > maximum:
        raise ApiError(413, "PLAYER_DATA_TOO_LARGE", f"{label} exceeds its size limit.")


def _normalize_level(level, exp):
    level, remaining = max(1, int(level)), max(0, int(exp))
    while level < 30:
        required = 5 * level * level + 25 * level + 70
        if remaining < required:
            break
        remaining -= required
        level += 1
    return level, 0 if level >= 30 else remaining


def effective_rows(rows):
    """Match economy_snapshot's business source; retain canonical row revisions."""
    result = copy.deepcopy(rows)
    snapshot = ((rows.get("player-snapshot") or {}).get("snapshot") or {})
    if not isinstance(snapshot, dict):
        snapshot = {}
    policy_active = int(((rows.get("state") or {}).get("profile") or {}).get("progressionVersion", 0)) > 0
    for section, row_key in {"wallet": "wallet", "heroes": "hero-state", "skills": "skill-state",
                             "stages": "stage-state", "box": "box-state"}.items():
        source = snapshot.get(section)
        if isinstance(source, dict) and (section == "heroes" or not policy_active):
            target = result.setdefault(row_key, {})
            for field in FIELDS[section]:
                if field in source:
                    target[field] = copy.deepcopy(source[field])
    rune_source = snapshot.get("runes")
    if isinstance(rune_source, dict):
        target = result.setdefault("rune-state", {})
        for field in ("heroEligibility", "equipment", "totalCount", "inventoryStackCount", "inventoryCounts"):
            if field in rune_source:
                target[field] = copy.deepcopy(rune_source[field])
    return result


def _resource_values(row, now):
    row = row or {}
    stored = int(row.get("energy", 0))
    updated = int(row.get("energyUpdatedAt", now))
    energy = stored if stored >= 30 else min(30, stored + max(0, now - updated) // 300)
    return {"normalKey": int(row.get("normalKey", 0)), "epicKey": int(row.get("epicKey", 0)),
            "dungeonKey": int(row.get("dungeonKey", 0)), "energy": energy}


def editable_data(rows, now):
    """Return metadata-free complete replacement values for the JSON editor."""
    selected = effective_rows(rows)
    profile = {**DEFAULT_PROFILE, **((selected.get("state") or {}).get("profile") or {})}
    progression = selected.get("player-progression") or profile
    values = {
        "profile": {field: copy.deepcopy(profile[field]) for field in FIELDS["profile"]},
        "progression": {"level": int(progression.get("level", 1)), "exp": int(progression.get("exp", 0))},
        "wallet": {field: int((selected.get("wallet") or {}).get(field, 0)) for field in FIELDS["wallet"]},
        "resources": _resource_values(selected.get("resource-state"), now),
        "heroes": {"selectedHeroId": (selected.get("hero-state") or {}).get("selectedHeroId", ""),
                   "heroes": copy.deepcopy((selected.get("hero-state") or {}).get("heroes", []))},
        "skills": {"skills": copy.deepcopy((selected.get("skill-state") or {}).get("skills", []))},
        "stages": {"stages": copy.deepcopy((selected.get("stage-state") or {}).get("stages", []))},
        "box": {"level": int((selected.get("box-state") or {}).get("level", 1)),
                "selectedSkinId": (selected.get("box-state") or {}).get("selectedSkinId", ""),
                "skins": copy.deepcopy((selected.get("box-state") or {}).get("skins", []))},
    }
    return {section: {"version": int((rows.get(SECTIONS[section]) or {}).get("version", 0)),
                      "value": json_compatible(value)} for section, value in values.items()}


def _validate_value(section, value, rows, now):
    _object(value, FIELDS[section], section)
    value = copy.deepcopy(value)
    result = copy.deepcopy(value)
    if section == "profile":
        result["displayName"] = _text(value["displayName"], "displayName", 24)
        if value["languageCode"] is not None and not is_supported_language(value["languageCode"]):
            _invalid("languageCode must be a released canonical language code or null.")
        country = value["countryCode"]
        if not isinstance(country, str) or (country and (len(country) != 2 or not country.isascii() or not country.isalpha())):
            _invalid("countryCode must be an ISO alpha-2 code or an empty string.")
        result["countryCode"] = country.upper()
        result["equippedProfileIconId"] = _text(value["equippedProfileIconId"], "equippedProfileIconId", 64, True)
        _boolean(value["tutorialComplete"], "tutorialComplete")
        _number(value["highestCombatPower"], "highestCombatPower")
        ids = value["unlockedProfileIconIds"]
        if not isinstance(ids, list) or len(ids) > 256:
            _invalid("unlockedProfileIconIds must be a list of at most 256 icon IDs.")
        result["unlockedProfileIconIds"] = [_text(item, "iconId", 64) for item in ids]
        if len(set(result["unlockedProfileIconIds"])) != len(ids):
            _invalid("Profile icon IDs must be unique.")
        if result["equippedProfileIconId"] not in ("", "0", *result["unlockedProfileIconIds"]):
            _invalid("The equipped profile icon must be unlocked.")
    elif section == "progression":
        old_level = int(((rows.get("state") or {}).get("profile") or {}).get("level", 1))
        level = _number(value["level"], "level", max(30, old_level), 1)
        exp = _number(value["exp"], "exp")
        result["level"], result["exp"] = _normalize_level(level, exp)
    elif section in ("wallet", "resources"):
        for field, item in value.items():
            _number(item, field, 1_000_000_000)
    elif section in ("heroes", "skills"):
        key, identity = ("heroes", "heroId") if section == "heroes" else ("skills", "skillId")
        source = value[key]
        row_key = SECTIONS[section]
        current = {entry[identity]: entry for entry in rows[row_key].get(key, [])}
        if not isinstance(source, list) or len(source) != len(current) or len(source) > 256:
            _invalid(f"{key} must retain the complete existing roster.")
        seen = set()
        for entry in source:
            _object(entry, (identity, "isOwned", "level", "exp"), key)
            item_id = entry[identity]
            if (isinstance(item_id, bool) or not isinstance(item_id, str if section == "heroes" else int)
                    or item_id not in current or item_id in seen):
                _invalid(f"{key} has an unknown or duplicate ID.")
            seen.add(item_id)
            _boolean(entry["isOwned"], "isOwned")
            _number(entry["level"], "level", max(10, int(current[item_id].get("level", 1))), 1)
            _number(entry["exp"], "exp")
            if section == "skills":
                if item_id not in SKILL_LEVELS and entry["isOwned"] and not current[item_id].get("isOwned"):
                    _invalid("Unreleased skills cannot be granted.")
                account_level = int((rows.get("player-progression") or rows["state"].get("profile") or {}).get("level", 1))
                if item_id in SKILL_LEVELS and account_level >= SKILL_LEVELS[item_id] and not entry["isOwned"]:
                    _invalid("Skills granted by the current player level cannot be revoked.")
                if not entry["isOwned"] and entry["level"] > 1:
                    _invalid("A locked skill cannot receive permanent upgrades.")
        if section == "heroes":
            selected = next((entry for entry in source if entry["heroId"] == value["selectedHeroId"]), None)
            if selected is None or not selected["isOwned"]:
                _invalid("selectedHeroId must select an owned hero.")
        result[key] = sorted(source, key=lambda entry: entry[identity])
    elif section == "stages":
        source = value["stages"]
        if not isinstance(source, list) or len(source) > 63:
            _invalid("stages must contain at most 63 valid stage entries.")
        seen = set()
        for entry in source:
            _object(entry, ("stageNumber", "stageLevel", "cleared", "rewardBoxes"), "stage")
            number = _number(entry["stageNumber"], "stageNumber", 102, 1)
            level = _number(entry["stageLevel"], "stageLevel", 9, 1)
            if number not in (*range(1, 6), 101, 102) or (number, level) in seen:
                _invalid("Stage ID is unknown or repeated.")
            seen.add((number, level))
            _boolean(entry["cleared"], "cleared")
            boxes = entry["rewardBoxes"]
            if not isinstance(boxes, list) or len(boxes) != 3:
                _invalid("Every stage must retain reward boxes 1, 2 and 3.")
            box_ids = set()
            for box in boxes:
                _object(box, ("boxIndex", "unlocked", "claimed"), "reward box")
                index = _number(box["boxIndex"], "boxIndex", 3, 1)
                if index in box_ids:
                    _invalid("Reward box IDs must be unique.")
                box_ids.add(index)
                _boolean(box["unlocked"], "unlocked")
                _boolean(box["claimed"], "claimed")
                if box["claimed"] and not box["unlocked"] or box["unlocked"] and not entry["cleared"]:
                    _invalid("Reward box claim/unlock requires a valid stage clear.")
            if entry["cleared"] and not next(box for box in boxes if box["boxIndex"] == 1)["unlocked"]:
                _invalid("Cleared stages must unlock reward box 1.")
            entry["rewardBoxes"] = sorted(boxes, key=lambda box: box["boxIndex"])
        result["stages"] = sorted(source, key=lambda entry: (entry["stageNumber"], entry["stageLevel"]))
    elif section == "box":
        _number(value["level"], "level", 30, 1)
        known = {item["skinId"] for item in rows["box-state"].get("skins", [])}
        if not isinstance(value["skins"], list) or len(value["skins"]) != len(known):
            _invalid("skins must retain the complete existing skin roster.")
        seen = set()
        for skin in value["skins"]:
            _object(skin, ("skinId", "isUnlocked"), "skin")
            if not isinstance(skin["skinId"], str) or skin["skinId"] not in known or skin["skinId"] in seen:
                _invalid("Skin ID is unknown or repeated.")
            seen.add(skin["skinId"])
            _boolean(skin["isUnlocked"], "isUnlocked")
        result["skins"] = sorted(value["skins"], key=lambda entry: entry["skinId"])
    return result


class PlayerMutationService:
    def __init__(self, player_table, audit_table, dynamodb_client, directory_table=None, clock=None, boss_table=None):
        self.players, self.audit, self.db, self.directory = player_table, audit_table, dynamodb_client, directory_table
        self.boss_table = boss_table
        self.clock = clock or time.time

    def _get(self, player_id, sk):
        return self.players.get_item(Key={"pk": "player#" + player_id, "sk": sk}, ConsistentRead=True).get("Item")

    def _rows(self, player_id):
        rows = {sk: self._get(player_id, sk) for sk in REQUIRED | {"player-progression", "player-snapshot", "stage-run"}}
        if rows["state"] is None:
            raise ApiError(404, "PLAYER_NOT_FOUND")
        if any(rows[key] is None for key in REQUIRED):
            raise ApiError(409, "PLAYER_STATE_INCOMPLETE")
        return rows

    def _active(self, player_id, rows, now):
        progression = rows.get("player-progression") or {}
        run_id = progression.get("activeRunId")
        if run_id:
            run = self._get(player_id, "battle-run#" + run_id)
            if run and run.get("status") in ("PREPARING", "RUNNING"):
                raise ApiError(409, "PLAYER_DATA_ACTIVE_BATTLE", "Finish or cancel the active battle before editing.")
        legacy = rows.get("stage-run") or {}
        if legacy.get("status") == "ACTIVE" and int(legacy.get("expiresAt", 0)) > now:
            raise ApiError(409, "PLAYER_DATA_ACTIVE_BATTLE", "Finish the active stage before editing.")

    def adjust(self, actor, player_id, section, payload):
        if not isinstance(actor, dict) or actor.get("role") != "admin":
            raise ApiError(403, "ADMIN_ROLE_REQUIRED")
        player_id = validate_player_id(player_id)
        if section not in SECTIONS:
            raise ApiError(404, "PLAYER_DATA_SECTION_NOT_FOUND")
        if isinstance(payload, dict):
            payload = {"reason": "", **payload}
        _object(payload, ("requestId", "reason", "expectedVersion", "value"), "request")
        request = _uuid_field(payload, "requestId")
        reason = optional_reason(payload.get("reason"))
        expected = _number(payload["expectedVersion"], "expectedVersion")
        _size(payload["value"], MAX_VALUE_BYTES, "value")
        mutation_hash = _request_hash({"playerId": player_id, "section": section, **payload, "requestId": request, "reason": reason})
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{request}", "sk": "RESULT"}
        ledger = self.audit.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if ledger:
            return self._replay(ledger, mutation_hash)
        now = int(self.clock())
        raw = self._rows(player_id)
        self._active(player_id, raw, now)
        before = editable_data(raw, now)[section]
        if before["version"] != expected:
            raise ApiError(409, "PLAYER_DATA_VERSION_CONFLICT")
        effective = effective_rows(raw)
        value = _validate_value(section, payload["value"], effective, now)
        if value == before["value"]:
            raise ApiError(422, "PLAYER_DATA_NO_CHANGES")
        updated = copy.deepcopy(effective)
        key = SECTIONS[section]
        if section == "profile":
            updated["state"]["profile"] = {**updated["state"].get("profile", {}), **value}
        elif section == "progression":
            pass  # Built below, even for a legacy account without a row.
        else:
            updated[key].update(value)
        progression = self._progression(player_id, raw, effective, updated, section, value, now)
        updated["player-progression"] = progression
        updated["state"]["profile"] = {**updated["state"].get("profile", {}),
            "level": progression["level"], "exp": progression["exp"],
            "progressionVersion": progression["version"], "unlockedContentIds": progression["unlockedContentIds"]}
        rights = set(progression["unlockedSkillIds"])
        for skill in updated["skill-state"]["skills"]:
            skill["isOwned"] = int(skill["skillId"]) in rights
            if skill["isOwned"]:
                skill["level"] = max(1, int(skill.get("level", 1)))
        if section == "resources":
            # Store the materialized energy exactly once and retain a partial
            # recovery tick when only keys were corrected.
            old_timestamp = int(effective[key].get("energyUpdatedAt", now))
            remainder = max(0, now - old_timestamp) % 300
            updated[key]["energyUpdatedAt"] = (now if value["energy"] >= 30
                or value["energy"] != before["value"]["energy"] else now - remainder)
        if section in ("box", "stages"):
            self._box_rights(updated)
        if section == "heroes":
            self._hero_runes(updated, raw)
        changed = {}
        for sk in REQUIRED | {"player-progression"}:
            old, new = raw.get(sk), updated[sk]
            if new != old or sk in ("state", "player-progression", key):
                new["version"] = int((old or {}).get("version", 0)) + 1
                new["updatedAt"] = now
                new.setdefault("createdAt", now)
                changed[sk] = new
        snapshot = self._snapshot(player_id, raw, updated, now)
        changed["player-snapshot"] = snapshot
        event_id = str(uuid.uuid4())
        after = editable_data({**updated, "player-snapshot": snapshot}, now)[section]
        response = {"playerId": player_id, "section": section, "version": after["version"],
                    "auditEventId": event_id, "changedAt": now, "replayed": False}
        event = {"pk": "GLOBAL", "sk": f"{now:020d}#{event_id}", "eventId": event_id,
            "gsiActorPk": f"ACTOR#{actor['sub']}", "gsiActorSk": f"{now:020d}#{event_id}",
            "eventType": "PLAYER_DATA_ADJUSTED", "actorSub": actor["sub"], "actorUsername": actor["username"],
            "requestId": request, "target": {"type": "PLAYER_DATA", "id": player_id, "section": section},
            "reason": reason, "before": before, "after": after, "createdAt": now}
        saved_ledger = {**ledger_key, "requestHash": mutation_hash, "response": response,
                        "createdAt": now, "expiresAt": now + LEDGER_TTL_SECONDS}
        actions = [self._put(self.players, new, raw.get(sk), "snapshotVersion" if sk == "player-snapshot" else "version")
                   for sk, new in sorted(changed.items())]
        # Guard every read aggregate, including a missing legacy stage-run.
        for sk in (REQUIRED | {"player-progression", "stage-run"}) - set(changed):
            actions.append(self._guard(self.players, {"pk": "player#" + player_id, "sk": sk}, raw.get(sk)))
        if section == "profile" and self.directory is not None:
            existing = self.directory.get_item(Key={"playerId": player_id}, ConsistentRead=True).get("Item")
            if existing is not None:
                actions.append(self._directory_put(existing, updated["state"]["profile"], now))
        actions += [withdrawal_guard(self.players, player_id), self._put(self.audit, event, None), self._put(self.audit, saved_ledger, None)]
        for row in (*changed.values(), event, saved_ledger):
            _size(row, MAX_ITEM_BYTES, "transaction item")
        if len(actions) > 100:
            raise ApiError(413, "PLAYER_DATA_TOO_LARGE")
        try:
            self.db.transact_write_items(TransactItems=actions)
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay:
                return self._replay(replay, mutation_hash)
            withdrawal_guard(self.players, player_id)
            self._active(player_id, self._rows(player_id), now)
            raise ApiError(409, "PLAYER_DATA_VERSION_CONFLICT", "Player data changed; reload before saving.")
        return response

    def _progression(self, player_id, raw, effective, updated, section, value, now):
        old = raw.get("player-progression")
        profile = effective["state"].get("profile") or {}
        level, exp = _normalize_level(profile.get("level", 1), profile.get("exp", 0))
        owned = {int(skill["skillId"]) for skill in effective["skill-state"].get("skills", []) if skill.get("isOwned")}
        row = copy.deepcopy(old) if old else {"pk": "player#" + player_id, "sk": "player-progression",
            "policyVersion": "player-level-v2", "maxLevel": 30, "level": level, "exp": exp,
            "unlockedContentIds": sorted(set(profile.get("unlockedContentIds", [])) |
                {key for key, required in CONTENT_LEVELS.items() if level >= required}),
            "unlockedSkillIds": sorted(owned | {key for key, required in SKILL_LEVELS.items() if level >= required}), "firstClearIds": [],
            "lastBossBonusDay": "", "activeRunId": "", "createdAt": now}
        if section == "progression":
            row.update(value)
        if section == "skills":
            row["unlockedSkillIds"] = [int(skill["skillId"]) for skill in value["skills"] if skill["isOwned"]]
        row["unlockedSkillIds"] = sorted(set(row.get("unlockedSkillIds", [])) |
            {skill_id for skill_id, required in SKILL_LEVELS.items() if int(row["level"]) >= required})
        cleared = {f'{stage["stageNumber"]}-{stage["stageLevel"]}' for stage in updated["stage-state"].get("stages", []) if stage.get("cleared")}
        if not old:
            # A correction may remove a clear from the visible stage list;
            # initialization must still remember its historical first bonus.
            cleared |= {f'{stage["stageNumber"]}-{stage["stageLevel"]}' for stage in effective["stage-state"].get("stages", []) if stage.get("cleared")}
        content = set(row.get("unlockedContentIds", [])) | {key for key, required in CONTENT_LEVELS.items() if int(row["level"]) >= required}
        if not old:
            if any(stage.startswith("101-") for stage in cleared): content.add("daily_gold")
            if any(stage.startswith("102-") for stage in cleared): content.add("daily_gem")
            if self.players.query(KeyConditionExpression="pk = :pk AND begins_with(sk, :prefix)",
                    ExpressionAttributeValues={":pk": "player#" + player_id, ":prefix": "boss-rank#"},
                    ConsistentRead=True, Limit=1).get("Items"):
                content.add("season_boss")
            elif self.boss_table is not None and self.boss_table.query(
                    KeyConditionExpression="pk = :pk AND begins_with(sk, :prefix)",
                    ExpressionAttributeValues={":pk": "PLAYER#" + player_id, ":prefix": "RUN#"},
                    ConsistentRead=True, Limit=1).get("Items"):
                content.add("season_boss")
        row["unlockedContentIds"] = sorted(content)
        row["policyVersion"] = "player-level-v2"
        row["firstClearIds"] = sorted(set(row.get("firstClearIds", [])) | cleared)
        row["version"] = int((old or {}).get("version", 0)) + 1
        row["updatedAt"] = now
        return row

    @staticmethod
    def _box_rights(rows):
        box = rows["box-state"]
        cleared = {(int(s["stageNumber"]), int(s["stageLevel"])) for s in rows["stage-state"].get("stages", []) if s.get("cleared")}
        for skin in box.get("skins", []):
            identity = skin["skinId"]
            unlocked = identity == "4000" or (identity == "4001" and (1, 5) in cleared) or (identity == "4002" and (1, 9) in cleared)
            unlocked |= identity in ("4003", "4004", "4005") and int(box["level"]) >= {"4003": 10, "4004": 20, "4005": 30}.get(identity, 999)
            skin["isUnlocked"] = bool(skin["isUnlocked"] or unlocked)
        if not any(skin["skinId"] == box.get("selectedSkinId") and skin["isUnlocked"] for skin in box.get("skins", [])):
            _invalid("The selected box skin must be unlocked.")

    def _hero_runes(self, rows, raw):
        heroes = {hero["heroId"]: hero for hero in rows["hero-state"]["heroes"]}
        assignments = {}
        for entry in rows["rune-state"].get("equipment", []):
            hero = heroes.get(entry["heroId"])
            for index, rune_id in enumerate(entry.get("slots", [])):
                if rune_id and (not hero or not hero["isOwned"] or int(hero["level"]) < (1 if index <= 2 else 5 if index == 3 else 10 if index == 4 else 15)):
                    _invalid("Unequip affected runes before revoking a hero or locking its rune slots.")
                if rune_id:
                    if rune_id in assignments:
                        _invalid("Rune equipment contains a repeated instance; repair equipment first.")
                    assignments[rune_id] = (entry["heroId"], index)
        instances = {rune["ownedRuneId"]: rune for rune in self._rune_instances(rows["state"]["playerId"], raw)}
        for rune_id, assignment in assignments.items():
            rune = instances.get(rune_id)
            if not rune or rune.get("location") != "EQUIPPED" or (rune.get("equippedHeroId"), int(rune.get("equippedSlotIndex", -1))) != assignment:
                _invalid("Rune equipment and instances disagree; repair equipment first.")
        for rune_id, rune in instances.items():
            if rune.get("location") == "EQUIPPED" and rune_id not in assignments:
                _invalid("An equipped rune instance has no matching hero slot; repair equipment first.")
        rows["rune-state"]["heroEligibility"] = [{"heroId": key, "isOwned": hero["isOwned"], "level": hero["level"]}
            for key, hero in sorted(heroes.items())]

    def _rune_instances(self, player_id, rows):
        snapshot = ((rows.get("player-snapshot") or {}).get("snapshot") or {})
        if "runeInstances" in snapshot:
            return copy.deepcopy(snapshot["runeInstances"])
        items, cursor = [], None
        while True:
            arguments = {"KeyConditionExpression": "pk = :pk AND begins_with(sk, :prefix)",
                "ExpressionAttributeValues": {":pk": "player#" + player_id, ":prefix": "rune#"}, "ConsistentRead": True}
            if cursor: arguments["ExclusiveStartKey"] = cursor
            page = self.players.query(**arguments)
            items.extend({key: value for key, value in row.items() if key not in ("pk", "sk")} for row in page.get("Items", []))
            cursor = page.get("LastEvaluatedKey")
            if not cursor: return items

    def _snapshot(self, player_id, raw, updated, now):
        old = raw.get("player-snapshot") or {}
        snapshot = copy.deepcopy(old.get("snapshot") or {})
        state = {key: copy.deepcopy(value) for key, value in updated["state"].items() if key not in ("pk", "sk")}
        snapshot["profileState"] = state
        for section, sk in {"wallet": "wallet", "heroes": "hero-state", "skills": "skill-state", "stages": "stage-state", "box": "box-state", "runes": "rune-state"}.items():
            snapshot[section] = {key: copy.deepcopy(value) for key, value in updated[sk].items() if key not in ("pk", "sk")}
        resource = updated["resource-state"]
        values = _resource_values(resource, now)
        remaining = max(0, now - int(resource.get("energyUpdatedAt", now))) % 300
        snapshot["resources"] = {"version": resource["version"], "migrationVersion": resource.get("migrationVersion"),
            **values, "maxEnergy": 30, "energyRecoverySeconds": 300, "serverNow": now,
            "energyPurchaseVersion": 1, "energyPurchaseDayKey": resource.get("energyPurchaseDayKey", ""),
            "energyPurchasesToday": int(resource.get("energyPurchasesToday", 0)),
            "nextEnergyRecoveryAt": 0 if values["energy"] >= 30 else now + 300 - remaining}
        for section in ("hero", "skill", "stage", "box"):
            snapshot[section + "ContentVersion"] = updated[{"hero": "hero-state", "skill": "skill-state", "stage": "stage-state", "box": "box-state"}[section]].get("contentVersion", snapshot.get(section + "ContentVersion"))
        if "runeInstances" not in snapshot:
            snapshot["runeInstances"] = self._rune_instances(player_id, raw)
        version = int(old.get("snapshotVersion", 0)) + 1
        snapshot["snapshotVersion"] = version
        snapshot["activeStageRun"] = None
        return {**old, "pk": "player#" + player_id, "sk": "player-snapshot", "snapshotVersion": version,
                "snapshot": snapshot, "createdAt": int(old.get("createdAt", now)), "updatedAt": now}

    @staticmethod
    def _put(table, row, old, version_key="version"):
        put = {"TableName": table.name, "Item": _ddb_map(row), "ConditionExpression": "attribute_not_exists(pk)"}
        if old is not None:
            put.update(ConditionExpression="attribute_exists(pk) AND #v = :v", ExpressionAttributeNames={"#v": version_key},
                       ExpressionAttributeValues=_ddb_map({":v": int(old.get(version_key, 0))}))
            if row.get("sk") == "state":
                # Login telemetry updates do not increment state.version.
                # Compare the prior fields too before replacing the whole row.
                for index, field in enumerate(sorted((set(old) | LOGIN_FIELDS) - {"pk", "sk", version_key})):
                    alias, token = "#p" + str(index), ":p" + str(index)
                    put["ExpressionAttributeNames"][alias] = field
                    if field in old:
                        put["ExpressionAttributeValues"].update(_ddb_map({token: old[field]}))
                        put["ConditionExpression"] += " AND " + alias + " = " + token
                    else:
                        put["ConditionExpression"] += " AND attribute_not_exists(" + alias + ")"
        return {"Put": put}

    @staticmethod
    def _guard(table, key, old):
        check = {"TableName": table.name, "Key": _ddb_map(key), "ConditionExpression": "attribute_not_exists(pk)"}
        if old is not None and "version" in old:
            check.update(ConditionExpression="attribute_exists(pk) AND #v = :v", ExpressionAttributeNames={"#v": "version"},
                         ExpressionAttributeValues=_ddb_map({":v": int(old.get("version", 0))}))
        elif old is not None:
            # The legacy stage-run contract has no version attribute. Guard
            # its full prior value so an expired row does not block edits and
            # a concurrently issued run cannot slip through.
            names, values, conditions = {}, {}, ["attribute_exists(pk)"]
            for index, field in enumerate(sorted(set(old) - {"pk", "sk"})):
                alias, token = "#f" + str(index), ":v" + str(index)
                names[alias], values[token] = field, old[field]
                conditions.append(alias + " = " + token)
            check["ConditionExpression"] = " AND ".join(conditions)
            if names: check["ExpressionAttributeNames"] = names
            if values: check["ExpressionAttributeValues"] = _ddb_map(values)
        return {"ConditionCheck": check}

    def _directory_put(self, old, profile, now):
        updated = {**old, "displayName": profile["displayName"], "displayNameNormalized": profile["displayName"].casefold(),
                   "languageCode": profile.get("languageCode"), "countryCode": profile.get("countryCode") or "", "updatedAt": now}
        _size(updated, MAX_ITEM_BYTES, "directory item")
        names, values, conditions = {}, {}, ["attribute_exists(playerId)"]
        for index, field in enumerate(sorted((set(old) | LOGIN_FIELDS | {"updatedAt", "recentSort", "displayName"}) - {"playerId"})):
            alias = "#f" + str(index)
            names[alias] = field
            if field in old:
                values[":v" + str(index)] = old[field]
                conditions.append(alias + " = :v" + str(index))
            else:
                conditions.append("attribute_not_exists(" + alias + ")")
        operation = {"TableName": self.directory.name, "Item": _ddb_map(updated),
            "ConditionExpression": " AND ".join(conditions), "ExpressionAttributeNames": names}
        if values: operation["ExpressionAttributeValues"] = _ddb_map(values)
        return {"Put": operation}

    @staticmethod
    def _replay(ledger, request_hash):
        if ledger.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSE_MISMATCH")
        result = json_compatible(ledger.get("response"))
        if not isinstance(result, dict) or "auditEventId" not in result:
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        return {**result, "replayed": True}
