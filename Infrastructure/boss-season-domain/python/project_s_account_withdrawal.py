"""UID-wide withdrawal, explicit sign-in and the durable deletion queue."""
import hashlib
import hmac
import secrets
import time

import logging

from botocore.exceptions import ClientError
from project_s_account_reset import AccountReset, encoded, retired_identity_key, retired_player_key
from project_s_boss.domain import BossError

GRACE = 7 * 24 * 3600
GUEST_HEADER = "x-projects-guest-session"
QUEUE = "account-withdrawal-queue"


def key(player):
    return {"pk": "account-withdrawal#" + player, "sk": "state"}


def digest(value):
    return hashlib.sha256(value.encode()).hexdigest()


def queue_key(due, request):
    return {"pk": QUEUE, "sk": f"{int(due):020d}#{request}"}


def active_condition(epoch):
    condition = "(attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active)"
    values = {":active": "ACTIVE"}
    if epoch:
        return condition + " AND sessionEpoch = :epoch", {**values, ":epoch": epoch}
    return condition + " AND attribute_not_exists(sessionEpoch)", values


def action(table, kind, **args):
    return {kind: {"TableName": table, **{k: encoded(v) if k in ("Item", "Key", "ExpressionAttributeValues") else v
                                        for k, v in args.items()}}}


def check(table, item_key, condition, values=None):
    return action(table, "ConditionCheck", Key=item_key, ConditionExpression=condition,
                  **({"ExpressionAttributeValues": values} if values else {}))


