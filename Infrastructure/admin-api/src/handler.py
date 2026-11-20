import json
import logging
import os
import re
import uuid

from audit import AuditReader
from authz import actor_from_event, actor_permissions
from boss_ranking import BossRankingService
from boss_seasons import route as route_boss_seasons
from project_s_boss.domain import BossError
from project_s_boss.seasons import Seasons
from daily_login import DailyLoginService
from mail import MailAdminService
from player_mutations import PlayerMutationService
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
USER_PURCHASES_PATH = re.compile(r"^/v1/users/([^/]+)/google-purchases$")
USER_DAILY_LOGIN_PATH = re.compile(r"^/v1/users/([^/]+)/daily-login$")
USER_DATA_PATH = re.compile(r"^/v1/users/([^/]+)/data/([^/]+)$")
MAIL_CANCEL_PATH = re.compile(r"^/v1/mails/([^/]+)/cancel$")
ENVIRONMENT_PATH = re.compile(r"^/v1/environments/(dev|live)(?P<path>/.*)?$")
BOSS_ENTRY_PATH = re.compile(r"^/v1/boss-ranking/([^/]+)/players/([^/]+)$")
_CONTEXT = None
_CONTEXTS = {}


class AppContext:
    def __init__(self, player_table, directory_table, service_table, audit_table, dynamodb_client,
                 season_table, environment):
        self.players = PlayerReader(player_table, directory_table, environment=environment)
        self.player_data = PlayerMutationService(
            player_table, audit_table, dynamodb_client,
            directory_table=directory_table, boss_table=season_table, environment=environment)
        self.daily_login = DailyLoginService(player_table, audit_table, dynamodb_client)
        self.boss_seasons = Seasons(season_table, player_table, audit_table, dynamodb_client, environment)
        self.boss_ranking = BossRankingService(player_table, audit_table, dynamodb_client, seasons=self.boss_seasons)
        self.mail = MailAdminService(player_table, audit_table, dynamodb_client)
        self.service = ServiceControlService(service_table, audit_table, dynamodb_client)
        self.audit = AuditReader(audit_table)


