# Player progression API

`project_s_progression.py` ships in the existing boss domain Lambda layer. Update
that layer together with the game API before enabling the new client. This work
does not deploy either component.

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
| `settle` | `runId`, `finishReason`, `elapsedSeconds`, `completedWaves`, `healthPermille`, `validDamageEvents` | Atomically settle rewards, EXP, first clear / daily bonus, stage records, skills and profile |
| `cancel` | `runId` | Refund a PREPARING run once; RUNNING runs cannot refund |
| `acknowledge` | `receiptIds` (1–90 UUIDs) | Mark presentation receipts acknowledged; no reward mutation |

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
RUNNING battle as GiveUp. A second boss season on the same KST date cannot award
a second bonus: the player/environment progression row owns `lastBossBonusDay`.
The first successful settlement fixes the day; replay across midnight preserves
it. Boss score submission remains separately retryable.

Level, residual EXP, feature rights, skill ownership and stage clear rights are
server-owned. Legacy profile writes cannot replace them. Dev `/save-all` remains
available for existing non-progression features; it requires an exact current
`snapshot.profileState.profile.progressionVersion` and returns
`PROGRESSION_REVISION_CONFLICT` (409) for an older capture. The client must recover
the latest progression/snapshot instead of uploading stale economy state. Skill
pieces accumulate without granting ownership. Legacy reward-box claims in dev
remain monotonic, but cannot create a clear or unlock a locked box. Live
client snapshot writes remain disabled.

Combat telemetry is **not a server combat simulation**. The server bounds the
reported game clock against the elapsed server wall clock at the maximum shipped
2x speed (plus 2 seconds), requires the configured duration for a clear, bounds
completed waves by their spawn schedule, and requires a nonzero boss damage-event
report to award the daily EXP bonus. A zero-damage completion still settles and
shows its result with 0 EXP, preserving the first eligible completion bonus for
a later run. It cannot prove kills or damage using those client reports alone. Stronger
anti-cheat must replace that validation before treating telemetry as authoritative.

Tests: `python -m unittest discover -s Infrastructure/tests -p test_player_progression.py`.
