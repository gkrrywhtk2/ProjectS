# 회귀 테스트 실행 방법

이 프로젝트의 게임 코드는 아직 Unity의 기본 `Assembly-CSharp`에 컴파일된다. 따라서 별도 test asmdef에서 게임 로직을 직접 참조할 수 없다. 테스트는 `UNITY_INCLUDE_TESTS`일 때만 기본 어셈블리에 포함되도록 작성했다.

Unity Test Runner에서 EditMode 테스트를 실행하기 전에 메뉴의 **Enable tests for all assemblies**(Unity 버전에 따라 **Enable playmode tests for all assemblies**)를 켠다. 이 설정이 켜지면 기본 어셈블리에 들어 있는 테스트가 검색된다.

- EditMode: JSON fixture 역직렬화·해시, DTO 기본값, 영웅 구매/강화, 룬 장착·해제·합성·판매, 스테이지 클리어/상자 수령, 상자 강화의 성공·실패 규칙, 8개 Local/Mock async store round-trip 및 Coordinator 재시도
- 통합: ShopBox, 스테이지 보상 상자, 일일 특가가 `ResultRewardGrantService`를 통해 실제 wallet 값을 변경하고 중복 지급하지 않는지 확인. 현재 기본 `Assembly-CSharp` 구조에서는 `UnityTest` 코루틴 참조를 넣을 수 없으므로, 동일한 런타임 경로를 빈 GameObject에서 실행하는 표준 NUnit 통합 테스트로 둔다. 완전한 PlayMode 코루틴 테스트는 런타임 asmdef 분리(1단계) 후 전환한다.

테스트는 `Docs/BackendFixtures/PlayerData/v1`만 읽으며, 현재 에디터 저장 파일인 `Docs/*.json`은 수정하지 않는다.

## Backend boundary tests

- `Editor/RemotePlayerBootstrapTests.cs` verifies the local-cache comparison rules and deterministic SigV4 request metadata without calling AWS.
- `Editor/BackendStartupGateTests.cs` verifies the fail-closed release policy and that `BackendStartup` is the first build scene before `Main`.
- `Editor/RemoteUserProfileProjectionTests.cs` verifies the limited legacy profile projection, cache merge boundaries, migration marker, and stable Profile command outbox ID without calling AWS.
