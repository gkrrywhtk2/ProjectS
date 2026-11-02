# Player progression API

`project_s_progression.py` ships in the existing boss domain Lambda layer. Update
that layer together with the game API before enabling the new client.

Deployment record, 2026-11-01: dev game API now references domain layer v8
(`player-level-v2`). The update replaced only `project_s_progression.py` in the
previously deployed v7 archive and preserved the API function body and all other
layer modules. The existing Lv2 account's dungeon rights refresh was verified
through the deployed progression GET handler, with no battle start or resource
charge. Live was not updated. See
[the incident and verification record](../../Docs/BugReports/BUG-2026-11-01-002-DailyDungeonContentLevelLocked.md).

The game API exposes IAM-authenticated `GET /player-progression` and
`POST /battle-runs`. Both return `progression`, `pendingReceipts`, the active
`run` (or null), and a current `snapshot` containing the same server profile.
Progression `version` maps to profile `progressionVersion`.

Every POST includes a UUID `requestId` and an `action`. The shared Unity request
DTO may serialize unused known fields as zero/empty; each action checks its own
required fields. Unknown fields are rejected.

| action | Required fields | Behavior |
| --- | --- | --- |
| `start` | `contentId`, `stageNumber`, `stageLevel` | Validate feature and stage gates, reserve one run and charge energy 5 / dungeon key 1 once |
| `start` for boss | `contentId=season_boss`, `seasonId`, `bossRunId` | Bind an existing server boss ticket to one progression run; no resource cost |
| `begin` | `runId` | Change PREPARING to RUNNING; start the server wall clock |
| `settle` | `runId`, `finishReason`, `elapsedSeconds`, `completedWaves`, `healthPermille`, `validDamageEvents` | Atomically settle rewards, EXP, first clear, stage records, skills and profile |
| `cancel` | `runId` | Refund a PREPARING run once; RUNNING runs cannot refund |
| `acknowledge` | `receiptIds` (1–90 UUIDs) | Mark presentation receipts acknowledged; no reward mutation |

Policy `player-level-v2` opens both daily dungeons at player Lv.2 and the season
boss at Lv.5; main stages remain available at Lv.1. Existing progression rows
receive any newly eligible content rights on the next progression read/request.
This transaction also updates the profile projection, preserves prior rights,
EXP, skills, active runs and receipts, and does not replay rewards or level-ups.
The admin API uses the same thresholds. Deploy the updated domain layer and
admin API with the client; changing Unity alone does not change server entry gates.

Feature IDs are `main_stage`, `daily_gold`, `daily_gem`, `season_boss`. Main
stageNumber is 1–5; gold and gem use 101 and 102. Stage levels are 1–9. Boss stage
coordinates are ignored and returned as 0. Finish reasons are case-sensitive
`Clear`, `Defeat`, `GiveUp`.

A settled run keeps its receipt permanently, without a DynamoDB TTL. Settling it
again with another requestId returns the same receipt and the current snapshot.
The receipt contains `earnedExp` and its compatibility alias `awardedExp`,
`appliedExp`, `basicExp`, `firstClearExp`, before/after level and residual EXP,
`newContentIds`, `newSkillIds`, `progressionVersion`, `bonusDayKey`, and item
`grantedRewards` where applicable. A replay never rewinds current progression.

Only one unexpired PREPARING/RUNNING run may be active per account. GET returns
that run for recovery: cancel a preparation failure, settle an interrupted
RUNNING battle as GiveUp. As of 2026-11-02, season boss settlement grants no
player EXP or items for any finish reason, damage count, date, or season. The
retired `lastBossBonusDay` remains for legacy compatibility but is not read or
updated by new settlements. Previously settled receipts replay unchanged and
never grant again. Boss score submission and season-ranking rewards remain
separate from this score-only battle result.

Level, residual EXP, feature rights, skill ownership and stage clear rights are
server-owned. Legacy profile writes cannot replace them. Dev `/save-all` remains
available for existing non-progression features; it requires an exact current
`snapshot.profileState.profile.progressionVersion` and returns
`PROGRESSION_REVISION_CONFLICT` (409) for an older capture. The client must recover
the latest progression/snapshot instead of uploading stale economy state. Skill
pieces accumulate without granting ownership. Legacy reward-box claims in dev
remain monotonic, but cannot create a clear or unlock a locked box. Live
client snapshot writes remain disabled.

Combat duration and speed are client-owned. Settlement does not compare reported
time with the server wall clock, require a minimum clear duration, or infer how
many waves can finish from elapsed time. Even a 0-second clear can settle. The
server still validates telemetry types/ranges (`elapsedSeconds` 0–7200, waves
0–`totalWaves`, health 0–1000, nonnegative damage events), requires all waves and
positive health for a clear, and enforces run ownership, lifecycle, expiry and
idempotent rewards. Reward calculations are unchanged: main-stage defeat EXP
requires at least 60 reported seconds and one completed wave; the daily boss EXP
bonus requires a nonzero damage-event report. A zero-damage boss completion still
settles with 0 EXP and preserves the bonus for a later eligible run. Telemetry
remains a client report, not authoritative combat simulation. Deploy the updated
domain layer to apply this settlement policy to the game API.

Tests: `python -m unittest discover -s Infrastructure/tests -p test_player_progression.py`.
