"""Recover a bounded window of Apple notification history into the inbox.

The scheduled runner persists a watermark only after a whole window succeeds.
"""

import json
import time

from appstoreserverlibrary.api_client import APIException
from appstoreserverlibrary.models.NotificationHistoryRequest import NotificationHistoryRequest
from requests import exceptions as request_errors

from project_s_apple_notification_inbox import enqueue_verified_notification, verify_notification


class AppleNotificationHistoryError(ValueError):
    """History cannot safely be considered complete for this window."""


def _lookup_failure(error):
    # SDK exception text, request URLs and response bodies can contain private
    # data. Only expose fixed categories, a valid HTTP status and known codes.
    if isinstance(error, APIException):
        fields = {"reason": "APPLE_HTTP"}
        if type(error.http_status_code) is int and 100 <= error.http_status_code <= 599:
            fields["httpStatus"] = error.http_status_code
        if error.api_error is not None:
            fields["appleErrorCode"] = error.api_error.value
        return fields
    for kind, reason in (
        (request_errors.ConnectTimeout, "CONNECT_TIMEOUT"),
        (request_errors.ReadTimeout, "READ_TIMEOUT"),
        ((request_errors.Timeout, TimeoutError), "TIMEOUT"),
        (request_errors.SSLError, "TLS"),
        (request_errors.ConnectionError, "CONNECTION"),
        (json.JSONDecodeError, "INVALID_JSON"),
    ):
        if isinstance(error, kind):
            return {"reason": reason}
    return {"reason": "OTHER"}


def recover_window(table, dynamodb, *, verifier, api_client, environment, start_ms, end_ms, now, page_limit=10):
    """Verify and enqueue every Apple notification in a bounded date window.

    Previously persisted events remain idempotent if the process fails and the
    caller retries the entire window. Exceeding the page limit fails rather than
    advancing the watermark: the caller must retry with a smaller date range.
    """
    if (environment not in {"Sandbox", "Production"} or type(now) is not int or now <= 0
            or type(start_ms) is not int or type(end_ms) is not int
            or not 0 < start_ms < end_ms <= now * 1000
            or type(page_limit) is not int or not 1 <= page_limit <= 20):
        raise AppleNotificationHistoryError("HISTORY_WINDOW_INVALID")
    retention_days = 30 if environment == "Sandbox" else 180
    if start_ms < now * 1000 - retention_days * 86_400_000:
        raise AppleNotificationHistoryError("HISTORY_RETENTION_EXCEEDED")
    request = NotificationHistoryRequest(startDate=start_ms, endDate=end_ms)
    token = None
    seen_tokens = set()
    totals = {"pages": 0, "seen": 0, "inserted": 0, "replayed": 0}
    while True:
        if totals["pages"] >= page_limit:
            raise AppleNotificationHistoryError("HISTORY_PAGE_LIMIT")
        started = time.monotonic_ns()
        try:
            response = api_client.get_notification_history(token, request)
        except Exception as error:
            print(json.dumps({
                "appleNotificationHistoryLookupFailed": environment,
                "startMillis": start_ms, "endMillis": end_ms, "page": totals["pages"] + 1,
                "elapsedMs": (time.monotonic_ns() - started) // 1_000_000,
                **_lookup_failure(error),
            }, separators=(",", ":")))
            raise AppleNotificationHistoryError("HISTORY_LOOKUP_UNAVAILABLE") from None
        entries = getattr(response, "notificationHistory", None)
        has_more = getattr(response, "hasMore", None)
        if entries is None:
            entries = []
        if not isinstance(entries, list) or len(entries) > 20 or type(has_more) is not bool:
            raise AppleNotificationHistoryError("HISTORY_RESPONSE_INVALID")
        totals["pages"] += 1
        for entry in entries:
            signed = getattr(entry, "signedPayload", None)
            event = verify_notification(signed, verifier, expected_environment=environment)
            result = enqueue_verified_notification(table, dynamodb, event=event, now=now)
            totals["seen"] += 1
            totals["replayed" if result["replayed"] else "inserted"] += 1
        if not has_more:
            return totals
        token = getattr(response, "paginationToken", None)
        if not isinstance(token, str) or not 1 <= len(token) <= 4096 or token in seen_tokens:
            raise AppleNotificationHistoryError("HISTORY_PAGINATION_INVALID")
        seen_tokens.add(token)
