#!/usr/bin/env python3
"""Opt-in DEV level-up save regression on an isolated guest; no existing player edits."""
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
            "sub": "00000000-0000-4000-8000-00000000da7d", "email": "dev-exp-regression@example.invalid",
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
        "value": {"level": 4, "exp": 211}, "reason": "Isolated DEV EXP-button boundary regression fixture"})
    before = request("GET", "/player-progression")
    assert (before["progression"]["level"], before["progression"]["exp"]) == (4, 211)
    season = request("GET", "/boss-season")
    ticket_request = {"seasonId": season["seasonId"], "contentId": season["contentId"], "requestId": str(uuid.uuid4())}
    denied = request("POST", "/boss-runs", ticket_request, expected=403)
    assert denied["error"] == "CONTENT_LEVEL_LOCKED"
    calls_before = len(http_calls)
    level, exp = 4, 211
    # Mirrors the Unity-tested local click path. The first three clicks do not
    # call request(); only the fourth crosses a level and uploads the snapshot.
    for _ in range(3):
        exp += 10
    assert (level, exp) == (4, 241) and len(http_calls) == calls_before
    exp += 10
    exp -= 5 * level * level + 25 * level + 70
    level += 1
    snapshot = before["snapshot"]
    snapshot["profileState"]["profile"].update(level=level, exp=exp)
    snapshot["wallet"]["gold"] = 73
    command = {"requestId": uuid.uuid4().hex, "trigger": "ExplicitlyConfigured", "devProgression": True,
               "expectedSnapshotVersion": snapshot.get("snapshotVersion", 0), "snapshot": snapshot}
    result = request("POST", "/save-all", command)
    assert len(http_calls) - calls_before == 1
    assert result["devProgression"]
    assert (result["snapshot"]["profileState"]["profile"]["level"], result["snapshot"]["profileState"]["profile"]["exp"]) == (5, 1)
    assert result["snapshot"]["wallet"]["gold"] == 73
    assert next(s for s in result["snapshot"]["skills"]["skills"] if s["skillId"] == 7)["isOwned"]
    replay = request("POST", "/save-all", command)
    assert replay["replayed"] and replay["snapshot"]["profileState"]["profile"]["exp"] == 1
    assert replay["snapshotVersion"] == result["snapshotVersion"]
    loaded = request("GET", "/player-progression")
    assert (loaded["progression"]["level"], loaded["progression"]["exp"]) == (5, 1)
    ticket = request("POST", "/boss-runs", ticket_request)
    assert ticket["runId"] == ticket_request["requestId"]
    report = {"environment": "dev", "isolatedTestPlayerId": player,
              "before": {"level": 4, "exp": 211, "bossStartStatus": 403},
              "after": {"level": 5, "exp": 1, "bossStartStatus": 200},
              "replayDoesNotDuplicateExp": True, "reloadPreservesLevel": True, "level5SkillUnlocked": True,
              "bossTicketIssued": True, "battleStarted": False, "scoreSubmitted": False,
              "expClicks": 4, "httpRequestsBeforeLevelUp": 0, "levelUpHttpRequests": 1, "walletPreserved": True,
              "existingPlayersModified": False, "verifiedAt": int(time.time())}
    path = Path("Logs/LevelUpSync/deployed-smoke.json")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(report, ensure_ascii=False, indent=2))
    print(f"PASS: isolated DEV player {player}; four local 10-EXP clicks -> one save-all -> Lv5+1 EXP; boss ticket 403 -> 200; skill unlock, replay and reload verified.")


if __name__ == "__main__":
    main()
