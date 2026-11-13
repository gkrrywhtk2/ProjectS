# 회귀 테스트 실행 방법

이 프로젝트의 게임 코드는 아직 Unity의 기본 `Assembly-CSharp`에 컴파일된다. 따라서 별도 test asmdef에서 게임 로직을 직접 참조할 수 없다. 테스트는 `UNITY_INCLUDE_TESTS`일 때만 기본 어셈블리에 포함되도록 작성했다.

Unity Test Runner에서 EditMode 테스트를 실행하기 전에 메뉴의 **Enable tests for all assemblies**(Unity 버전에 따라 **Enable playmode tests for all assemblies**)를 켠다. 이 설정이 켜지면 기본 어셈블리에 들어 있는 테스트가 검색된다.

- EditMode: JSON fixture 역직렬화·해시, DTO 기본값, 영웅 구매/강화, 룬 장착·해제·합성·판매, 스테이지 클리어/상자 수령, 상자 강화의 성공·실패 규칙, 8개 Local/Mock async store round-trip 및 Coordinator 재시도
- 통합: ShopBox, 스테이지 보상 상자, 일일 특가가 `ResultRewardGrantService`를 통해 실제 wallet 값을 변경하고 중복 지급하지 않는지 확인. 현재 기본 `Assembly-CSharp` 구조에서는 `UnityTest` 코루틴 참조를 넣을 수 없으므로, 동일한 런타임 경로를 빈 GameObject에서 실행하는 표준 NUnit 통합 테스트로 둔다. 완전한 PlayMode 코루틴 테스트는 런타임 asmdef 분리(1단계) 후 전환한다.

테스트는 `Docs/BackendFixtures/PlayerData/v1`만 읽으며, 현재 에디터 저장 파일인 `Docs/*.json`은 수정하지 않는다.

`Editor/PlayerAccountResetTests.cs`는 초기화 도중 통신 실패·재실행, 여러 페이지 삭제,
서버 완료 후 로컬 정리 실패, 잘못된 응답 거부, 현재 player에 한정된 캐시 삭제를 검사한다.
모든 삭제는 임시 디렉터리에서 실행한다. `PlayerAccountResetUITests.cs`는 취소 시 일시정지
복원, 확인 연타 방지, 완료 확인 후에만 재접속, 실패 후 재시도를 검사한다.
`PlayerAccountResetSceneTests.cs`는 실제 Main 씬을 열어 기존 팝업 복제본과 로비·전투 설정의
두 버튼, 로딩 순서, callback 연결을 검증한다. 실제 초기화 API나 PlayerPrefs 삭제는 실행하지 않는다.

`PlayMode/BackendStartupLoadingPlayModeTests.cs`는 시작 화면의 회전·진행률 보간, 준비 전 99% 상한,
실패 후 정지·재시도, Main의 초기 데이터 적용과 화면 준비를 마친 뒤 100% 유지 및 로컬라이즈된
탭 안내와 사용자 입력 대기를 검사한다.
준비 전·같은 프레임·중복 탭 차단, 대기의 실패·재시도·닫기·토큰 취소 수명, 한·영·일 문구도
포함한다. 초기화 지연·실패 및 Main의 별도 로딩 화면 표시 중에는 탭 안내가 나오지 않으며,
정상 준비 뒤 탭하면 추가 로딩이나 페이드 없이 즉시 시작 화면을 닫고 Main을 보여주는지 검사한다.
시작 화면을 닫은 뒤에도 별도 투명 가드가 기본 0.5초 동안 Main 입력을 차단하도록 예약되는지와
준비 전·취소·실패한 탭에는 이 가드를 만들지 않는지도 확인한다. 게임 시간이 정지해도 안내의
크기 확대·축소가 반복되고 대기 종료 시 크기와 애니메이션 위상이 초기화되는지도 확인한다.
접속 국가가 KR인 경우의 한국 로고, 그 외·미확인 국가의 영어 로고, 언어와 무관한 국가 우선
판정 및 재접속 전 로고 초기화도 포함한다.
비활성 매니저와 가짜 완료 신호를 사용해 실제 인증·저장 요청을 보내지 않는다. 표준 NUnit
테스트를 Play Mode에서 실행하며 EditMode에서는 건너뛴다. 실제 프레임에서 timeScale 0을
유지한 채 회전과 안내의 크기 확대·축소가 진행하는지도 별도로 확인한다.