def lambda_handler(event, context):
    correlation_id = getattr(context, "aws_request_id", None) or str(uuid.uuid4())
    try:
        method, path, environment = _route(event)
        if method == "OPTIONS" and path.startswith("/v1/"):
            return _response(204, {}, correlation_id)
        actor = actor_from_event(event)
        if environment == "live" and os.environ.get("LIVE_ADMIN_READ_ONLY") == "true" and method != "GET":
            raise ApiError(403, "LIVE_ADMIN_READ_ONLY", "라이브 관리 기능은 현재 조회만 가능합니다.")
        query = event.get("queryStringParameters") or {}
        app = _context(environment)

        if path == "/v1/boss-seasons" or path.startswith("/v1/boss-seasons/"):
            result = route_boss_seasons(app.boss_seasons, method, path, query, event, actor)
            if result is None:
                raise ApiError(404, "NOT_FOUND")
            return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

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
                "dataEnvironment": environment,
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
            users = app.players.list_users(
                parse_limit(query),
                query.get("cursor"),
                **({"status": query["status"]} if query.get("status") else {}),
            )
            return _response(200, {**users, "dataEnvironment": environment}, correlation_id)

        if method == "GET" and path == "/v1/boss-ranking":
            result = app.boss_ranking.list_entries(
                query.get("seasonId"), parse_limit(query, default=50, maximum=50),
                query.get("cursor"))
            return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

        boss_match = BOSS_ENTRY_PATH.fullmatch(path)
        if boss_match:
            season_id = boss_match.group(1)
            player_id = validate_player_id(boss_match.group(2))
            if method == "GET":
                result = app.boss_ranking.get_entry(season_id, player_id)
                return _response(200, {**result, "dataEnvironment": environment}, correlation_id)
            if method in {"PUT", "DELETE"}:
                result = app.boss_ranking.change(
                    season_id, player_id, json_body(event), actor,
                    remove=method == "DELETE")
                return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

        if method == "GET" and path == "/v1/mails/catalog":
            return _response(200, app.mail.catalog(), correlation_id)

        if method == "GET" and path == "/v1/mails":
            return _response(200, {**app.mail.list_sent(
                parse_limit(query), query.get("cursor")),
                "dataEnvironment": environment}, correlation_id)

        if method == "POST" and path == "/v1/mails":
            result = app.mail.send(json_body(event), actor)
            return _response(201 if not result["replayed"] else 200,
                             {**result, "dataEnvironment": environment}, correlation_id)

        cancel_match = MAIL_CANCEL_PATH.fullmatch(path)
        if method == "POST" and cancel_match:
            result = app.mail.cancel(cancel_match.group(1), json_body(event), actor)
            return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

        purchase_match = USER_PURCHASES_PATH.fullmatch(path)
        if method == "GET" and purchase_match:
            if actor.get("role") not in {"operator", "admin"}:
                raise ApiError(403, "ADMIN_ROLE_REQUIRED")
            purchases = app.players.list_live_google_purchases(validate_player_id(purchase_match.group(1)),
                parse_limit(query, default=25, maximum=50), query.get("cursor"))
            return _response(200, {**purchases, "dataEnvironment": environment}, correlation_id)

        rune_match = USER_RUNES_PATH.fullmatch(path)
        if method == "GET" and rune_match:
            runes = app.players.list_runes(
                validate_player_id(rune_match.group(1)),
                parse_limit(query, default=50, maximum=100),
                query.get("cursor"),
            )
            return _response(200, {**runes, "dataEnvironment": environment}, correlation_id)

        daily_login_match = USER_DAILY_LOGIN_PATH.fullmatch(path)
        if method == "PUT" and daily_login_match:
            player_id = validate_player_id(daily_login_match.group(1))
            result = app.daily_login.update(player_id, json_body(event), actor)
            return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

        user_data_match = USER_DATA_PATH.fullmatch(path)
        if method == "PUT" and user_data_match:
            player_id = validate_player_id(user_data_match.group(1))
            result = app.player_data.adjust(
                actor, player_id, user_data_match.group(2), json_body(event))
            return _response(200, {**result, "dataEnvironment": environment}, correlation_id)

        user_match = USER_DETAIL_PATH.fullmatch(path)
        if method == "GET" and user_match:
            player = app.players.get_player_detail(validate_player_id(user_match.group(1)))
            return _response(200, {**player, "dataEnvironment": environment}, correlation_id)

        if method == "GET" and path == "/v1/audit":
            return _response(200, app.audit.list_events(
                parse_limit(query),
                query.get("cursor"),
                validate_actor_sub(query.get("actorSub")),
            ), correlation_id)

        raise ApiError(404, "NOT_FOUND")
    except (ApiError, BossError) as error:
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


def _context(environment="dev"):
    global _CONTEXT
    if environment not in {"dev", "live"}:
        raise ApiError(404, "NOT_FOUND")
    if environment == "dev" and _CONTEXT is not None:
        return _CONTEXT
    if environment in _CONTEXTS:
        return _CONTEXTS[environment]

    import boto3
    dynamodb = boto3.resource("dynamodb")
    prefix = environment.upper()

    def table_name(table):
        environment_key = f"{prefix}_{table}_TABLE_NAME"
        value = os.environ.get(environment_key)
        if value:
            return value
        # Keep the previous single-dev deployment working during portal migration.
        legacy_key = f"{table}_TABLE_NAME"
        if environment == "dev" and os.environ.get(legacy_key):
            return os.environ[legacy_key]
        raise KeyError(environment_key)

    app = AppContext(
        dynamodb.Table(table_name("PLAYER_STATE")),
        dynamodb.Table(table_name("USER_DIRECTORY")),
        dynamodb.Table(table_name("SERVICE_CONTROL")),
        dynamodb.Table(table_name("ADMIN_AUDIT")),
        boto3.client("dynamodb"),
        dynamodb.Table(table_name("BOSS_SEASON")),
        environment,
    )
    _CONTEXTS[environment] = app
    if environment == "dev":
        _CONTEXT = app
    return app


def _route(event):
    request = event.get("requestContext", {}).get("http", {})
    method = request.get("method") or event.get("httpMethod")
    path = event.get("rawPath") or event.get("path")
    if not isinstance(method, str) or not isinstance(path, str):
        raise ApiError(404, "NOT_FOUND")
    path = path.rstrip("/") or "/"
    environment_match = ENVIRONMENT_PATH.fullmatch(path)
    if environment_match:
        suffix = environment_match.group("path") or ""
        return method.upper(), f"/v1{suffix}", environment_match.group(1)
    if path.startswith("/v1/environments/"):
        raise ApiError(404, "NOT_FOUND")
    return method.upper(), path, "dev"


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
