"""Versioned, reward-free onboarding. No battle/economy rows are written here.

New clients play entirely locally and report only completion. Legacy checkpoint
commands remain supported for installed clients; gameplay validation is client-owned.
All progress and command receipts commit together; account reset's guarded DB
also prevents a retired session from recreating these rows.
"""
import copy
import time
import uuid

from project_s_boss.domain import BossError, digest
from project_s_boss.storage import cancelled, get, put

TUTORIAL_ID = "first-battle"
CONTENT_VERSION = 1
# The client owns gameplay rules. The server stores bounded checkpoint data and
# enforces account/run ownership and idempotency, not card balance.


def integer(value, low, high):
    if isinstance(value, bool) or not isinstance(value, int) or not low <= value <= high:
        raise BossError("TUTORIAL_REQUEST_INVALID", 422)
    return value


def checkpoint(value, wave):
    fields = {"completedWave", "choices", "level", "exp"}
    if not isinstance(value, dict) or not fields.issubset(value):
        raise BossError("TUTORIAL_CHECKPOINT_INVALID", 422)
    if integer(value["completedWave"], 1, 5) != wave:
        raise BossError("TUTORIAL_WAVE_CONFLICT", 409)
    choices = value["choices"]
    if (not isinstance(choices, list) or len(choices) > 64
            or any(not isinstance(c, str) or not c.strip() or len(c) > 128 or not c.isprintable() for c in choices)):
        raise BossError("TUTORIAL_CHOICES_INVALID", 422)
    integer(value["level"], 1, 100000)
    integer(value["exp"], 0, 2147483647)
    return {key: copy.deepcopy(value[key]) for key in fields}