`PlayMode/StartupInputGuardPlayModeTests.cs`는 Input System의 가상 마우스·터치로 투명 입력 가드,
누른 상태·손을 뗀 프레임·다중 터치·탐색 입력 및 차단 기한을 검사한다.
Input System 입력 백엔드가 필요하며, 실제 백엔드 요청이나 유저 저장 데이터는 사용하지 않는다.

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

## Localization 검증과 언어 계약

프로젝트 언어 정책의 원본은 `Assets/Resources/Localization/ProjectSLanguageCatalog.asset`이다.
각 항목은 canonical code, native name, Unity Locale GUID, Released/Development 상태,
명시적 fallback, alias, RTL 여부를 갖는다. 번역 원문은 기존 Unity String Table에 유지한다.
기본 언어는 Released 항목이어야 하며 alias 충돌·fallback 순환·존재하지 않는 Locale은 설정 오류다.
Locale을 Resources에 중복 포함하지 않도록 카탈로그는 Locale asset 자체 대신 GUID를 저장한다.

Unity 메뉴는 다음과 같다.

- `Tools/ProjectS/Localization/Validate All`: 현재 카탈로그와 전체 번역·참조를 검증하고 결과 창을 연다.
- `Tools/ProjectS/Localization/Open Validation Window`: 카탈로그 선택, 재검증, Error/Warning/Info 필터와 결과 위치 이동을 제공한다.
- `Tools/ProjectS/Localization/Select Language Catalog`: 언어 카탈로그를 선택한다.
- `Tools/ProjectS/Localization/Export Language Contract`: 지정한 JSON 경로로 공용 언어 계약을 내보낸다.
- 결과 창의 `Export Report JSON`: 현재 검증 결과를 사용자가 선택한 JSON 경로로 저장한다.

검증과 빌드 차단은 번역·씬·프리팹·Addressables 설정을 자동 보완하거나 저장하지 않는다.
보고서 저장과 계약 내보내기만 명시한 출력 파일에 쓴다. 결과는 실행 당시의 snapshot이므로
번역이나 참조를 수정한 뒤에는 다시 검증한다. 기존 번역 텍스트, Shared Data GUID,
signed 64-bit Entry ID를 재생성하지 않는다. 음수 Entry ID도 유효하며 숫자를 float/double로 변환하면 안 된다.

`ProjectSLocalizationValidator.Validate(catalog, includeReferences: true)`는 다음을 검사한다.

- 등록 컬렉션과 StringTable/SharedData asset을 함께 대조하여 누락·고아·중복 링크와 ID·키 충돌을 확인한다.
- Released 언어의 테이블·번역 누락이나 공백은 Error다. Development 후보의 번역 완성도 문제는 Warning으로 구분한다.
  후보도 유효한 카탈로그·Locale·fallback 구조가 필요하며, 다른 구조 오류까지 무시하는 상태가 아니다.
- Addressables의 Locale/Locale-code label, table address, Shared Data 등록, 빌드 그룹 포함과 lookup 설정을 확인한다.
- Smart/String.Format 형식과 언어별 인자 계약을 검사한다. 실제 화면의 문장 품질·길이·glyph 렌더링 검사는 별도로 수행한다.
- 정책이 정한 외부 패키지·보관 폴더를 제외한 `Assets` 아래 `.unity`, `.prefab`, `.asset`의
  Unity text YAML에서 LocalizedString의 table/entry 구조와 직렬화된 tableKey/key 참조를 읽는다.
  씬을 열거나 프리팹을 인스턴스화하지 않는다. 비 text asset과 부분 prefab override는 별도 진단으로 남긴다.

참조 범위와 예외는 `Assets/Editor/Localization/ProjectSLocalizationValidationPolicy.asset`에서 관리한다.
동적으로 값을 채우는 빈 참조는 asset GUID + component file ID + property path 및 실제 런타임 소유자의 사유를
정확히 지정한 예외만 인정한다. 이미 값이 있는 잘못된 참조를 예외로 숨기지 않는다.
사용하지 않는 예외도 진단한다. C#에서 조합하는 키, 런타임 할당, 상속된 prefab override의 최종 결합 상태는
이 정적 스캔만으로 보장할 수 없으므로 기능별 계약 테스트와 실제 Addressables/플레이어 smoke 검사가 필요하다.
검증기는 C# 문구를 추측하여 번역하거나 테이블로 자동 이관하지 않는다.

