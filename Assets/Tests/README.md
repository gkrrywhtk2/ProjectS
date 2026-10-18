# 회귀 테스트 실행 방법

이 프로젝트의 게임 코드는 아직 Unity의 기본 `Assembly-CSharp`에 컴파일된다. 따라서 별도 test asmdef에서 게임 로직을 직접 참조할 수 없다. 테스트는 `UNITY_INCLUDE_TESTS`일 때만 기본 어셈블리에 포함되도록 작성했다.

Unity Test Runner에서 EditMode 테스트를 실행하기 전에 메뉴의 **Enable tests for all assemblies**(Unity 버전에 따라 **Enable playmode tests for all assemblies**)를 켠다. 이 설정이 켜지면 기본 어셈블리에 들어 있는 테스트가 검색된다.

- EditMode: JSON fixture 역직렬화·해시, DTO 기본값, 영웅 구매/강화, 룬 장착·해제·합성·판매, 스테이지 클리어/상자 수령, 상자 강화의 성공·실패 규칙, 8개 Local/Mock async store round-trip 및 Coordinator 재시도
- 통합: ShopBox, 스테이지 보상 상자, 일일 특가가 `ResultRewardGrantService`를 통해 실제 wallet 값을 변경하고 중복 지급하지 않는지 확인. 현재 기본 `Assembly-CSharp` 구조에서는 `UnityTest` 코루틴 참조를 넣을 수 없으므로, 동일한 런타임 경로를 빈 GameObject에서 실행하는 표준 NUnit 통합 테스트로 둔다. 완전한 PlayMode 코루틴 테스트는 런타임 asmdef 분리(1단계) 후 전환한다.

테스트는 `Docs/BackendFixtures/PlayerData/v1`만 읽으며, 현재 에디터 저장 파일인 `Docs/*.json`은 수정하지 않는다.

`PlayMode/BossStageEntryViewPlayModeTests.cs`는 Play Mode에서 실행한다. 비활성 보스 화면의 첫 열기·재진입, 편집용 화면의 초기 숨김, 부모 메뉴가 늦게 활성화되는 경우를 실제 `Awake` 호출로 검사한다. EditMode에서는 이 테스트를 건너뛴다.

`PlayMode/BossStageEntryMotionPlayModeTests.cs`는 게임 시간이 정지한 상태의 모션·진입 효과 재생, 진입 도중 닫았을 때 UI와 원본 그림 복원, 재진입 시 레이어 재사용, 반복 경계의 연속성, 파괴 시 소유 Tween 종료를 검사한다. 효과가 메뉴 입력을 가로채지 않는지도 확인한다. 기본 어셈블리의 참조 구조에 맞춰 `[Test]`를 사용하며, 실제 생성된 Tween에 scaled delta 0과 unscaled delta를 전달하는 `ManualUpdate`로 시간을 진행한다. `UnityTest` 코루틴이나 추가 TestRunner 참조가 필요하지 않다. Play Mode에서 실행하고 EditMode에서는 건너뛴다.

`PlayMode/StageLoadoutEntrancePlayModeTests.cs`는 일반 스테이지 하단 패널에 CanvasGroup이 없는 첫 진입, 일시정지 중 등장 모션, 중도 닫기·재진입 시 기존 상태 복원과 컴포넌트 재사용, 닫힌 동안 제거된 CanvasGroup의 재생성을 검사한다. Unity의 null 판정을 우회하는 `??` 사용으로 첫 진입이 실패하지 않도록 회귀 검증한다. 위와 같은 NUnit·ManualUpdate 방식으로 Play Mode에서 실행한다.

`Editor/BossRankingCacheTests.cs`는 시작 로딩의 보스 캐시 수신 시각 보존, 60초 만료·시즌 마감, 계정·환경 분리, 늦게 도착한 이전 응답 거부와 캐시 초기화를 검사한다.

## Backend boundary tests

- `Editor/RemotePlayerBootstrapTests.cs` verifies the local-cache comparison rules and deterministic SigV4 request metadata without calling AWS.
- `Editor/BackendStartupGateTests.cs` verifies the fail-closed release policy and that `BackendStartup` is the first build scene before `Main`.
- `Editor/RemoteUserProfileProjectionTests.cs` verifies the limited legacy profile projection, cache merge boundaries, migration marker, and stable Profile command outbox ID without calling AWS.
