import time
import re
from decimal import Decimal

from daily_login import daily_login_projection
from player_mutations import editable_data, effective_rows
from validation import ApiError, decode_cursor, encode_cursor, json_compatible


REQUIRED_AGGREGATES = {
    "state",
    "wallet",
    "resource-state",
    "hero-state",
    "skill-state",
    "stage-state",
    "box-state",
    "rune-state",
}
RESOURCE_MAX_ENERGY = 30
RESOURCE_ENERGY_RECOVERY_SECONDS = 300
USER_CURSOR_FIELDS = {"playerId", "recentPartition", "recentSort"}
RUNE_CURSOR_FIELDS = {"pk", "sk"}
LINKED_PROVIDERS = ("apple", "google")
LIVE_GOOGLE_PACKAGE = "com.ninedragonsgames.shootshoothero"
CURRENT_LIVE_GOOGLE_PACKAGE = "com.komopirates.shootshoothero"
PURCHASE_SK = re.compile(r"^google-purchase#[0-9]{20}#(?:com\.komopirates\.shootshoothero#)?[0-9a-f]{64}$")


def _valid_integer(value, minimum, maximum):
    return (not isinstance(value, bool) and isinstance(value, (int, Decimal))
            and (not isinstance(value, Decimal) or value.is_finite())
            and minimum <= value <= maximum and value == int(value))


