"""Resumable account retirement. Minimal tombstones prevent old sessions resurrecting data.

The optional economy fence is an unconnected prototype seam, not transition
safety. Its enabled caller actions are limited to the bound player's own rows
in the configured player table and, only if explicitly configured by trusted
server code, the corresponding player partitions in boss/directory tables.
Opaque shared rows, ranking indices, global metadata, and multi-player writes
remain unsupported; do not enable this guard on those paths.

The handler does not yet clear its context at request boundaries; raw DynamoDB,
account reset/withdrawal, and background workers bypass the seam entirely.
AUTH_GUARD can contain opaque identity/session keys and this wrapper does not
prove their ownership or bind them to the current player's session. It remains
a separate trusted-but-unintegrated boundary, not evidence of account safety.
Before any future integration, audit every writer, add request reset and
multi-player fencing, verify trusted table names and key schemas, and publish
and pin the compatible domain layer before deploying handler code that imports
these symbols. A mode transition must not be enabled until all prerequisites
and recovery tests pass.
"""
from contextvars import ContextVar
from dataclasses import dataclass
import uuid

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError
from project_s_boss.domain import BossError

PLAYER = ContextVar("reset_guard_player", default=None)
WITHDRAWAL_GUARD = ContextVar("withdrawal_write_guard", default=None)
AUTH_GUARD = ContextVar("apple_session_write_guard", default=None)
# Isolated integration seam only: no route or worker enables this context.
# A future server-owned caller must bind a trusted EconomyFenceContext from a
# consistent server read, and reset the context at request boundaries.
# RAW_DYNAMODB and background workers do not use this wrapper and remain
# unfenced; this seam must not be used to activate account mode transitions.
# If request-boundary reset is later integrated in the game Lambda, publish
# and pin the compatible layer first; older layers lack these new symbols.
ECONOMY_WRITE_FENCE = ContextVar("economy_write_fence", default=None)
SERIALIZER = TypeSerializer()


@dataclass(frozen=True)
class EconomyFenceContext:
    """Trusted internal injection; never populate from client request fields."""
    player_id: str
    expected: object
    allowed_mode: str
    condition_factory: object


def encoded(value):
    return {key: SERIALIZER.serialize(item) for key, item in value.items()}


def retired_player_key(player_id):
    return {"pk": "retired-player#" + player_id, "sk": "reset"}


def retired_identity_key(identity_id):
    return {"pk": "retired-identity#" + identity_id, "sk": "reset"}


def guard(table_name, player_id):
    return {"ConditionCheck": {"TableName": table_name, "Key": encoded(retired_player_key(player_id)),
                               "ConditionExpression": "attribute_not_exists(pk)"}}


def _validation_error(message):
    # Match DynamoDB's service-level failure for invalid transaction structure.
    return ClientError({"Error": {"Code": "ValidationException", "Message": message}}, "TransactWriteItems")


def _same_table(actual, expected):
    # A same-name ARN may belong to a different AWS account or region. Do not
    # infer aliases: the trusted configuration and transaction must match.
    return isinstance(actual, str) and isinstance(expected, str) and bool(expected) and actual == expected


def _validate_withdrawal_guard(action, table_name, player_id):
    """Only the bound player's withdrawal state is a supported internal guard."""
    if not isinstance(action, dict) or set(action) != {"ConditionCheck"}:
        raise _validation_error("The withdrawal guard is invalid.")
    check = action["ConditionCheck"]
    if (not isinstance(check, dict) or not _same_table(check.get("TableName"), table_name)
            or check.get("Key") != encoded({"pk": "account-withdrawal#" + player_id, "sk": "state"})
            or not isinstance(check.get("ConditionExpression"), str) or not check["ConditionExpression"]):
        raise _validation_error("The withdrawal guard is invalid.")


