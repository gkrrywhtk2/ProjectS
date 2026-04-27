# 스킬 특성 업그레이드 시스템

이 문서는 런타임 스킬 특성 업그레이드 구조와 새 스킬을 추가하는 방법을 설명한다.

현재 시스템의 핵심 원칙은 하나다.

각 스킬은 자기 런타임 로직을 직접 가진다. 전역 업그레이드 매니저는 특성 상태, 후보 생성, 선택된 업그레이드 적용 요청만 관리한다.

## 전체 구조

```text
SkillTraitUpgradeManager
    모든 스킬의 특성 레벨 상태를 가진다.
    업그레이드 후보를 생성한다.
    선택된 후보를 알맞은 RuntimeManager에 적용한다.

ISkillRuntimeManager
    SkillTraitUpgradeManager가 각 스킬 RuntimeManager를 공통 방식으로 다루기 위한 인터페이스다.

<Skill>RuntimeManager
    한 스킬의 런타임 데이터를 가진다.
    쿨타임과 Fire() 로직을 실행한다.
    선택된 특성 효과를 자기 런타임 변수에 누적 적용한다.

<Skill>TraitLevelEffectSO
    업그레이드 노드 하나를 표현하는 ScriptableObject다.
    예: traitId 0, level 2는 0-2 노드를 의미한다.

<Skill>TraitDatabase
    RuntimeManager가 소유하는 직렬화 데이터 클래스다.
    특성 SO 목록을 들고 있고, 노드 검색과 선행 조건 검사를 담당한다.

<Skill>RuntimeData
    발사체 프리팹에 전달되는 실제 투사체 실행 데이터다.

<Skill>SpawnContext
    풀링 시스템에서 발사체 프리팹으로 넘기는 전체 생성 정보다.

<Skill> 발사체 스크립트
    발사체 프리팹에 붙는 MonoBehaviour다.
    SpawnContext를 받아 이동, 수명, 충돌, 피격 처리를 수행한다.
```

## 공통 파일

공통 스킬 업그레이드 파일 위치:

```text
Assets/Scripts/Skill/
```

중요한 공통 파일:

```text
TraitLevel.cs
SkillTraitState.cs
TraitUpgradeCandidate.cs
ISkillRuntimeManager.cs
SkillTraitUpgradeManager.cs
```

### TraitLevel

특성 하나의 현재 레벨을 표현한다.

```text
traitId
level
```

level 0은 아직 업그레이드하지 않은 상태다.

### SkillTraitState

스킬 하나가 가진 모든 특성 레벨 상태를 표현한다.

```text
skillId
traits
```

예시:

```text
skillId = 0
traits:
  traitId 0, level 0
  traitId 1, level 0
  traitId 2, level 0
  traitId 3, level 0
```

### TraitUpgradeCandidate

플레이어에게 보여줄 업그레이드 후보 하나를 표현한다.

```text
skillId
traitId
nextLevel
```

예시:

```text
skillId = 0
traitId = 2
nextLevel = 1
```

의미:

```text
0번 스킬의 2번 특성을 1레벨로 업그레이드한다.
```

## 후보 생성 규칙

업그레이드 후보를 생성할 때 적용되는 규칙:

- 현재 등록된 모든 스킬 상태에서 후보를 찾는다.
- 후보 레벨은 항상 현재 레벨 + 1이다.
- RuntimeManager가 업그레이드 불가능하다고 판단한 노드는 제외한다.
- 해당 traitId + level의 ScriptableObject가 없으면 제외한다.
- 선행 조건을 만족하지 못한 노드는 제외한다.
- 한 번의 선택지 안에서 같은 skillId + traitId는 중복 등장하지 않는다.
- 가능한 후보가 3개보다 적으면 가능한 만큼만 반환한다.

## 런타임 흐름

```text
1. 플레이어가 레벨업한다.
2. SkillTraitUpgradeManager.GenerateUpgradeCandidates()를 호출한다.
3. UI가 CurrentCandidates를 표시한다.
4. 플레이어가 TraitUpgradeCandidate 하나를 선택한다.
5. SkillTraitUpgradeManager.TryApplyUpgrade(candidate)를 호출한다.
6. 해당 SkillTraitState의 trait level이 갱신된다.
7. 해당 ISkillRuntimeManager에 ApplyTraitEffect(traitId, nextLevel)이 호출된다.
8. RuntimeManager가 특성 값을 자기 런타임 변수에 누적 적용한다.
```

## NormalBullet 예시

NormalBullet 관련 파일 위치:

```text
Assets/Scripts/Skill/NormalBullet/
```

중요한 파일:

```text
NormalBulletRuntimeManager.cs
NormalBulletTraitLevelEffectSO.cs
NormalBulletTraitDatabase.cs
NormalBulletRuntimeData.cs
NormalBulletSpawnContext.cs
NormalBullet.cs
```

### NormalBulletTraitLevelEffectSO

ScriptableObject asset 하나가 업그레이드 노드 하나를 의미한다.

예시:

```text
traitId = 0
level = 2
requirements:
  traitId = 0
  level = 1
```

이 노드는 0-2 노드이며, 0-1 노드가 이미 업그레이드되어야 후보로 등장할 수 있다.

NormalBullet이 현재 지원하는 노드 효과 값:

```text
attackPowerBonusPercent
cooldownReductionPercent
fireCountBonus
penetrationPlus
```

새 효과 값을 추가하면 RuntimeManager에서도 반드시 값을 누적하고 실제 발사 로직에 반영해야 한다.

### NormalBulletRuntimeManager

실제 스킬 실행 컴포넌트다. 씬의 GameObject에 붙인다.

역할:

- skillId를 가진다.
- NormalBulletTraitDatabase를 가진다.
- 쿨타임, 탄속, 수명, 관통력, 타겟 레이어 같은 기본 런타임 값을 가진다.
- Update()를 실행한다.
- 쿨타임이 준비되면 Fire()를 호출한다.
- DamageCalculator를 통해 DamageContext를 만든다.
- NormalBulletRuntimeData를 만든다.
- NormalBulletSpawnContext를 만든다.
- BulletsPolling을 통해 NormalBullet을 생성한다.
- 선택된 특성 효과를 자기 런타임 변수에 누적 적용한다.

데미지는 RuntimeManager에서 직접 최종 계산하지 않는다. 최종 데미지 계산은 DamageCalculator가 담당한다.

데미지 흐름:

```text
HeroFinalStatus.AttackPower
* 스킬 attackCoefficient
* 특성으로 증가한 attackPowerMultiplier
* 치명타 계산
= 최종 데미지
```

## 새 스킬 추가 절차

새 스킬을 추가할 때는 아래 순서를 따른다.

### 1. Skill ID 정하기

스킬마다 고정 정수 ID를 정한다.

예시:

```text
NormalBullet = 0
FireBullet = 1
IceBullet = 2
```

skillId는 아래 두 곳에서 반드시 같아야 한다.

- SkillTraitUpgradeManager의 SkillTraitStates
- 새 RuntimeManager의 skillId 필드

### 2. 스킬 폴더 만들기

스킬 전용 폴더를 만든다.

```text
Assets/Scripts/Skill/<SkillName>/
```

예시:

```text
Assets/Scripts/Skill/IceBullet/
```

### 3. Trait Effect SO 만들기

파일 생성:

```text
<SkillName>TraitLevelEffectSO.cs
```

이 ScriptableObject에는 아래 값들이 들어간다.

```text
TraitPresentationData presentation
int traitId
int level
List<TraitNodeRequirement> requirements
스킬 전용 효과 값들
```

스킬 전용 효과 값 예시:

```text
float attackPowerBonusPercent
float cooldownReductionPercent
int fireCountBonus
float projectileSpeedPlus
int penetrationPlus
bool enableSpecialEffect
```

필드는 private SerializeField로 만들고, 외부에서는 읽기 전용 프로퍼티로 접근한다.

```csharp
[SerializeField] private float attackPowerBonusPercent;
public float AttackPowerBonusPercent => attackPowerBonusPercent;
```

### 4. Trait Database 만들기

파일 생성:

```text
<SkillName>TraitDatabase.cs
```

이 클래스는 MonoBehaviour가 아니다. 보통 ScriptableObject로 만들 필요도 없다. RuntimeManager 안에서 인스펙터로 관리되는 직렬화 클래스다.

예시:

```csharp
[System.Serializable]
public class IceBulletTraitDatabase
{
    [SerializeField] private List<IceBulletTraitLevelEffectSO> effects = new();
}
```

필수 메서드:

```text
FindEffect(int traitId, int level)
GetMaxLevel(int traitId)
HasEffect(int traitId, int level)
CanUpgradeTrait(SkillTraitState state, int traitId, int nextLevel)
AreRequirementsMet(effect, state)
```

RuntimeManager는 이 database를 소유한다.

```csharp
[SerializeField] private IceBulletTraitDatabase traitDatabase = new();
```

