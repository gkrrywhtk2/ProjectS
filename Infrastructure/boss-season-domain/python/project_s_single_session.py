"""Opt-in presence lease for rejecting overlapping provider sessions.

The lease is a liveness signal, not a device identifier or an authorization
credential. Session-family fences must also be included in every write path.
"""
import time
from decimal import Decimal

from botocore.exceptions import ClientError
from project_s_account_reset import encoded

LEASE_SECONDS = 60


def presence_key(player_id):
    return {"pk": "player#" + player_id, "sk": "provider-session-presence"}


class SingleSession:
    def __init__(self, table, *, now=None):
        self.table = table
        self.now = now or (lambda: int(time.time()))

    def read(self, player_id):
        return self.table.get_item(Key=presence_key(player_id), ConsistentRead=True).get("Item")

    def invalidate_other(self, player_id, family):
        """Invalidate an observed active session; a changed row wins the race."""
        previous = self.read(player_id)
        now = self.now()
        if (not previous or previous.get("status") != "ACTIVE" or previous.get("family") == family
                or previous.get("leaseUntil", 0) <= now):
            return False
        try:
            self.table.update_item(Key=presence_key(player_id),
                UpdateExpression="SET #status = :revoked, #lease = :now",
                ConditionExpression="#status = :active AND #family = :family AND #generation = :generation AND #lease > :now",
                ExpressionAttributeNames={"#status": "status", "#family": "family", "#generation": "generation", "#lease": "leaseUntil"},
                ExpressionAttributeValues={":revoked": "REVOKED", ":active": "ACTIVE", ":now": now,
                    ":family": previous["family"], ":generation": previous["generation"]})
            return True
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
                return False
            raise

    def acquire_action(self, player_id, family):
        """Prepare a conditional lease write for the session-creation transaction."""
        previous, now = self.read(player_id), self.now()
        if previous and previous.get("status") == "ACTIVE" and previous.get("leaseUntil", 0) > now:
            return None
        if previous:
            generation = previous.get("generation")
            if (isinstance(generation, bool) or not isinstance(generation, (int, Decimal))
                    or int(generation) != generation or generation < 1):
                raise ValueError("SESSION_PRESENCE_INVALID")
            condition = "#generation = :generation AND (#status <> :active OR #lease <= :now)"
            values = {":generation": int(generation), ":active": "ACTIVE", ":now": now}
            generation = int(generation) + 1
        else:
            condition, values, generation = "attribute_not_exists(pk)", None, 1
        item = {**presence_key(player_id), "family": family, "generation": generation,
                "status": "ACTIVE", "leaseUntil": now + LEASE_SECONDS}
        put = {"TableName": self.table.name, "Item": encoded(item), "ConditionExpression": condition}
        if values is not None:
            put["ExpressionAttributeNames"] = {"#status": "status", "#generation": "generation", "#lease": "leaseUntil"}
            put["ExpressionAttributeValues"] = encoded(values)
        return {"Put": put}

    def touch(self, player_id, family):
        """Extend only the same family, even when its lease has elapsed."""
        try:
            self.table.update_item(Key=presence_key(player_id), UpdateExpression="SET #lease = :until",
                ConditionExpression="#status = :active AND #family = :family",
                ExpressionAttributeNames={"#status": "status", "#family": "family", "#lease": "leaseUntil"},
                ExpressionAttributeValues={":until": self.now() + LEASE_SECONDS,
                                           ":active": "ACTIVE", ":family": family})
            return True
        except ClientError as error:
            if error.response.get("Error", {}).get("Code") == "ConditionalCheckFailedException":
                return False
            raise

    def release_action(self, player_id, family):
        return {"Update": {"TableName": self.table.name, "Key": encoded(presence_key(player_id)),
            "UpdateExpression": "SET #status = :closed, #lease = :now",
            "ConditionExpression": "#status = :active AND #family = :family",
            "ExpressionAttributeNames": {"#status": "status", "#family": "family", "#lease": "leaseUntil"},
            "ExpressionAttributeValues": encoded({":closed": "CLOSED", ":active": "ACTIVE",
                                                 ":now": self.now(), ":family": family})}}

    @staticmethod
    def guard(player_id, family):
        return (presence_key(player_id), "#status = :active AND #family = :family",
                {":active": "ACTIVE", ":family": family}, {"#status": "status", "#family": "family"})
