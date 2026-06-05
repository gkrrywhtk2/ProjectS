# Skill Planning Template

새 스킬을 추가할 때 사용하는 기획서 양식이다.

현재 코드에 실제로 존재하는 데이터와, 구현 방향을 이해하기 위한 참고용 항목을 구분해서 작성한다.

## 1. 기본 정보

| 항목 | 내용 |
|---|---|
| SkillId |  |
| 스킬 이름 |  |
| 내부 클래스명 | 예: NormalBulletRuntimeManager |
| 표시 이름 Localization Key | 예: skill.xxx.name |
| 아이콘 컨셉 |  |
| 아이콘 색상 |  |
| 스킬 구현 타입/컨셉 | 예: 투사체, 장판, 지속 효과, 즉발, 소환, 오라 |

> 스킬 구현 타입/컨셉은 현재 `SkillDefinitionSO`에 존재하는 필드는 아니다. 새 스킬의 구현 방향을 이해하기 위한 참고용 항목이다.

## 2. 획득 설명

| 항목 | 내용 |
|---|---|
| 획득 제목 Localization Key | 예: skill.xxx.acquire.title |
| 획득 설명 Localization Key | 예: skill.xxx.acquire.description |
| 선택지 강조 문구 | 예: New!, 공격 스킬, 광역 피해 |

## 3. 기본 동작

- 발동 조건:
- 발동 방식:
- 생성 오브젝트:
- 이동/추적 방식:
- 충돌/피해 방식:
- 종료 조건:
- 특수 규칙:

예시:

```text
쿨타임마다 플레이어 전방으로 탄환을 발사한다.
탄환은 직선으로 이동하며, 적에게 충돌하면 피해를 주고 관통 수를 1 소모한다.
관통 수가 0이 되거나 수명이 끝나면 사라진다.
```

## 4. 기본 스탯

| 항목 | 값 |
|---|---:|
| 공격 계수 |  |
| 쿨타임 |  |
| 지속 시간 |  |
| 피해 간격 |  |
| 발사 수 |  |
| 관통 수 |  |
| 투사체 속도 |  |
| 투사체 수명 |  |
| 치명타 가능 여부 |  |
| 기타 스탯 |  |

## 5. SkillInfo 표시 스탯

스킬 상세창에 표시할 스탯만 작성한다.

| 표시 순서 | StatType | 표시 이름 Localization Key | 값 | Format | 소수점 |
|---:|---|---|---:|---|---:|
| 1 | AttackPower | skill_stat.attack_power |  | Number | 0 |
| 2 |  |  |  |  |  |
| 3 |  |  |  |  |  |

현재 사용 가능한 `SkillStatType`:

- `Custom`
- `AttackPower`
- `Penetration`
- `Duration`
- `Cooldown`
- `FireCount`
- `ProjectileSpeed`
- `DamageInterval`
- `Range`

현재 사용 가능한 `SkillStatValueFormat`:

- `Number`
- `SignedNumber`
- `Percent`
- `SignedPercent`
- `Seconds`
- `Count`

## 6. 전투 중 Trait 업그레이드

전투 중 레벨업 선택지로 등장하는 임시 강화다.

### Trait 0

| Level | 제목 Localization Key | 설명 Localization Key | 효과 | 선행 조건 |
|---:|---|---|---|---|
| 1 |  |  |  | 없음 |
| 2 |  |  |  | Trait 0 Lv.1 |
| 3 |  |  |  | Trait 0 Lv.2 |

### Trait 1

| Level | 제목 Localization Key | 설명 Localization Key | 효과 | 선행 조건 |
|---:|---|---|---|---|
| 1 |  |  |  |  |
| 2 |  |  |  |  |
| 3 |  |  |  |  |

### Trait 2

| Level | 제목 Localization Key | 설명 Localization Key | 효과 | 선행 조건 |
|---:|---|---|---|---|
| 1 |  |  |  |  |
| 2 |  |  |  |  |
| 3 |  |  |  |  |

## 7. 영구 성장 정보

스킬 뽑기로 EXP를 얻고, EXP가 충분하면 골드를 지불해서 스킬 레벨을 올린다.

