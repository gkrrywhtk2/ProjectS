from project_s_locale_code import LEGACY_SERVICE_CODES, is_valid_locale_code
import base64
import json
import re
import uuid
from datetime import date
from decimal import Decimal
from urllib.parse import urlparse


SEMANTIC_VERSION = re.compile(r"^[0-9]+(?:\.[0-9]+){0,2}$")
MODES = {
    "OPEN",
    "UPDATE_REQUIRED",
    "SOFT_MAINTENANCE",
    "HARD_MAINTENANCE",
    "READ_ONLY",
}


class ApiError(Exception):
    def __init__(self, status_code, code, message=None):
        super().__init__(message or code)
        self.status_code = status_code
        self.code = code
        self.message = message


def json_body(event):
    body = event.get("body")
    if not isinstance(body, str) or not body.strip():
        raise ApiError(422, "INVALID_REQUEST", "A JSON request body is required.")
    if event.get("isBase64Encoded"):
        try:
            body = base64.b64decode(body, validate=True).decode("utf-8")
        except (ValueError, UnicodeDecodeError):
            raise ApiError(422, "INVALID_REQUEST", "The request body is not valid base64 JSON.")
    try:
        value = json.loads(body)
    except (TypeError, ValueError):
        raise ApiError(422, "INVALID_REQUEST", "The request body is not valid JSON.")
    if not isinstance(value, dict):
        raise ApiError(422, "INVALID_REQUEST", "The request body must be a JSON object.")
    return value


def parse_limit(query, default=25, maximum=50):
    raw = (query or {}).get("limit")
    if raw in (None, ""):
        return default
    try:
        value = int(raw)
    except (TypeError, ValueError):
        raise ApiError(422, "INVALID_REQUEST", "limit must be an integer.")
    if value < 1 or value > maximum:
        raise ApiError(422, "INVALID_REQUEST", f"limit must be between 1 and {maximum}.")
    return value


def validate_player_id(value):
    if not isinstance(value, str):
        raise ApiError(422, "INVALID_REQUEST", "playerId must be a UUID.")
    try:
        parsed = uuid.UUID(value)
    except (ValueError, AttributeError):
        raise ApiError(422, "INVALID_REQUEST", "playerId must be a UUID.")
    return str(parsed)


def encode_cursor(value):
    if value is None:
        return None
    payload = json.dumps(
        json_compatible(value),
        sort_keys=True,
        separators=(",", ":"),
    ).encode("utf-8")
    return base64.urlsafe_b64encode(payload).decode("ascii").rstrip("=")


def decode_cursor(value, required_fields=None, allowed_fields=None):
    if value in (None, ""):
        return None
    if not isinstance(value, str) or len(value) > 4096:
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    try:
        padding = "=" * (-len(value) % 4)
        decoded = base64.b64decode(value + padding, altchars=b"-_", validate=True)
        cursor = json.loads(decoded.decode("utf-8"))
    except (ValueError, UnicodeDecodeError):
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    if not isinstance(cursor, dict) or not cursor:
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    fields = set(cursor)
    if required_fields is not None and not set(required_fields).issubset(fields):
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    if allowed_fields is not None and not fields.issubset(set(allowed_fields)):
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    if any(not isinstance(item, str) or not item or len(item) > 512 for item in cursor.values()):
        raise ApiError(422, "INVALID_REQUEST", "Invalid pagination cursor.")
    return cursor


def validate_actor_sub(value):
    if value in (None, ""):
        return None
    if not isinstance(value, str) or len(value) > 128:
        raise ApiError(422, "INVALID_REQUEST", "actorSub is invalid.")
    try:
        return str(uuid.UUID(value))
    except ValueError:
        raise ApiError(422, "INVALID_REQUEST", "actorSub is invalid.")


