import json

from validation import ApiError


ROLE_RANK = {"viewer": 1, "operator": 2, "admin": 3}
OPERATOR_TARGET_MODES = {"OPEN", "UPDATE_REQUIRED", "SOFT_MAINTENANCE"}
ADMIN_ONLY_MODES = {"HARD_MAINTENANCE", "READ_ONLY"}


def actor_from_event(event):
    claims = (
        event.get("requestContext", {})
        .get("authorizer", {})
        .get("jwt", {})
        .get("claims", {})
    )
    if not isinstance(claims, dict) or not claims.get("sub"):
        raise ApiError(401, "ADMIN_AUTH_REQUIRED")
    groups = _groups(claims.get("cognito:groups"))
    role = max(groups, key=lambda value: ROLE_RANK.get(value, 0), default=None)
    if role not in ROLE_RANK:
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")
    return {
        "sub": str(claims["sub"]),
        "username": str(
            claims.get("email")
            or claims.get("cognito:username")
            or claims["sub"]
        ),
        "groups": sorted(groups),
        "role": role,
    }


def require_service_control_write(actor, current_mode, target_mode):
    role = actor.get("role") if isinstance(actor, dict) else None
    if role == "admin":
        return
    if role != "operator":
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")
    if target_mode not in OPERATOR_TARGET_MODES or current_mode in ADMIN_ONLY_MODES:
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")


def require_daily_login_write(actor):
    if not isinstance(actor, dict) or actor.get("role") != "admin":
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")


def require_balance_write(actor):
    if not isinstance(actor, dict) or actor.get("role") != "admin":
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")


def require_boss_season_write(actor):
    if not isinstance(actor, dict) or actor.get("role") != "admin":
        raise ApiError(403, "ADMIN_ROLE_REQUIRED")


def actor_permissions(actor, current_mode=None):
    role = actor["role"]
    can_change = role in {"operator", "admin"}
    if role == "operator" and current_mode in ADMIN_ONLY_MODES:
        can_change = False
    return {
        "role": role,
        "canRead": True,
        "canChangeServiceControl": can_change,
        "allowedServiceControlModes": (
            sorted({"OPEN", "UPDATE_REQUIRED", "SOFT_MAINTENANCE", "HARD_MAINTENANCE", "READ_ONLY"})
            if role == "admin"
            else sorted(OPERATOR_TARGET_MODES) if can_change else []
        ),
    }


def _groups(value):
    if isinstance(value, list):
        source = value
    elif isinstance(value, str):
        stripped = value.strip()
        if stripped.startswith("[") and stripped.endswith("]"):
            try:
                parsed = json.loads(stripped)
                source = parsed if isinstance(parsed, list) else []
            except ValueError:
                # API Gateway HTTP API stringifies array claims as values such
                # as "[admin]", which is not valid JSON because the element is
                # unquoted. Preserve Cognito's list semantics in that format.
                source = stripped[1:-1].split(",")
        else:
            source = stripped.split(",")
    else:
        source = []
    return {
        str(group).strip().strip('"\'')
        for group in source
        if str(group).strip().strip('"\'') in ROLE_RANK
    }