플레이어 빌드는 `ProjectSLocalizationBuildProcessor`의 callback order `-1500`에서 같은 전수 검증을 실행하며,
Error가 있으면 `BuildFailedException`으로 중단한다. Warning만 있는 보고서는 통과한다.
CI에서는 Unity가 열려 있지 않은 별도 checkout을 사용하여 다음 entry point를 호출한다.

```sh
"/Applications/Unity/Hub/Editor/6000.3.13f1/Unity.app/Contents/MacOS/Unity" \
  -batchmode -quit -projectPath "/path/to/ProjectS" \
  -executeMethod ProjectSLocalizationBuildProcessor.ValidateForCI \
  -localizationReport "/path/to/artifacts/localization-report.json" \
  -logFile "/path/to/artifacts/localization.log"
```

`-localizationReport`를 생략하면 프로젝트의 `Logs/LocalizationValidationReport.json`에 저장한다.
Unity가 종료할 때 지우는 `Temp` 폴더를 피하여 batch process가 끝난 뒤에도 기본 보고서를 보존한다.
옵션은 한 번만 사용하며 `.json` 경로를 지정한다. 검증 Error 또는 실행 실패는 batch process를 exit code 1로 끝낸다.
JSON에는 schema version, locale/collection/table/key/translation/reference 수, Error/Warning 수와
severity/code/message/assetPath/objectPath/line을 담는다. reference 수는 정적 스캐너가 찾은 참조 수이며
모든 동적 런타임 참조의 개수를 뜻하지 않는다. CI는 이 검증 뒤 EditMode 계약 테스트, 명시적인 Addressables 콘텐츠
빌드와 빌드된 카탈로그 로딩 검사를 실행한다. `UNITY_INCLUDE_TESTS`가 켜져 실제 테스트가 검색·실행되었는지도 확인한다.

`Editor/ProjectSLocalizationToolingTests.cs`는 Error 보고서의 빌드 차단과 비차단 진단 허용,
JSON 보고서 정렬·위치·카운트, CI 출력 경로 검사, 언어 계약의 결정적 출력과 후보/출시 목록 분리를 검사한다.
기존 PublicProfile·SeasonBossHud·시작 화면 번역 테스트도 함께 유지한다.

공용 언어 계약 JSON은 schemaVersion=1, defaultLanguageCode, releasedLanguageCodes,
developmentLanguageCodes와 languages 배열을 가진다. 언어별 code/nativeName/localeCode/state/
fallbackCode/aliases/rightToLeft를 기록하며 언어·alias를 정렬하고 timestamp를 넣지 않는다.
서버/TypeScript/Python 소비자는 허용 언어를 `releasedLanguageCodes`에서 읽어야 한다.
Development 항목이 languages에 있다는 이유로 서비스를 열면 안 된다. 계약 내보내기는 전체 번역 검증과
독립적으로 카탈로그 설정만 검사한다. 서버와 관리자 소비 경로는 아래 후속 구현을 사용하며 실제 배포는 별도다.
이번 도구는 새 언어 생성 마법사·CSV import·번역 테이블 재생성 기능을 제공하지 않는다.

### 네 번째 언어 출시 전 일반화 — 2026-11-07

`UiTypographyTheme.localeProfiles`가 언어별 폰트·역할 수치·색상·compact 한도를 소유한다.
`UiTextStyle.EditLocale(code)`는 새 코드의 보정을 영어와 분리한다. 출시 프로필 누락과 현재
지원하지 않는 RTL 출시 선언은 검증 Error다. 기존 한국어 직렬화 보정은 승인본 보존을 위해 유지한다.

고정 런타임 문구는 `RuntimeUI`, 튜토리얼은 기존 `Tutorial`, 시스템 문구는 `ButtomUI`에서 읽는다.
`ProjectSLocalization`은 선택 언어의 Culture와 Smart Strings를 사용하며 초기화 전에는 테이블에서
생성한 로컬 snapshot을 읽는다. `Generate Local Bootstrap Data` 메뉴로 snapshot을 갱신한다.
서버는 출시 언어 목록을 요구하지 않으며 이전 관리자 표시 자료는 별도 메뉴에서 관리한다. 빌드 검증은 오래된 로컬 자료와 명시적인 Runtime API의
문자열 키 누락을 차단한다. 동적 키·화면의 실제 콜백·조판은 별도 검사 대상이다.

`Editor/LocalizationGeneralizationTests.cs`는 다음 계약을 확인한다.

