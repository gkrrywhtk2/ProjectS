#!/usr/bin/env python3
"""Opt-in DEV season boss score-only regression on an isolated guest; no existing player edits."""
import json
import re
import time
import urllib.error
import urllib.request
import uuid
from pathlib import Path

import boto3
from botocore.auth import SigV4Auth
from botocore.awsrequest import AWSRequest
from botocore.credentials import Credentials


def main():
    region = "ap-northeast-2"
    session = boto3.Session(profile_name="easy-calendar-dev", region_name=region)
    assert session.client("sts").get_caller_identity()["Account"] == "820697997074"
    stack = session.client("cloudformation").describe_stacks(StackName="project-s-dev-guest-crud")["Stacks"][0]
    outputs = {row["OutputKey"]: row["OutputValue"] for row in stack["Outputs"]}
    endpoint = outputs["ApiEndpoint"]
    assert endpoint.endswith("/dev")
    cognito = session.client("cognito-identity")
    identity = cognito.get_id(IdentityPoolId=outputs["GuestIdentityPoolId"])["IdentityId"]
    value = cognito.get_credentials_for_identity(IdentityId=identity)["Credentials"]
    credentials = Credentials(value["AccessKeyId"], value["SecretKey"], value["SessionToken"])
    settings = (Path(__file__).resolve().parents[2] / "Assets/Resources/ProjectSBackendSettings.asset").read_text()
    client_build = re.search(r"^  clientBuild: (\d+)$", settings, re.MULTILINE).group(1)

    http_calls = []

    def request(method, path, body=None, expected=200):
        headers = {"Content-Type": "application/json", "X-ProjectS-Client-Platform": "macOS",
                   "X-ProjectS-Client-Version": "1.0.0", "X-ProjectS-Client-Build": client_build, "X-ProjectS-Environment": "dev"}
        data = json.dumps(body).encode() if body is not None else None
        signed = AWSRequest(method=method, url=endpoint + path, data=data, headers=headers)
        SigV4Auth(credentials, "execute-api", region).add_auth(signed)
        try:
            response = urllib.request.urlopen(urllib.request.Request(endpoint + path, method=method,
                data=data, headers=dict(signed.headers)), timeout=30)
        except urllib.error.HTTPError as error:
            response = error
        with response:
            result = json.load(response)
            assert response.code == expected, (response.code, result)
        http_calls.append({"method": method, "path": path})
        return result

    functions = session.client("lambda")

    def admin(method, path, body=None):
        event = {"rawPath": path, "requestContext": {"http": {"method": method}, "authorizer": {"jwt": {"claims": {
            "sub": "00000000-0000-4000-8000-00000000da7d", "email": "dev-boss-result-regression@example.invalid",
            "cognito:groups": "[admin]"}}}}, "body": json.dumps(body) if body else None}
        invoked = functions.invoke(FunctionName="project-s-dev-admin-api", Payload=json.dumps(event).encode())
        result = json.load(invoked["Payload"])
        assert "FunctionError" not in invoked and 200 <= result["statusCode"] < 300, result
        return json.loads(result["body"])

    player = request("GET", "/bootstrap")["state"]["playerId"]
    request("GET", "/player-progression")
    detail = admin("GET", "/v1/environments/dev/users/" + player)
    assert detail["dataEnvironment"] == "dev"
    admin("PUT", f"/v1/environments/dev/users/{player}/data/progression", {
        "requestId": str(uuid.uuid4()), "expectedVersion": detail["editableData"]["progression"]["version"],
        "value": {"level": 10, "exp": 123}, "reason": "Isolated DEV season boss score-only settlement regression"})
    before = request("GET", "/player-progression")
    season = request("GET", "/boss-season")
    results = []
    for reason in ("Clear", "Defeat", "GiveUp"):
        ticket = request("POST", "/boss-runs", {"seasonId": season["seasonId"],
            "contentId": season["contentId"], "requestId": str(uuid.uuid4())})
        started = request("POST", "/battle-runs", {"action": "start", "requestId": str(uuid.uuid4()),
            "contentId": "season_boss", "stageNumber": 0, "stageLevel": 0,
            "bossRunId": ticket["runId"], "seasonId": season["seasonId"]})
        run_id = started["run"]["runId"]
        request("POST", "/battle-runs", {"action": "begin", "requestId": str(uuid.uuid4()), "runId": run_id})
        command = {"action": "settle", "requestId": str(uuid.uuid4()), "runId": run_id,
            "finishReason": reason, "elapsedSeconds": 180, "completedWaves": 0,
            "healthPermille": 999 if reason == "Clear" else 0, "validDamageEvents": 10}
        settled = request("POST", "/battle-runs", command)
        receipt = settled["receipt"]
        assert all(receipt[field] == 0 for field in ("earnedExp", "awardedExp", "appliedExp", "basicExp", "firstClearExp")), receipt
        assert receipt["grantedRewards"] == [] and receipt["bonusDayKey"] == ""
        assert (receipt["afterLevel"], receipt["afterExp"]) == (10, 123)
        command["requestId"] = str(uuid.uuid4())
        replay = request("POST", "/battle-runs", command)
        assert replay["replayed"] and replay["receipt"] == receipt
        request("POST", "/battle-runs", {"action": "acknowledge", "requestId": str(uuid.uuid4()),
            "receiptIds": [receipt["receiptId"]]})
        results.append({"finishReason": reason, "earnedExp": receipt["earnedExp"], "items": receipt["grantedRewards"],
            "sameReceiptOnReplay": True})
    loaded = request("GET", "/player-progression")
    assert (loaded["progression"]["level"], loaded["progression"]["exp"]) == (10, 123)
    assert loaded["run"] is None
    for domain in ("wallet", "heroes", "skills", "stages"):
        before_domain = before["snapshot"][domain]
        after_domain = loaded["snapshot"][domain]
        if isinstance(before_domain, dict):
            before_domain = {k: v for k, v in before_domain.items() if k not in ("version", "updatedAt")}
            after_domain = {k: v for k, v in after_domain.items() if k not in ("version", "updatedAt")}
        assert before_domain == after_domain, domain
    report = {"environment": "dev", "isolatedTestPlayerId": player, "results": results,
        "level": 10, "exp": 123, "scoreSubmitted": False, "existingPlayersModified": False,
        "verifiedAt": int(time.time())}
    Path("Logs/SeasonBossResult/deployed-smoke.json").write_text(json.dumps(report, ensure_ascii=False, indent=2))
    print("PASS: DEV isolated player; boss Clear/Defeat/GiveUp and replays award 0 EXP / 0 items; profile and inventory preserved.")


if __name__ == "__main__":
    main()