| Level | 필요 EXP | 업그레이드 골드 |
|---:|---:|---:|
| 1 |  |  |
| 2 |  |  |
| 3 |  |  |
| 4 |  |  |
| 5 |  |  |
| 6 |  |  |
| 7 |  |  |
| 8 |  |  |
| 9 |  |  |
| 10 |  |  |

## 8. 영구 마일스톤

현재 구조에서는 스킬마다 마일스톤 10개를 사용한다.

UI는 Localization Table의 설명을 표시하고, 실제 효과는 `SkillPermanentEffectSO`를 통해 적용한다.

| Unlock LV | 설명 Localization Key | 표시 문구 예시 | 실제 효과 |
|---:|---|---|---|
| 1 | skill.xxx.milestone.1 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 2 | skill.xxx.milestone.2 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 3 | skill.xxx.milestone.3 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 4 | skill.xxx.milestone.4 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 5 | skill.xxx.milestone.5 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 6 | skill.xxx.milestone.6 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 7 | skill.xxx.milestone.7 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 8 | skill.xxx.milestone.8 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 9 | skill.xxx.milestone.9 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |
| 10 | skill.xxx.milestone.10 | 최종 데미지 10% 증가 | FinalDamageBonus +10% |

## 9. 이펙트 / 사운드

| 항목 | 내용 |
|---|---|
| 발동 이펙트 |  |
| 발사 이펙트 |  |
| 명중 이펙트 |  |
| 지속 이펙트 |  |
| 종료 이펙트 |  |
| 발동 사운드 |  |
| 명중 사운드 |  |
| 화면 흔들림 |  |
| 기타 연출 |  |

## 10. Localization Key 제안

### 스킬 기본 키

테이블명:

```text
Skill_?
```

키:

```text
skill.xxx.name
skill.xxx.acquire.title
skill.xxx.acquire.description
```

### 마일스톤 키

```text
skill.xxx.milestone.1
skill.xxx.milestone.2
skill.xxx.milestone.3
skill.xxx.milestone.4
skill.xxx.milestone.5
skill.xxx.milestone.6
skill.xxx.milestone.7
skill.xxx.milestone.8
skill.xxx.milestone.9
skill.xxx.milestone.10
```

### Trait 키

```text
skill.xxx.trait.0.level.1.title
skill.xxx.trait.0.level.1.description
skill.xxx.trait.0.level.2.title
skill.xxx.trait.0.level.2.description
skill.xxx.trait.0.level.3.title
skill.xxx.trait.0.level.3.description
```

## 11. 구현 메모

| 항목 | 필요 여부 / 메모 |
|---|---|
| 새 RuntimeManager 필요 |  |
| 새 스킬 GameObject/Prefab 필요 |  |
| 새 투사체/이펙트 Prefab 필요 |  |
| BulletsPolling 확장 필요 |  |
| RuntimeData 필요 |  |
| SpawnContext 필요 |  |
| TraitLevelEffectSO 필요 |  |
| TraitDatabase 필요 |  |
| 특수 PermanentEffectSO 필요 |  |
| 추가 Localization Table 필요 |  |

## 12. 최소 작성 버전

빠르게 스킬을 만들 때는 아래 항목만 먼저 작성해도 된다.

```md
# 스킬 이름

- SkillId:
- 내부 클래스명:
- 한 줄 컨셉:

## 기본 동작
- 어떻게 발동:
- 무엇을 생성:
- 어떻게 피해:
- 언제 사라짐:

## 기본 스탯
- 공격 계수:
- 쿨타임:
- 지속 시간:
- 피해 간격:
- 발사 수:
- 관통:
- 속도:

## 상세창 표시 스탯
| StatType | 값 | Format |
|---|---:|---|
| AttackPower |  | Number |
| Cooldown |  | Seconds |

## 전투 중 Trait
| TraitId | Level | 효과 |
|---:|---:|---|
| 0 | 1 |  |
| 0 | 2 |  |
| 0 | 3 |  |

## 영구 마일스톤
| LV | 설명 | 효과 |
|---:|---|---|
| 1 |  |  |
| 2 |  |  |
| 3 |  |  |
| 4 |  |  |
| 5 |  |  |
| 6 |  |  |
| 7 |  |  |
| 8 |  |  |
| 9 |  |  |
| 10 |  |  |
```
