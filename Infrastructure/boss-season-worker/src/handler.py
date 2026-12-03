import json
import os
import time

import boto3

from project_s_boss.domain import BossError, digest, season_key
from project_s_boss.seasons import Seasons
from project_s_boss.settlement import Settlement
from project_s_boss.storage import get, query


def services():
    dynamodb = boto3.resource("dynamodb")
    environment = os.environ["ENVIRONMENT_NAME"]
    seasons = Seasons(dynamodb.Table(os.environ["BOSS_SEASON_TABLE_NAME"]),
                      dynamodb.Table(os.environ["PLAYER_STATE_TABLE_NAME"]),
                      dynamodb.Table(os.environ["ADMIN_AUDIT_TABLE_NAME"]),
                      boto3.client("dynamodb"), environment)
    return seasons, Settlement(seasons)


def metric(name, value):
    # Embedded metrics keep alarm reporting independent of an extra network call.
    print(json.dumps({"_aws": {"Timestamp": int(time.time() * 1000), "CloudWatchMetrics": [{
        "Namespace": "ProjectS/BossSeasons", "Dimensions": [["Environment"]],
        "Metrics": [{"Name": name, "Unit": "Count"}]}]},
        "Environment": os.environ["ENVIRONMENT_NAME"], name: value}))


def lambda_handler(event, context):
    seasons, settlement = services()
    operation = event.get("action", "coordinate")
    if operation == "coordinate":
        try:
            current = seasons.current()
        except BossError as error:
            if error.code == "BOSS_SEASON_NOT_CONFIGURED":
                metric("SeasonAutomationDisabled", 1)
                return {"enabled": False, "configured": False}
            raise
        # Pausing new transitions must not strand rewards for an already closed season.
        if current["automationEnabled"]:
            for _ in range(3):
                if not seasons.advance():
                    break
        current = seasons.current()
        metric("SeasonAutomationDisabled", int(not current["automationEnabled"]))
        metric("SeasonTransitionOverdue", int(current["automationEnabled"] and current["current"]["endsAt"] + 120 < seasons.now()))
        started, cursor, stalled = 0, None, 0
        client = boto3.client("stepfunctions")
        while True:
            page = query(seasons.table, "SETTLEMENT_QUEUE", limit=25, cursor=cursor)
            for row in page.get("Items", []):
                job = get(seasons.table, season_key(row["seasonId"], "JOB"))
                if not job or job["phase"] in {"FAILED", "COMPLETED"}:
                    continue
                stalled += int(job["lastProgressAt"] + 300 < seasons.now())
                if job["leaseUntil"] > seasons.now():
                    continue
                # Version changes on every lease/checkpoint. Delivery retries of
                # this same start request use the same Standard execution name.
                name = row["seasonId"] + "-" + digest({"version": job["version"], "minute": seasons.now() // 60})[:20]
                try:
                    client.start_execution(stateMachineArn=os.environ["WORKFLOW_ARN"], name=name,
                        input=json.dumps({"seasonId": row["seasonId"], "steps": 0}))
                    started += 1
                except client.exceptions.ExecutionAlreadyExists:
                    pass
            cursor = page.get("LastEvaluatedKey")
            if not cursor or context.get_remaining_time_in_millis() < 10000:
                break
        metric("SettlementStalled", stalled)
        return {"enabled": current["automationEnabled"], "started": started}
    season_id, owner = event["seasonId"], event["executionId"]
    if operation == "fail":
        settlement.fail(season_id, owner, event.get("error", "Workflow retry limit exceeded"))
        metric("SettlementFailed", 1)
        return {"failed": True}
    try:
        more = settlement.step(season_id, owner)
    except BossError as error:
        if error.code == "BOSS_SETTLEMENT_BUSY":
            return {"seasonId": season_id, "steps": event.get("steps", 0), "more": False}
        settlement.fail(season_id, owner, error.code)
        metric("SettlementFailed", 1)
        return {"seasonId": season_id, "steps": event.get("steps", 0), "more": False, "failed": True}
    steps = event.get("steps", 0) + 1
    if more and steps >= 400:
        settlement.release(season_id, owner)
        more = False  # Coordinator starts another bounded execution at its next tick.
    return {"seasonId": season_id, "steps": steps, "more": more}
