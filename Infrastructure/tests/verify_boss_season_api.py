#!/usr/bin/env python3
"""Verify the deployed dev season API with a new, isolated Cognito guest.

The zero-score run verifies writes and replay protection without adding a rank.
Credentials stay in memory. Test guest/run records are retained for auditability.
"""
import argparse
import json
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from uuid import uuid4

import boto3
from botocore.auth import SigV4Auth
from botocore.awsrequest import AWSRequest
from botocore.credentials import Credentials


def verify(args):
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    account = session.client("sts").get_caller_identity()["Account"]
    if account != args.expected_account:
        raise RuntimeError("AWS account mismatch")
    stack = session.client("cloudformation").describe_stacks(
        StackName="project-s-dev-guest-crud")["Stacks"][0]
    outputs = {row["OutputKey"]: row["OutputValue"] for row in stack["Outputs"]}
    endpoint = outputs["ApiEndpoint"].rstrip("/")
    if (outputs["PlayerStateTableName"] != "project-s-dev-player-state"
            or not endpoint.endswith(".execute-api." + args.region + ".amazonaws.com/dev")):
        raise RuntimeError("This verification only supports the dev game stack")

    identity = session.client("cognito-identity")
    guest = identity.get_id(IdentityPoolId=outputs["GuestIdentityPoolId"])["IdentityId"]
    temporary = identity.get_credentials_for_identity(IdentityId=guest)["Credentials"]
    credentials = Credentials(temporary["AccessKeyId"], temporary["SecretKey"],
                              temporary["SessionToken"])

    def call(method, path, payload=None, expected_status=200):
        body = json.dumps(payload).encode() if payload is not None else None
        headers = {"Accept": "application/json", "Content-Type": "application/json",
                   "X-ProjectS-Client-Platform": "macOS",
                   "X-ProjectS-Client-Version": "1.0.0",
                   "X-ProjectS-Client-Build": str(args.client_build),
                   "X-ProjectS-Environment": "dev"}
        signed = AWSRequest(method=method, url=endpoint + path, data=body, headers=headers)
        SigV4Auth(credentials, "execute-api", args.region).add_auth(signed)
        request = Request(signed.url, data=body, headers=dict(signed.headers), method=method)
        try:
            response = urlopen(request, timeout=30)
        except HTTPError as error:
            response = error
        with response:
            status = response.code
            data = json.load(response)
        if status != expected_status:
            raise RuntimeError(f"{method} {path}: HTTP {status}, {data.get('error', 'unexpected response')}")
        return data

    bootstrap = call("GET", "/bootstrap")
    assert bootstrap["created"] is True, "Expected an isolated new guest"
    player_id = bootstrap["state"]["playerId"]
    season = call("GET", "/boss-season")
    assert season["status"] == "ACTIVE"
    assert season["startsAt"] <= season["serverNow"] < season["endsAt"]
    assert season["endsAt"] - season["serverNow"] > season["durationSeconds"] + 10
    assert season["minimumClientBuild"] <= args.client_build
    assert season["contentId"] and season["rewardTiers"] and season["rewardTableHash"]
    assert season["nextSeason"]["startsAt"] == season["endsAt"]
    print("PASS: current season, server clock, rewards and next season")

    ranking = call("GET", "/boss-ranking")
    for key in ("seasonId", "contentId", "startsAt", "endsAt", "version", "rewardTableHash"):
        assert ranking[key] == season[key], f"Ranking season metadata mismatch: {key}"
    assert ranking["myEntry"] is None
    print("PASS: ranking includes the complete server season metadata")

    start = {"seasonId": season["seasonId"], "contentId": season["contentId"],
             "requestId": str(uuid4())}
    run = call("POST", "/boss-runs", start)
    replay = call("POST", "/boss-runs", start)
    assert run["runId"] == replay["runId"] and replay["replayed"] is True
    assert run["endsAt"] == season["endsAt"]
    print("PASS: authenticated run authorization and idempotent retry")

    submission = {"seasonId": season["seasonId"], "runId": run["runId"],
                  "requestId": str(uuid4()), "score": 0}
    result = call("POST", "/boss-ranking", submission)
    replay = call("POST", "/boss-ranking", submission)
    assert result["bestScore"] == 0 and replay["bestScore"] == 0 and replay["replayed"] is True
    rejected = call("POST", "/boss-runs", start, expected_status=409)
    assert rejected["error"] == "BOSS_RUN_ALREADY_FINISHED"
    ranking = call("GET", "/boss-ranking")
    assert ranking["myEntry"] is None
    assert all(row["playerId"] != player_id for row in ranking["entries"])
    print("PASS: zero-score submission, duplicate protection and no ranking entry")

    legacy = {"seasonId": season["seasonId"], "requestId": str(uuid4()), "score": 1}
    rejected = call("POST", "/boss-ranking", legacy, expected_status=422)
    assert rejected["error"] == "BOSS_REQUEST_INVALID"
    print("PASS: legacy score submissions without a run ticket are rejected")
    print(json.dumps({"environment": "dev", "seasonId": season["seasonId"],
                      "endsAt": season["endsAt"], "testPlayerId": player_id}, indent=2))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--profile", required=True)
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--client-build", required=True, type=int)
    verify(parser.parse_args())