class PlayerReader:
    def __init__(self, player_table, directory_table, *, environment="dev"):
        self.player_table = player_table
        self.directory_table = directory_table
        self.environment = environment

    def list_users(self, limit, cursor=None, status=None):
        if status is not None and status != "withdrawal":
            raise ApiError(400, "INVALID_ACCOUNT_STATUS")
        if status == "withdrawal":
            return self._withdrawal_users(limit, cursor)
        arguments = {
            "IndexName": "RecentPlayers",
            "KeyConditionExpression": "recentPartition = :partition",
            "ExpressionAttributeValues": {":partition": "PLAYER"},
            "ScanIndexForward": False,
            "Limit": limit,
        }
        start_key = decode_cursor(
            cursor,
            required_fields=USER_CURSOR_FIELDS,
            allowed_fields=USER_CURSOR_FIELDS,
        )
        if start_key:
            arguments["ExclusiveStartKey"] = start_key
        page = self.directory_table.query(**arguments)
        items = [self._directory_projection(item) for item in page.get("Items", [])]
        linked_providers = self._linked_providers([item["playerId"] for item in items])
        for item in items:
            item["linkedProviders"] = linked_providers[item["playerId"]]
        statuses = self._withdrawal_statuses([item["playerId"] for item in items])
        for item in items:
            item.update(statuses.get(item["playerId"], {"accountStatus": "ACTIVE"}))
        return {
            "items": items,
            "nextCursor": encode_cursor(page.get("LastEvaluatedKey")),
            "indexedPlayerCount": self.indexed_player_count(),
        }

    def _withdrawal_users(self, limit, cursor):
        fields = {"pk", "sk"}
        start = decode_cursor(cursor, required_fields=fields, allowed_fields=fields)
        if start and start["pk"] != "account-withdrawal-queue":
            raise ApiError(400, "INVALID_CURSOR")
        page = self.player_table.query(
            KeyConditionExpression="pk = :p",
            ExpressionAttributeValues={":p": "account-withdrawal-queue"},
            Limit=limit, ConsistentRead=True, **({"ExclusiveStartKey": start} if start else {}))
        ids = [row["playerId"] for row in page.get("Items", [])]
        statuses = self._withdrawal_statuses(ids)
        providers = self._linked_providers(ids)
        items = []
        for player in ids:
            status = statuses.get(player, {})
            if status.get("accountStatus") not in ("PENDING_DELETION", "DELETING"):
                continue
            row = self.directory_table.get_item(Key={"playerId": player}, ConsistentRead=True).get("Item")
            if row:
                items.append({**self._directory_projection(row), **status, "linkedProviders": providers[player]})
        return {"items": items, "nextCursor": encode_cursor(page.get("LastEvaluatedKey")),
                "indexedPlayerCount": self.indexed_player_count()}

    def _withdrawal_statuses(self, player_ids):
        keys = [{"pk": f"account-withdrawal#{p}", "sk": "state"} for p in dict.fromkeys(player_ids)]
        if not keys:
            return {}
        name = self.player_table.name
        pending = {name: {"Keys": keys, "ConsistentRead": True,
                         "ProjectionExpression": "pk, withdrawalStatus, withdrawalRequestedAt, deletionDueAt, withdrawalCancelledAt"}}
        statuses = {}
        for _ in range(3):
            response = self.player_table.meta.client.batch_get_item(RequestItems=pending)
            for row in response.get("Responses", {}).get(name, []):
                statuses[row["pk"].split("#", 1)[1]] = {
                    "accountStatus": row["withdrawalStatus"],
                    **{field: int(row[field]) for field in ("withdrawalRequestedAt", "deletionDueAt", "withdrawalCancelledAt")
                       if field in row},
                }
            pending = response.get("UnprocessedKeys", {})
            if not pending:
                return statuses
        raise ApiError(503, "WITHDRAWAL_STATUS_UNAVAILABLE")

    def _linked_providers(self, player_ids):
        if not player_ids:
            return {}

        # Apple writes its player-to-provider record atomically during signup or link.
        # Google can use the same key layout when its account flow is enabled.
        keys = [{"pk": f"{provider}-player#{player_id}", "sk": "auth"}
                for player_id in player_ids for provider in LINKED_PROVIDERS]
        table_name = self.player_table.name
        request = {table_name: {"Keys": keys, "ProjectionExpression": "pk", "ConsistentRead": True}}
        linked_keys = set()
        for attempt in range(3):
            if attempt:
                time.sleep(0.025 * 2 ** (attempt - 1))
            result = self.player_table.meta.client.batch_get_item(RequestItems=request)
            linked_keys.update(item["pk"] for item in result.get("Responses", {}).get(table_name, []))
            request = result.get("UnprocessedKeys", {})
            if not request:
                break

        unresolved_players = {key["pk"].split("#", 1)[1]
                              for key in request.get(table_name, {}).get("Keys", [])}
        return {
            player_id: None if player_id in unresolved_players else [
                provider for provider in LINKED_PROVIDERS if f"{provider}-player#{player_id}" in linked_keys]
            for player_id in player_ids
        }

    def indexed_player_count(self):
        item = self.directory_table.get_item(
            Key={"playerId": "__META__"},
            ConsistentRead=True,
        ).get("Item")
        return int((item or {}).get("indexedPlayerCount", 0))

    def get_player_detail(self, player_id):
        rows = {}
        for sort_key in sorted(REQUIRED_AGGREGATES | {"stage-run", "daily-login", "player-progression"}):
            item = self.player_table.get_item(
                Key={"pk": f"player#{player_id}", "sk": sort_key},
                ConsistentRead=True,
            ).get("Item")
            if item is not None:
                rows[sort_key] = item

        rows["player-snapshot"] = self.player_table.get_item(
            Key={"pk": f"player#{player_id}", "sk": "player-snapshot"},
            ConsistentRead=True,
        ).get("Item")

        if "state" not in rows:
            raise ApiError(404, "PLAYER_NOT_FOUND")
        missing = sorted(REQUIRED_AGGREGATES - set(rows))
        if missing:
            raise ApiError(
                409,
                "PLAYER_STATE_INCOMPLETE",
                "Required player aggregates are missing.",
            )

        state = rows["state"]
        profile = state.get("profile") if isinstance(state.get("profile"), dict) else {}
        now = int(time.time())
        editable = editable_data(rows, now)
        active_run = self._active_stage_run(rows.get("stage-run"), now)
        active_run_id = (rows.get("player-progression") or {}).get("activeRunId")
        if active_run_id:
            battle = self.player_table.get_item(
                Key={"pk": f"player#{player_id}", "sk": f"battle-run#{active_run_id}"},
                ConsistentRead=True,
            ).get("Item")
            if isinstance(battle, dict) and battle.get("status") in {"PREPARING", "RUNNING"}:
                active_run = _allow(battle, (
                    "runId", "contentId", "stageNumber", "stageLevel", "status",
                    "durationSeconds", "totalWaves", "costType", "costAmount",
                    "createdAt", "startedAt", "deadlineAt"))

        def economy_value(section, fields):
            # Legacy full snapshots and newer command-owned aggregates use
            # different read paths. Show the same values that the editor and
            # the game will use, while keeping server metadata read-only.
            row_key = {
                "wallet": "wallet", "heroes": "hero-state", "skills": "skill-state",
                "stages": "stage-state", "box": "box-state",
            }[section]
            projected = _allow(rows[row_key], fields) or {}
            source = editable[section]
            return {**projected, **source["value"], "version": source["version"]}

        wallet_view = economy_value("wallet", ("version", "gold", "gem", "createdAt", "updatedAt"))
        if self.environment == "live":
            # Live gems are not in the legacy wallet/snapshot. Do not show an
            # old balance or offer an editor that cannot change the real one.
            gem_wallet = self.player_table.get_item(
                Key={"pk": f"player#{player_id}", "sk": "gem-wallet"}, ConsistentRead=True).get("Item")
            if not isinstance(gem_wallet, dict):
                raise ApiError(409, "LIVE_GEM_WALLET_INVALID", "Live gem wallet is unavailable.")
            gem, version = gem_wallet.get("gem"), gem_wallet.get("version")
            if not _valid_integer(gem, -1_000_000_000, 1_000_000_000) or not _valid_integer(version, 1, 2_147_483_647):
                raise ApiError(409, "LIVE_GEM_WALLET_INVALID", "Live gem wallet is unavailable.")
            wallet_view.update(gem=int(gem), gemVersion=int(version))
            editable.pop("wallet", None)

        return {
            "editableData": editable,
            "player": {
                "playerId": state.get("playerId", player_id),
                "displayName": profile.get("displayName", ""),
                "languageCode": profile.get("languageCode"),
                **self._withdrawal_statuses([player_id]).get(player_id, {"accountStatus": "ACTIVE"}),
                "linkedProviders": self._linked_providers([player_id])[player_id],
                "storageMode": state.get("storageMode"),
                "newPlayerBaselineVersion": int(state.get("newPlayerBaselineVersion", 0)),
                "createdAt": _integer_or_none(state.get("createdAt")),
                "firstLogin": {
                    "platform": state.get("firstLoginPlatform", "Unknown"),
                    "at": _integer_or_none(state.get("firstLoginAt")),
                },
                "lastLogin": {
                    "platform": state.get("lastLoginPlatform", "Unknown"),
                    "clientVersion": state.get("lastClientVersion", "Unknown"),
                    "clientBuild": int(state.get("lastClientBuild", 0)),
                    "environment": state.get("lastClientEnvironment", "Unknown"),
                    "deviceModel": state.get("lastDeviceModel", "Unknown"),
                    "region": state.get("lastRegion", "Unknown"),
                    "at": _integer_or_none(state.get("lastLoginAt")),
                },
            },
            "economy": {
                "wallet": wallet_view,
                "resources": _resource_projection(rows["resource-state"], now),
                "heroes": economy_value("heroes", (
                    "version", "selectedHeroId", "heroes", "createdAt", "updatedAt")),
                "skills": economy_value("skills", (
                    "version", "skills", "createdAt", "updatedAt")),
                "stages": economy_value("stages", (
                    "version", "stages", "createdAt", "updatedAt")),
                "activeStageRun": active_run,
                "box": economy_value("box", (
                    "version", "level", "selectedSkinId", "skins", "createdAt", "updatedAt")),
                "runeSummary": _rune_summary(effective_rows(rows)["rune-state"]),
            },
            "dailyLogin": daily_login_projection(rows.get("daily-login"), now),
        }

    def list_live_google_purchases(self, player_id, limit, cursor=None):
        """Read purchase history by player without exposing purchase tokens."""
        if self.environment != "live":
            raise ApiError(404, "NOT_FOUND")
        pk = f"player#{player_id}"
        if self.player_table.get_item(Key={"pk": pk, "sk": "state"}, ConsistentRead=True).get("Item") is None:
            raise ApiError(404, "PLAYER_NOT_FOUND")
        start = decode_cursor(cursor, required_fields={"pk", "sk"}, allowed_fields={"pk", "sk"})
        if start and (start["pk"] != pk or not PURCHASE_SK.fullmatch(start["sk"])):
            raise ApiError(422, "INVALID_CURSOR")
        args = {"KeyConditionExpression": "pk = :pk AND begins_with(sk, :prefix)",
                "ExpressionAttributeValues": {":pk": pk, ":prefix": "google-purchase#"},
                "ConsistentRead": True, "ScanIndexForward": False, "Limit": limit}
        if start: args["ExclusiveStartKey"] = start
        page = self.player_table.query(**args)
        result = []
        for row in page.get("Items", []):
            sort_key, digest = row.get("sk"), row.get("tokenHash")
            if (not isinstance(sort_key, str) or not PURCHASE_SK.fullmatch(sort_key)
                    or not isinstance(digest, str) or sort_key.rsplit("#", 1)[-1] != digest):
                raise ApiError(409, "PURCHASE_RECORD_INVALID")
            package = row.get("packageName", LIVE_GOOGLE_PACKAGE)
            if package not in {LIVE_GOOGLE_PACKAGE, CURRENT_LIVE_GOOGLE_PACKAGE}:
                raise ApiError(409, "PURCHASE_RECORD_INVALID")
            expected_scope = "" if package == LIVE_GOOGLE_PACKAGE else package + "#"
            if sort_key != f"google-purchase#{int(sort_key.split('#')[1]):020d}#{expected_scope}{digest}":
                raise ApiError(409, "PURCHASE_RECORD_INVALID")
            receipt = self.player_table.get_item(Key={"pk": f"google-iap#live#{package}#{digest}",
                "sk": "receipt"}, ConsistentRead=True).get("Item")
            product = receipt.get("productId") if isinstance(receipt, dict) else None
            order = receipt.get("orderId") if isinstance(receipt, dict) else None
            revoked_at = receipt.get("revokedAt") if isinstance(receipt, dict) else None
            if (not isinstance(receipt, dict) or receipt.get("playerId") != player_id
                    or receipt.get("packageName", LIVE_GOOGLE_PACKAGE) != package
                    or receipt.get("tokenHash") != digest or receipt.get("historySk") != sort_key
                    or not isinstance(product, str) or not 1 <= len(product) <= 128
                    or (order is not None and (not isinstance(order, str) or not 1 <= len(order) <= 256))
                    or not _valid_integer(receipt.get("gems"), 1, 1_000_000_000)
                    or not _valid_integer(receipt.get("grantedAt"), 1, 2**63 - 1)
                    or int(sort_key.split("#")[1]) != receipt.get("grantedAt")
                    or receipt.get("productId") != row.get("productId") or receipt.get("gems") != row.get("gems")
                    or receipt.get("grantedAt") != row.get("grantedAt")
                    or receipt.get("status") not in {"GRANTED", "REVOKED"}
                    or receipt.get("consumeStatus") not in {"PENDING", "CONSUMED", "CANCELLED"}
                    or type(receipt.get("testPurchase")) is not bool or receipt.get("testPurchase") != row.get("testPurchase")
                    or (receipt.get("status") == "REVOKED" and not _valid_integer(revoked_at, 1, 2**63 - 1))
                    or (receipt.get("status") == "GRANTED" and revoked_at is not None)
                    or (receipt.get("consumeStatus") == "CANCELLED" and receipt.get("status") != "REVOKED")):
                raise ApiError(409, "PURCHASE_RECORD_INVALID")
            # Status comes from the receipt read, not the earlier index read;
            # a refund or consume may have committed between the two reads.
            result.append({"packageName": package, **{key: receipt.get(key) for key in ("productId", "gems", "testPurchase", "orderId",
                "status", "consumeStatus", "grantedAt", "revokedAt")}})
        return {"items": result, "nextCursor": encode_cursor(page.get("LastEvaluatedKey"))}

    def list_runes(self, player_id, limit, cursor=None):
        if self.player_table.get_item(
            Key={"pk": f"player#{player_id}", "sk": "state"},
            ConsistentRead=True,
        ).get("Item") is None:
            raise ApiError(404, "PLAYER_NOT_FOUND")

        saved_snapshot = self.player_table.get_item(
            Key={"pk": f"player#{player_id}", "sk": "player-snapshot"},
            ConsistentRead=True,
        ).get("Item")
        snapshot = (saved_snapshot or {}).get("snapshot")
        if isinstance(snapshot, dict) and isinstance(snapshot.get("runeInstances"), list):
            items = sorted(
                snapshot["runeInstances"],
                key=lambda item: item.get("ownedRuneId", "") if isinstance(item, dict) else "",
            )
            start_key = decode_cursor(
                cursor,
                required_fields=RUNE_CURSOR_FIELDS,
                allowed_fields=RUNE_CURSOR_FIELDS,
            )
            offset = 0
            if start_key:
                expected_pk = f"player#{player_id}"
                if start_key.get("pk") != expected_pk:
                    raise ApiError(422, "INVALID_CURSOR")
                last_id = str(start_key.get("sk", "")).removeprefix("rune#")
                for index, item in enumerate(items):
                    if isinstance(item, dict) and item.get("ownedRuneId") == last_id:
                        offset = index + 1
                        break
            page_items = items[offset:offset + limit]
            next_cursor = None
            if offset + limit < len(items) and page_items:
                last_id = page_items[-1].get("ownedRuneId", "")
                next_cursor = encode_cursor({
                    "pk": f"player#{player_id}",
                    "sk": f"rune#{last_id}",
                })
            return {
                "items": [
                    _allow(item, (
                        "ownedRuneId", "runeDefinitionId", "location",
                        "equippedHeroId", "equippedSlotIndex"))
                    for item in page_items
                ],
                "nextCursor": next_cursor,
            }

        arguments = {
            "KeyConditionExpression": "pk = :pk AND begins_with(sk, :prefix)",
            "ExpressionAttributeValues": {
                ":pk": f"player#{player_id}",
                ":prefix": "rune#",
            },
            "ConsistentRead": True,
            "Limit": limit,
        }
        start_key = decode_cursor(
            cursor,
            required_fields=RUNE_CURSOR_FIELDS,
            allowed_fields=RUNE_CURSOR_FIELDS,
        )
        if start_key:
            arguments["ExclusiveStartKey"] = start_key
        page = self.player_table.query(**arguments)
        return {
            "items": [
                _allow(item, (
                    "ownedRuneId", "runeDefinitionId", "location",
                    "equippedHeroId", "equippedSlotIndex"))
                for item in page.get("Items", [])
            ],
            "nextCursor": encode_cursor(page.get("LastEvaluatedKey")),
        }

    @staticmethod
    def _directory_projection(item):
        return _allow(item, (
            "playerId", "displayName", "languageCode", "accountStatus", "storageMode", "createdAt",
            "lastLoginAt", "lastLoginPlatform", "lastClientVersion", "lastClientBuild",
            "lastClientEnvironment"))

    @staticmethod
    def _active_stage_run(item, now=None):
        if not isinstance(item, dict):
            return None
        if now is None:
            now = int(time.time())
        if item.get("status") != "ACTIVE" or int(item.get("expiresAt", 0)) <= now:
            return None
        return _allow(item, (
            "runId", "stageNumber", "stageLevel", "startedAt", "minCompleteAt", "expiresAt"))


