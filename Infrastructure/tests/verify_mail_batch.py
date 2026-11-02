#!/usr/bin/env python3
"""Opt-in DEV integration test; creates an isolated guest and targeted test mail.

Guest, delivery, receipt, and audit rows remain in DEV for traceability.
No existing player's mailbox or balances are changed. Requires AWS SSO.
"""
import argparse
import json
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
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--profile", default="easy-calendar-dev")
    parser.add_argument("--output", default="Logs/MailBatch/deployed-smoke.json")
    args = parser.parse_args()
    region = "ap-northeast-2"
    session = boto3.Session(profile_name=args.profile, region_name=region)
    assert session.client("sts").get_caller_identity()["Account"] == "820697997074"
    stack = session.client("cloudformation").describe_stacks(StackName="project-s-dev-guest-crud")["Stacks"][0]
    outputs = {value["OutputKey"]: value["OutputValue"] for value in stack["Outputs"]}
    endpoint = outputs["ApiEndpoint"]
    assert endpoint.endswith("/dev")
    cognito = session.client("cognito-identity")
    identity = cognito.get_id(IdentityPoolId=outputs["GuestIdentityPoolId"])["IdentityId"]
    value = cognito.get_credentials_for_identity(IdentityId=identity)["Credentials"]
    credentials = Credentials(value["AccessKeyId"], value["SecretKey"], value["SessionToken"])
    http_calls = []

    def request(method, path, body=None):
        headers = {"Content-Type": "application/json", "X-ProjectS-Client-Platform": "macOS",
                   "X-ProjectS-Client-Version": "1.0.0", "X-ProjectS-Client-Build": "1",
                   "X-ProjectS-Environment": "dev"}
        data = json.dumps(body, ensure_ascii=False).encode("utf-8") if body is not None else None
        signed = AWSRequest(method=method, url=endpoint + path, data=data, headers=headers)
        SigV4Auth(credentials, "execute-api", region).add_auth(signed)
        started = time.monotonic()
        with urllib.request.urlopen(urllib.request.Request(endpoint + path, method=method,
                data=data, headers=dict(signed.headers)), timeout=35) as response:
            result = json.load(response)
        http_calls.append({"method": method, "path": path, "elapsedSeconds": round(time.monotonic() - started, 3)})
        return result

    lambdas = session.client("lambda")

    def admin(method, path, body=None):
        event = {"rawPath": path, "requestContext": {"http": {"method": method}, "authorizer": {"jwt": {"claims": {
            "sub": "00000000-0000-4000-8000-00000000da7c", "email": "dev-mail-batch@example.invalid",
            "cognito:groups": "[admin]"}}}}, "body": json.dumps(body, ensure_ascii=False) if body else None}
        response = lambdas.invoke(FunctionName="project-s-dev-admin-api", Payload=json.dumps(event).encode())
        result = json.load(response["Payload"])
        assert "FunctionError" not in response and 200 <= result["statusCode"] < 300, result
        return json.loads(result["body"])

    bootstrap = request("GET", "/bootstrap")
    player = bootstrap["state"]["playerId"]
    assert bootstrap["state"]["storageMode"] == "SERVER_ONLY_V1"
    # Initialize the normal gameplay progression handshake before measuring claims.
    initialized = request("GET", "/player-progression")
    baseline = initialized["snapshot"]
    baseline.setdefault("snapshotVersion", 0)
    assert baseline["wallet"]["gold"] == 0
    print(f"Isolated DEV test player: {player}", flush=True)
    root = Path(__file__).resolve().parents[2]
    catalog = json.loads((root / "Docs/BackendContent/mail-rewards.v1.json").read_text())["items"]
    grades = {row["runeId"]: row["grade"] for row in json.loads(
        (root / "Docs/BackendContent/content.v1.json").read_text())["runes"]}
    selected = [row for row in catalog if row["itemType"] != "Rune" or grades[row["runeId"]] == "Grade1"]
    assert len(selected) == 29

    def send(item_id, label):
        sent = admin("POST", "/v1/environments/dev/mails", {
            "requestId": str(uuid.uuid4()), "scope": "PLAYER", "playerId": player,
            "itemId": item_id, "quantity": 1,
            "title": {"ko": "일괄 수령 검증", "en": "Batch claim verification", "ja": "一括受取検証"},
            "body": {"ko": label, "en": label, "ja": label},
            "expiresAt": int(time.time()) + 86400,
            "reason": "Automated DEV batch mail claim verification for an isolated guest."})
        assert sent["dataEnvironment"] == "dev" and sent["mail"]["playerId"] == player
        return sent["mail"]["mailId"]

    mail_ids = [send(row["itemId"], row["names"]["ko"]) for row in selected]
    baseline["wallet"]["gold"] = 37  # Unsaved runtime changes travel with the claim.
    payload = {"requestId": uuid.uuid4().hex, "trigger": "ExplicitlyConfigured",
               "expectedSnapshotVersion": baseline["snapshotVersion"], "snapshot": baseline, "mailIds": mail_ids}
    before = len(http_calls)
    claimed = request("POST", "/mail/claim-all", payload)
    assert len(http_calls) - before == 1
    assert len(claimed["claimedMailIds"]) == 28  # Full energy stays in the mailbox.
    assert claimed["skippedMails"] == [{"mailId": mail_ids[1], "error": "MAIL_REWARD_FULL"}]
    assert claimed["snapshot"]["wallet"]["gold"] == 38
    assert len(claimed["snapshot"]["runeInstances"]) == 4
    assert claimed["snapshotVersion"] == claimed["committedSnapshotVersion"]
    first_timing = dict(http_calls[-1])
    replay = request("POST", "/mail/claim-all", payload)
    assert replay["replayed"] and replay["snapshotVersion"] == claimed["snapshotVersion"]
    assert replay["snapshot"]["wallet"]["gold"] == 38
    assert replay["claimedMailIds"] == claimed["claimedMailIds"]
    mails = {row["mailId"]: row for row in request("GET", "/mail")["items"]}
    assert all(mails[mail_id]["claimed"] == (mail_id != mail_ids[1]) for mail_id in mail_ids)
    loaded = request("GET", "/economy")
    assert loaded["wallet"]["gold"] == 38 and len(loaded["runeInstances"]) == 4
    print(f"PASS: 29 items in one HTTP request ({first_timing['elapsedSeconds']}s), 28 claimed, energy retained; replay and reload verified.", flush=True)

    # Check the actual gateway/Lambda duration at the mailbox's 100-mail limit.
    hundred = [send("gold", "100-mail batch verification") for _ in range(100)]
    payload100 = {"requestId": uuid.uuid4().hex, "trigger": "ExplicitlyConfigured",
                  "expectedSnapshotVersion": loaded["snapshotVersion"], "snapshot": loaded, "mailIds": hundred}
    before = len(http_calls)
    result100 = request("POST", "/mail/claim-all", payload100)
    assert len(http_calls) - before == 1 and result100["claimedMailIds"] == hundred
    assert result100["skippedMails"] == [] and result100["snapshot"]["wallet"]["gold"] == 138
    hundred_timing = dict(http_calls[-1])
    print(f"PASS: 100 mails in one HTTP request ({hundred_timing['elapsedSeconds']}s).", flush=True)
    report = {"environment": "dev", "isolatedTestPlayerId": player,
              "test29": {"httpRequests": 1, "claimed": 28, "retained": 1, **first_timing},
              "test100": {"httpRequests": 1, "claimed": 100, **hundred_timing},
              "replayNoDuplicateGrant": True, "persistedReloadVerified": True,
              "otherPlayersModified": False, "httpCalls": http_calls}
    output = Path(args.output)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