def _player_scope_check(items, player_id, *, internal_guards=False, player_table_name=None,
                        boss_player_table_name=None, directory_table_name=None):
    """Fail closed for unclassified or other-player actions in preview.

    Only a known single-player key is accepted from the caller: player#ID,
    PLAYER#ID, or a directory key whose sole playerId is ID. Shared indices,
    administrative rows and multi-player transactions require a separate,
    reviewed multi-fence design. The wrapper's own trusted auth/retirement/
    withdrawal ConditionChecks may use non-player keys, but recognizable
    foreign-player keys are rejected there as well.
    """
    for action in items:
        if not isinstance(action, dict) or len(action) != 1:
            raise _validation_error("The economy transaction action is invalid.")
        kind, body = next(iter(action.items()))
        if kind not in {"Put", "Update", "Delete", "ConditionCheck"} or not isinstance(body, dict):
            raise _validation_error("The economy transaction action is invalid.")
        if internal_guards and kind != "ConditionCheck":
            raise _validation_error("An internal guard must be a condition check.")
        key = body.get("Item") if kind == "Put" else body.get("Key")
        if not isinstance(key, dict):
            raise _validation_error("The economy transaction key is invalid.")
        pk = key.get("pk", {}).get("S") if isinstance(key.get("pk"), dict) else None
        owner = key.get("playerId", {}).get("S") if isinstance(key.get("playerId"), dict) else None
        if "playerId" in key and (not isinstance(owner, str) or owner != player_id):
            raise _validation_error("The economy transaction targets another player.")
        if isinstance(pk, str):
            for prefix in ("player#", "PLAYER#", "retired-player#"):
                if pk.startswith(prefix) and pk != prefix + player_id:
                    raise _validation_error("The economy transaction targets another player.")
        if internal_guards:
            continue
        exact_pair = (isinstance(key.get("sk"), dict) and isinstance(key["sk"].get("S"), str)
                      and (kind == "Put" or set(key) == {"pk", "sk"}))
        owned_partition = exact_pair and (
            (pk == "player#" + player_id and _same_table(body.get("TableName"), player_table_name))
            or (pk == "PLAYER#" + player_id and boss_player_table_name is not None
                and _same_table(body.get("TableName"), boss_player_table_name)))
        owned_directory = ("pk" not in key and owner == player_id and directory_table_name is not None
                           and _same_table(body.get("TableName"), directory_table_name)
                           and (kind == "Put" or set(key) == {"playerId"}))
        if not (owned_partition or owned_directory):
            raise _validation_error("The economy transaction contains an unsupported shared key.")


def _economy_fence_guard(items, table_name, player_id, context):
    """Build a fence condition without ever duplicating its transaction key."""
    if (not player_id or not isinstance(context, EconomyFenceContext) or context.player_id != player_id
            or not isinstance(context.allowed_mode, str) or not callable(context.condition_factory)):
        raise _validation_error("A bound player and trusted economy fence are required.")
    try:
        condition = context.condition_factory(table_name, player_id, context.expected, allowed_mode=context.allowed_mode)
    except Exception as error:
        raise _validation_error("The economy fence context is invalid.") from error
    if not isinstance(condition, dict) or set(condition) != {"ConditionCheck"}:
        raise _validation_error("The economy fence condition is invalid.")
    expected = condition["ConditionCheck"]
    if (not isinstance(expected, dict) or expected.get("TableName") != table_name
            or expected.get("Key") != encoded({"pk": "player#" + player_id, "sk": "economy-write-fence"})
            or not isinstance(expected.get("ConditionExpression"), str) or not expected["ConditionExpression"]):
        raise _validation_error("The economy fence condition is invalid.")
    fence_key = expected["Key"]
    matched = False
    for action in items:
        if not isinstance(action, dict) or len(action) != 1:
            continue  # Let the DynamoDB client validate unrelated malformed items.
        kind, body = next(iter(action.items()))
        if kind not in {"Put", "Update", "Delete", "ConditionCheck"} or not isinstance(body, dict):
            continue
        if not _same_table(body.get("TableName"), table_name):
            continue
        key = body.get("Item") if kind == "Put" else body.get("Key")
        if not isinstance(key, dict) or any(key.get(k) != v for k, v in fence_key.items()):
            continue
        # An identical caller-supplied condition is already the correct guard.
        # No other write/check against this item is permitted: DynamoDB does
        # not allow two actions on the same key in one transaction.
        comparable = {**body, "TableName": table_name}
        if kind != "ConditionCheck" or comparable != expected or matched:
            raise _validation_error("An economy fence transaction key is already used.")
        matched = True
    return [] if matched else [condition]


