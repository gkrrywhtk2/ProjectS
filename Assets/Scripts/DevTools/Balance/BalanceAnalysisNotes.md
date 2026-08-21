# Balance Analysis Notes

This document records the current balance-analysis assumptions for future report reviews.
Read this before analyzing new `BalanceReports` CSV sets.

## Stage 1-1 Target

Stage 1-1 is the first stage after the tutorial.
Its goal is not heavy pressure. Its goal is a reliable first success experience.

- Normal play should clear Stage 1-1 with Box HP at 100%.
- Target success rate for normal play is about 99% HP 100% clear.
- A clear with Box HP below 100% should be treated as a player-facing failure because the player loses the full 3-reward outcome.
- Do not judge Stage 1-1 only by `FinalResult = Clear`.

Primary success metrics:

- `FinalResult = Clear`
- `ReachedWave = 20`
- `SpawnCompleted = TRUE`
- `AliveMonsterCountAtGameEnd = 0`
- `AliveMonsterHPAtGameEnd = 0`
- `BoxRemainingHPPercent = 100`
- `BoxDamageTaken = 0`
- `BoxHitCount = 0`
- `FirstBoxDamageWave = 0` or no-hit sentinel
- `FirstBoxDamageTime = -1` or no-hit sentinel

Secondary pressure metric:

- `MonsterReachBoxCount`

For Stage 1-1, `MonsterReachBoxCount = 0` is acceptable. If this stays at 0 across many normal runs, the stage may be easy, but that is not automatically a problem for 1-1.

## Box HP Interpretation

The third reward box requires full Box HP.
Therefore:

- `BoxRemainingHPPercent = 100` means full success.
- `BoxRemainingHPPercent < 100` means the run failed the main Stage 1-1 reward goal, even if the stage was cleared.
- Small damage is still important. Even one hit can break full reward.

Useful diagnostics:

- `BoxDamageTaken`: total Box HP lost.
- `BoxHitCount`: how many damaging hits the box received.
- `FirstBoxDamageWave`: first wave where reward integrity failed.
- `FirstBoxDamageTime`: time after runtime reset when the first box damage happened.
- `MonsterReachBoxCount`: monsters that reached attack range. This can be nonzero without actual damage, but for 1-1 lower is safer.

If `FirstBoxDamageWave` is late, such as 17-20, reduce only the late waves first.
If it is early, such as 11-13, reduce the mid-game ramp as well.

## Current Stage 1-1 Wave Shape

The current accepted Stage 1-1 direction is a gentle ramp:

- Early waves teach and feed early skill choices.
- Mid waves should not break the box line.
- Late waves may feel busier but should still normally produce HP 100% clear.

Recent stable wave table direction:

```csv
wave,monsterId,spawnCount,additionalHealthPlus
1,MonsterData_0,5,0
2,MonsterData_0,6,0
3,MonsterData_0,7,0
4,MonsterData_0,8,0
5,MonsterData_0,10,25
6,MonsterData_0,12,25
7,MonsterData_0,14,50
8,MonsterData_0,16,50
9,MonsterData_0,18,75
10,MonsterData_0,20,75
11,MonsterData_0,22,75
12,MonsterData_0,24,100
13,MonsterData_0,26,100
14,MonsterData_0,28,100
15,MonsterData_0,30,125
16,MonsterData_0,34,125
17,MonsterData_0,38,150
18,MonsterData_0,42,150
19,MonsterData_0,46,175
20,MonsterData_0,50,175
```

With MonsterData_0 at 15 EXP, this gives:

- Total EXP through Wave 18: 5400
- Total EXP through Wave 20: 6840

## In-Game EXP Curve

`HeroInGameLevel` now reads in-game level requirements from:

`Assets/Scripts/Hero/HeroInGameRequiredExp.csv`

The current intended curve is:

```csv
level,requiredExp
1,30
2,60
3,80
4,105
5,130
6,155
7,185
8,215
9,245
10,275
11,305
12,335
13,365
14,395
15,425
16,455
17,485
18,515
19,545
20,585
```

Interpretation:

- `level = 1` means EXP required for Lv1 -> Lv2.
- The effective Lv1 -> Lv20 total is the sum of levels 1 through 19.
- Stage 1-1 should reach Lv20 around Wave 18 when normal EXP is collected.

Expected Stage 1-1 level flow:

- Wave 5 end: around Lv6
- Wave 10 end: around Lv11
- Wave 15 end: around Lv16
- Wave 17 end: around Lv19
- Wave 18 end: Lv20

## Skill Damage Interpretation

Do not analyze skill balance from `DamagePercent` alone.
Skill traits intentionally make selected skills stronger.

Important rule:

- A skill with 4-7 trait choices is expected to become an ace skill for that run.
- It is normal for the top 1-2 skills to carry most of the damage if they received most of the traits.

Use `TraitChoiceCount` together with `DamagePercent`.

Interpretation guide:

- 4-7 traits and 30-45%+ damage: usually normal ace behavior.
- 0-1 traits and 40%+ damage: possible overtuned base skill.
- 4-7 traits and under 10% damage: possible weak trait scaling or poor skill structure.
- 0 traits and 10-15% damage: can be natural base/support contribution.

For support skills such as Enhancement Circle:

- `DMGOverall = 0` does not mean useless.
- Current report does not measure buff contribution well.
- Future reports may need a buff contribution estimate if support balance becomes important.

## Report Review Order

When analyzing a new report set:

1. Read `run_summary.csv`.
2. Judge full-reward success first using Box metrics.
3. Read `waves.csv` and identify where pressure starts.
4. Compare `FirstBoxDamageWave` to the wave HP/count curve.
5. Read `skill_damage.csv` and `skill_traits.csv` together.
6. Interpret damage share based on trait investment.
7. Read `player_growth.csv` to confirm CP and permanent growth context.
8. For Stage 1-1, prefer keeping it safe and moving difficulty growth to Stage 1-2+.

## Current Player Growth Context Used In Recent Tests

Recent Stage 1-1 reports used approximately:

- `CP.TotalPower = 1238`
- `FinalStat.AttackPower = 100`
- `FinalStat.AttackSpeed = 100`
- `FinalStat.CriticalChance = 8`
- `FinalStat.CriticalDamage = 160`
- `GlobalPermanent.CriticalChanceBonus = 3`
- `GlobalPermanent.CriticalDamageBonus = 10`

If future player growth values differ significantly, do not compare results directly without noting the change.
