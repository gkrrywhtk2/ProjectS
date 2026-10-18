import base64
import hashlib
import json
import re
import uuid
from datetime import datetime, timezone
from decimal import Decimal
from zoneinfo import ZoneInfo

MAX_SCORE = 999_999_999_999
KST = ZoneInfo("Asia/Seoul")
SERIES_KEY = {"pk": "SERIES#boss-main", "sk": "CURRENT"}
SYSTEM_ACTOR = {"sub": "boss-season-worker", "username": "Boss season automation", "role": "admin"}
MAIL_DAYS = 30
MAIL_NAMESPACE = uuid.UUID("d439e9c2-d161-4f15-81cd-6497f6b768ee")
# Only supported, icon-mapped items may be published to the season catalog.
REWARD_LIMITS = {"epic_key": 1_000_000, "gem": 1_000_000}


class BossError(Exception):
    def __init__(self, code, status_code=409, message=None):
        super().__init__(message or code)
        self.code, self.status_code, self.message = code, status_code, message
        self.details = {}


def plain(value):
    if isinstance(value, Decimal):
        return int(value) if value == int(value) else float(value)
    if isinstance(value, dict):
        return {key: plain(item) for key, item in value.items()}
    if isinstance(value, list):
        return [plain(item) for item in value]
    return value


def digest(value):
    return hashlib.sha256(json.dumps(plain(value), sort_keys=True, ensure_ascii=False,
                                    separators=(",", ":")).encode()).hexdigest()


def integer(value, minimum=0, maximum=MAX_SCORE):
    if isinstance(value, bool) or not isinstance(value, (int, Decimal)) or value != int(value) or not minimum <= value <= maximum:
        raise BossError("BOSS_REQUEST_INVALID", 422)
    return int(value)


def identifier(value):
    if not isinstance(value, str) or not re.fullmatch(r"[a-z0-9][a-z0-9-]{0,63}", value):
        raise BossError("BOSS_REQUEST_INVALID", 422)
    return value


def request_id(value):
    try:
        return str(uuid.UUID(value))
    except (ValueError, TypeError, AttributeError):
        raise BossError("BOSS_REQUEST_INVALID", 422)


def month_end(timestamp):
    try:
        local = datetime.fromtimestamp(timestamp, KST)
        year, month = (local.year + 1, 1) if local.month == 12 else (local.year, local.month + 1)
        return int(datetime(year, month, 1, tzinfo=KST).timestamp())
    except (ValueError, OverflowError, OSError):
        raise BossError("BOSS_SEASON_END_INVALID", 422)


def season_key(season_id, kind="META"):
    return {"pk": "SEASON#" + identifier(season_id), "sk": kind}


def score_key(season_id, player_id, score):
    return {"pk": "boss#" + season_id, "sk": f"score#{MAX_SCORE - score:012d}#{player_id}"}


def player_rank_key(season_id, player_id):
    return {"pk": "player#" + player_id, "sk": "boss-rank#" + season_id}


def result_key(season_id, player_id):
    return {"pk": "PLAYER#" + player_id, "sk": "RESULT#" + season_id}


def queue_key(season):
    return {"pk": "SETTLEMENT_QUEUE", "sk": f"{int(season['endsAt']):020d}#{season['seasonId']}"}


def public(row):
    return plain({key: value for key, value in row.items() if key not in {"pk", "sk"}}) if row else None


def season_index(season):
    return {**season, "pk": "SEASONS#boss-main", "sk": f"SEASON#{int(season['sequence']):012d}"}


def validate_rewards(tiers):
    if not isinstance(tiers, list) or not 1 <= len(tiers) <= 50:
        raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
    previous_fixed = 0
    previous_percent = 0
    result = []
    for index, tier in enumerate(tiers):
        if not isinstance(tier, dict) or set(tier) != {"tierOrder", "rankMin", "rankMax", "topPercent", "rewards"}:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        if integer(tier["tierOrder"], 1, 50) != index + 1:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        low, high = integer(tier["rankMin"]), integer(tier["rankMax"])
        percent = integer(tier["topPercent"], 0, 100)
        if low:
            if percent or previous_percent or low <= previous_fixed or high < low:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
            previous_fixed = high
        elif high or not previous_percent < percent <= 100:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        else:
            previous_percent = percent
        rewards, seen = [], set()
        if not isinstance(tier["rewards"], list) or not 1 <= len(tier["rewards"]) <= 2:
            raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
        for reward in tier["rewards"]:
            if not isinstance(reward, dict) or set(reward) != {"itemId", "quantity"}:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
            item = reward["itemId"]
            if not isinstance(item, str) or item not in REWARD_LIMITS or item in seen:
                raise BossError("BOSS_SEASON_CONFIGURATION_INVALID", 422)
            seen.add(item)
            rewards.append({"itemId": item, "quantity": integer(reward["quantity"], 1, REWARD_LIMITS[item])})
        result.append({"tierOrder": index + 1, "rankMin": low, "rankMax": high,
                       "topPercent": percent, "rewards": rewards})
    return result


def reward_for(tiers, rank, count):
    if not 1 <= rank <= count:
        return None
    for tier in tiers:
        if tier["rankMin"] and tier["rankMin"] <= rank <= tier["rankMax"]:
            return tier
    for tier in tiers:
        if not tier["rankMin"] and rank <= (count * tier["topPercent"] + 99) // 100:
            return tier
    return None


def mail_id(environment, season_id, player_id, index, epoch):
    name = json.dumps([environment, season_id, player_id, index], separators=(",", ":"))
    return f"{epoch:010d}-{uuid.uuid5(MAIL_NAMESPACE, name).hex}"


def encode_cursor(key, environment=None):
    if not key:
        return None
    value = {**key, "environment": environment} if environment else key
    return base64.urlsafe_b64encode(json.dumps(value, separators=(",", ":")).encode()).decode()


def decode_cursor(value, pk, prefix="", environment=None):
    if not value:
        return None
    try:
        if not isinstance(value, str) or len(value) > 2048:
            raise ValueError()
        key = json.loads(base64.urlsafe_b64decode(value))
        if not isinstance(key, dict):
            raise ValueError()
        if environment and key.pop("environment", None) != environment:
            raise ValueError()
        if set(key) != {"pk", "sk"} or key["pk"] != pk or not isinstance(key["sk"], str) or not key["sk"].startswith(prefix):
            raise ValueError()
        return key
    except (ValueError, TypeError, KeyError):
        raise BossError("BOSS_CURSOR_INVALID", 422)


def event(actor, event_type, target, before, after, now, reason, req=None):
    event_id = str(uuid.uuid4())
    sort = f"{now:020d}#{event_id}"
    return {"pk": "GLOBAL", "sk": sort, "gsiActorPk": "ACTOR#" + actor["sub"],
            "gsiActorSk": sort, "eventId": event_id, "eventType": event_type,
            "actorSub": actor["sub"], "actorUsername": actor["username"],
            "target": target, "before": before, "after": after, "createdAt": now,
            "reason": reason, "requestId": req or event_id}