class TutorialGame:
    def __init__(self, table, db, clock=None):
        self.table, self.db, self.clock = table, db, clock or time.time

    @staticmethod
    def key(player, sk):
        return {"pk": "player#" + player, "sk": sk}

    def read(self, player, sk):
        return get(self.table, self.key(player, sk))

    def response(self, player, row=None):
        state = self.read(player, "state")
        if not state:
            raise BossError("PLAYER_STATE_INCOMPLETE", 409)
        eligible = int(state.get("tutorialEligibleVersion", 0))
        complete = bool(state.get("profile", {}).get("tutorialComplete"))
        row = row or self.read(player, "tutorial")
        return {"playerId": player, "tutorialId": TUTORIAL_ID, "eligibleVersion": eligible,
                "exempt": eligible == 0, "contentVersion": int((row or {}).get("contentVersion", CONTENT_VERSION)),
                "status": "COMPLETED" if complete else "EXEMPT" if eligible == 0 else (row or {}).get("status", "NOT_STARTED"),
                "runId": (row or {}).get("runId", ""), "revision": int((row or {}).get("version", 0)),
                "checkpoint": copy.deepcopy((row or {}).get("checkpoint", {
                    "completedWave": 0, "choices": [], "level": 1, "exp": 0}))}

    def dispatch(self, player, operation, payload):
        completion_fields = {"requestId", "contentVersion", "tutorialId"}
        completion_only = (operation == "complete" and isinstance(payload, dict)
                           and not {"runId", "expectedRevision", "checkpoint"}.intersection(payload))
        fields = completion_fields if completion_only else completion_fields | {"runId", "expectedRevision"}
        if not completion_only and operation in {"checkpoint", "complete"}:
            fields.add("checkpoint")
        if operation not in {"start", "checkpoint", "complete"} or not isinstance(payload, dict) or not fields.issubset(payload):
            raise BossError("TUTORIAL_REQUEST_INVALID", 422)
        try:
            request_id = str(uuid.UUID(payload["requestId"]))
        except (ValueError, TypeError, AttributeError):
            raise BossError("TUTORIAL_REQUEST_INVALID", 422) from None
        if payload["tutorialId"] != TUTORIAL_ID or integer(payload["contentVersion"], 1, 999) != CONTENT_VERSION:
            raise BossError("TUTORIAL_VERSION_UNSUPPORTED", 409)
        revision = 0 if completion_only else integer(payload["expectedRevision"], 0, 5)
        signature = digest({"operation": operation, "payload": payload})
        receipt_key = "tutorial-command#" + request_id
        for _ in range(3):
            receipt = self.read(player, receipt_key)
            if receipt:
                if receipt["digest"] != signature:
                    raise BossError("TUTORIAL_REQUEST_MISMATCH", 409)
                return {**copy.deepcopy(receipt["result"]), "replayed": True}
            state = self.read(player, "state")
            if not state:
                raise BossError("PLAYER_STATE_INCOMPLETE", 409)
            if int(state.get("tutorialEligibleVersion", 0)) != CONTENT_VERSION:
                raise BossError("TUTORIAL_NOT_ELIGIBLE", 409)
            before = self.read(player, "tutorial")
            if (before or {}).get("status") == "COMPLETED" or state.get("profile", {}).get("tutorialComplete"):
                if completion_only:
                    return self.response(player, before)
                raise BossError("TUTORIAL_ALREADY_COMPLETED", 409)
            if completion_only:
                # A finished local run replaces any abandoned legacy checkpoint. No
                # wave/choice/EXP data or prior server run is needed for completion.
                after = {**self.key(player, "tutorial"), "version": int((before or {}).get("version", 0)) + 1,
                         "contentVersion": CONTENT_VERSION, "runId": (before or {}).get("runId", ""),
                         "status": "COMPLETED"}
            elif operation == "start":
                # Re-entering uses the committed run; it must never reset progress.
                if before:
                    if revision != int(before["version"]) or payload["runId"] != before["runId"]:
                        raise BossError("TUTORIAL_REVISION_CONFLICT", 409)
                    return self.response(player, before)
                if revision != 0 or payload["runId"] != "":
                    raise BossError("TUTORIAL_REVISION_CONFLICT", 409)
                after = {**self.key(player, "tutorial"), "version": 1, "contentVersion": CONTENT_VERSION,
                         "runId": str(uuid.uuid4()), "status": "RUNNING", "checkpoint": {
                             "completedWave": 0, "choices": [], "level": 1, "exp": 0}}
            else:
                if not before or revision != int(before["version"]) or payload["runId"] != before["runId"]:
                    raise BossError("TUTORIAL_REVISION_CONFLICT", 409)
                wave = int(before["checkpoint"]["completedWave"]) + 1
                if (operation == "complete") != (wave == 5):
                    raise BossError("TUTORIAL_WAVE_CONFLICT", 409)
                progress = checkpoint(payload["checkpoint"], wave)
                old_choices = before["checkpoint"]["choices"]
                if progress["choices"][:len(old_choices)] != old_choices:
                    raise BossError("TUTORIAL_CHOICES_CONFLICT", 409)
                after = {**before, "version": revision + 1, "checkpoint": progress,
                         "status": "COMPLETED" if operation == "complete" else "RUNNING"}
            now = int(self.clock())
            after["updatedAt"] = now
            result = {"playerId": player, "tutorialId": TUTORIAL_ID, "eligibleVersion": CONTENT_VERSION,
                      "exempt": False, "contentVersion": CONTENT_VERSION, "status": after["status"],
                      "runId": after["runId"], "revision": after["version"], "checkpoint": after.get("checkpoint", {
                          "completedWave": 0, "choices": [], "level": 1, "exp": 0})}
            receipt = {**self.key(player, receipt_key), "digest": signature, "result": result, "createdAt": now}
            writes = [put(self.table, after, before["version"] if before else None), put(self.table, receipt)]
            # Check current state on EVERY write, including a race with retirement or profile migration.
            next_state = copy.deepcopy(state)
            next_state.update(version=int(state.get("version", 1)) + 1, updatedAt=now)
            if operation == "complete":
                next_state.setdefault("profile", {})["tutorialComplete"] = True
            writes.append(put(self.table, next_state, state.get("version", 1)))
            try:
                self.db.transact_write_items(TransactItems=writes)
                return result
            except Exception as error:
                if not cancelled(error):
                    raise
        raise BossError("TUTORIAL_REVISION_CONFLICT", 409)