class GuardedDynamo:
    """Every game transaction, including a request that started before reset, checks retirement atomically."""
    def __init__(self, raw, player_table_name, *, player_directory_table_name=None, boss_player_table_name=None):
        self.raw, self.player_table_name = raw, player_table_name
        # Optional trusted server configuration, never supplied by the client.
        # Until configured, even own directory writes fail closed under fence.
        self.player_directory_table_name = player_directory_table_name
        self.boss_player_table_name = boss_player_table_name

    def bind_player(self, player_id):
        PLAYER.set(player_id)

    def __getattr__(self, name):
        return getattr(self.raw, name)

    def transact_write_items(self, **kwargs):
        player_id = PLAYER.get()
        economy_context = ECONOMY_WRITE_FENCE.get()
        if economy_context is not None and not player_id:
            raise _validation_error("An economy fence cannot be used without a bound player.")
        if player_id:
            guards = [guard(self.player_table_name, player_id)]
            if AUTH_GUARD.get():
                auth = AUTH_GUARD.get()
                entries = auth if isinstance(auth, list) else [auth]
                for entry in entries:
                    key, condition, values = entry[:3]
                    names = entry[3] if len(entry) > 3 else None
                    check = {"TableName": self.player_table_name, "Key": encoded(key), "ConditionExpression": condition}
                    if values:
                        check["ExpressionAttributeValues"] = encoded(values)
                    if names:
                        check["ExpressionAttributeNames"] = names
                    guards.append({"ConditionCheck": check})
            withdrawal_guard = WITHDRAWAL_GUARD.get()
            if economy_context is not None and withdrawal_guard is not None:
                _validate_withdrawal_guard(withdrawal_guard, self.player_table_name, player_id)
            if withdrawal_guard:
                guards.append(withdrawal_guard)
            if economy_context is not None:
                _player_scope_check(kwargs["TransactItems"], player_id,
                    player_table_name=self.player_table_name, boss_player_table_name=self.boss_player_table_name,
                    directory_table_name=self.player_directory_table_name)
                _player_scope_check(guards, player_id, internal_guards=True)
                guards.extend(_economy_fence_guard([*kwargs["TransactItems"], *guards],
                    self.player_table_name, player_id, economy_context))
                if len(kwargs["TransactItems"]) + len(guards) > 100:
                    raise _validation_error("A transaction cannot contain more than 100 actions.")
            kwargs = {**kwargs, "TransactItems": [*kwargs["TransactItems"], *guards]}
        return self.raw.transact_write_items(**kwargs)


class GuardedTable:
    """Route the few single-item game writes through the same atomic retirement guard."""
    def __init__(self, raw, db):
        self.raw, self.db = raw, db

    def __getattr__(self, name):
        return getattr(self.raw, name)

    def _write(self, kind, kwargs):
        method = {"Put": "put_item", "Update": "update_item", "Delete": "delete_item"}[kind]
        if not PLAYER.get():
            if ECONOMY_WRITE_FENCE.get() is not None:
                raise _validation_error("An economy fence cannot be used without a bound player.")
            return getattr(self.raw, method)(**kwargs)
        args = dict(kwargs)
        returns = args.pop("ReturnValues", "NONE")
        key = args.get("Key")
        if key is None:
            key = ({field: args["Item"][field] for field in ("pk", "sk")}
                   if "pk" in args["Item"] else {"playerId": args["Item"]["playerId"]})
        before = self.raw.get_item(Key=key, ConsistentRead=True).get("Item") if returns == "ALL_OLD" else None
        for field in ("Item", "Key", "ExpressionAttributeValues"):
            if field in args:
                args[field] = encoded(args[field])
        try:
            self.db.transact_write_items(TransactItems=[{kind: {"TableName": self.raw.name, **args}}])
        except ClientError as error:
            reasons = error.response.get("CancellationReasons", [])
            if (error.response["Error"]["Code"] == "TransactionCanceledException" and len(reasons) >= 2
                    and reasons[0].get("Code") == "ConditionalCheckFailed"
                    and all(reason.get("Code") in (None, "None") for reason in reasons[1:])):
                # Preserve the original Table API's conditional-write contract.
                raise ClientError({"Error": {"Code": "ConditionalCheckFailedException",
                    "Message": "The conditional request failed"}}, method) from error
            raise
        if returns == "ALL_NEW":
            return {"Attributes": self.raw.get_item(Key=key, ConsistentRead=True).get("Item", {})}
        return {"Attributes": before or {}} if returns == "ALL_OLD" else {}

    def put_item(self, **kwargs):
        return self._write("Put", kwargs)

    def update_item(self, **kwargs):
        return self._write("Update", kwargs)

    def delete_item(self, **kwargs):
        return self._write("Delete", kwargs)


