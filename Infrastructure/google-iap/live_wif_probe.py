"""One-shot, read-only live role/WIF probe. Never log credentials or API bodies.

Deploy only as a temporary isolated diagnostic Lambda with the live IAP layer,
the exact existing role, and PROBE_ROLE set to api or consume. Remove afterward.
This performs no database writes and no purchase/consume calls.
"""
import json
import os

import boto3


ACCOUNT = "820697997074"
REGION = "ap-northeast-2"
SECRET_ARN = "arn:aws:secretsmanager:ap-northeast-2:820697997074:secret:project-s/live/google-play-iap-wif-IYU8VU"
PACKAGE = "com.ninedragonsgames.shootshoothero"
ROLES = {"api": "project-s-live-guest-crud-function", "consume": "project-s-live-google-consume-worker"}
SCOPE = "https://www.googleapis.com/auth/androidpublisher"
SAFE_ERROR_REASONS = frozenset({"notFound", "permissionDenied", "forbidden", "accessNotConfigured",
    "insufficientPermissions", "unauthorized", "rateLimitExceeded", "backendError", "serviceDisabled"})
SAFE_ERROR_STATUSES = frozenset({"NOT_FOUND", "PERMISSION_DENIED", "UNAUTHENTICATED", "FAILED_PRECONDITION",
                                "RESOURCE_EXHAUSTED", "UNAVAILABLE", "INTERNAL"})


def classify_error(response):
    """Return only fixed labels; never expose a response, message, URL or token."""
    try:
        body = response.raw.read(8192, decode_content=True)
        try:
            error = json.loads(body).get("error", {})
        except (ValueError, AttributeError):
            lower = body.lower()
            return {"errorFormat": "HTML" if b"<html" in lower or b"<!doctype html" in lower else "OTHER"}
        if not isinstance(error, dict):
            return {"errorFormat": "OTHER"}
        raw_reasons = [item.get("reason") for item in error.get("errors", []) if isinstance(item, dict)]
        reason = next((value for value in raw_reasons if value in SAFE_ERROR_REASONS), "OTHER_OR_ABSENT")
        status = error.get("status")
        code = error.get("code")
        message = error.get("message", "")
        message = message.lower()[:1024] if isinstance(message, str) else ""
        patterns = (("no application was found for the given package name", "NO_APP_FOUND_FOR_PACKAGE"),
                    ("requested entity was not found", "REQUESTED_ENTITY_NOT_FOUND"),
                    ("application not found", "APPLICATION_NOT_FOUND"),
                    ("package not found", "PACKAGE_NOT_FOUND"),
                    ("could not be found", "OTHER_NOT_FOUND"),
                    ("not found", "OTHER_NOT_FOUND"),
                    ("does not exist", "DOES_NOT_EXIST"),
                    ("not been published", "NOT_PUBLISHED"),
                    ("not published", "NOT_PUBLISHED"),
                    ("permission", "PERMISSION_RELATED"),
                    ("access", "ACCESS_RELATED"),
                    ("not authorized", "ACCESS_RELATED"),
                    ("invalid", "INVALID_REQUEST"),
                    ("unsupported", "UNSUPPORTED"),
                    ("not supported", "UNSUPPORTED"),
                    ("application", "APPLICATION_RELATED"),
                    ("package", "PACKAGE_RELATED"),
                    ("method", "METHOD_RELATED"),
                    ("api", "API_RELATED"))
        message_class = next((label for text, label in patterns if text in message), "OTHER_OR_ABSENT")
        indicators = [word for word in ("application", "package", "user", "account", "developer", "project",
                      "permission", "access", "published", "registered", "linked", "enabled", "invalid",
                      "missing", "exists", "exist", "found", "available", "configured", "supported", "request",
                      "credentials", "authorized", "ownership", "identifier", "disabled") if word in message]
        return {"errorFormat": "JSON", "errorReason": reason,
                "errorStatus": status if status in SAFE_ERROR_STATUSES else "OTHER_OR_ABSENT",
                "errorCode": code if type(code) is int and 400 <= code <= 599 else None,
                "messageClass": message_class, "messageIndicators": indicators}
    except Exception:
        return {"errorFormat": "UNREADABLE"}


def authorized_session(config):
    import google.auth
    from google.auth.transport.requests import AuthorizedSession, Request
    credentials, _ = google.auth.load_credentials_from_dict(config, scopes=[SCOPE])
    credentials.refresh(Request())
    return AuthorizedSession(credentials)


def run_probe(role, aws, session_factory):
    expected = ROLES.get(role)
    if expected is None:
        return {"stage": "ROLE_CONFIG_INVALID"}
    try:
        arn = aws.client("sts").get_caller_identity()["Arn"]
        if not arn.startswith(f"arn:aws:sts::{ACCOUNT}:assumed-role/{expected}/"):
            return {"stage": "AWS_ROLE_MISMATCH"}
    except Exception:
        return {"stage": "AWS_IDENTITY_UNAVAILABLE"}
    try:
        secret = aws.client("secretsmanager").get_secret_value(SecretId=SECRET_ARN)
        config = json.loads(secret["SecretString"])
        if config.get("type") != "external_account":
            return {"stage": "WIF_CONFIG_INVALID"}
    except Exception:
        return {"stage": "WIF_CONFIG_UNAVAILABLE"}
    try:
        play = session_factory(config)
    except Exception:
        return {"stage": "GOOGLE_AUTH_FAILED"}
    try:
        response = play.get(
            "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/" + PACKAGE + "/purchases/voidedpurchases",
            params={"maxResults": 1, "type": 0}, timeout=(3, 8), stream=True)
        status = int(response.status_code)
        error_details = None
        if status >= 400:
            error_details = classify_error(response)
        response.close()
        result = {"stage": "COMPLETE", "googleAuth": "OK", "voidListHttpStatus": status}
        if error_details is not None:
            result.update(error_details)
        return result
    except Exception:
        return {"stage": "PLAY_READ_UNAVAILABLE", "googleAuth": "OK"}


def lambda_handler(event, context):
    return run_probe(os.environ.get("PROBE_ROLE", ""), boto3.Session(region_name=REGION), authorized_session)