- 8개 프로필과 공유 머티리얼의 독립 선택, 새 보정과 영어/별칭의 구분, 출시 프로필 누락.
- 미지원 선택 언어의 표시 fallback, OS 문화권과 다른 숫자 포맷 및 Smart plural.
- 파생 자료의 원본 일치, Tutorial·TIP 문자 수집, 현재 세 언어 문구 보존.
- JsonUtility의 메시지 코드·수치·구형 메시지 필드 호환, 실제 우편 프리팹과 11개 출시 언어의 표시, Main 선택 행과 출시 목록의 정확한 일치.

`ProjectSTypographyFontBuilder`는 모든 출시 프로필과 등록 컬렉션의 Unicode scalar를 순회한다.
기존 TMP에 빠진 문자만 준비하며 GUID·폰트 굵기·fallback·기존 glyph와 화면 배치는 바꾸지 않는다.
추가 TMP 에셋이 필요하면 사용자 제작 절차를 따른다.

`Infrastructure/tests/test_localization_contract.py`는 8개 언어 계약의 서버 저장·메시지 출력·우편,
구형 서비스 요청 정규화 및 레이어 ZIP의 JSON 포함을 검사한다. 관리자 UI는 생성 계약으로 목록을
구성하고 미래 언어 코드를 읽을 수 있다. `AdminPortal/tests/service-control-localization.spec.ts`는
실제 서버에 접속하지 않는 모의 API로 서비스 메시지 입력·구형 요청 모양·재로딩을 검사한다.

원본 Unity 편집기에서의 실행 결과, 미통과 검사와 기기·배포 미검증 범위는
[구현 보고서](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07.md)에 기록한다.

### 남은 9건의 후속 회귀 — 2026-11-07

로비 도움말은 Main의 실제 `ButtomUI/settings.help` 이벤트와 persistent target을 복구했다.
기존 static binding 검사를 유지하며 `ActualSettingsHelpLocaleCallbacks`가 실제 PlayMode의
en→ko→ja→en·재활성화·복제를 검사한다. 검사가 문구를 직접 넣지 않으며 visible alpha와 culling도 확인한다.

보상 수량 경계는 폰트의 빈 행 공간을 포함하는 `textBounds` 대신 glyph+SDF 경계로 검사한다.
세 언어·두 Grid 크기·두 줄에서 원본 수량 폰트·머티리얼·자동 크기·위치와 인접 비겹침을 함께 검사한다.
`ItemFrameData.count`의 원본 보존 예외는 유지한다. 다른 Numeric의 검사에는 이 예외를 확대하지 않는다.

관리자 API의 기존 실패 fixture는 계정 탈퇴 guard를 구분하고 의미가 있는 키로 transaction을 검사한다.
`test_account_guard.py`는 Moto에서 정상·보호 상태·탈퇴/재로그인 경쟁과 원자적 rollback·replay를 확인한다.
상세 원인·실행 결과·한계는 [후속 버그 리포트](/Users/kimseungki/Unity/ProjectS/Docs/BugReports/BUG-2026-11-07-001-LocalizationRegressionFailures.md)를 참고한다.

### 포르투갈·브라질 지역 추가 — 2026-11-08

`Editor/PortugueseLocalizationTests.cs`는 `pt-PT`와 `pt-BR`의 독립 프로필·기존 Sen 참조,
27개 컬렉션의 991개 공유 Entry ID·Smart flag·빈 번역 부재, 실제 문화권 숫자·날짜 문자,
지역별 plural의 Unity Database/초기 snapshot 일치와 기존 세 언어 동작을 검사한다.
소수의 보이는 0이 의미를 가지면 decimal 인자를 사용한다(`1m`과 `1.0m`).
실제 설정 목록을 8개/14개 출시 항목으로 구성하여 중복 생성 방지와 ScrollRect·마스크·행 높이도 확인한다.

PlayMode 프레임 검사는 다섯 지역 사이의 20방향 전환, 실제 번역 이벤트, 열린 설정 목록의 국기·이름,
재활성화·복제·씬 이동·저장 선호를 검사한다. 숫자 원본 유지 예외의 기존 검사도 계속 실행한다.
새 지역별 격리 28화면의 조판과 기존 세 언어 회귀 결과는 별도로 남긴다.

원본 Editor의 최종 결과는 EditMode 264/264, PlayMode 52/52다. XML·화면·번역/폰트 보존·
Addressables/iOS 내보내기와 미검증 범위는
[구현 보고서](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07.md)를 참고한다.
