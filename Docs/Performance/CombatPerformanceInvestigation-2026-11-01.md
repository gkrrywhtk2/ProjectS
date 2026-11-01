# ProjectS 전투 프레임 저하 원인 분석과 최적화 제안

작성일: 2026년 11월 1일 · 기준 커밋: `e3eff621a` · Unity `6000.3.13f1`, URP `17.3.0`

후속 적용: 아래 내용은 조사 당시 소스의 기록이다. 3번 처치 퀘스트 저장 항목의 구현과 검증은 [처치 퀘스트 저장 최적화 적용 기록](/Users/kimseungki/Unity/ProjectS/Docs/Performance/DailyQuestPersistenceOptimization-2026-11-01.md)에 별도로 남겼다.

2번 전투 숫자 스타일은 이후 사용자 지시에 따라 언어 독립 표현으로 분리했고, 5번의 풀 검색·애니메이터 중복 초기화도 함께 정리했다. 현재 구현과 검증은 [데미지 숫자 리팩터링 기록](/Users/kimseungki/Unity/ProjectS/Docs/Performance/DamageTextRefactor/ImplementationReport.md)을 따른다.

전투에서 우선 확인할 문제는 **피격 이펙트마다 몬스터 전체 정렬을 반복하는 구조**, **최근 전투 숫자에 추가된 스타일 재적용 비용**, **처치 퀘스트의 동기 저장**, **플라즈마 장판의 반복 검색과 메모리 할당**이다. 몬스터 수와 타격 수가 늘수록 부담이 커지는 호출 경로를 실제 코드에서 확인했다.

사용자는 Unity 에디터 Play 모드와 iOS 실행 환경 모두에서 프레임 저하를 확인했다. 따라서 두 환경에 공통인 전투 처리부터 조사해야 한다. 다만 아래 우선순위는 소스와 씬·프리팹 참조에 근거한 조사 순서다. **전투 Profiler 캡처와 iOS 기기 측정은 이번 조사에서 수집하지 않았으므로, 각 항목의 실제 소요 시간과 FPS 기여율, CPU/GPU 중 최종 병목은 아직 확정하지 않았다.** 개선율이나 회복 FPS를 임의로 제시하지 않는다.

## 조사 범위와 판단 기준

`Main.unity`의 몬스터 생성기, 데미지 숫자 풀, 이펙트 풀 연결을 확인하고 몬스터 피격·사망, 스킬 충돌·장판, 렌더 순서, 전투 숫자, 퀘스트 저장 경로를 추적했다. 최근 커밋과 직전 버전의 차이도 비교했다. 아래에서 “확인”은 코드의 동작을 확인했다는 뜻이며, 해당 동작이 현재 프레임 시간을 얼마나 차지하는지는 별도 측정 대상이다.

