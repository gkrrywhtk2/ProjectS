#!/usr/bin/env python3

import argparse
import time


def parse_args():
    parser = argparse.ArgumentParser(
        description="Rate-limited ProjectS PlayerState to UserDirectory backfill.")
    parser.add_argument("--environment", default="dev")
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--profile")
    parser.add_argument(
        "--rate",
        type=float,
        default=5.0,
        help="Maximum state projections processed per second, including dry-run.")
    parser.add_argument(
        "--scan-limit",
        type=int,
        default=25,
        help="Maximum PlayerState items evaluated by each scan request.")
    parser.add_argument(
        "--apply",
        action="store_true",
        help="Write projections. Without this flag the script is a dry run.")
    return parser.parse_args()


def main():
    args = parse_args()
    if args.rate <= 0 or args.rate > 100:
        raise SystemExit("--rate must be greater than 0 and no more than 100")
    if args.scan_limit < 1 or args.scan_limit > 100:
        raise SystemExit("--scan-limit must be between 1 and 100")

    try:
        import boto3
        from boto3.dynamodb.types import TypeSerializer
        from botocore.exceptions import ClientError
    except ImportError as error:
        raise SystemExit("boto3 is required to run the backfill script") from error

    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    dynamodb = session.resource("dynamodb")
    client = session.client("dynamodb")
    serializer = TypeSerializer()
    player_table = dynamodb.Table(f"project-s-{args.environment}-player-state")
    directory_table = dynamodb.Table(f"project-s-{args.environment}-user-directory")
    delay = 1.0 / args.rate
    scanned = 0
    created = 0
    updated = 0
    scan_args = {
        "Limit": args.scan_limit,
        "FilterExpression": "#sk = :state",
        "ExpressionAttributeNames": {"#sk": "sk"},
        "ExpressionAttributeValues": {":state": "state"},
        "ProjectionExpression": (
            "playerId, profile, storageMode, createdAt, firstLoginAt, firstLoginPlatform, "
            "lastLoginAt, lastLoginPlatform, lastClientVersion, lastClientBuild, "
            "lastClientEnvironment, "
            "lastDeviceModel, lastRegion"
        ),
    }

    while True:
        page = player_table.scan(**scan_args)
        for state in page.get("Items", []):
            scanned += 1
            item = directory_item(state)
            existing = directory_table.get_item(
                Key={"playerId": item["playerId"]},
                ConsistentRead=True,
            ).get("Item")
            if not args.apply:
                print(f"DRY-RUN {'update' if existing else 'create'} {item['playerId']}")
            elif existing:
                directory_table.put_item(Item=item)
                updated += 1
            else:
                try:
                    client.transact_write_items(TransactItems=[
                        {
                            "Put": {
                                "TableName": directory_table.name,
                                "Item": serialize_map(serializer, item),
                                "ConditionExpression": "attribute_not_exists(playerId)",
                            }
                        },
                        {
                            "Update": {
                                "TableName": directory_table.name,
                                "Key": serialize_map(serializer, {"playerId": "__META__"}),
                                "UpdateExpression": "SET #count = if_not_exists(#count, :zero) + :one",
                                "ExpressionAttributeNames": {"#count": "indexedPlayerCount"},
                                "ExpressionAttributeValues": serialize_map(
                                    serializer, {":zero": 0, ":one": 1}),
                            }
                        },
                    ])
                    created += 1
                except ClientError as error:
                    if error.response["Error"]["Code"] != "TransactionCanceledException":
                        raise
                    directory_table.put_item(Item=item)
                    updated += 1
            time.sleep(delay)

        if not page.get("Items"):
            time.sleep(delay)

        last_key = page.get("LastEvaluatedKey")
        if not last_key:
            break
        scan_args["ExclusiveStartKey"] = last_key

    print(
        f"complete dryRun={not args.apply} scanned={scanned} "
        f"created={created} updated={updated}")


def directory_item(state):
    player_id = state["playerId"]
    profile = state.get("profile") if isinstance(state.get("profile"), dict) else {}
    display_name = profile.get("displayName") or "Player"
    last_login_at = int(state.get("lastLoginAt") or state.get("createdAt") or 0)
    return {
        "playerId": player_id,
        "recentPartition": "PLAYER",
        "recentSort": f"{last_login_at:020d}#{player_id}",
        "displayName": display_name,
        "displayNameNormalized": display_name.casefold(),
        "accountStatus": "ACTIVE",
        "storageMode": state.get("storageMode"),
        "createdAt": int(state.get("createdAt") or 0),
        "firstLoginAt": int(state.get("firstLoginAt") or 0),
        "firstLoginPlatform": state.get("firstLoginPlatform") or "Unknown",
        "lastLoginAt": last_login_at,
        "lastLoginPlatform": state.get("lastLoginPlatform") or "Unknown",
        "lastClientVersion": state.get("lastClientVersion") or "Unknown",
        "lastClientBuild": int(state.get("lastClientBuild") or 0),
        "lastClientEnvironment": state.get("lastClientEnvironment") or "Unknown",
        "lastDeviceModel": state.get("lastDeviceModel") or "Unknown",
        "lastRegion": state.get("lastRegion") or "Unknown",
        "updatedAt": int(time.time()),
    }


def serialize_map(serializer, values):
    return {key: serializer.serialize(value) for key, value in values.items()}


if __name__ == "__main__":
    main()
