import time
import uuid

from authz import require_boss_season_write
from project_s_boss.domain import BossError
from service_control import LEDGER_TTL_SECONDS, _aws_error_code, _ddb_map, _request_hash
from validation import ApiError, decode_cursor, encode_cursor, json_compatible, _integer, _plain_text, _uuid_field


MAX_SCORE = 999_999_999_999


def _player_key(season_id, player_id):
    return {"pk": f"player#{player_id}", "sk": f"boss-rank#{season_id}"}


def _score_key(season_id, player_id, score):
    return {"pk": f"boss#{season_id}",
            "sk": f"score#{MAX_SCORE - score:012d}#{player_id}"}


def _entry(row, rank=None):
    result = {
        "playerId": row["playerId"],
        "displayName": row.get("displayName") or "Player",
        "languageCode": row.get("languageCode") or "en",
        "profileIconId": row.get("profileIconId") or "0",
        "score": int(row.get("score", 0)),
        "status": row.get("status", "ACTIVE"),
        "version": int(row.get("version", 0)),
        "updatedAt": int(row.get("updatedAt", 0)),
    }
    if rank is not None:
        result["rank"] = rank
    return result


class BossRankingService:
    def __init__(self, player_table, audit_table, dynamodb_client, clock=None, seasons=None):
        self.players = player_table
        self.audit = audit_table
        self.dynamodb = dynamodb_client
        self.clock = clock or time.time
        self.seasons = seasons

    def _season(self, season_id):
        if self.seasons is None:
            raise ApiError(503, "BOSS_SEASON_NOT_CONFIGURED")
        return self.seasons.season(season_id)

    def list_entries(self, season_id, limit, cursor=None):
        season = self._season(season_id)
        if season["status"] == "CLOSED":
            result = self.seasons.awards(season_id, limit, cursor)
            return {**result, "seasonId": season_id}
        start = decode_cursor(cursor, required_fields={"pk", "sk", "offset", "environment"},
                              allowed_fields={"pk", "sk", "offset", "environment"})
        offset = 0
        query = {
            "KeyConditionExpression": "pk = :pk",
            "ExpressionAttributeValues": {":pk": f"boss#{season_id}"},
            "ScanIndexForward": True,
            "ConsistentRead": True,
            "Limit": limit,
        }
        if start:
            if start["environment"] != self.seasons.environment or start["pk"] != f"boss#{season_id}" or not start["sk"].startswith("score#"):
                raise ApiError(422, "INVALID_REQUEST", "Ranking cursor is invalid.")
            try:
                offset = int(start["offset"])
            except ValueError:
                raise ApiError(422, "INVALID_REQUEST", "Ranking cursor is invalid.")
            if offset < 0:
                raise ApiError(422, "INVALID_REQUEST", "Ranking cursor is invalid.")
            query["ExclusiveStartKey"] = {"pk": start["pk"], "sk": start["sk"]}
        page = self.players.query(**query)
        rows = page.get("Items", [])
        last_key = page.get("LastEvaluatedKey")
        next_cursor = encode_cursor({**last_key, "offset": str(offset + len(rows)),
                                     "environment": self.seasons.environment}) if last_key else None
        return {"seasonId": season_id, "items": [
            _entry(row, offset + index + 1) for index, row in enumerate(rows)],
            "nextCursor": next_cursor}

    def get_entry(self, season_id, player_id):
        season = self._season(season_id)
        if season["status"] == "CLOSED":
            try:
                return {"seasonId": season_id, "entry": self.seasons.award(season_id, player_id)}
            except BossError as error:
                if error.code != "BOSS_RANKING_ENTRY_NOT_FOUND":
                    raise
                # Excluded players have no award; their immutable moderation row
                # remains inspectable. This also covers snapshot work in progress.
        row = self.players.get_item(
            Key=_player_key(season_id, player_id), ConsistentRead=True).get("Item")
        if row is None:
            raise ApiError(404, "BOSS_RANKING_ENTRY_NOT_FOUND")
        return {"seasonId": season_id, "entry": _entry(row)}

    def change(self, season_id, player_id, payload, actor, remove=False):
        require_boss_season_write(actor)
        season = self._season(season_id)
        allowed = {"requestId", "expectedVersion", "reason"}
        if not remove:
            allowed.add("score")
        if set(payload) != allowed:
            raise ApiError(422, "INVALID_REQUEST", "Ranking mutation fields are invalid.")
        request_id = _uuid_field(payload, "requestId")
        expected = _integer(payload.get("expectedVersion"), "expectedVersion", minimum=1)
        reason = _plain_text(payload.get("reason"), "reason", 500, required=True)
        if len(reason) < 10:
            raise ApiError(422, "INVALID_REQUEST", "reason must contain at least 10 characters.")
        score = None if remove else _integer(payload.get("score"), "score", minimum=1, maximum=MAX_SCORE)
        mutation = {"seasonId": season_id, "playerId": player_id,
                    "expectedVersion": expected, "requestId": request_id,
                    "reason": reason, "score": score, "remove": remove}
        request_hash = _request_hash(mutation)
        ledger_key = {"pk": f"OPERATION#{actor['sub']}#{request_id}", "sk": "RESULT"}
        replay = self.audit.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
        if replay:
            return self._replay(replay, request_hash)

        self.seasons.check_active(season)

        key = _player_key(season_id, player_id)
        current = self.players.get_item(Key=key, ConsistentRead=True).get("Item")
        if current is None:
            raise ApiError(404, "BOSS_RANKING_ENTRY_NOT_FOUND")
        if int(current.get("version", 0)) != expected:
            raise ApiError(409, "BOSS_RANKING_VERSION_CONFLICT")
        if remove and current.get("status") == "REMOVED":
            raise ApiError(422, "BOSS_RANKING_NO_CHANGES")
        if not remove and current.get("status") == "ACTIVE" and int(current.get("score", 0)) == score:
            raise ApiError(422, "BOSS_RANKING_NO_CHANGES")

        now = int(self.clock())
        next_score = 0 if remove else score
        next_key = None if remove else _score_key(season_id, player_id, score)
        updated = {**current, "score": next_score,
                   "rankKey": "" if remove else next_key["sk"],
                   "status": "REMOVED" if remove else "ACTIVE",
                   "version": expected + 1, "updatedAt": now}
        before = _entry(current)
        after = _entry(updated)
        event_id = str(uuid.uuid4())
        event = {
            "pk": "GLOBAL", "sk": f"{now:020d}#{event_id}",
            "gsiActorPk": f"ACTOR#{actor['sub']}",
            "gsiActorSk": f"{now:020d}#{event_id}",
            "eventId": event_id,
            "eventType": "BOSS_RANKING_ENTRY_REMOVED" if remove else "BOSS_RANKING_SCORE_EDITED",
            "actorSub": actor["sub"], "actorUsername": actor["username"],
            "requestId": request_id,
            "target": {"type": "BOSS_RANKING", "id": player_id, "seasonId": season_id},
            "reason": reason, "before": before, "after": after, "createdAt": now,
        }
        response = {"seasonId": season_id, "entry": after, "replayed": False}
        ledger = {**ledger_key, "requestHash": request_hash, "response": response,
                  "createdAt": now, "expiresAt": now + LEDGER_TTL_SECONDS}
        actions = [self.seasons.guard(season), {"Put": {
            "TableName": self.players.name, "Item": _ddb_map(updated),
            "ConditionExpression": "#version = :version AND #status = :status",
            "ExpressionAttributeNames": {"#version": "version", "#status": "status"},
            "ExpressionAttributeValues": _ddb_map({
                ":version": expected, ":status": current.get("status", "ACTIVE")}),
        }}]
        if current.get("status") == "ACTIVE" and current.get("rankKey"):
            actions.append({"Delete": {
                "TableName": self.players.name,
                "Key": _ddb_map({"pk": f"boss#{season_id}", "sk": current["rankKey"]}),
                "ConditionExpression": "attribute_exists(pk)",
            }})
        if next_key:
            actions.append({"Put": {
                "TableName": self.players.name,
                "Item": _ddb_map({**next_key, **_entry(updated)}),
                "ConditionExpression": "attribute_not_exists(pk)",
            }})
        actions.extend([
            {"Put": {"TableName": self.audit.name, "Item": _ddb_map(event),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
            {"Put": {"TableName": self.audit.name, "Item": _ddb_map(ledger),
                     "ConditionExpression": "attribute_not_exists(pk)"}},
        ])
        try:
            self.dynamodb.transact_write_items(TransactItems=actions)
            return response
        except Exception as error:
            if _aws_error_code(error) != "TransactionCanceledException":
                raise
            replay = self.audit.get_item(Key=ledger_key, ConsistentRead=True).get("Item")
            if replay:
                return self._replay(replay, request_hash)
            self.seasons.active(season_id)
            latest = self.players.get_item(Key=key, ConsistentRead=True).get("Item")
            if latest is None or int(latest.get("version", 0)) != expected:
                raise ApiError(409, "BOSS_RANKING_VERSION_CONFLICT")
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")

    @staticmethod
    def _replay(ledger, request_hash):
        if ledger.get("requestHash") != request_hash:
            raise ApiError(409, "REQUEST_ID_REUSE_MISMATCH")
        response = json_compatible(ledger.get("response"))
        if not isinstance(response, dict) or "entry" not in response:
            raise ApiError(500, "ADMIN_INTERNAL_ERROR")
        return {**response, "replayed": True}
