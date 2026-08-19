# Monster Types

Generated from current `MonsterData` ScriptableObject assets.

## Enum Reference

| Category | Value |
| --- | --- |
| MoveSpeedGrade | Low = 0.2, Middle = 0.3, High = 0.4 |
| AttackPowerGrade | Low = 5, Middle = 10, High = 20 |
| AttackSpeedGrade | Low = 5s, Middle = 4s, High = 2s |
| MovementType | Straight, Zigzag, Random |
| AttackType | Melee, Ranged |
| HealthBarType | None, Top |

## Monster Data Summary

| Asset | ID | Name | HP | EXP | HP Bar | Move Speed | Movement | Attack | Attack Speed | Attack Type | Range | Scale | Traits |
| --- | ---: | --- | ---: | ---: | --- | --- | --- | --- | --- | --- | ---: | --- | --- |
| `MonsterData_0` | 0 | 흔한 알 | 100 | 15 | None | Low (0.2) | Zigzag | Middle (10) | Middle (4s) | Melee | 0.5 | 0.5 | None |
| `MonsterData_1` | 1 | 풀 알 | 100 | 18 | None | High (0.4) | Straight | Middle (10) | Middle (4s) | Melee | 0.5 | 0.5 | FireBall damage x1.5, FlameBurst damage x1.5 |
| `MonsterData_2` | 2 | 달팽이 알 | 100 | 18 | None | Middle (0.3) | Straight | Middle (10) | Middle (4s) | Ranged | 1.5 | 0.5 | None |
| `MonsterData_3` | 3 | 워터 알 | 100 | 15 | None | High (0.4) | Straight | Low (5) | Low (5s) | Melee | 0.5 | 0.5 | None |
| `MonsterData_4` | 4 | 복제 에그 | 100 | 15 | None | Middle (0.3) | Straight | Low (5) | Low (5s) | Melee | 0.5 | 0.5 | Split On Death: 2 x `MonsterData_4444`, child HP x0.5, radius 0.35, max depth 1 |
| `MonsterData_5` | 5 | 폭주 에그 | 100 | 15 | None | Low (0.2) | Straight | Low (5) | Low (5s) | Melee | 0.5 | 0.45 | Tornado damage x2, periodic speed boost: every 3s, 50% chance, 1s duration, speed x2 |
| `MonsterData_6` | 6 | 큐피트 에그 | 100 | 15 | None | Low (0.2) | Random | Middle (10) | Middle (4s) | Melee | 0.5 | 0.45 | None |
| `MonsterData_7` | 7 | 엔젤 에그 | 100 | 15 | None | Middle (0.3) | Zigzag | High (20) | Low (5s) | Melee | 0.5 | 0.45 | None |
| `MonsterData_9` | 9 | 바위 에그 | 100 | 15 | None | Low (0.2) | Straight | Low (5) | Low (5s) | Melee | 0.5 | 0.45 | WaterCannon damage x2, max HP x2 |
| `MonsterData_4444` | 4444 | 미니 복제 에그 | 100 | 5 | None | Middle (0.3) | Straight | Low (5) | Low (5s) | Melee | 0.5 | 0.35 | None |
| `Boss_01` | - | Boss01 | 1000 | 100 | Top | Low (0.2) | Straight | High (20) | Low (5s) | Melee | 1 | 1 | None |
| `Monster_Spesical` | - | spical | 1000 | 100 | Top | Low (0.2) | Straight | High (20) | Low (5s) | Melee | 1 | 1 | None |

## Notes

- `MovementType` is omitted in some older assets. Those are treated as `Straight`, the enum default.
- `AttackSpeedGrade` represents attack interval seconds. Lower seconds means faster attacks.
- `MonsterData_4444` is the child monster used by `MonsterData_4` split behavior and is described as not needing monster description UI display.
- `Monster_Spesical` has no `monsterId` and appears to be a special/test-style asset.