def _allow(item, fields):
    if not isinstance(item, dict):
        return None
    return {
        field: json_compatible(item[field])
        for field in fields
        if field in item
    }


def _integer_or_none(value):
    return None if value is None else int(value)


def _resource_projection(item, now):
    try:
        stored_energy = int(item["energy"])
        energy_updated_at = int(item["energyUpdatedAt"])
        normal_key = int(item.get("normalKey", 0))
        epic_key = int(item.get("epicKey", 0))
        dungeon_key = int(item.get("dungeonKey", 0))
    except (KeyError, TypeError, ValueError):
        raise ApiError(409, "PLAYER_STATE_INCOMPLETE", "Resource state is incomplete.")

    if stored_energy < 0 or stored_energy > 1_000_000_000 or energy_updated_at < 1:
        raise ApiError(409, "PLAYER_STATE_INCOMPLETE", "Resource state is invalid.")

    if stored_energy >= RESOURCE_MAX_ENERGY:
        energy = stored_energy
        next_recovery_at = 0
    else:
        elapsed = max(0, now - energy_updated_at)
        energy = min(
            RESOURCE_MAX_ENERGY,
            stored_energy + elapsed // RESOURCE_ENERGY_RECOVERY_SECONDS,
        )
        if energy >= RESOURCE_MAX_ENERGY:
            next_recovery_at = 0
        else:
            canonical_updated_at = now - (elapsed % RESOURCE_ENERGY_RECOVERY_SECONDS)
            next_recovery_at = canonical_updated_at + RESOURCE_ENERGY_RECOVERY_SECONDS

    projection = {
        "version": int(item.get("version", 1)),
        "normalKey": normal_key,
        "epicKey": epic_key,
        "dungeonKey": dungeon_key,
        "energy": energy,
        "maxEnergy": RESOURCE_MAX_ENERGY,
        "nextEnergyRecoveryAt": next_recovery_at,
    }
    for field in ("createdAt", "updatedAt"):
        if field in item:
            projection[field] = int(item[field])
    return projection


def _rune_summary(item):
    equipment = item.get("equipment", [])
    if not isinstance(equipment, list):
        raise ApiError(409, "PLAYER_STATE_INCOMPLETE", "Rune state is invalid.")
    equipped_count = 0
    for entry in equipment:
        if not isinstance(entry, dict) or not isinstance(entry.get("slots"), list):
            raise ApiError(409, "PLAYER_STATE_INCOMPLETE", "Rune state is invalid.")
        equipped_count += sum(
            1 for owned_rune_id in entry["slots"]
            if isinstance(owned_rune_id, str) and owned_rune_id
        )
    return {
        "version": int(item.get("version", 1)),
        "totalCount": int(item.get("totalCount", 0)),
        "inventoryStackCount": int(item.get("inventoryStackCount", 0)),
        "equippedCount": equipped_count,
    }
