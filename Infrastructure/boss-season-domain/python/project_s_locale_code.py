"""Wire helpers independent of the set of languages shipped by any client."""

import re
from decimal import Decimal

_LOCALE_TAG = re.compile(r"[A-Za-z]{2,8}(?:-[A-Za-z0-9]{1,8})*", re.ASCII)
_MAIL_CODE = re.compile(r"MAIL_[A-Z][A-Z0-9_]{0,58}", re.ASCII)
LEGACY_CODES = ("ko", "en", "ja")
LEGACY_SERVICE_CODES = ("ko", "en")


def is_valid_locale_code(code):
    """Treat a locale as an opaque, bounded tag, not a server language list."""
    return isinstance(code, str) and len(code) <= 35 and _LOCALE_TAG.fullmatch(code) is not None


def is_valid_mail_code(code):
    """Validate representation only; the client owns the message inventory."""
    return isinstance(code, str) and _MAIL_CODE.fullmatch(code) is not None


def legacy_localized_wire(values):
    """Compatibility for old clients and old, operator-authored content only."""
    values = values if isinstance(values, dict) else {}
    result = {code: values[code] for code in LEGACY_CODES
              if isinstance(values.get(code), str)}
    result["entries"] = [{"locale": code, "text": text}
                         for code, text in sorted(values.items())
                         if is_valid_locale_code(code) and isinstance(text, str) and text.strip()]
    return result


def _positive_int(value):
    if isinstance(value, bool) or not isinstance(value, (int, Decimal)):
        return None
    if value != int(value) or not 0 < value <= 2147483647:
        return None
    return int(value)


def mail_text_wire(item, field, codes_enabled):
    """Use codes for identified templates; preserve old unknown custom content."""
    if codes_enabled:
        code = item.get(field + "Code")
        if is_valid_mail_code(code):
            return {"code": code}
        if item.get("sourceType") == "BOSS_SEASON":
            season = _positive_int(item.get("seasonNumber"))
            rank = _positive_int(item.get("finalRank"))
            tier = _positive_int(item.get("rewardTier"))
            if field == "title" and season:
                return {"code": "BOSS_SEASON_REWARD_TITLE", "seasonNumber": season}
            if field == "body" and rank and tier:
                return {"code": "BOSS_SEASON_REWARD_BODY", "rank": rank, "tier": tier}
    # Existing operator-authored text has no corresponding local template. Keep
    # it until the record is explicitly migrated, even for a new client.
    return legacy_localized_wire(item.get(field))