class AccountReset:
    PAGE_SIZE = 20

    def __init__(self, players, bosses, directory, db, *, fence_provider=None):
        self.players, self.bosses, self.directory, self.db = players, bosses, directory, db
        # Unconnected trusted injection only; never enable before every writer
        # and transition participates in the same protocol.
        self.fence_provider = fence_provider

    def receipt(self, identity_id):
        return self.players.get_item(Key=retired_identity_key(identity_id), ConsistentRead=True).get("Item")

    def reset(self, identity_id, payload, withdrawal_guard=None):
        if not isinstance(payload, dict) or set(payload) != {"requestId", "playerId"}:
            raise BossError("ACCOUNT_RESET_INVALID", 422)
        try:
            request_id, player_id = str(uuid.UUID(payload["requestId"])), str(uuid.UUID(payload["playerId"]))
        except (TypeError, ValueError, AttributeError):
            raise BossError("ACCOUNT_RESET_INVALID", 422) from None
        fence = None
        if self.fence_provider is not None:
            try:
                fence = self.fence_provider(player_id)
            except Exception as error:
                raise BossError("ACCOUNT_RESET_FENCE_UNAVAILABLE", 503) from error
            if not isinstance(fence, EconomyFenceContext) or fence.player_id != player_id:
                raise BossError("ACCOUNT_RESET_FENCE_UNAVAILABLE", 503)
        initial_db = (_FencedPurgeDynamo(self.db, self.players.name, player_id, fence)
                      if fence is not None else self.db)
        receipt = self.receipt(identity_id)
        if receipt is None:
            mapping_key = {"pk": "identity#" + identity_id, "sk": "mapping"}
            mapping = self.players.get_item(Key=mapping_key, ConsistentRead=True).get("Item")
            if not mapping or mapping.get("playerId") != player_id:
                raise BossError("ACCOUNT_RESET_IDENTITY_MISMATCH", 409)
            receipt = {**retired_identity_key(identity_id), "requestId": request_id,
                       "playerId": player_id, "completed": False}
            # The retirement markers and unlink are indivisible. No new requests
            # can enter the old account; already-running writes fail their guard.
            try:
                initial_db.transact_write_items(TransactItems=[
                    *([withdrawal_guard] if withdrawal_guard else []),
                    {"Put": {"TableName": self.players.name, "Item": encoded(receipt),
                             "ConditionExpression": "attribute_not_exists(pk)"}},
                    {"Put": {"TableName": self.players.name, "Item": encoded({**retired_player_key(player_id), "requestId": request_id}),
                             "ConditionExpression": "attribute_not_exists(pk)"}},
                    {"Delete": {"TableName": self.players.name, "Key": encoded(mapping_key),
                                "ConditionExpression": "playerId = :player AND attribute_not_exists(appleLinked) AND attribute_not_exists(appleSubject) AND attribute_not_exists(googleLinked) AND attribute_not_exists(googleSubject)",
                                "ExpressionAttributeValues": encoded({":player": player_id})}}
                ])
            except ClientError as error:
                if error.response["Error"]["Code"] != "TransactionCanceledException":
                    raise
                receipt = self.receipt(identity_id)
                if receipt is None:
                    raise BossError("ACCOUNT_RESET_CONFLICT", 409) from error
        if receipt.get("requestId") != request_id or receipt.get("playerId") != player_id:
            raise BossError("ACCOUNT_RESET_REQUEST_MISMATCH", 409)
        if receipt["completed"]:
            return self.response(receipt)

        purge = self
        if fence is not None:
            receipt_guard = {"ConditionCheck": {"TableName": self.players.name,
                "Key": encoded(retired_identity_key(identity_id)),
                "ConditionExpression": "requestId = :request AND playerId = :player AND completed = :no",
                "ExpressionAttributeValues": encoded({":request": request_id, ":player": player_id, ":no": False})}}
            retirement_guard = {"ConditionCheck": {"TableName": self.players.name,
                "Key": encoded(retired_player_key(player_id)), "ConditionExpression": "requestId = :request",
                "ExpressionAttributeValues": encoded({":request": request_id})}}
            guarded_db = _FencedPurgeDynamo(self.db, self.players.name, player_id, fence,
                                           [receipt_guard, retirement_guard])
            purge = _FencedPurgeReset(self.players, self.bosses, self.directory, guarded_db, player_id,
                                      "ACCOUNT_RESET_FENCED_SHARED_INDEX_UNSUPPORTED")
        if not purge.purge_player_rows(player_id):
            return self.response(receipt)
        purge.remove_directory(player_id)
        if fence is None:
            self.players.update_item(Key=retired_identity_key(identity_id), UpdateExpression="SET completed = :yes",
                                     ExpressionAttributeValues={":yes": True})
        else:
            # Receipt is updated, so its condition is merged into this write;
            # DynamoDB forbids two actions against the same key.
            final_db = _FencedPurgeDynamo(self.db, self.players.name, player_id, fence, [retirement_guard])
            try:
                final_db.transact_write_items(TransactItems=[{"Update": {"TableName": self.players.name,
                    "Key": encoded(retired_identity_key(identity_id)), "UpdateExpression": "SET completed = :yes",
                    "ConditionExpression": "requestId = :request AND playerId = :player AND completed = :no",
                    "ExpressionAttributeValues": encoded({":yes": True, ":no": False,
                                                          ":request": request_id, ":player": player_id})}}])
            except ClientError as error:
                if error.response["Error"]["Code"] != "TransactionCanceledException":
                    raise
                # A competing identical invocation may already have completed.
                latest = self.receipt(identity_id)
                if latest and latest.get("requestId") == request_id and latest.get("playerId") == player_id and latest.get("completed"):
                    return self.response(latest)
                raise BossError("ACCOUNT_RESET_CONFLICT", 409) from error
        return self.response({**receipt, "completed": True})

    def purge_player_rows(self, player_id):
        # Bounded pages allow retry after Lambda/network/app termination. Secondary
        # ranking and mail indexes are removed in the same transaction as their source.
        rows = self.page(self.players, "player#" + player_id)
        if rows:
            deletes = []
            for row in rows:
                deletes.append((self.players.name, {"pk": row["pk"], "sk": row["sk"]}))
                if row["sk"].startswith(("auth-index#apple-session#", "auth-index#google-session#")):
                    deletes.append((self.players.name, {"pk": row["sk"].split("#", 1)[1], "sk": "auth"}))
                if row["sk"].startswith("boss-rank#") and row.get("rankKey"):
                    deletes.append((self.players.name, {"pk": "boss#" + row["sk"][10:], "sk": row["rankKey"]}))
                if row["sk"].startswith("mail#"):
                    deletes.append((self.players.name, {"pk": "mail#admin", "sk": row["sk"]}))
            self.delete_rows(deletes)
            return False
        rows = self.page(self.bosses, "PLAYER#" + player_id)
        if rows:
            self.delete_rows([(self.bosses.name, {"pk": row["pk"], "sk": row["sk"]}) for row in rows])
            return False
        return True

    def page(self, table, pk):
        return table.query(KeyConditionExpression="pk = :pk", ExpressionAttributeValues={":pk": pk},
                           ConsistentRead=True, Limit=self.PAGE_SIZE).get("Items", [])

    def delete_rows(self, entries):
        unique = {(table, key["pk"], key["sk"]) for table, key in entries}
        self.db.transact_write_items(TransactItems=[{"Delete": {"TableName": table, "Key": encoded({"pk": pk, "sk": sk})}}
                                                    for table, pk, sk in sorted(unique)])

    def remove_directory(self, player_id):
        if self.directory.get_item(Key={"playerId": player_id}, ConsistentRead=True).get("Item") is None:
            return
        try:
            self.db.transact_write_items(TransactItems=[
                {"Delete": {"TableName": self.directory.name, "Key": encoded({"playerId": player_id}),
                            "ConditionExpression": "attribute_exists(playerId)"}},
                {"Update": {"TableName": self.directory.name, "Key": encoded({"playerId": "__META__"}),
                            "UpdateExpression": "ADD indexedPlayerCount :minus", "ConditionExpression": "indexedPlayerCount > :zero",
                            "ExpressionAttributeValues": encoded({":minus": -1, ":zero": 0})}}
            ])
        except ClientError:
            # A concurrent reset may have already removed this projection.
            if self.directory.get_item(Key={"playerId": player_id}, ConsistentRead=True).get("Item") is not None:
                raise

    @staticmethod
    def response(receipt):
        return {"requestId": receipt["requestId"], "playerId": receipt["playerId"], "completed": receipt["completed"]}


