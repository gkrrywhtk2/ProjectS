#!/usr/bin/env python3
"""Grant or revoke time-limited LIVE TestFlight purchase access.

Only an operator with direct access to the LIVE DynamoDB table can write these
approval records. The game API requires the approval in the grant transaction.
"""
import argparse
from datetime import datetime, timezone
import time
from uuid import UUID

import boto3
from boto3.dynamodb.types import TypeSerializer

ACCOUNT = "820697997074"
REGION = "ap-northeast-2"
TABLE = "project-s-live-player-state"


def canonical_player_id(value):
    parsed = str(UUID(value))
    if parsed != value:
        raise ValueError("The player ID must be a canonical lowercase UUID.")
    return parsed


def execute(db, *, player_id, action, reason, hours=168, now=None):
    player = canonical_player_id(player_id)
    if action not in ("grant", "revoke") or not isinstance(reason, str) or not reason.strip() or len(reason) > 240:
        raise ValueError("An action and a short, non-empty reason are required.")
    if type(hours) is not int or not 1 <= hours <= 168:
        raise ValueError("The approval must expire within 1 to 168 hours.")
    current = int(time.time()) if now is None else now
    if type(current) is not int or current < 1:
        raise ValueError("Invalid current time.")
    encode = lambda value: {k: TypeSerializer().serialize(v) for k, v in value.items()}
    key = {"pk": "apple-testflight-player#" + player, "sk": "approval"}
    if action == "revoke":
        db.update_item(TableName=TABLE, Key=encode(key),
            UpdateExpression="SET #status = :revoked, updatedAt = :now, reason = :reason",
            ConditionExpression="playerId = :player",
            ExpressionAttributeNames={"#status": "status"},
            ExpressionAttributeValues=encode({":revoked": "REVOKED", ":now": current,
                                              ":reason": reason.strip(), ":player": player}))
        return None
    expiry = current + hours * 3600
    item = {**key, "playerId": player, "status": "ACTIVE", "expiresAt": expiry,
            "updatedAt": current, "reason": reason.strip()}
    db.transact_write_items(TransactItems=[
        {"ConditionCheck": {"TableName": TABLE, "Key": encode({"pk": "player#" + player, "sk": "state"}),
            "ConditionExpression": "attribute_exists(pk)"}},
        {"ConditionCheck": {"TableName": TABLE, "Key": encode({"pk": "retired-player#" + player, "sk": "reset"}),
            "ConditionExpression": "attribute_not_exists(pk)"}},
        {"ConditionCheck": {"TableName": TABLE, "Key": encode({"pk": "account-withdrawal#" + player, "sk": "state"}),
            "ConditionExpression": "attribute_not_exists(withdrawalStatus) OR withdrawalStatus = :active",
            "ExpressionAttributeValues": encode({":active": "ACTIVE"})}},
        {"Put": {"TableName": TABLE, "Item": encode(item),
            "ConditionExpression": "attribute_not_exists(pk) OR playerId = :player",
            "ExpressionAttributeValues": encode({":player": player})}},
    ])
    return expiry


def execute_all(db, *, action, reason, hours=168, now=None):
    """Explicitly enable or disable all players for the official app Sandbox."""
    if action not in ("grant-all", "revoke-all") or not isinstance(reason, str) or not reason.strip() or len(reason) > 240:
        raise ValueError("An action and a short, non-empty reason are required.")
    if type(hours) is not int or not 1 <= hours <= 168:
        raise ValueError("The approval must expire within 1 to 168 hours.")
    current = int(time.time()) if now is None else now
    if type(current) is not int or current < 1:
        raise ValueError("Invalid current time.")
    encode = lambda value: {k: TypeSerializer().serialize(v) for k, v in value.items()}
    key = {"pk": "apple-testflight-policy#all", "sk": "approval"}
    if action == "revoke-all":
        db.update_item(TableName=TABLE, Key=encode(key),
            UpdateExpression="SET #status = :revoked, updatedAt = :now, reason = :reason",
            ConditionExpression="#scope = :all",
            ExpressionAttributeNames={"#status": "status", "#scope": "scope"},
            ExpressionAttributeValues=encode({":revoked": "REVOKED", ":now": current,
                                              ":reason": reason.strip(), ":all": "ALL"}))
        return None
    expiry = current + hours * 3600
    item = {**key, "scope": "ALL", "status": "ACTIVE", "expiresAt": expiry,
            "updatedAt": current, "reason": reason.strip()}
    db.put_item(TableName=TABLE, Item=encode(item), ConditionExpression="attribute_not_exists(pk) OR #scope = :all",
                ExpressionAttributeNames={"#scope": "scope"}, ExpressionAttributeValues=encode({":all": "ALL"}))
    return expiry


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=("grant", "revoke", "grant-all", "revoke-all"))
    parser.add_argument("--player-id")
    parser.add_argument("--reason", required=True)
    parser.add_argument("--hours", type=int, default=168)
    parser.add_argument("--profile", default="easy-calendar-dev")
    args = parser.parse_args()
    session = boto3.Session(profile_name=args.profile, region_name=REGION)
    if session.client("sts").get_caller_identity().get("Account") != ACCOUNT:
        raise SystemExit("AWS account does not match the LIVE environment.")
    if args.action in ("grant", "revoke"):
        if not args.player_id:
            parser.error("--player-id is required for a single-player action")
        expiry = execute(session.client("dynamodb"), player_id=args.player_id, action=args.action,
                         reason=args.reason, hours=args.hours)
    else:
        if args.player_id:
            parser.error("--player-id is not used with all-player actions")
        expiry = execute_all(session.client("dynamodb"), action=args.action, reason=args.reason, hours=args.hours)
    if expiry is None:
        print("TestFlight purchase approval revoked.")
    else:
        print("TestFlight purchase approval expires", datetime.fromtimestamp(expiry, timezone.utc).isoformat())


if __name__ == "__main__":
    main()