게임은 [GameManager.cs](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/GameManager.cs:22)에서 VSync를 끄고 60 FPS를 요청한다. 코드상 목표는 60 FPS이므로 제한값 변경보다 전투 작업 시간을 먼저 점검해야 한다. 60 FPS의 프레임 예산은 약 16.67 ms이며, 실제 달성 여부는 CPU와 GPU를 각각 측정해야 한다. [Unity 프로파일링 지침](https://unity.com/how-to/best-practices-for-profiling-game-performance)

## 우선순위

| 순서 | 확인된 문제 | 부담이 커지는 조건 | 우선 조치 |
| --- | --- | --- | --- |
| 1 | 피격 이펙트가 몬스터 전체 정렬을 매번 강제 실행 | 몬스터와 피격 이펙트가 동시에 많음 | 전체 정렬을 프레임당 한 번으로 통합 |
| 2 | 전투 숫자를 풀에서 꺼낼 때 전체 스타일 복원·적용과 객체 할당 | 초당 타격 수 증가, 모든 언어 | 동일한 스타일의 반복 적용을 생략 |
| 3 | 미완료 처치 퀘스트 진행마다 JSON 직렬화와 동기 저장 | 일반 전투에서 해당 퀘스트를 진행하며 대량 처치 | 메모리 반영과 디스크 저장을 분리 |
| 4 | 플라즈마 장판마다 매 프레임 배열·리스트 생성과 중복 대상 검색 | Ball Lightning의 플라즈마 특성 활성화 | 재사용 버퍼와 단일 접촉 관리 방식 사용 |
| 5 | 데미지 숫자 애니메이터를 타격당 두 번 초기화하고 풀을 선형 검색 | 초당 타격 수와 동시 숫자 수 증가 | 초기화 한 번, 반환 큐, 표시량 관리 |
| 6 | 2D 충돌 레이어 조합을 모두 허용 | 몬스터·투사체·장판이 밀집, 2배속 | 전투 레이어 분리와 허용 조합 축소 |
| 7 | 신경독 보너스 타격마다 문자열 로그 출력 | CorruptionBall의 신경독 보너스 적용 | 기본 전투 경로에서 상세 로그 제거 |
| 8 | 사망 이펙트·적 탄환·플라즈마 장판에 생성·파괴가 남음 | 대량 처치, 원거리 몬스터, 장판 연속 생성 | 기존 풀 구조를 해당 오브젝트로 확장 |

1·2·5는 다수 타격 연출과 직접 연결된다. 3·4·7·8은 해당 기능이 실행되는 조건에서만 원인 후보가 된다. 6은 실제 접촉 수를 확인한 뒤 적용 범위를 결정한다.

## 1 피격 이펙트가 몬스터 전체 정렬을 반복한다

**가장 먼저 계측하고 수정할 구조다.** 수리검, 물대포, 디스코볼의 피격 이펙트와 FlameBurst의 소각 이펙트에서 아래 경로를 사용한다.

```text
PooledParticleEffect.LateUpdate
  → ImpactEffectUtility.ApplySortingAboveTarget
    → TryGetHighestTargetSortingOrder
      → MonsterSortingOrder.RefreshSortingOrder
        → MonsterSortingOrderManager.ApplyNow
          → 전체 몬스터 SortAndApply(force: true)
```

근거: [이펙트의 매 프레임 호출](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Bullets/PooledParticleEffect.cs:48), [대상 순서 조회 중 강제 갱신](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Bullets/ImpactEffectUtility.cs:128), [전역 정렬 호출](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Monster/MonsterSortingOrder.cs:39), [전체 정렬과 적용](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Monster/MonsterSortingOrderManager.cs:60).

이펙트 한 개가 자신의 순서를 확인할 때마다 모든 활성 몬스터를 다시 정렬한다. `force: true`이므로 순서가 같아도 SpriteRenderer에 값을 다시 쓴다. 이 과정에서 `CacheSpriteRenderers()`는 이름과 달리 매번 `GetComponentsInChildren<SpriteRenderer>(true)`로 배열을 만든다. 이펙트 렌더러 목록도 매 호출 새 배열로 얻는다.

이펙트가 처음 생성될 때도 중복이 있다. `ApplySortingAboveTarget(effect, damageable, collider)`가 한 번 적용한 뒤 `FollowSortingTarget()`에서 즉시 다시 적용한다. 매니저 자신의 `LateUpdate()` 정렬까지 별도로 실행한다.

활성 몬스터를 N, 유효한 추적 이펙트를 E라고 하면 이 경로의 정렬 비용은 대략 `O((1 + E) × N log N)`이며 신규 이펙트의 초기 정렬이 추가된다. **설명용 가정**으로 N=100, E=100이고 매니저가 등록된 대상들을 정상 추적한다면, 신규 생성이 없어도 프레임당 전체 정렬이 101번 발생할 수 있다. 이는 코드에서 계산한 호출 횟수이며 실제 플레이에서 관측한 개체 수나 성능 배율은 아니다.

해결 방법은 전체 정렬을 중앙 매니저에서 프레임당 한 번 수행하고, 이펙트가 그 결과를 읽게 하는 것이다. 정렬 단계 이후에 이펙트 순서 갱신 단계를 실행하도록 순서를 명시한다. 이펙트와 대상의 렌더러 참조를 캐시하고 계층 변경 때만 다시 수집한다. 정렬 비교 전에 각 몬스터의 깊이를 한 번 계산하면 비교마다 Bounds와 카메라 좌표를 다시 구하는 비용도 줄일 수 있다.

완료 조건은 이펙트 수가 늘어도 전체 정렬 횟수가 프레임당 한 번인 것이다. 생성·사망·풀 재사용, 몬스터의 앞뒤 교차, 첫 피격 프레임에서도 이펙트가 대상 뒤로 숨지 않는지 확인해야 한다.

## 2 최근 전투 숫자에 스타일 재적용 비용이 추가됐다

최근 하락과의 시간적 연관성을 먼저 확인할 항목이다. `e3eff621a` 직전의 `DamageFont_Root.prefab`은 `Numeric` 역할이었고, 당시 `UiTextStyle.Apply()`는 Numeric이면 즉시 반환했다. 현재는 `CombatNumeric` 역할로 바뀌었으며 스타일 적용 전체 경로가 실행된다. 다국어 정책을 적용한 변화 자체는 필요하지만, 고빈도 숫자 재사용에 맞는 비용 관리가 필요하다.

근거: [데미지 숫자 역할](/Users/kimseungki/Unity/ProjectS/Assets/Prefabs/UI/DamageFont_Root.prefab:278), [OnEnable에서 Apply 호출](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:237), [전체 상태 복원과 재적용](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:266).

데미지 숫자를 활성화할 때마다 작성 상태를 복원하고 폰트·머티리얼·크기·정렬 등의 프로필을 다시 적용한 뒤 `UpdateMeshPadding()`을 호출한다. 마지막 적용 상태를 저장하는 `TextState.Read()`도 매번 새 클래스 인스턴스를 만든다. 한국어는 `ReadLegacyPresentation()`에서도 새 객체를 만든다. 따라서 영어·일본어뿐 아니라 한국어 전투에서도 반복 비용이 발생한다.

해결 시에는 마지막 언어·역할·프로필 버전·레이아웃 설정이 동일한 재사용 객체의 전체 스타일 적용을 생략한다. 스타일을 다시 적용해야 할 때도 상태 객체를 재사용하도록 한다. 피해 값, 치명타 색상, 알파, 애니메이션은 전투 숫자의 소유 코드가 갱신하게 하고 스타일 캐시 무효화와 구분한다.

비활성 풀 안에서 언어가 바뀐 경우에는 다음 활성화 때 반드시 새 프로필을 적용해야 한다. 현재 적용 상태를 원본으로 저장하거나 Numeric 전체를 적용 대상에서 제외하는 방식으로 되돌려서는 안 된다. 한국어 완료본과 영어·일본어의 서체·굵기·외곽선을 유지하면서 재사용 비용만 줄여야 한다.

이 변경이 최근 FPS 하락의 주원인이라는 결론은 아직 내리지 않는다. 같은 전투 조건에서 이 경로의 할당량과 실행 시간을 분리 측정하면 최근 변경의 기여도를 확인할 수 있다.

## 3 처치 퀘스트 진행마다 동기 저장한다

일반 전투의 사망 처리에서 `DailyQuest_Root.ReportProgress()`를 호출한다. 오늘 선택된 퀘스트에 해당 처치 목표가 있고 아직 완료하지 않았다면, 진행도가 바뀔 때마다 `SaveCurrentState()`를 실행한다. 저장 구현은 `JsonUtility.ToJson()` → `PlayerPrefs.SetString()` → `PlayerPrefs.Save()`다.

근거: [사망 시 퀘스트 갱신](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Monster/Monster_Health.cs:456), [진행도 변경 시 저장](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/DailyQuest/DailyQuest_Root.cs:240), [실제 저장 구현](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/DailyQuest/DailyQuestStateStore.cs:72).

플레이 시간 목표에는 5초 저장 간격이 있지만 처치 목표에는 없다. 한 프레임에 여러 마리가 죽으면 여러 번 직렬화·저장을 요청할 수 있다. 해당 처치 퀘스트가 없거나 이미 완료됐다면 이 반복 저장은 발생하지 않는다. `LocalOnlyResult` 전투는 이 사망 퀘스트 보고를 생략한다. 따라서 **모든 스테이지의 상시 저하보다는 대량 처치 시 끊김을 설명하는 조건부 후보**다.

진행도는 즉시 메모리에 반영하되 디스크 저장을 중앙에서 합쳐 수행한다. 같은 프레임의 요청은 한 번으로 묶고 일반 진행은 짧은 주기로 저장한다. 퀘스트 완료·보상 수령·스테이지 종료·앱 일시정지 등 보존이 필요한 경계에서는 즉시 저장한다. 보상 수령 기록과 outbox의 보존 보장은 진행도 저장 최적화와 별도로 유지한다.

계측에서는 미완료 처치 퀘스트가 있는 전투와 없는 전투를 비교하고, 프레임별 저장 호출 횟수와 소요 시간을 기록한다. 수정 후 iOS 앱 백그라운드 전환·강제 종료에서 허용할 진행도 손실 범위도 검증한다.

## 4 플라즈마 장판이 매 프레임 검색 결과와 키 목록을 만든다

Ball Lightning의 처치 후 장판인 `PlazmaBall`은 `Update()`마다 `Physics2D.OverlapAreaAll()`을 호출한다. 대상이 남아 있으면 피해 타이머와 감속 타이머의 Dictionary 키를 각각 새 List로 복사한다. `OnTriggerEnter2D`·`OnTriggerStay2D`에서도 동일한 효과 적용 경로를 호출한다.

근거: [매 프레임 처리와 영역 검색](</Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillDatas/Ball Lightning/PlazmaBall.cs:32>), [새 키 목록 생성](</Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillDatas/Ball Lightning/PlazmaBall.cs:141>). Unity도 `OverlapAreaAll()`의 반환 배열이 메모리를 할당한다고 명시한다. [Unity API 문서](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/physics2d/overlapareaall)

타이머로 중복 피해는 제한하지만 물리 검색·컴포넌트 조회·할당 비용은 중복된다. 장판이 많을수록 이 부담이 누적된다. 두 키 목록은 타이머가 만료되어도 여기서 제거하지 않으므로 살아 있는 장판은 이전 접촉 대상까지 순회할 수 있다.

수정은 재사용 가능한 결과 버퍼를 받는 물리 API와 재사용 키 버퍼로 시작한다. 또는 접촉 집합과 다음 피해 시각을 관리하는 단일 방식으로 통합한다. 같은 Dictionary를 순회하면서 구조적으로 수정하지 않도록 제거 목록을 분리한다. 새 버퍼가 가득 찬 경우 확장하거나 포화를 감지해 대상 누락을 막는다.

검색 빈도를 줄일 때는 피해 간격·감속 갱신·빠르게 통과하는 적의 판정을 보존해야 한다. 다중 Collider, 비활성화된 적, 풀에서 같은 적 객체가 재사용되는 경우도 검사한다. 장판 특성을 사용하지 않은 전투의 저하를 이 항목으로 설명해서는 안 된다.

## 5 데미지 숫자의 애니메이터 초기화와 풀 검색이 중복된다

`DamageText.OnEnable()`과 `InitText()`가 모두 `ResetAnimationState()`를 호출한다. 이 함수는 `Animator.Rebind()`와 `Animator.Update(0f)`를 실행한다. 풀 재활성화 직후 `InitText()`를 호출하므로 일반적인 한 번의 숫자 표시에서 두 차례 수행된다.

근거: [숫자 바인딩](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Others/DamageText.cs:19), [재활성화](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Others/DamageText.cs:43), [애니메이터 초기화](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Others/DamageText.cs:72), [풀 검색](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Others/DamageTextPooling.cs:31).

풀은 요청마다 기존 목록 앞에서부터 비활성 객체를 찾는다. 동시 숫자가 많아지면 검색도 길어지고, 여유가 없으면 전투 중 `Instantiate()`로 확장한다. 피격 처리에서 `GetComponentInChildren<DamageText>()`도 다시 호출한다. 이 숫자는 Canvas 텍스트가 아닌 월드 `TextMeshPro`와 MeshRenderer를 사용하므로, Canvas 분리만으로 이 경로를 해결할 수는 없다.

초기화 책임을 한 곳으로 모아 타격당 한 번만 수행한다. 이후 가벼운 상태 재시작으로 `Rebind()`를 대체할 수 있는지 검증한다. 풀은 반환 큐와 캐시된 컴포넌트 참조를 사용하고 로딩 중 필요한 양을 준비한다. 최대 표시량을 관리할 경우 같은 대상의 짧은 시간 내 피해 숫자 합산 등 표시 규칙을 먼저 정한다. **피해 계산·치명타 판정·전투 기록을 생략해서 표시량을 줄여서는 안 된다.**

반복 재사용 후 숫자의 이동 방향, 위치, 크기, 알파와 치명타 색상이 이전 애니메이션 상태에 오염되지 않는 것이 완료 조건이다.

## 6 2D 충돌 레이어 조합이 모두 열려 있다

[Physics2DSettings.asset](/Users/kimseungki/Unity/ProjectS/ProjectSettings/Physics2DSettings.asset:56)의 Layer Collision Matrix는 전체 허용 값이다. `Monster`는 Layer 6, 다수 플레이어 투사체·장판은 Default Layer 0이다. 공통 몬스터 프리팹의 Collider와 Rigidbody에는 이 조합을 막는 제외 레이어가 설정되어 있지 않다.

스킬 코드가 콜백 안에서 `targetLayers`를 확인하는 것은 게임 판정을 필터링하는 단계다. 물리 엔진이 앞서 접촉 후보를 계산하고 불필요한 콜백을 전달하는 비용까지 없애지는 않는다. 실제 부담은 공간 밀집도와 Collider 조합에 따라 달라지므로 접촉 수와 Physics2D 시간을 함께 측정한다.

플레이어 탄환, 적 탄환, 몬스터, 공격 대상, 벽, 장판을 의미에 따라 분리하고 필요한 조합만 허용한다. 몬스터끼리 겹치며 이동해도 되는지는 현재 의도를 확인한 뒤 결정한다. 기존 LayerMask와 Raycast, 자식 Collider의 레이어까지 함께 이행해야 한다. 3D의 Sorting Layer와 물리 Layer는 별도 설정이다.

현재 고정 물리 간격은 약 0.02초이고 게임 배속에 2배속이 있다. 배속을 올리면 실제 시간당 물리 스텝과 타격량도 늘 수 있으므로 1배속과 2배속을 별도 비교한다. 고정 간격을 무작정 늘리거나 물리 멀티스레딩을 켜는 변경은 우선 해결책으로 잡지 않는다.

## 7 신경독 보너스 타격이 상세 로그를 남긴다

[CorruptionBall.cs](</Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillDatas/Sticky Corruption Ball/CorruptionBall.cs:227>)는 신경독 보너스가 적용된 피해 틱마다 보간 문자열을 만들고 `Debug.Log()`를 호출한다. 컴파일 조건이나 기본 비활성 디버그 옵션으로 감싸져 있지 않다. 해당 특성과 상태가 조합될 때 발생한다.

다중 대상·다중 구체·연속 틱에서 로그와 문자열 생성이 누적된다. 에디터 Console뿐 아니라 플레이어의 로그 경로도 확인해야 한다. 일반 전투에서는 상세 출력을 제거하고 필요할 때만 켜는 개발 옵션 또는 조건부 호출로 옮긴다. 로거 내부에서만 출력을 끄면 호출 전에 만드는 문자열 비용이 남을 수 있다. 피해 계산은 유지하고 신경독 조합에서 반복 로그가 사라지는지 확인한다.

## 8 일회성 오브젝트의 생성과 파괴가 남아 있다

몬스터와 여러 플레이어 투사체는 이미 재사용한다. 모든 오브젝트가 미풀링 상태인 것은 아니다. 남은 경로는 다음과 같다.

| 오브젝트 | 생성 경로 | 처리 방향 |
| --- | --- | --- |
| 몬스터 사망 이펙트 | [Monster_Health.SpawnDeathEffect](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Monster/Monster_Health.cs:587) | 종료를 감지해 반환하는 이펙트 풀로 통합 |
| 원거리 몬스터 탄환 | [MonsterAttack.FireMonsterBullet](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Monster/MonsterAttack.cs:115) | 적 탄환 풀 추가, 수명 만료·명중 시 반환 |
| 플라즈마 장판 | [BallLightning.TrySpawnPlazmaBall](</Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillDatas/Ball Lightning/BallLightning.cs:154>) | 장판 풀 추가, 수명 만료 시 상태를 정리하고 반환 |

기존 [BulletEffectPooling](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Bullets/BulletEffectPooling.cs:16)도 처음에는 프리팹당 한 개를 준비하고 부족하면 즉시 생성한다. 풀의 존재와 전투 중 생성이 없는 상태는 다르다. 실제 최대 동시 수와 메모리 예산에 맞춰 전투 진입 전에 예열한다. 최초 웨이브와 예열 후 반복 웨이브를 따로 비교해야 한다.

## 추가 측정 항목

### VFX의 GPU 부담

Tornado 프리팹에는 ParticleSystem 정의가 16개, `Plazma_Ball_Prefab`에는 4개 있다. 이는 프리팹 내부 구성 수이며 실행 중 활성 파티클 수가 아니다. 큰 투명 이펙트가 겹치면 픽셀을 반복해서 그리는 오버드로가 문제가 될 수 있지만, 구성 수나 파일 크기만으로 GPU 병목을 확정할 수 없다.

현재 URP 에셋은 Render Scale 1, HDR 지원 활성, SRP Batcher 활성이다. GPU 시간이 예산을 넘는다면 이펙트 표시만 끈 비교, 렌더 해상도를 낮춘 비교, Frame Debugger의 패스·재질·드로콜 조사를 수행한다. 충돌·피해 계산은 그대로 둬야 GPU 연출 비용을 분리할 수 있다. 확인된 원인에 따라 파티클 생성률·화면 점유 면적·중첩·트레일·셰이더를 조절한다. URP에 그림자 관련 필드가 있다는 이유만으로 2D 전투에서 그 패스가 실행된다고 단정하지 않는다.

### 낮은 순위의 CPU 정리

- `MonsterStatusEffectController.Update()`는 매 프레임 인스펙터용 상태 뷰를 재구성한다. 개발용 화면에서 필요할 때만 갱신하도록 분리할 수 있다. Snapshot과 DebugView는 struct이므로 `new` 문법만 보고 프레임당 클래스 할당이라고 판단하면 안 된다.
- `MonsterAttack`은 몬스터마다 매 프레임 공격 범위를 Raycast로 확인한다. 다수 몬스터에서 시간이 크면 범위 진입 관리나 검사 주기 분산을 검토한다.
- `MonsterVisual.PlayHitFlash()`는 타격마다 기존 코루틴을 멈추고 다시 시작한다. 종료 시각을 연장하는 방식으로 바꾸면 고빈도 타격의 코루틴 생성 부담을 줄일 수 있다.
- 자동 조준·생존 수 계산·몬스터 풀 획득은 자식 목록을 순회하며 컴포넌트를 조회한다. 실제 비용이 크면 활성 몬스터 레지스트리와 캐시 참조로 바꾼다.

공유 폰트 머티리얼은 이미 `(폰트, 역할, 언어, 표면)` 키로 캐시한다. 매 타격마다 새 Material을 만든다고 볼 근거는 없다. 로컬라이제이션 전체 화면 검색이 매 프레임 실행된다는 근거도 확인하지 못했다. 이번 최적화는 해당 구조를 불필요하게 교체하는 방향으로 진행하지 않는다.

## 실행 순서와 검증 계획

### 기준 전투 기록

에디터와 iOS에서 같은 스테이지·웨이브 구간·영웅·스킬·특성·언어·배속을 기록한다. 아직 특정 스테이지와 스킬 조합, iOS 기기 모델·OS·빌드 옵션은 전달되지 않았다. 재현 시 함께 확정한다. 가능한 경우 동일한 난수 시드와 입력을 사용하고, 결과가 다른 전투는 타격 수와 개체 수를 맞춰 비교한다.

실제 하락 구간을 포함한 전투를 최소 세 번 기록한다. 시작 직후의 로딩·셰이더 준비와 예열 후 전투를 구분하고, iOS는 짧은 실행과 여러 판 후 발열 상태도 구분한다. Simulator 성능은 iOS 기기 결과로 대신하지 않는다.

### 기록할 지표

| 분류 | 기록 내용 | 판별할 문제 |
| --- | --- | --- |
| 프레임 | 프레임 시간 P50·P95·P99, 33.3 ms 초과 프레임 수 | 지속 저하와 순간 끊김 구분 |
| CPU | Main Thread·Render Thread의 작업 시간과 대기, Physics2D·Animation·Particle 처리 | CPU 병목 위치와 GPU 대기 구분 |
| 메모리 | 프레임별 GC.Alloc, 수집 시점, 호출 스택 | 정렬·스타일·장판 할당 경로 |
| 반복 작업 | 전체 정렬·숫자 활성화·Rebind·PlayerPrefs 저장·생성 횟수 | 소스에서 확인한 반복의 실제 규모 |
| 전투 규모 | 활성 몬스터·투사체·피격 이펙트·숫자·장판·초당 타격 수 | 동일 조건 비교와 규모별 증가율 |
| GPU | GPU 프레임 시간, 드로콜·패스·파티클·투명 중첩 | VFX와 화면 해상도 비용 |

먼저 Deep Profile을 끈 상태에서 CPU Timeline을 수집하고 GC.Alloc 호출 스택을 사용한다. 일반 캡처에서 내부 함수가 구분되지 않으면 정렬·스타일·저장·장판 경로에 한정해 ProfilerMarker를 추가하는 진단 변경을 따로 준비한다. Deep Profile은 필요할 때 짧게 사용하고 그 수치를 일반 실행의 기준값으로 삼지 않는다. [Unity CPU Profiler 문서](https://docs.unity.com/en-us/engine/6000.3/manual/analysis/profiler/visualizing-data/cpu/introduction)

에디터는 원인 추적에 사용하고 최종 판단은 iOS 실기기 Development Build에서 호출 경로를 확인한 뒤 Release 구성에서도 검증한다. GPU 측정이 해당 기기·API에서 제공되지 않으면 Xcode의 지원 도구로 보완한다. CPU와 GPU 작업은 겹쳐 실행될 수 있으므로 두 시간을 단순 합산하지 않는다.

### 원인별 비교와 수정 단위

1. 정렬 경로만 고친 전후를 비교한다. 이펙트 증가와 전체 정렬 횟수가 분리되는지 확인한다.
2. 전투 숫자의 스타일 캐시를 적용하고 언어별 할당량을 비교한다. 이어서 애니메이터 초기화와 풀 검색을 별도 수정한다.
3. 미완료 처치 퀘스트가 있는 대량 처치에서 저장을 합친 전후를 비교한다.
4. 플라즈마 특성의 동일한 처치·장판 수에서 검색과 할당을 비교한다.
5. 신경독 상세 로그를 끈 비교, 물리 레이어 변경, 남은 생성·파괴의 풀링을 각각 측정한다.
6. GPU 병목이 남아 있으면 VFX 표시·해상도 비교 결과를 바탕으로 표현 비용을 줄인다.

모든 변경은 피해량·타격 횟수·스킬 발동 간격·상태이상 지속 시간·스폰 수·전투 결과가 유지되는지 함께 확인한다. 숫자와 UI 관련 변경은 한국어 회귀 결과와 영어·일본어 결과를 각각 남기며, 비활성 풀에서의 언어 변경과 언어 왕복을 포함한다.

### 완료 기준

전체 정렬은 이펙트 수와 무관하게 프레임당 한 번이어야 한다. 동일 프로필의 숫자 재사용과 장판 갱신에는 반복 상태 객체·키 목록 할당이 없어야 한다. 처치 저장은 같은 프레임에 중복 플러시하지 않고, 예열 후 목표 전투 규모에서 불필요한 생성·파괴가 없어야 한다.

60 FPS 기준으로 대표 전투의 P95 프레임 시간을 16.67 ms 이내로 관리하고 P99와 긴 끊김도 함께 비교하는 것을 검증 목표로 제안한다. 에디터와 iOS의 통과 결과는 별도로 남긴다. 실제 최저 사양 기기와 기준 전투가 확정되기 전에는 최적화 완료나 60 FPS 보장을 선언하지 않는다.

## 제출물과 변경 범위

이번 작업은 조사와 해결안 제출이다. 게임 코드·씬·프리팹·폰트 에셋을 수정하지 않았다. 작업 시작 전에 존재하던 `link.xml.meta`, `ProjectSBackendSettings.asset`, `ProjectSettings.asset`의 변경을 보존했다.

소스의 해시, 근거 위치, 최근 Numeric 경로의 전후 차이와 예시 계산은 [정적 조사 근거](/Users/kimseungki/Unity/ProjectS/Docs/Performance/CombatPerformanceSourceAudit-2026-11-01.json)에 기록한다. 이 파일의 호출 수 계산은 런타임 벤치마크 결과가 아니다.
