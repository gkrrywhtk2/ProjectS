import json
import logging
import os
import re
import uuid

from audit import AuditReader
from authz import actor_from_event, actor_permissions
from player_reader import PlayerReader
from service_control import ServiceControlService
from validation import (
    ApiError,
    json_body,
    json_compatible,
    parse_limit,
    validate_actor_sub,
    validate_player_id,
)


LOGGER = logging.getLogger()
LOGGER.setLevel(logging.INFO)
USER_DETAIL_PATH = re.compile(r"^/v1/users/([^/]+)$")
USER_RUNES_PATH = re.compile(r"^/v1/users/([^/]+)/runes$")
_CONTEXT = None


class AppContext:
    def __init__(self, player_table, directory_table, service_table, audit_table, dynamodb_client):
        self.players = PlayerReader(player_table, directory_table)
        self.service = ServiceControlService(service_table, audit_table, dynamodb_client)
        self.audit = AuditReader(audit_table)


def lambda_handler(event, context):
    correlation_id = getattr(context, "aws_request_id", None) or str(uuid.uuid4())
    try:
        method, path = _route(event)
        if method == "OPTIONS" and path.startswith("/v1/"):
            return _response(204, {}, correlation_id)
        actor = actor_from_event(event)
        query = event.get("queryStringParameters") or {}
        app = _context()

        if method == "GET" and path == "/v1/me":
            current = app.service.get_current()
            return _response(200, {
                "actor": actor,
                "permissions": actor_permissions(actor, current.get("mode")),
            }, correlation_id)

        if method == "GET" and path == "/v1/dashboard":
            control = app.service.get_current()
            recent = app.players.list_users(10)
            return _response(200, {
                "serviceControl": control,
                "indexedPlayerCount": recent["indexedPlayerCount"],
                "recentPlayers": recent["items"],
            }, correlation_id)

        if method == "GET" and path == "/v1/service-control":
            control = app.service.get_current()
            return _response(200, {
                "serviceControl": control,
                "permissions": actor_permissions(actor, control.get("mode")),
            }, correlation_id)

        if method == "PUT" and path == "/v1/service-control":
            result = app.service.update(json_body(event), actor)
            return _response(200, result, correlation_id)

        if method == "GET" and path == "/v1/users":
            return _response(200, app.players.list_users(
                parse_limit(query),
                query.get("cursor"),
            ), correlation_id)

        rune_match = USER_RUNES_PATH.fullmatch(path)
        if method == "GET" and rune_match:
            return _response(200, app.players.list_runes(
                validate_player_id(rune_match.group(1)),
                parse_limit(query, default=50, maximum=100),
                query.get("cursor"),
            ), correlation_id)

        user_match = USER_DETAIL_PATH.fullmatch(path)
        if method == "GET" and user_match:
            return _response(200, app.players.get_player_detail(
                validate_player_id(user_match.group(1))), correlation_id)

        if method == "GET" and path == "/v1/audit":
            return _response(200, app.audit.list_events(
                parse_limit(query),
                query.get("cursor"),
                validate_actor_sub(query.get("actorSub")),
            ), correlation_id)

        raise ApiError(404, "NOT_FOUND")
    except ApiError as error:
        body = {"error": error.code, "correlationId": correlation_id}
        if error.message:
            body["message"] = error.message
        return _response(error.status_code, body, correlation_id)
    except Exception as error:
        LOGGER.exception(json.dumps({
            "event": "admin_api_unhandled_error",
            "correlationId": correlation_id,
            "errorType": type(error).__name__,
        }))
        return _response(500, {
            "error": "ADMIN_INTERNAL_ERROR",
            "correlationId": correlation_id,
        }, correlation_id)


def _context():
    global _CONTEXT
    if _CONTEXT is not None:
        return _CONTEXT
    import boto3
    dynamodb = boto3.resource("dynamodb")
    _CONTEXT = AppContext(
        dynamodb.Table(os.environ["PLAYER_STATE_TABLE_NAME"]),
        dynamodb.Table(os.environ["USER_DIRECTORY_TABLE_NAME"]),
        dynamodb.Table(os.environ["SERVICE_CONTROL_TABLE_NAME"]),
        dynamodb.Table(os.environ["ADMIN_AUDIT_TABLE_NAME"]),
        boto3.client("dynamodb"),
    )
    return _CONTEXT


def _route(event):
    request = event.get("requestContext", {}).get("http", {})
    method = request.get("method") or event.get("httpMethod")
    path = event.get("rawPath") or event.get("path")
    if not isinstance(method, str) or not isinstance(path, str):
        raise ApiError(404, "NOT_FOUND")
    return method.upper(), path.rstrip("/") or "/"


def _response(status_code, body, correlation_id):
    return {
        "statusCode": status_code,
        "headers": {
            "Content-Type": "application/json; charset=utf-8",
            "Cache-Control": "no-store",
            "X-Correlation-Id": correlation_id,
        },
        "body": json.dumps(
            json_compatible(body),
            ensure_ascii=False,
            separators=(",", ":"),
        ),
    }
