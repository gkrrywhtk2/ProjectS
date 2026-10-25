"""Server-owned login country from API Gateway's source IP and an offline DB-IP database."""
from functools import lru_cache
import ipaddress
import logging
import os

LOG = logging.getLogger(__name__)


def normalize_country(value):
    if not isinstance(value, str):
        return ""
    value = value.strip().upper()
    return value if len(value) == 2 and value.isascii() and value.isalpha() and value not in {"XX", "ZZ"} else ""


@lru_cache(maxsize=1)
def _reader():
    import maxminddb
    return maxminddb.open_database(os.environ.get("COUNTRY_DB_PATH", "/opt/geoip/country.mmdb"))


def country_from_event(event):
    # Never trust X-Forwarded-For, CloudFront headers or client region/language fields.
    context = event.get("requestContext") or {}
    source = (context.get("identity") or {}).get("sourceIp")
    if source is None:
        source = (context.get("http") or {}).get("sourceIp")
    if not isinstance(source, str):
        return ""
    try:
        address = ipaddress.ip_address(source)
        if isinstance(address, ipaddress.IPv6Address) and address.ipv4_mapped:
            address = address.ipv4_mapped
        if not address.is_global or address.is_multicast:
            return ""
    except ValueError:
        return ""
    try:
        record = _reader().get(str(address)) or {}
        return normalize_country((record.get("country") or {}).get("iso_code"))
    except (ImportError, OSError, ValueError, RuntimeError):
        # Country lookup must not prevent login. Do not log or retain the player's IP.
        LOG.warning("country_lookup_unavailable")
        return ""
