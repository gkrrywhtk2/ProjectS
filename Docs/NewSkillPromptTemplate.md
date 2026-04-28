# 신규 스킬 추가 요청 프롬프트 템플릿

아래 내용을 새 스킬을 만들 때 그대로 복사해서 사용한다.

```text
새로운 스킬을 기존 Skill RuntimeManager 구조에 맞춰 추가해줘.

프로젝트 구조 요약:
- 각 스킬은 독립 RuntimeManager를 가진다.
- RuntimeManager는 MonoBehaviour이며 ISkillRuntimeManager를 구현한다.
- SkillManager는 현재 캐릭터가 가진 스킬 슬롯을 관리한다.
- SkillTraitUpgradeManager는 SkillManager에서 unlocked skill runtime manager를 조회해서 업그레이드 후보를 만든다.
- BulletsPolling은 각 발사체 타입별 Spawn/Release 메서드를 가진다.
- DamageCalculator.Build(heroFinalStatus, ownerRoot, attackCoefficient, canCritical, attackPowerMultiplier)를 통해 데미지를 만든다.
- 발사체는 SpawnContext와 RuntimeData를 통해 초기화한다.
- 풀링 오브젝트는 Initialize 때 이전 상태를 완전히 복구해야 한다.

새 스킬 정보:
- skillId: [숫자]
- skillName: [이름]
- 동작 설명: [예: 발사 후 몬스터를 추적한다 / 화면 끝에서 튕긴다 / 범위 피해를 준다]
- 필요한 기본 스탯:
  - [예: attackCoefficient, cooldown, fireCount, projectileSpeed, projectileLifeTime]
- 특성 업그레이드:
  - trait 0: [예: 공격력 증가]
  - trait 1: [예: 발사 개수 증가]
  - trait 2: [예: 지속시간 증가]
  - trait 3: [선택]
- 충돌/타겟 규칙:
  - [예: Monster 레이어만 공격, Wall 무시, 화면 가장자리 반사]
- 비주얼/종료 연출:
  - [예: lifetime 종료 시 스크립트로 scale 축소 후 풀 반환]

구현 요구사항:
1. Assets/Scripts/Skill/[SkillName]/ 폴더에 스크립트를 추가/수정한다.
2. 다음 구조를 만든다:
   - [SkillName].cs
   - [SkillName]RuntimeManager.cs
   - [SkillName]RuntimeData.cs
   - [SkillName]SpawnContext.cs
   - [SkillName]TraitLevelEffectSO.cs
   - [SkillName]TraitDatabase.cs
   - 필요한 경우 [SkillName]VisualModule.cs
3. [SkillName]RuntimeManager는 ISkillRuntimeManager를 구현한다:
   - int SkillId
   - bool IsActive
   - void SetActive(bool isActive)
   - bool CanUpgradeTrait(SkillTraitState state, int traitId, int nextLevel)
   - void ApplyTraitEffect(int traitId, int level)
4. RuntimeManager는 isActive가 true일 때만 Update에서 자동 발사/동작한다.
5. TraitDatabase는 SO 목록에서 traitId + level로 Effect를 찾고, requirement를 검사한다.
6. TraitLevelEffectSO는 TraitPresentationData, traitId, level, requirements, 업그레이드 수치를 가진다.
7. BulletsPolling에 해당 발사체 타입의 Spawn/Release 풀링 메서드를 추가한다.
8. 발사체 Initialize에서는 풀에서 재사용될 때 남을 수 있는 모든 상태를 초기화한다:
   - position, direction, speed, lifetime, damageContext, ownerRoot, targetLayers
   - collider enabled/isTrigger
   - Rigidbody velocity/angularVelocity/simulated
   - visual scale/effect 상태
   - 종료 중 플래그
9. Monster만 공격해야 하는 스킬은 LayerMask targetLayers를 사용하고, 필요한 경우 ProjectSettings의 Monster 레이어와 MonsterSpawner의 layer 적용 구조를 따른다.
10. 구현 후 dotnet build Assembly-CSharp.csproj --no-restore 로 컴파일 확인한다.

주의사항:
- 기존 NormalBullet, DiscoBall 패턴을 참고한다.
- RuntimeManager가 스킬의 데이터와 런타임 변수를 소유한다.
- BulletData, BulletManager, SkillTraitManager 같은 레거시 구조에 의존하지 않는다.
- 풀링 오브젝트는 SetActive(true)만 믿지 말고 명시적으로 초기화한다.
- Animator로 scale을 건드리는 연출은 풀링 초기화와 충돌할 수 있으니, 단순 축소/사라짐은 VisualModule 스크립트 트윈을 우선 사용한다.
```
