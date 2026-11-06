"""Resumable account retirement. Minimal tombstones prevent old sessions resurrecting data."""
from contextvars import ContextVar
import uuid

from boto3.dynamodb.types import TypeSerializer
from botocore.exceptions import ClientError
from project_s_boss.domain import BossError

PLAYER = ContextVar("reset_guard_player", default=None)
WITHDRAWAL_GUARD = ContextVar("withdrawal_write_guard", default=None)
AUTH_GUARD = ContextVar("apple_session_write_guard", default=None)
SERIALIZER = TypeSerializer()


def encoded(value):
    return {key: SERIALIZER.serialize(item) for key, item in value.items()}


def retired_player_key(player_id):
    return {"pk": "retired-player#" + player_id, "sk": "reset"}


def retired_identity_key(identity_id):
    return {"pk": "retired-identity#" + identity_id, "sk": "reset"}


def guard(table_name, player_id):
    return {"ConditionCheck": {"TableName": table_name, "Key": encoded(retired_player_key(player_id)),
                               "ConditionExpression": "attribute_not_exists(pk)"}}


class GuardedDynamo:
    """Every game transaction, including a request that started before reset, checks retirement atomically."""
    def __init__(self, raw, player_table_name):
        self.raw, self.player_table_name = raw, player_table_name

    def bind_player(self, player_id):
        PLAYER.set(player_id)

    def __getattr__(self, name):
        return getattr(self.raw, name)

    def transact_write_items(self, **kwargs):
        if PLAYER.get():
            guards = [guard(self.player_table_name, PLAYER.get())]
            if AUTH_GUARD.get():
                key, condition, values = AUTH_GUARD.get()
                check = {"TableName": self.player_table_name, "Key": encoded(key), "ConditionExpression": condition}
                if values:
                    check["ExpressionAttributeValues"] = encoded(values)
                guards.append({"ConditionCheck": check})
            if WITHDRAWAL_GUARD.get():
                guards.append(WITHDRAWAL_GUARD.get())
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

    def __init__(self, players, bosses, directory, db):
        self.players, self.bosses, self.directory, self.db = players, bosses, directory, db

    def receipt(self, identity_id):
        return self.players.get_item(Key=retired_identity_key(identity_id), ConsistentRead=True).get("Item")

    def reset(self, identity_id, payload, withdrawal_guard=None):
        if not isinstance(payload, dict) or set(payload) != {"requestId", "playerId"}:
            raise BossError("ACCOUNT_RESET_INVALID", 422)
        try:
            request_id, player_id = str(uuid.UUID(payload["requestId"])), str(uuid.UUID(payload["playerId"]))
        except (TypeError, ValueError, AttributeError):
            raise BossError("ACCOUNT_RESET_INVALID", 422) from None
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
                self.db.transact_write_items(TransactItems=[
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

        if not self.purge_player_rows(player_id):
            return self.response(receipt)
        self.remove_directory(player_id)
        self.players.update_item(Key=retired_identity_key(identity_id), UpdateExpression="SET completed = :yes",
                                 ExpressionAttributeValues={":yes": True})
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
