# 회귀 테스트 실행 방법

이 프로젝트의 게임 코드는 아직 Unity의 기본 `Assembly-CSharp`에 컴파일된다. 따라서 별도 test asmdef에서 게임 로직을 직접 참조할 수 없다. 테스트는 `UNITY_INCLUDE_TESTS`일 때만 기본 어셈블리에 포함되도록 작성했다.

Unity Test Runner에서 EditMode 테스트를 실행하기 전에 메뉴의 **Enable tests for all assemblies**(Unity 버전에 따라 **Enable playmode tests for all assemblies**)를 켠다. 이 설정이 켜지면 기본 어셈블리에 들어 있는 테스트가 검색된다.

- EditMode: JSON fixture 역직렬화·해시, DTO 기본값, 영웅 구매/강화, 룬 장착·해제·합성·판매, 스테이지 클리어/상자 수령, 상자 강화의 성공·실패 규칙, 8개 Local/Mock async store round-trip 및 Coordinator 재시도
- 통합: ShopBox, 스테이지 보상 상자, 일일 특가가 `ResultRewardGrantService`를 통해 실제 wallet 값을 변경하고 중복 지급하지 않는지 확인. 현재 기본 `Assembly-CSharp` 구조에서는 `UnityTest` 코루틴 참조를 넣을 수 없으므로, 동일한 런타임 경로를 빈 GameObject에서 실행하는 표준 NUnit 통합 테스트로 둔다. 완전한 PlayMode 코루틴 테스트는 런타임 asmdef 분리(1단계) 후 전환한다.

테스트는 `Docs/BackendFixtures/PlayerData/v1`만 읽으며, 현재 에디터 저장 파일인 `Docs/*.json`은 수정하지 않는다.

`PlayMode/BackendStartupLoadingPlayModeTests.cs`는 시작 화면의 회전·진행률 보간, 준비 전 99% 상한,
실패 후 정지·재시도, Main 초기화 완료 신호 이후 100% 유지와 페이드·입력 해제를 검사한다.
접속 국가가 KR인 경우의 한국 로고, 그 외·미확인 국가의 영어 로고, 언어와 무관한 국가 우선
판정 및 재접속 전 로고 초기화도 포함한다.
비활성 매니저와 가짜 완료 신호를 사용해 실제 인증·저장 요청을 보내지 않는다. 표준 NUnit
테스트를 Play Mode에서 실행하며 EditMode에서는 건너뛴다. 실제 프레임에서 timeScale 0을
유지한 채 회전과 페이드가 진행하는지도 별도로 확인한다.

`PlayMode/BossStageEntryViewPlayModeTests.cs`는 Play Mode에서 실행한다. 비활성 보스 화면의 첫 열기·재진입, 편집용 화면의 초기 숨김, 부모 메뉴가 늦게 활성화되는 경우를 실제 `Awake` 호출로 검사한다. EditMode에서는 이 테스트를 건너뛴다.

`PlayMode/BossStageEntryMotionPlayModeTests.cs`는 게임 시간이 정지한 상태의 모션·진입 효과 재생, 진입 도중 닫았을 때 UI와 원본 그림 복원, 재진입 시 레이어 재사용, 반복 경계의 연속성, 파괴 시 소유 Tween 종료를 검사한다. 효과가 메뉴 입력을 가로채지 않는지도 확인한다. 기본 어셈블리의 참조 구조에 맞춰 `[Test]`를 사용하며, 실제 생성된 Tween에 scaled delta 0과 unscaled delta를 전달하는 `ManualUpdate`로 시간을 진행한다. `UnityTest` 코루틴이나 추가 TestRunner 참조가 필요하지 않다. Play Mode에서 실행하고 EditMode에서는 건너뛴다.

`PlayMode/StageLoadoutEntrancePlayModeTests.cs`는 일반 스테이지 하단 패널에 CanvasGroup이 없는 첫 진입, 일시정지 중 등장 모션, 중도 닫기·재진입 시 기존 상태 복원과 컴포넌트 재사용, 닫힌 동안 제거된 CanvasGroup의 재생성을 검사한다. Unity의 null 판정을 우회하는 `??` 사용으로 첫 진입이 실패하지 않도록 회귀 검증한다. 위와 같은 NUnit·ManualUpdate 방식으로 Play Mode에서 실행한다.

