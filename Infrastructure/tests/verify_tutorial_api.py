#!/usr/bin/env python3
"""Verify deployed onboarding with isolated DEV guests; never changes existing players.

Run prepare before deploying to retain a legacy account, then verify afterwards.
Use verify-local to test the completion-only contract with one isolated new guest.
The fixture stores only test identity/player IDs, never temporary credentials.
"""
import argparse
import copy
import json
from pathlib import Path
import time
from urllib.error import HTTPError
from urllib.request import Request, urlopen
from uuid import uuid4

import boto3
from botocore.auth import SigV4Auth
from botocore.awsrequest import AWSRequest
from botocore.credentials import Credentials


def verify(args):
    session = boto3.Session(profile_name=args.profile, region_name=args.region)
    assert session.client("sts").get_caller_identity()["Account"] == args.expected_account
    stack = session.client("cloudformation").describe_stacks(StackName="project-s-dev-guest-crud")["Stacks"][0]
    outputs = {x["OutputKey"]: x["OutputValue"] for x in stack["Outputs"]}
    endpoint = outputs["ApiEndpoint"].rstrip("/")
    assert endpoint.endswith("/dev") and outputs["PlayerStateTableName"] == "project-s-dev-player-state"
    identity = session.client("cognito-identity")
    checks = []

    def passed(message):
        checks.append(message)
        print("PASS " + message, flush=True)

    def credentials(identity_id):
        value = identity.get_credentials_for_identity(IdentityId=identity_id)["Credentials"]
        return Credentials(value["AccessKeyId"], value["SecretKey"], value["SessionToken"])

    def guest():
        value = identity.get_id(IdentityPoolId=outputs["GuestIdentityPoolId"])["IdentityId"]
        return value, credentials(value)

    def call(creds, method, path, payload=None, expected=200):
        body = json.dumps(payload).encode() if payload is not None else None
        headers = {"Accept": "application/json", "Content-Type": "application/json",
                   "X-ProjectS-Client-Platform": "macOS", "X-ProjectS-Client-Version": "0.1.0",
                   "X-ProjectS-Client-Build": str(args.client_build), "X-ProjectS-Environment": "dev"}
        for attempt in range(4):
            signed = AWSRequest(method=method, url=endpoint + path, data=body, headers=headers)
            SigV4Auth(creds, "execute-api", args.region).add_auth(signed)
            try:
                response = urlopen(Request(signed.url, data=body, headers=dict(signed.headers), method=method), timeout=30)
            except HTTPError as error:
                response = error
            with response:
                status, value = response.code, json.load(response)
            if status == 429 and attempt < 3:
                time.sleep(1 + attempt)
                continue
            if status != expected:
                raise RuntimeError(f"{method} {path}: HTTP {status}, {value.get('error', 'unexpected response')}")
            return value

    def command(progress, checkpoint=None):
        value = {"requestId": str(uuid4()), "runId": progress["runId"], "expectedRevision": progress["revision"],
                 "tutorialId": "first-battle", "contentVersion": 1}
        if checkpoint is not None:
            value["checkpoint"] = checkpoint
        return value

    fixture_path = Path(args.fixture)
    if args.phase == "verify-local":
        reused = fixture_path.exists()
        if reused:
            fixture = json.loads(fixture_path.read_text())
            assert fixture["endpoint"] == endpoint and fixture["mode"] == "completion-only"
            new_id = fixture["identityId"]
            new = credentials(new_id)
        else:
            new_id, new = guest()
            fixture = {"endpoint": endpoint, "mode": "completion-only", "identityId": new_id,
                       "requestId": str(uuid4()), "createdAt": int(time.time())}
            fixture_path.parent.mkdir(parents=True, exist_ok=True)
            fixture_path.write_text(json.dumps(fixture, indent=2) + "\n")
        initial = call(new, "GET", "/bootstrap")
        assert initial["state"]["tutorialEligibleVersion"] == 1 and initial["capabilities"]["tutorialVersion"] == 1
        assert reused or initial["created"] and not initial["state"]["profile"]["tutorialComplete"]
        fixture["playerId"] = initial["state"]["playerId"]
        fixture_path.write_text(json.dumps(fixture, indent=2) + "\n")
        payload = {"requestId": fixture["requestId"], "tutorialId": "first-battle", "contentVersion": 1}
        completed = call(new, "POST", "/tutorial/complete", payload)
        completed.pop("replayed", None)
        assert completed["status"] == "COMPLETED"
        passed("Completion succeeds directly after bootstrap, without tutorial GET/start/checkpoint or a gameplay snapshot.")
        replay = call(new, "POST", "/tutorial/complete", payload)
        assert replay.pop("replayed") and replay == completed
        passed("Lost completion response can be retried using the same request ID without a second commit.")
        another = call(new, "POST", "/tutorial/complete", {**payload, "requestId": str(uuid4())})
        assert another == completed
        passed("A second completion request/device also receives successful canonical completion.")
        final = call(credentials(new_id), "GET", "/bootstrap")
        assert final["state"]["profile"]["tutorialComplete"]
        passed("Confirmed completion survives reauthentication and bootstrap.")
        fields = {"wallet": ("gold", "gem"), "heroes": ("selectedHeroId", "heroes"), "skills": ("skills",),
                  "stages": ("stages",), "box": ("level", "selectedSkinId", "skins"),
                  "resources": ("energy", "normalKey", "epicKey", "dungeonKey")}
        for section, names in fields.items():
            for name in names:
                assert final["economySnapshot"][section][name] == initial["economySnapshot"][section][name], section + "." + name
        passed("Completion leaves currency, resources, heroes, skills, stages and Box ownership unchanged.")
        result_path = Path(args.result)
        result_path.parent.mkdir(parents=True, exist_ok=True)
        result_path.write_text(json.dumps({"environment": "dev", "endpoint": endpoint, "verifiedAt": int(time.time()),
            "checks": checks, "mode": "completion-only", "testAccountsCreatedThisRun": int(not reused),
            "credentialsPersisted": False, "tutorialRequestsBeforeCompletion": 0}, indent=2) + "\n")
        return

    if args.phase == "prepare":
        if fixture_path.exists():
            raise RuntimeError("Fixture already exists; refusing to replace test account identities.")
        old_id, old = guest()
        initial = call(old, "GET", "/bootstrap")
        assert initial["created"] and initial["state"].get("tutorialEligibleVersion", 0) == 0
        fixture_path.parent.mkdir(parents=True, exist_ok=True)
        fixture_path.write_text(json.dumps({"endpoint": endpoint, "legacyIdentityId": old_id,
            "legacyPlayerId": initial["state"]["playerId"], "preparedAt": int(time.time())}, indent=2) + "\n")
        passed("Pre-deployment legacy test guest created without tutorial eligibility.")
        return

    fixture = json.loads(fixture_path.read_text())
    assert fixture["endpoint"] == endpoint
    old = credentials(fixture["legacyIdentityId"])
    old_bootstrap = call(old, "GET", "/bootstrap")
    assert not old_bootstrap["created"] and old_bootstrap["state"]["tutorialEligibleVersion"] == 0
    legacy = call(old, "GET", "/tutorial")
    assert legacy["exempt"] and legacy["status"] == "EXEMPT"
    assert call(old, "POST", "/tutorial/start", command(legacy), expected=409)["error"] == "TUTORIAL_NOT_ELIGIBLE"
    passed("Legacy guest remains exempt and cannot start mandatory onboarding.")

    reused = "newIdentityId" in fixture
    if reused:
        if not args.resume_existing_fixture:
            raise RuntimeError("Fixture already has a test guest; use --resume-existing-fixture only to resume a pre-start verification failure.")
        new_id = fixture["newIdentityId"]
        new = credentials(new_id)
        assert call(new, "GET", "/tutorial")["status"] == "NOT_STARTED"
    else:
        new_id, new = guest()
    initial = call(new, "GET", "/bootstrap")
    fixture.update(newIdentityId=new_id, newPlayerId=initial["state"]["playerId"])
    fixture_path.write_text(json.dumps(fixture, indent=2) + "\n")
    assert (reused or initial["created"]) and initial["state"]["tutorialEligibleVersion"] == 1
    assert initial["capabilities"]["tutorialVersion"] == 1 and not initial["state"]["profile"]["tutorialComplete"]
    assert initial["serviceControl"]["access"] == "ALLOWED"
    passed("New guest receives persistent eligibility v1, capability v1, incomplete profile, and allowed entry.")
    # Follow the game's existing progression initialization before testing full saves.
    call(new, "GET", "/player-progression")
    repeated = call(new, "GET", "/bootstrap")
    initial_economy = copy.deepcopy(repeated["economySnapshot"])
    assert not repeated["created"] and repeated["state"]["tutorialEligibleVersion"] == 1
    progress = call(new, "GET", "/tutorial")
    assert progress["status"] == "NOT_STARTED" and progress["checkpoint"]["completedWave"] == 0
    passed("Repeated bootstrap retains first-run eligibility even when created is false.")

    # A stale/old client cannot bypass the tutorial via its regular full save.
    forged = copy.deepcopy(initial_economy)
    forged["profileState"]["profile"]["tutorialComplete"] = True
    saved = call(new, "POST", "/save-all", {"requestId": str(uuid4()), "trigger": "ExplicitlyConfigured",
        "expectedSnapshotVersion": forged.get("snapshotVersion", 0), "snapshot": forged})
    assert not call(new, "GET", "/bootstrap")["state"]["profile"]["tutorialComplete"]
    assert not saved["snapshot"]["profileState"]["profile"]["tutorialComplete"]
    passed("Regular snapshot save cannot forge tutorial completion.")

    start = command(progress)
    progress = call(new, "POST", "/tutorial/start", start)
    replay = call(new, "POST", "/tutorial/start", start)
    assert replay.pop("replayed") and replay == progress
    assert progress["revision"] == 1 and progress["status"] == "RUNNING"
    passed("Start creates one run; retrying the same request replays its receipt.")
    levels, experience = [1, 2, 3, 4, 4], [15, 5, 5, 5, 60]
    all_choices = args.choices
    for wave in range(1, 6):
        checkpoint = {"completedWave": wave, "level": levels[wave - 1], "exp": experience[wave - 1],
                      "choices": all_choices[:max(0, min(3, wave - 1))]}
        payload = command(progress, checkpoint)
        route = "/tutorial/complete" if wave == 5 else "/tutorial/checkpoint"
        progress = call(new, "POST", route, payload)
        if wave in (1, 5):
            replay = call(new, "POST", route, payload)
            assert replay.pop("replayed") and replay == progress
        if wave == 1:
            altered = copy.deepcopy(payload)
            altered["checkpoint"]["exp"] = 0
            assert call(new, "POST", route, altered, expected=409)["error"] == "TUTORIAL_REQUEST_MISMATCH"
        if wave == 2:
            new = credentials(new_id)
            resumed = call(new, "GET", "/tutorial")
            assert resumed["checkpoint"] == checkpoint and resumed["runId"] == progress["runId"]
            assert not call(new, "GET", "/bootstrap")["state"]["profile"]["tutorialComplete"]
            passed("Reauthenticated guest resumes at wave 3 with wave-2 choices/EXP preserved.")
    final = call(new, "GET", "/bootstrap")
    canonical = call(new, "GET", "/tutorial")
    assert canonical["status"] == "COMPLETED" and canonical["checkpoint"]["completedWave"] == 5
    assert canonical["revision"] == 6 and final["state"]["profile"]["tutorialComplete"]
    passed("All five consecutive checkpoints commit; completion and profile survive re-login.")

    stale = copy.deepcopy(saved["snapshot"])
    stale["profileState"]["profile"]["tutorialComplete"] = False
    persisted = call(new, "POST", "/save-all", {"requestId": str(uuid4()), "trigger": "ExplicitlyConfigured",
        "expectedSnapshotVersion": saved["snapshotVersion"], "snapshot": stale})
    assert persisted["snapshot"]["profileState"]["profile"]["tutorialComplete"]
    assert call(new, "GET", "/bootstrap")["state"]["profile"]["tutorialComplete"]
    passed("Stale full save cannot revoke server-confirmed completion.")
    fields = {"wallet": ("gold", "gem"), "heroes": ("selectedHeroId", "heroes"),
              "skills": ("skills",), "stages": ("stages",), "box": ("level", "selectedSkinId", "skins"),
              "resources": ("energy", "normalKey", "epicKey", "dungeonKey")}
    for section, names in fields.items():
        for name in names:
            assert persisted["snapshot"][section][name] == initial_economy[section][name], "Unexpected account mutation: " + section + "." + name
    passed("Currency, energy, keys, heroes, skills, stages, and Box data remain unchanged.")
    result = {"environment": "dev", "endpoint": endpoint, "verifiedAt": int(time.time()), "checks": checks,
              "testAccountsCreatedThisRun": 0 if reused else 1, "choices": all_choices, "credentialsPersisted": False, "finalTutorialRevision": canonical["revision"]}
    result_path = Path(args.result)
    result_path.parent.mkdir(parents=True, exist_ok=True)
    result_path.write_text(json.dumps(result, indent=2) + "\n")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("phase", choices=["prepare", "verify", "verify-local"])
    parser.add_argument("--profile", required=True)
    parser.add_argument("--region", default="ap-northeast-2")
    parser.add_argument("--expected-account", required=True)
    parser.add_argument("--client-build", type=int, required=True)
    parser.add_argument("--fixture", required=True)
    parser.add_argument("--resume-existing-fixture", action="store_true")
    parser.add_argument("--choices", nargs=3, default=["trait:0:0:1", "acquire:3", "trait:0:1:1"])
    parser.add_argument("--result", default="Logs/TutorialDeployment/api-verification.json")
    verify(parser.parse_args())