class _FencedPurgeDynamo:
    """Scoped internal purge transactions. Lifecycle conditions are trusted."""
    def __init__(self, raw, player_table_name, player, fence, lifecycle_guards=()):
        self.raw, self.player_table_name, self.player, self.fence = raw, player_table_name, player, fence
        self.lifecycle_guards = tuple(lifecycle_guards)

    def transact_write_items(self, **kwargs):
        items = kwargs.get("TransactItems", [])
        guards = _economy_fence_guard(items, self.player_table_name, self.player, self.fence)
        combined = [*items, *self.lifecycle_guards, *guards]
        if len(combined) > 100:
            raise _validation_error("A transaction cannot contain more than 100 actions.")
        seen = set()
        for action in combined:
            if not isinstance(action, dict) or len(action) != 1:
                raise _validation_error("The purge transaction action is invalid.")
            kind, body = next(iter(action.items()))
            if kind not in {"Put", "Update", "Delete", "ConditionCheck"} or not isinstance(body, dict):
                raise _validation_error("The purge transaction action is invalid.")
            key = body.get("Item") if kind == "Put" else body.get("Key")
            if not isinstance(key, dict) or not isinstance(body.get("TableName"), str):
                raise _validation_error("The purge transaction key is invalid.")
            def string_key(field):
                value = key.get(field)
                return value["S"] if isinstance(value, dict) and set(value) == {"S"} and isinstance(value["S"], str) else None
            pk, sk, owner = string_key("pk"), string_key("sk"), string_key("playerId")
            if pk is not None and sk is not None:
                identity = (body["TableName"], "pk-sk", pk, sk)
            elif owner is not None:
                identity = (body["TableName"], "playerId", owner)
            else:
                raise _validation_error("The purge transaction key is invalid.")
            if identity in seen:
                raise _validation_error("The purge transaction contains a duplicate key.")
            seen.add(identity)
        return self.raw.transact_write_items(**{**kwargs, "TransactItems": combined})

    def __getattr__(self, name):
        if name in {"put_item", "update_item", "delete_item", "batch_write_item", "execute_statement", "batch_execute_statement"}:
            raise RuntimeError("Unfenced purge write is unavailable")
        return getattr(self.raw, name)