`Editor/BossRankingCacheTests.cs`는 시작 로딩의 보스 캐시 수신 시각 보존, 60초 만료·시즌 마감, 계정·환경 분리, 늦게 도착한 이전 응답 거부와 캐시 초기화를 검사한다.

`Editor/HeroInGameLevelBossTests.cs`는 실제 스킬 선택 적용을 사용해 시작 레벨업 3회, 연속 선택의 일시정지 유지, 보스 경험치의 소수·초과분·분할 입력 보존, 최대 Lv20, 취소·초기화·종료를 검사한다. 런타임 테스트 협력 객체는 `Support/BossLevelTestSkillRuntime.cs`에 둬 Editor 전용 어셈블리의 MonoBehaviour 부착 제한을 피한다.

`Editor/BossMonsterSpawnTests.cs`는 시즌 보스와 정확히 일치하는 세션에서만 일반 스폰을 막는지, 빈 일정에서도 300초 종료와 재개가 가능한지, 보스가 중복 생성되지 않는지 검사한다. `Editor/BossRunSessionTests.cs`에는 준비 상태의 로비 비활성화, 실행권, 피해량 경험치, 일시정지·종료, 점수 상한 이후 경험치를 포함한다.

`Editor/BossColliderOverrideTests.cs`는 보스 생성 시 전용 Capsule Collider 크기·오프셋 적용과 외형 크기 보존, 전용 설정 해제, 보스에서 일반 몬스터로 풀링 재사용할 때 원래 콜라이더 복원을 검사한다.

`Editor/BossDurationCompletionTests.cs`는 비활성 레거시 타이머가 있어도 HUD와 종료 판정이 같은 시계를 사용하는지, HUD가 처음부터 비활성인 경우 같은 오브젝트의 시계를 찾는지 검사한다. 180초에서 실제 ResultManager의 VICTORY 표시·승리 효과·보스 세션 종료가 한 번 처리되는지와 Main 씬의 HUD·종료·시작 초기화 시계 연결도 확인한다.

`Editor/SeasonBossHudTests.cs`는 기존 TOP_Slider의 제목·레벨·경험치, 시즌 보스의 3분 카운트다운과 일반 스테이지 경과 시간, 준비·전투·종료 점수와 일반 스테이지 복원, 실제 한·영·일 Smart String 및 긴 점수 표시를 검사한다. 씬에 배치한 점수 행의 디자인 수정값이 보존되는지와 `GameTimeManager`가 같은 시간 레이블을 덮어쓰지 않는지도 포함한다. `Editor/SeasonBossHudInstallerTests.cs`는 누락된 행 설치와 기존 행의 디자인을 보존하는 재연결을 검사한다.

`Editor/BossCombatPreparationTests.cs`는 실제 setup·영웅·스킬·선택·초기화·시계를 메모리 저장소와 연결한다. 진입 시 한 번의 로딩에서 실행권을 요청하고 로딩 종료 후 초기 선택 3회를 여는지, 선택 뒤 추가 요청 없이 전투가 시작되는지 검사한다. 실제 로비 컨트롤러 비활성화, 선택 효과 보존, 취소 뒤 재도전, 실행권 대기 중 로비 복귀와 늦은 응답 차단, 선택 후 로컬 검증 실패 시 복귀도 포함한다. 비동기 continuation은 테스트의 Unity 스레드에서 실행한다.

`Editor/BossPreparedRunTicketTests.cs`는 선택 중 같은 계정·환경·시즌의 자동 조회가 준비된 실행권을 보존하는지 검사한다. 90초 이상 선택해도 추가 요청 없이 입장할 수 있는지, 계정·시즌·콘텐츠 변경과 시즌 마감이 입장을 막는지, 실행권이 한 번만 소비되는지 확인한다. 실제 서버 요청이나 현재 유저의 저장 파일은 사용하지 않는다.

`Editor/BossRankingIdentityTests.cs`는 실제 랭킹 행·UserIcon 프리팹을 사용한다. 언어와 무관한 국가 국기, 국가 미확인 시 숨김, 설정한 상자 프로필과 기본 아이콘 복원, 캐시보다 최신인 본인 프로필, 아이콘 비율·클릭 통과, 서버가 관리하는 국가의 로컬 캐시 반영을 검사한다. 인증 요청이나 현재 유저 저장 파일은 사용하지 않는다.