class Withdrawal:
    def __init__(self, table, db, now=None):
        self.table, self.db = table, db
        self.name = table.name
        self.now = now or (lambda: int(time.time()))

    def read(self, item_key):
        return self.table.get_item(Key=item_key, ConsistentRead=True).get("Item") or {}

    def commit(self, items):
        try:
            self.db.transact_write_items(TransactItems=items)
        except ClientError as error:
            if error.response["Error"]["Code"] == "TransactionCanceledException":
                raise BossError("WITHDRAWAL_ACCOUNT_CHANGED", 409) from None
            raise

    def authorize(self, player, epoch=None):
        row = self.read(key(player))
        if row.get("withdrawalStatus", "ACTIVE") != "ACTIVE":
            raise BossError("ACCOUNT_WITHDRAWAL_PENDING", 403)
        if row.get("sessionEpoch") != epoch:
            raise BossError("ACCOUNT_SESSION_EXPIRED", 401)
        return check(self.name, key(player), *active_condition(epoch))

    def sign_in(self, player, new_epoch=None, row=None):
        if row is None:
            row = self.read(key(player))
        status = row.get("withdrawalStatus", "ACTIVE")
        if status == "ACTIVE":
            return row.get("sessionEpoch"), [check(self.name, key(player), *active_condition(row.get("sessionEpoch")))]
        now = self.now()
        if status != "PENDING_DELETION" or row["deletionDueAt"] <= now:
            raise BossError("ACCOUNT_WITHDRAWAL_PENDING", 403)
        epoch = new_epoch or secrets.token_hex(32)
        return epoch, [
            action(self.name, "Put", Item={**key(player), "withdrawalStatus": "ACTIVE",
                                          "sessionEpoch": epoch, "withdrawalCancelledAt": now},
                   ConditionExpression="withdrawalStatus = :pending AND requestId = :id AND deletionDueAt > :now",
                   ExpressionAttributeValues={":pending": status, ":id": row["requestId"], ":now": now}),
            action(self.name, "Delete", Key=queue_key(row["deletionDueAt"], row["requestId"])),
        ]

    def guest_sign_in(self, identity, mapping, guest_token):
        if not mapping:
            return {}
        player = mapping["playerId"]
        row = self.read(key(player))
        status = row.get("withdrawalStatus", "ACTIVE")
        if status == "ACTIVE":
            # Direct guest login can recover after a response was lost, without
            # converting a background bootstrap into a withdrawal cancellation.
            if not row.get("sessionEpoch") or (guest_token and digest(guest_token) == row["sessionEpoch"]):
                return {}
            token = secrets.token_urlsafe(32)
            condition, values = active_condition(row["sessionEpoch"])
            changes = [action(self.name, "Put", Item={**row, "sessionEpoch": digest(token)},
                              ConditionExpression=condition, ExpressionAttributeValues=values)]
        else:
            token = secrets.token_urlsafe(32)
            _, changes = self.sign_in(player, digest(token), row)
        self.commit([*changes, check(self.name, retired_player_key(player), "attribute_not_exists(pk)"),
                     check(self.name, {"pk": "identity#" + identity, "sk": "mapping"},
                           "playerId = :p AND attribute_not_exists(appleLinked) AND attribute_not_exists(googleLinked)"
                           " AND attribute_not_exists(appleSubject) AND attribute_not_exists(googleSubject)", {":p": player})])
        return {"guestSession": token}

    def challenge(self, player, identity, epoch, principal, auth_check):
        request, code = secrets.token_urlsafe(32), f"{secrets.randbelow(10000):04d}"
        row = {"pk": "withdrawal-request#" + request, "sk": "request", "playerId": player,
               "identity": identity, "epoch": epoch or "", "principal": principal, "codeHash": digest(request + code),
               "expiresAt": self.now() + 600}
        self.commit([action(self.name, "Put", Item=row, ConditionExpression="attribute_not_exists(pk)"),
                     check(self.name, key(player), *active_condition(epoch)), auth_check])
        return {"requestId": request, "confirmationCode": code}

    def request(self, payload, identity):
        request, code = payload.get("requestId"), payload.get("confirmationCode")
        if (not isinstance(request, str) or len(request) != 43 or not isinstance(code, str)
                or len(code) != 4 or not code.isascii() or not code.isdigit()):
            raise BossError("WITHDRAWAL_CONFIRMATION_INVALID", 400)
        row = self.read({"pk": "withdrawal-request#" + request, "sk": "request"})
        if (row.get("identity") != identity or row["expiresAt"] <= self.now()
                or not hmac.compare_digest(row["codeHash"], digest(request + code))):
            raise BossError("WITHDRAWAL_CONFIRMATION_INVALID", 400)
        return row

    def receipt(self, row):
        if not row.get("deletionDueAt"):
            return None
        return {field: int(row[field]) for field in ("withdrawalRequestedAt", "deletionDueAt")}

    def submit(self, row, player, epoch, principal, auth_check):
        if (row["playerId"] != player or row["epoch"] != (epoch or "")
                or row["principal"] != principal):
            raise BossError("WITHDRAWAL_ACCOUNT_CHANGED", 409)
        now = self.now()
        due, request = now + GRACE, row["pk"].split("#", 1)[1]
        pending = {**key(player), "requestId": request, "withdrawalStatus": "PENDING_DELETION",
                   "withdrawalRequestedAt": now, "deletionDueAt": due, "identity": row["identity"]}
        condition, values = active_condition(epoch)
        receipt = {"withdrawalRequestedAt": now, "deletionDueAt": due}
        try:
            self.commit([
                action(self.name, "Put", Item=pending, ConditionExpression=condition, ExpressionAttributeValues=values),
                action(self.name, "Put", Item={**queue_key(due, request), "playerId": player, "requestId": request}),
                action(self.name, "Put", Item={**row, **receipt, "expiresAt": now + 3600},
                       ConditionExpression="attribute_exists(pk) AND attribute_not_exists(deletionDueAt)"),
                auth_check,
                check(self.name, retired_player_key(player), "attribute_not_exists(pk)"),
            ])
        except BossError:
            replay = self.receipt(self.read({k: row[k] for k in ("pk", "sk")}))
            if replay:
                return replay
            raise
        return receipt

    def sweep(self, bosses, directory, revoke_apple=None, budget=15):
        """Bounded batches; unfinished work remains queued for the next invocation."""
        reset = AccountReset(self.table, bosses, directory, self.db)
        started = time.monotonic()
        for row in self.table.query(
                KeyConditionExpression="pk = :pk AND sk <= :due",
                ExpressionAttributeValues={":pk": QUEUE, ":due": f"{self.now():020d}#~"},
                Limit=budget, ConsistentRead=True).get("Items", []):
            if time.monotonic() - started > 18:
                break
            try:
                self.purge_step(row, reset, revoke_apple)
            except Exception:
                # Retry on next scheduled invocation and let other accounts progress.
                logging.exception("Account withdrawal cleanup step failed")

    def purge_step(self, queued, reset, revoke_apple=None):
        player = queued["playerId"]
        row = self.read(key(player))
        queued_key = {k: queued[k] for k in ("pk", "sk")}
        if row.get("requestId") != queued["requestId"]:
            self.table.delete_item(Key=queued_key)
            return
        if row["withdrawalStatus"] == "PENDING_DELETION":
            if row["deletionDueAt"] > self.now():
                return
            row["withdrawalStatus"] = "DELETING"
            self.commit([
                action(self.name, "Put", Item=row,
                       ConditionExpression="withdrawalStatus = :pending AND requestId = :id AND deletionDueAt <= :now",
                       ExpressionAttributeValues={":pending": "PENDING_DELETION", ":id": row["requestId"], ":now": self.now()}),
                action(self.name, "Put", Item={**retired_player_key(player), "retiredAt": self.now()}),
            ])
        if row["withdrawalStatus"] != "DELETING":
            return
        if not reset.purge_player_rows(player):
            return
        provider_actions = []
        identities = {row["identity"]}
        provider_identities = set()
        for provider in ("apple", "google"):
            reverse = {"pk": f"{provider}-player#{player}", "sk": "auth"}
            subject = self.read(reverse).get("subject")
            if not subject:
                continue
            forward = {"pk": f"{provider}-subject#{subject}", "sk": "auth"}
            account = self.read(forward)
            if account.get("playerId") == player:
                if provider == "apple" and account.get("revocationCiphertext"):
                    if revoke_apple is None:
                        raise RuntimeError("Apple token revocation is unavailable")
                    revoke_apple(account["revocationCiphertext"])
                provider_identities.add(account["identityId"])
                identities.add(account["identityId"])
                if account.get("guestIdentityId"):
                    identities.add(account["guestIdentityId"])
                provider_actions.append(action(self.name, "Delete", Key=forward,
                                               ConditionExpression="playerId = :p", ExpressionAttributeValues={":p": player}))
            provider_actions.append(action(self.name, "Delete", Key=reverse))
        for identity in identities:
            mapping = {"pk": "identity#" + identity, "sk": "mapping"}
            if self.read(mapping).get("playerId") == player:
                provider_actions.append(action(self.name, "Delete", Key=mapping,
                                               ConditionExpression="playerId = :p", ExpressionAttributeValues={":p": player}))
                if identity not in provider_identities:
                    provider_actions.append(action(self.name, "Put", Item=retired_identity_key(identity)))
        reset.remove_directory(player)
        self.commit([*provider_actions, action(self.name, "Delete", Key=queued_key),
                     action(self.name, "Delete", Key=key(player),
                            ConditionExpression="withdrawalStatus = :deleting AND requestId = :id",
                            ExpressionAttributeValues={":deleting": "DELETING", ":id": row["requestId"]})])
