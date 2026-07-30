# 신규 스킬 추가 요청 프롬프트 템플릿

아래 내용을 새 스킬을 만들 때 복사해서 사용한다.

이 템플릿은 0번 스킬인 `Shuriken` 구조를 기준 샘플로 삼는다.

```text
새로운 스킬을 현재 Skill RuntimeManager 구조에 맞춰 추가해줘.

기준 샘플:
- 0번 스킬 `Shuriken`을 기준으로 구조를 맞춘다.
- 참고 코드:
  - Assets/Scripts/Skill/SkillDatas/Shuriken/ShurikenRuntimeManager.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/Shuriken.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/ShurikenRuntimeData.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/ShurikenSpawnContext.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/ShurikenTraitLevelEffectSO.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/ShurikenTraitDatabase.cs
  - Assets/Scripts/Skill/SkillDatas/Shuriken/Skill0_Defintion.asset
  - Assets/Scripts/Skill/SkillDatas/Shuriken/SOs/
  - Assets/Scripts/Bullets/BulletsPolling.cs
- 기존 사용 skillId는 0~8이다. 새 skillId는 충돌하지 않게 정한다.

프로젝트 구조 요약:
- 각 스킬은 `Assets/Scripts/Skill/SkillDatas/[SkillName]/` 아래에 독립 RuntimeManager와 관련 파일을 가진다.
- RuntimeManager는 MonoBehaviour이며 `ISkillRuntimeManager`를 구현한다.
- 스킬 상세 UI/영구 성장 스탯 표시가 필요하면 RuntimeManager는 `ISkillStatDisplayProvider`도 구현한다.
- 공통 영구 효과를 받을 스킬이면 RuntimeManager는 `ISkillPermanentEffectReceiver`도 구현한다.
- `SkillManager`는 전체 스킬 슬롯, unlock 상태, active 상태, SkillDefinitionSO, RuntimeManager 참조를 관리한다.
- `SkillTraitUpgradeManager`는 unlocked 스킬 중 active 여부에 따라 획득 후보 또는 trait 업그레이드 후보를 만든다.
- 전투 중 trait 업그레이드는 `<SkillName>TraitLevelEffectSO`와 `<SkillName>TraitDatabase`가 담당한다.
- 영구 성장 milestone은 `SkillDefinitionSO.milestones`의 `SkillPermanentEffectSO`로 적용한다.
- `BulletsPolling`은 발사체 타입별 Spawn/Release 메서드, pool dictionary, pool root, instance 생성 로직을 가진다.
- 데미지는 RuntimeManager에서 `DamageCalculator.Build(skillId, heroFinalStatus, ownerRoot, attackCoefficient, canCritical, attackPowerMultiplier, skillCriticalDamageBonusPercent)`로 만든다.
- 발사체는 `SpawnContext`와 `RuntimeData`를 통해 초기화한다.
- 풀링 오브젝트는 `Initialize()` 때 이전 상태를 완전히 복구해야 한다.

새 스킬 정보:
- skillId: [숫자]
- skillName: [영문 클래스명, 예: IceShard]
- localizationKeyPrefix: [예: skill.ice_shard]
- tableKey: [예: Skill_9]
- 표시 이름: [예: Ice Shard / 얼음 파편]
- 한 줄 컨셉: [예: 가까운 몬스터를 추적하는 얼음 투사체]
- 동작 설명:
  - 발동 조건: [예: 쿨타임마다 자동 발사]
  - 생성 오브젝트: [예: 투사체 1개 / 장판 1개 / 폭발 이펙트]
  - 이동/추적 방식: [예: 직선 / 유도 / 회전 / 주변 순환 / 즉발]
  - 충돌/피해 방식: [예: Monster 레이어만 공격, 첫 충돌 시 피해, 관통 가능]
  - 종료 조건: [예: lifetime 종료, 관통 소진, 타겟 소실, 애니메이션 종료]
- 필요한 기본 스탯:
  - [예: attackCoefficient, baseCooldown, baseFireCount, projectileSpeed, projectileLifeTime, penetration, range, damageInterval]
- SkillInfo 표시 스탯:
  - [예: AttackPower, Cooldown, FireCount, ProjectileSpeed]
- 전투 중 trait 업그레이드:
  - trait 0: [예: 공격력 증가, 1~3레벨]
  - trait 1: [예: 쿨타임 감소, 1~3레벨]
  - trait 2: [예: 발사 수 증가, 1~3레벨]
  - trait 3: [선택]
  - trait 4: [영구 milestone flag로 해금되는 특수 trait가 필요할 때만 사용]
- 영구 성장 milestone:
  - Level 1~10에 들어갈 효과와 표시 문구를 정한다.
  - 공통 효과 후보: FinalDamageBonus, PenetrationBonus, CooldownReduction, CriticalDamageBonus, GlobalStatBonus, PermanentFlag
  - 스킬 전용 영구 효과가 필요하면 `<SkillName>...PermanentEffectSO`를 추가한다.
- 충돌/타겟 규칙:
  - [예: Monster 레이어만 공격, ownerRoot와 같은 root는 제외, Wall 무시]
- 비주얼/종료 연출:
  - [예: TrailRenderer 사용, impactEffectPrefabs 사용, lifetime 종료 시 풀 반환]
- 프리팹/에셋:
  - 발사체 prefab 경로: [예: Assets/Prefabs/Bullets/[SkillName]/[SkillName].prefab]
  - 명중 이펙트 prefab 경로: [선택]
  - 아이콘 sprite: [선택]

구현 요구사항:
1. `Assets/Scripts/Skill/SkillDatas/[SkillName]/` 폴더에 스킬 전용 코드를 추가한다.
2. 최소 파일 구조를 만든다:
   - `[SkillName].cs`
   - `[SkillName]RuntimeManager.cs`
   - `[SkillName]RuntimeData.cs`
   - `[SkillName]SpawnContext.cs`
   - `[SkillName]TraitLevelEffectSO.cs`
   - `[SkillName]TraitDatabase.cs`
   - 필요한 경우 `[SkillName]VisualModule.cs`
   - 필요한 경우 `[SkillName]...PermanentEffectSO.cs`
3. `[SkillName]RuntimeManager`는 `ISkillRuntimeManager`를 구현한다:
   - `int SkillId`
   - `bool IsActive`
   - `bool IsSkillRunning`
   - `float CooldownDuration`
   - `float CooldownRemaining`
   - `void SetActive(bool isActive)`
   - `bool CanUpgradeTrait(SkillTraitState state, int traitId, int nextLevel)`
   - `bool TryGetTraitPresentation(int traitId, int level, out TraitPresentationData presentation)`
   - `void ApplyTraitEffect(int traitId, int level)`
4. 스킬 상세창에서 현재 런타임/영구 효과 반영값을 보여줘야 하면 `ISkillStatDisplayProvider.TryGetSkillStatValue()`를 구현한다.
5. 공통 영구 milestone 효과를 받을 수 있어야 하면 `ISkillPermanentEffectReceiver`를 구현한다:
   - `ResetPermanentEffects()`
   - `AddPermanentFinalDamageBonusPercent(float percent)`
   - `AddPermanentPenetrationBonus(int amount)`
   - `AddPermanentCooldownReductionPercent(float percent)`
   - `AddPermanentCriticalDamageBonusPercent(float percent)`
6. RuntimeManager는 `isActive == true`이고 게임이 진행 중일 때만 `Update()`에서 자동 발사/동작한다.
7. RuntimeManager는 `GameStateManager`, `bulletPrefab`, `BulletsPolling`, `muzzle`, `ownerRoot`, `HeroFinalStatus`, `impactEffectPrefabs` 참조 패턴을 필요에 맞게 가진다.
8. `DamageCalculator.Build()`에는 반드시 `skillId`를 함께 전달한다. 치명타 피해 영구 보너스를 쓰면 마지막 인자로 전달한다.
9. `RuntimeData`에는 발사체 실행에 필요한 값만 넣는다. trait state나 후보 생성 정보는 넣지 않는다.
10. `SpawnContext`에는 `SourcePrefab`, `DamageContext`, `RuntimeData`, `Position`, `Direction`, `OwnerRoot`처럼 생성 시점의 전체 문맥을 넣는다.
11. `TraitDatabase`는 SO 목록에서 `traitId + level`로 effect를 찾고, `TraitLevel`/`PermanentFlag` requirement를 검사한다.
12. `TraitLevelEffectSO`는 `TraitPresentationData`, `traitId`, `level`, `requirements`, 업그레이드 수치를 가진다.
13. bool trait 효과는 누적 적용 시 OR 로직을 사용한다. 숫자 효과는 `+=`로 누적한다.
14. `BulletsPolling`에 해당 발사체 타입의 풀링 코드를 추가한다:
   - `available[SkillName]s`
   - `[skillName]PoolRoots`
   - `Spawn[SkillName](int initialPoolSize, [SkillName]SpawnContext context)`
   - `Release[SkillName]([SkillName] bullet, GameObject prefab)`
   - `GetOrCreate[SkillName]Pool()`
   - `Create[SkillName]PoolRoot()`
   - `Create[SkillName]Instance()`
   - `IsValid[SkillName]Prefab()`
   - `ClearPools()`에서 새 pool/root clear 처리
15. 발사체 `Initialize()`에서는 풀에서 재사용될 때 남을 수 있는 모든 상태를 초기화한다:
   - position, rotation/direction, speed, lifetime, damageContext, ownerRoot, targetLayers
   - collider enabled/isTrigger
   - Rigidbody2D linearVelocity/angularVelocity/simulated
   - visualRoot localRotation/localScale
   - TrailRenderer Clear/emitting
   - impactEffectPrefabs/effectPool/종료 플래그/관통 카운트/피격 카운트
16. 발사체가 피해를 줄 때는 `IDamageable`을 찾고, 실제 hit 시점 치명타 판정이 필요하면 `DamageCalculator.ResolveForHit()` 흐름을 확인한다.
17. Monster만 공격해야 하는 스킬은 `LayerMask targetLayers`를 사용하고, `ownerRoot`와 같은 root는 제외한다.
18. `SkillDefinitionSO` asset을 만든다:
   - `skillId`
   - icon/iconColor
   - displayName
   - acquirePresentation
   - detailDescription
   - statDisplays
   - milestones 1~10
19. `Assets/_Locale/Tables/Skill_[ID] Shared Data.asset` 및 locale table에 필요한 key/value를 추가하거나 Unity Editor에서 생성한다:
   - `skill.xxx.name`
   - `skill.xxx.acquire.title`
   - `skill.xxx.acquire.description`
   - `skill.xxx.detail.description`
   - `skill.xxx.trait.[traitId].level.[level].title`
   - `skill.xxx.trait.[traitId].level.[level].description`
   - `skill.xxx.milestone.1` ~ `skill.xxx.milestone.10`
20. `SkillManager`의 Runtime Skill Slot에 새 스킬을 등록한다:
   - SkillDefinitionSO
   - skillId
   - RuntimeManager component
   - isUnlocked/isActive 초기값
21. `SkillTraitUpgradeManager`의 `skillTraitStates`에 새 skillId와 traitId 목록을 등록한다.
22. 새 발사체 prefab에 올바른 `[SkillName]` 컴포넌트, Collider2D, Rigidbody2D 설정이 들어가도록 만든다.
23. 구현 후 `dotnet build Assembly-CSharp.csproj --no-restore`로 컴파일을 확인한다.

주의사항:
- `Shuriken`을 기본 패턴으로 참고한다. 복합 스킬은 `FireBall`, `Barrel Roll`, `Ball Lightning`도 참고한다.
- `Assets/Scripts/Skill/[SkillName]/`가 아니라 현재 구조인 `Assets/Scripts/Skill/SkillDatas/[SkillName]/`를 사용한다.
- `SkillDefinitionSO`와 RuntimeManager의 `skillId`, `SkillManager` 슬롯의 skillId, `SkillTraitUpgradeManager`의 SkillTraitState skillId가 모두 같아야 한다.
- `Skill_0`의 localization key는 아직 `skill.normal_bullet.*` 이름을 사용하지만, 새 스킬은 새 prefix를 일관되게 사용한다.
- `BulletData`, `BulletManager`, `SkillTraitManager` 같은 레거시 구조에 의존하지 않는다.
- RuntimeManager가 스킬의 데이터와 런타임 변수를 소유한다.
- 발사체 스크립트는 trait level이나 후보 생성 로직을 알면 안 된다.
- 풀링 오브젝트는 `SetActive(true)`만 믿지 말고 명시적으로 초기화한다.
- Animator로 scale을 건드리는 종료 연출은 풀링 초기화와 충돌할 수 있으니, 단순 축소/사라짐은 스크립트 기반 VisualModule 또는 명시적 reset 로직을 우선 사용한다.
- Unity `.asset`/`.prefab`/`.unity` 파일은 GUID와 serialization이 중요하므로 가능하면 Unity Editor에서 생성/연결하고, 텍스트 수정 시 기존 패턴과 meta 파일을 반드시 확인한다.
```