`Editor/PlayerPublicProfileTests.cs`는 공개 프로필 프리팹·에셋 연결, 타인 아이콘·국가·플레이어/영웅 레벨, 서버 룬 수치와 로컬 에셋 불변성, 슬롯 상태·효과 합산·배율·스킬 구분, 랭킹 행 재바인딩·드래그 제외를 검사한다. `Editor/PlayerPublicProfileClientTests.cs`는 주입된 조회 경계와 시계로 30초 캐시, 요청 병합·취소, 계정 전환, 저장 도중 완료된 응답의 캐시 무효화, 잘못된 대상 거부와 실패 시 이전 캐시 보존을 검사한다.

공개 프로필의 캐릭터 비율은 `Image.OnPopulateMesh`가 생성한 실제 정점 경계로 8종 영웅 모두를 확인한다. `Editor/PlayerPublicProfileLocalizationTests.cs`는 실제 String Table과 `LocalizedFontManager`를 사용해 한·영·일 번역, 언어 변경 후 기존 폰트 매핑 복원, 오류·저장 대기 상태 보존, 48개 번역 키의 언어별 누락을 검사한다. `Main`의 Sen 및 기존 룬 상세 폰트 매핑을 테스트 루트에 구성하고, 종료 시 선택 언어와 테이블 공급자를 복원한다. 룬 상세에도 서버 수치·번역·폰트가 유지되는지 검사한다.

`PlayMode/PlayerPublicProfileLifecyclePlayModeTests.cs`는 Resources의 실제 팝업 프리팹을 생성해 `Awake`/`OnEnable`에서 연결한 룬 상세·닫기 버튼, 닫은 뒤 재열기, 프로필 그림의 클릭 통과를 검사한다. 표준 NUnit `[Test]`만 사용하며 Play Mode에서 실행하고 EditMode에서는 건너뛴다. 서버나 현재 유저의 저장 파일은 사용하지 않는다.

`Editor/BossRecordLoadoutTests.cs`는 시작 시 영웅과 종료 시 활성 스킬·실제 강화 횟수의 캡처, 종료 이벤트 전 동결, 리셋·누락 데이터, 반환값과 큐의 깊은 복사, 구버전 점수 요청의 4필드 유지, 전송 실패 후 같은 구성 재시도를 검사한다. 현재 유저 파일과 AWS는 사용하지 않는다.

`Editor/PlayerPublicProfileRecordSkillsTests.cs`는 실제 팝업 프리팹과 기존 인게임 스킬 슬롯 그림을 사용한다. 기록 당시 영웅과 최신 저장 영웅·룬의 분리, 스킬 5개와 Lv.0, 과거 기록의 정보 없음, 알 수 없는 스킬, 언어 변경, 동일 유저의 다른 기록, 클릭 후 원본 데이터 변경으로부터의 보존을 검사한다. 게임플레이용 슬롯 컨트롤러나 쿨타임 UI가 포함되지 않는지도 확인한다.

룬 상세는 기존 `RuneInfo_Inven`의 실제 에셋·폰트를 사용하고 장착/판매 컨트롤러가 없는지 검사한다. `RuneInfo_HeroDetail`이 서버 수치로 표시한 뒤 다시 그려도 로컬 수치로 바뀌지 않으며, 일반 인벤토리의 `Refresh(RuneData)` 동작은 유지되는지 확인한다. 상세의 닫기/바깥 영역은 프로필을 유지하고, 프로필 닫기 후 재열기에는 이전 상세가 남지 않아야 한다.

## Backend boundary tests

- `Editor/RemotePlayerBootstrapTests.cs` verifies the local-cache comparison rules and deterministic SigV4 request metadata without calling AWS.
- `Editor/BackendStartupGateTests.cs` verifies the fail-closed release policy and that `BackendStartup` is the first build scene before `Main`.
- `Editor/RemoteUserProfileProjectionTests.cs` verifies the limited legacy profile projection, cache merge boundaries, migration marker, and stable Profile command outbox ID without calling AWS.
