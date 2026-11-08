#!/usr/bin/env python3
"""Verify DEV profile names using isolated guests; never store temporary credentials."""
import argparse
from datetime import datetime, timezone
import json
from pathlib import Path
import re
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen

import boto3
from botocore.auth import SigV4Auth
from botocore.awsrequest import AWSRequest
from botocore.credentials import Credentials


def verify(args):
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    assert session.client("sts").get_caller_identity()["Account"] == args.expected_account
    stack = session.client("cloudformation").describe_stacks(StackName="project-s-dev-guest-crud")["Stacks"][0]
    outputs = {item["OutputKey"]: item["OutputValue"] for item in stack["Outputs"]}
    endpoint = outputs["ApiEndpoint"].rstrip("/")
    assert endpoint.endswith("/dev") and outputs["PlayerStateTableName"] == "project-s-dev-player-state"
    table = session.resource("dynamodb").Table(outputs["PlayerStateTableName"])
    directory = session.resource("dynamodb").Table("project-s-dev-user-directory")
    identity = session.client("cognito-identity")
    fixture_path = Path(args.fixture)
    checks = []

    def save(path, value):
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps(value, indent=2) + "\n")

    def passed(message):
        checks.append(message)
        print("PASS " + message, flush=True)

    def credentials(identity_id):
        value = identity.get_credentials_for_identity(IdentityId=identity_id)["Credentials"]
        return Credentials(value["AccessKeyId"], value["SecretKey"], value["SessionToken"])

    def guest():
        return identity.get_id(IdentityPoolId=outputs["GuestIdentityPoolId"])["IdentityId"]

    def counter():
        item = table.get_item(Key={"pk": "system#profile-name", "sk": "sequence"},
                              ConsistentRead=True).get("Item")
        return int(item["nextValue"]) if item else 0

    def call(creds, path="/bootstrap"):
        headers = {"Accept": "application/json", "X-ProjectS-Client-Platform": "macOS",
                   "X-ProjectS-Client-Version": "0.1.0", "X-ProjectS-Client-Build": str(args.client_build),
                   "X-ProjectS-Environment": "dev"}
        for attempt in range(4):
            signed = AWSRequest(method="GET", url=endpoint + path, headers=headers)
            SigV4Auth(creds, "execute-api", args.region).add_auth(signed)
            try:
                response = urlopen(Request(signed.url, headers=dict(signed.headers)), timeout=30)
            except HTTPError as error:
                response = error
            with response:
                status, value = response.code, json.load(response)
            if status == 429 and attempt < 3:
                time.sleep(attempt + 1)
                continue
            if status != 200:
                raise RuntimeError(f"GET {path}: HTTP {status}, {value.get('error', 'unexpected response')}")
            return value

    if args.phase == "prepare":
        if fixture_path.exists():
            raise RuntimeError("Fixture already exists; refusing to replace isolated guest identities.")
        identity_id = guest()
        fixture = {"environment": "dev", "endpoint": endpoint, "existingIdentityId": identity_id,
                   "preparedAt": datetime.now(timezone.utc).isoformat(), "newGuests": []}
        save(fixture_path, fixture)
        initial = call(credentials(identity_id))
        assert initial["created"] and initial["serviceControl"]["access"] == "ALLOWED"
        fixture.update(existingPlayerId=initial["state"]["playerId"],
                       existingDisplayName=initial["state"]["profile"]["displayName"],
                       sequenceBeforeDeployment=counter())
        save(fixture_path, fixture)
        passed("Prepared an isolated pre-deployment guest with name " + fixture["existingDisplayName"])
        return

    fixture = json.loads(fixture_path.read_text())
    assert fixture["endpoint"] == endpoint and fixture["environment"] == "dev"
    before_existing = counter()
    existing = call(credentials(fixture["existingIdentityId"]))
    assert not existing["created"] and existing["state"]["playerId"] == fixture["existingPlayerId"]
    assert existing["state"]["profile"]["displayName"] == fixture["existingDisplayName"]
    assert existing["economySnapshot"]["profileState"]["profile"]["displayName"] == fixture["existingDisplayName"]
    assert counter() == before_existing
    passed("The existing guest kept its name and did not consume a sequence number.")

    reused = bool(fixture["newGuests"])
    for index in range(2):
        if len(fixture["newGuests"]) <= index:
            fixture["newGuests"].append({"identityId": guest()})
            save(fixture_path, fixture)
        record = fixture["newGuests"][index]
        creds = credentials(record["identityId"])
        sequence_before = counter()
        bootstrap = call(creds)
        sequence_after = counter()
        name = bootstrap["state"]["profile"]["displayName"]
        assert re.fullmatch(r"Player#[A-Z][0-9]{3}", name), name
        if "playerId" not in record:
            assert bootstrap["created"] and sequence_after == sequence_before + 1
            position = sequence_before % 26000
            assert name == "Player#" + chr(ord("A") + position // 1000) + f"{position % 1000:03d}", name
        else:
            assert not bootstrap["created"] and record["playerId"] == bootstrap["state"]["playerId"]
            assert record["displayName"] == name and sequence_after == sequence_before
        record.update(playerId=bootstrap["state"]["playerId"], displayName=name)
        save(fixture_path, fixture)
        assert bootstrap["economySnapshot"]["profileState"]["profile"]["displayName"] == name
        assert call(creds, "/profile")["state"]["profile"]["displayName"] == name
        assert call(creds, "/economy")["profileState"]["profile"]["displayName"] == name
        row = directory.get_item(Key={"playerId": record["playerId"]}, ConsistentRead=True)["Item"]
        assert row["displayName"] == name and row["displayNameNormalized"] == name.casefold()
        passed("Assigned " + name + " consistently in bootstrap, snapshot, profile, economy and UserDirectory.")
        next_value = counter()
        reconnect = call(credentials(record["identityId"]))
        assert not reconnect["created"] and reconnect["state"]["playerId"] == record["playerId"]
        assert reconnect["state"]["profile"]["displayName"] == name and counter() == next_value
        passed("Reauthenticated " + name + " without changing its name or consuming another number.")

    save(Path(args.result), {"environment": "dev", "endpoint": endpoint,
        "verifiedAt": datetime.now(timezone.utc).isoformat(), "checks": checks,
        "assignedNames": [record["displayName"] for record in fixture["newGuests"]],
        "nextSequenceValue": counter(), "testAccountsCreatedThisRun": 0 if reused else 2,
        "credentialsPersisted": False, "counterWasNotManuallyChanged": True})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("phase", choices=("prepare", "verify"))
    parser.add_argument("--profile", default="easy-calendar-dev")
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--fixture", required=True)
    parser.add_argument("--result", default="Logs/ProfileNames/api-verification.json")
    parser.add_argument("--client-build", type=int, default=215704570)
    verify(parser.parse_args())