def validate_service_control_request(payload, now):
    request_id = _uuid_field(payload, "requestId")
    expected_version = _integer(payload.get("expectedVersion"), "expectedVersion", minimum=1)
    mode = payload.get("mode")
    if mode not in MODES:
        raise ApiError(422, "INVALID_REQUEST", "Unsupported service-control mode.")

    message = payload.get("message")
    if not isinstance(message, dict):
        raise ApiError(422, "INVALID_REQUEST", "message must be an object.")
    if any(not is_valid_locale_code(code) for code in message):
        raise ApiError(422, "INVALID_REQUEST", "message contains an invalid locale tag.")
    # Keep the v1 normalized ko/en shape for old request hashes. New languages are opt-in fields.
    codes = list(LEGACY_SERVICE_CODES) + sorted(code for code in message if code not in LEGACY_SERVICE_CODES)
    messages = {code: _plain_text(message.get(code, ""), "message." + code, 500, required=False)
                for code in codes}
    retry_after = _integer(
        payload.get("retryAfterSeconds"),
        "retryAfterSeconds",
        minimum=30,
        maximum=86400,
    )

    builds = payload.get("minimumClientBuilds")
    if (not isinstance(builds, dict) or len(builds) > 16
            or any(not isinstance(platform, str) or platform == "Unknown"
                   or re.fullmatch(r"[A-Za-z][A-Za-z0-9_-]{0,31}", platform, flags=re.ASCII) is None
                   for platform in builds)):
        raise ApiError(
            422,
            "INVALID_REQUEST",
            "minimumClientBuilds contains an invalid platform.",
        )
    normalized_builds = {}
    for platform in sorted(builds):
        policy = builds.get(platform)
        if not isinstance(policy, dict):
            raise ApiError(422, "INVALID_REQUEST", f"{platform} build policy must be an object.")
        minimum_version = policy.get("minimumVersion")
        if not isinstance(minimum_version, str) or not SEMANTIC_VERSION.fullmatch(minimum_version.strip()):
            raise ApiError(422, "INVALID_REQUEST", f"{platform} minimumVersion is invalid.")
        store_url = _store_url(policy.get("storeUrl", ""), platform)
        normalized_builds[platform] = {
            "minimumVersion": minimum_version.strip(),
            "minimumBuild": _integer(
                policy.get("minimumBuild"),
                f"{platform}.minimumBuild",
                minimum=0,
            ),
            "storeUrl": store_url,
        }

    grace = payload.get("settlementGraceEndsAt")
    if grace is not None:
        grace = _integer(grace, "settlementGraceEndsAt", minimum=1)
    if mode == "SOFT_MAINTENANCE":
        if grace is not None and grace <= now:
            raise ApiError(422, "INVALID_REQUEST", "settlementGraceEndsAt must be in the future.")
    elif grace is not None:
        raise ApiError(
            422,
            "INVALID_REQUEST",
            "settlementGraceEndsAt is allowed only for SOFT_MAINTENANCE.",
        )

    reason = optional_reason(payload.get("reason"))

    return {
        "requestId": request_id,
        "expectedVersion": expected_version,
        "control": {
            "mode": mode,
            "message": messages,
            "retryAfterSeconds": retry_after,
            "minimumClientBuilds": normalized_builds,
            "settlementGraceEndsAt": grace,
        },
        "reason": reason,
    }


def validate_daily_login_adjustment(payload, today):
    allowed = {"requestId", "expectedVersion", "nextDay", "lastClaimDayKey", "reason"}
    if set(payload) - {"reason"} != allowed - {"reason"}:
        raise ApiError(422, "INVALID_REQUEST", "Daily login adjustment fields are invalid.")
    request_id = _uuid_field(payload, "requestId")
    expected_version = _integer(payload.get("expectedVersion"), "expectedVersion", minimum=0)
    next_day = _integer(payload.get("nextDay"), "nextDay", minimum=1, maximum=7)
    last_claim_day_key = payload.get("lastClaimDayKey")
    if not isinstance(last_claim_day_key, str):
        raise ApiError(422, "INVALID_REQUEST", "lastClaimDayKey must be a Korean date or empty.")
    if last_claim_day_key:
        if not re.fullmatch(r"\d{4}-\d{2}-\d{2}", last_claim_day_key):
            raise ApiError(422, "INVALID_REQUEST", "lastClaimDayKey must use YYYY-MM-DD.")
        try:
            date.fromisoformat(last_claim_day_key)
        except ValueError:
            raise ApiError(422, "INVALID_REQUEST", "lastClaimDayKey is not a valid date.")
        if last_claim_day_key > today:
            raise ApiError(422, "INVALID_REQUEST", "lastClaimDayKey cannot be in the future.")
    reason = optional_reason(payload.get("reason"))
    return {
        "requestId": request_id,
        "expectedVersion": expected_version,
        "nextDay": next_day,
        "lastClaimDayKey": last_claim_day_key,
        "reason": reason,
    }


def json_compatible(value):
    if isinstance(value, Decimal):
        return int(value) if value == value.to_integral_value() else float(value)
    if isinstance(value, dict):
        return {str(key): json_compatible(item) for key, item in value.items()}
    if isinstance(value, (list, tuple)):
        return [json_compatible(item) for item in value]
    return value


def _uuid_field(payload, field):
    value = payload.get(field)
    if not isinstance(value, str):
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be a UUID.")
    try:
        return str(uuid.UUID(value))
    except ValueError:
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be a UUID.")


def _integer(value, field, minimum=None, maximum=None):
    if isinstance(value, bool) or not isinstance(value, (int, Decimal)):
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be an integer.")
    value = int(value)
    if minimum is not None and value < minimum:
        raise ApiError(422, "INVALID_REQUEST", f"{field} is below its minimum.")
    if maximum is not None and value > maximum:
        raise ApiError(422, "INVALID_REQUEST", f"{field} exceeds its maximum.")
    return value


def _plain_text(value, field, maximum, required):
    if not isinstance(value, str):
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be text.")
    value = value.strip()
    if required and not value:
        raise ApiError(422, "INVALID_REQUEST", f"{field} is required.")
    if len(value) > maximum or any(ord(character) < 32 for character in value):
        raise ApiError(422, "INVALID_REQUEST", f"{field} contains invalid text.")
    if "<" in value or ">" in value:
        raise ApiError(422, "INVALID_REQUEST", f"{field} must be plain text.")
    return value


def _store_url(value, platform):
    if not isinstance(value, str) or len(value) > 2048:
        raise ApiError(422, "INVALID_REQUEST", f"{platform}.storeUrl is invalid.")
    value = value.strip()
    if not value:
        return ""
    parsed = urlparse(value)
    if parsed.scheme != "https" or not parsed.netloc:
        raise ApiError(422, "INVALID_REQUEST", f"{platform}.storeUrl must use HTTPS.")
    return value


def optional_reason(value):
    """Audit notes are optional; actor, action and before/after remain recorded."""
    return "" if value is None else _plain_text(value, "reason", 500, required=False)