### 5. RuntimeData 만들기

파일 생성:

```text
<SkillName>RuntimeData.cs
```

RuntimeData는 발사체가 실제로 동작하는 데 필요한 값을 담는다.

예시:

```csharp
public readonly struct IceBulletRuntimeData
{
    public float Speed { get; }
    public float LifeTime { get; }
    public int Penetration { get; }
    public LayerMask TargetLayers { get; }
    public float SlowPercent { get; }
}
```

RuntimeData에는 특성 레벨 상태를 넣지 않는다. 발사체 동작에 필요한 실행 데이터만 넣는다.

### 6. SpawnContext 만들기

파일 생성:

```text
<SkillName>SpawnContext.cs
```

SpawnContext는 발사체 프리팹으로 넘기는 전체 생성 정보다.

예시:

```csharp
public readonly struct IceBulletSpawnContext
{
    public GameObject SourcePrefab { get; }
    public DamageContext DamageContext { get; }
    public IceBulletRuntimeData RuntimeData { get; }
    public Vector3 Position { get; }
    public Vector2 Direction { get; }
    public Transform OwnerRoot { get; }
}
```

Initialize()의 파라미터가 길어지는 것을 막기 위해 SpawnContext를 사용한다.

### 7. 발사체 스크립트 만들기

파일 생성:

```text
<SkillName>.cs
```

이 스크립트는 발사체 프리팹에 붙는다.

보통 아래 구조를 가진다.

```text
Initialize(BulletsPolling pool, <SkillName>SpawnContext context)
ApplySpawnContext(context)
ActivatePhysics()
Update에서 이동/수명 처리
충돌/트리거에서 피격 처리
ReturnToPool()
```

발사체 스크립트는 trait level이나 후보 생성 로직을 알면 안 된다.

### 8. BulletsPolling에 Spawn 메서드 추가하기

BulletsPolling에 스킬 전용 spawn 메서드를 추가한다.

예시:

```csharp
public IceBullet SpawnIceBullet(
    int initialPoolSize,
    IceBulletSpawnContext context)
```

이 메서드가 할 일:

- context.SourcePrefab이 유효한지 검사한다.
- 프리팹 기준으로 풀을 가져오거나 만든다.
- 풀에서 꺼내거나 새로 생성한다.
- 발사체 GameObject를 활성화한다.
- projectile.Initialize(this, context)를 호출한다.

현재는 스킬별 Spawn 메서드를 명시적으로 추가해도 괜찮다. 스킬 수가 많아지면 BulletsPolling을 generic prefab pool로 리팩터링하는 것을 고려한다.

### 9. RuntimeManager 만들기

파일 생성:

```text
<SkillName>RuntimeManager.cs
```

반드시 ISkillRuntimeManager를 구현한다.

```csharp
public class IceBulletRuntimeManager : MonoBehaviour, ISkillRuntimeManager
```

필수 인터페이스:

```csharp
public int SkillId { get; }
public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel);
public void ApplyTraitEffect(int traitId, int level);
```

RuntimeManager의 역할:

- 발사체 프리팹, BulletsPolling, muzzle, ownerRoot, HeroFinalStatus 참조를 가진다.
- 스킬 기본 값을 가진다.
- 특성으로 누적되는 런타임 값을 가진다.
- Update()에서 쿨타임을 관리한다.
- Fire()를 호출한다.
- 특성 효과를 적용한다.
- DamageCalculator를 통해 DamageContext를 만든다.
- RuntimeData와 SpawnContext를 만든다.
- BulletsPolling을 호출한다.

### 10. Trait Effect 적용하기

ApplyTraitEffect()에서는 노드 effect를 찾고 값을 누적한다.

예시:

```csharp
public void ApplyTraitEffect(int traitId, int level)
{
    IceBulletTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
    if (effect == null)
    {
        Debug.LogWarning($"[IceBulletRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}", this);
        return;
    }

    attackPowerBonusPercent += effect.AttackPowerBonusPercent;
    cooldownReductionPercent += effect.CooldownReductionPercent;
    penetrationBonus += effect.PenetrationPlus;
    enableSpecialEffect |= effect.EnableSpecialEffect;
}
```

숫자 값은 `+=`로 누적한다.

bool 값은 OR 로직으로 적용한다.

```csharp
enableSpecialEffect |= effect.EnableSpecialEffect;
```

### 11. 인스펙터 등록하기

SkillTraitUpgradeManager가 붙은 GameObject에서:

1. SkillTraitState 항목을 추가한다.
2. 새 skillId를 입력한다.
3. trait 항목을 추가한다.
4. 시작 level은 모두 0으로 둔다.
5. Skill Runtime Manager Components에 새 RuntimeManager를 추가한다.

새 RuntimeManager에서:

1. skillId를 설정한다.
2. 발사체 prefab을 연결한다.
3. BulletsPolling을 연결한다.
4. muzzle을 연결한다.
5. 필요하면 ownerRoot를 연결한다.
6. HeroFinalStatus를 연결한다.
7. trait database의 effects 리스트에 trait effect SO asset들을 넣는다.
8. 기본 스탯과 투사체 스탯을 설정한다.

### 12. Trait Node Asset 만들기

각 노드에 해당하는 ScriptableObject asset을 만든다.

예시:

```text
0_1: 공격력 +20%, 선행 조건 없음
0_2: 공격력 +30%, 0_1 필요
1_1: 쿨타임 -10%, 선행 조건 없음
2_1: 발사 횟수 +1, 선행 조건 없음
3_1: 관통력 +1, 선행 조건 없음
```

특정 노드가 다른 노드 이후에만 등장해야 한다면 requirements에 선행 노드를 넣는다.

```text
traitId = 0
level = 2
requirements:
  traitId = 0
  level = 1
```

## 인스펙터 테스트 흐름

SkillTraitUpgradeManager에는 테스트용 에디터 버튼이 있다.

```text
Log Available
Log Random
Apply Selected Candidate
```

테스트 순서:

```text
1. Play Mode에 진입한다.
2. SkillTraitUpgradeManager 오브젝트를 선택한다.
3. Log Random을 누른다.
4. 표시된 candidate 버튼 중 하나를 선택한다.
5. Apply Selected Candidate를 누른다.
6. RuntimeManager 값과 발사체 동작을 확인한다.
```

## 자주 하는 실수

### 후보가 나오지 않는 경우

확인할 것:

- SkillTraitState에 skillId가 등록되어 있는가?
- 해당 traitId의 TraitLevel 항목이 있는가?
- RuntimeManager의 skillId와 SkillTraitState의 skillId가 같은가?
- RuntimeManager가 Skill Runtime Manager Components에 등록되어 있는가?
- 현재 레벨 + 1에 해당하는 trait effect SO가 있는가?
- requirements를 만족하고 있는가?

### 특성은 적용됐는데 발사체가 변하지 않는 경우

확인할 것:

- ApplyTraitEffect()에서 effect 값을 런타임 변수에 누적하고 있는가?
- Fire()에서 최종 계산 값을 사용하고 있는가?
- RuntimeData에 최종 계산 값이 들어가는가?
- 발사체 Initialize()가 RuntimeData 값을 읽고 있는가?

### 총알이 생성되지 않는 경우

확인할 것:

- RuntimeManager에 발사체 prefab이 연결되어 있는가?
- 발사체 prefab에 올바른 발사체 스크립트가 붙어 있는가?
- BulletsPolling 참조가 연결되어 있는가?
- muzzle 방향이 올바른가?
- targetLayers에 적 레이어가 포함되어 있는가?

### 중복 발사되는 경우

이전 SkillController가 켜져 있으면 새 RuntimeManager와 동시에 발사할 수 있다.

새 RuntimeManager를 테스트할 때는 이전 컨트롤러를 비활성화한다.

## 네이밍 규칙

권장 이름:

```text
<SkillName>RuntimeManager
<SkillName>TraitLevelEffectSO
<SkillName>TraitDatabase
<SkillName>RuntimeData
<SkillName>SpawnContext
<SkillName>
```

예시:

```text
NormalBulletRuntimeManager
NormalBulletTraitLevelEffectSO
NormalBulletTraitDatabase
NormalBulletRuntimeData
NormalBulletSpawnContext
NormalBullet
```

## 설계 원칙

- SkillTraitUpgradeManager는 스킬 내부 구현을 몰라야 한다.
- RuntimeManager는 쿨타임, Fire(), 런타임 스탯 변경을 책임진다.
- Trait effect SO는 데이터만 가진다.
- TraitDatabase는 노드 검색과 선행 조건 검사만 담당한다.
- 발사체 스크립트는 이동과 피격 동작을 담당한다.
- 최종 데미지 계산은 DamageCalculator가 담당한다.
- RuntimeManager 안에서 최종 데미지를 직접 계산하지 않는다.
- Initialize() 파라미터가 길어질 경우 SpawnContext를 사용한다.