class _FencedPurgeReset(AccountReset):
    """Keep the fence and refuse unverified shared-index deletion."""
    def __init__(self, players, bosses, directory, db, player, shared_index_error):
        super().__init__(players, bosses, directory, db)
        self.bound_player, self.shared_index_error = player, shared_index_error
        self._page_rows = {}

    def page(self, table, pk):
        if table.name != self.players.name or pk != "player#" + self.bound_player:
            rows = super().page(table, pk)
        else:
            rows = table.query(KeyConditionExpression="pk = :pk", ExpressionAttributeValues={":pk": pk},
                               ConsistentRead=True, Limit=self.PAGE_SIZE + 1).get("Items", [])
            rows = [row for row in rows if row.get("sk") != "economy-write-fence"][:self.PAGE_SIZE]
        self._page_rows = {(table.name, row["pk"], row["sk"]): row for row in rows}
        return rows

    def delete_rows(self, entries):
        for table, item_key in entries:
            if table == self.players.name and item_key.get("pk") == "player#" + self.bound_player:
                continue
            if table == self.bosses.name and item_key.get("pk") == "PLAYER#" + self.bound_player:
                continue
            raise BossError(self.shared_index_error, 503)
        unique = {(table, item_key["pk"], item_key["sk"]) for table, item_key in entries}
        actions = []
        for table, pk, sk in sorted(unique):
            row = self._page_rows.get((table, pk, sk))
            if row is None:
                raise BossError(self.shared_index_error, 503)
            delete = {"TableName": table, "Key": encoded({"pk": pk, "sk": sk})}
            if table == self.players.name and sk.startswith("boss-rank#"):
                # rankKey determines whether a shared row needs deletion. Check
                # its observed absence as well as its observed value.
                if "rankKey" in row:
                    delete.update(ConditionExpression="rankKey = :rank",
                                  ExpressionAttributeValues=encoded({":rank": row["rankKey"]}))
                else:
                    delete["ConditionExpression"] = "attribute_not_exists(rankKey)"
            actions.append({"Delete": delete})
        self.db.transact_write_items(TransactItems=actions)
