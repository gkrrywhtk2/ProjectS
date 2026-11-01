# 영어 타이포그래피 작업 기록

2026-10-31 · 단계: Applied · 원본 Unity Editor/Play Mode Verified. 플레이어 빌드·실기기는 미검증.
공통 규칙은 [다국어 실무 정책](MultilingualTypographyPolicy.md), 구현·예외·캡처는
[구현 기록](MultilingualImplementation/ImplementationReport.md), 실제 API는 `Assets/_Locale/FontManagerGuide.md`를 따른다.
작업 전 서체 해시·실제 굵기·문자 지원·기존 TMP 설정은 `EnglishTypographyBaseline.json`에 보존했다.

기존 Sen 800/700/500 TMP와 원본을 사용했다. 추가 다운로드·새 TMP 제작은 필요하지 않았다.
폰트 GUID/원본 해시를 보존하고 역할별 중복 아틀라스를 만들지 않았다. Dynamic/Multi Atlas를 유지하며
실제 번역을 예열하고 빌드에서 예열 데이터를 보존한다. 합성 Bold/Spacing은 0, 실제 굵기 에셋을 연결한다.

역할의 실제 굵기·크기·최소값·외곽선·행 높이는 `UiTypographyTheme`의 englishStyles에서 독립 관리한다.
Numeric/Timer/CombatNumeric도 같은 정책을 적용한다. 공통 presentation과 언어별 localeOverrides로
한국어에서 확정한 정렬·열·보상 수량·배속 배지·아이콘+비용 버튼 관계를 유지한다.

2026-11-01 후속 사용자 지시: 몬스터 피격·박스 HP 피해 두 연출은 언어 독립 프리팹 표현으로 분리한다.
이 두 프리팹에는 CombatNumeric 언어 프로필을 적용하지 않는다. 가격·타이머·스탯 정책은 유지한다.

보정은 `MultilingualImplementation/layout-calibrations.json`에 기록했다. 좁은 로비 버튼, 알림 배지,
큰 경험치 분수, 보상 제목, 던전 설명, 스탯 열 등을 포함한다. 작은 컨트롤의 최소값과 Auto Size 90% 하한을 지키며
영역·여백·줄 수부터 조정한다. Title/Action의 중앙과 설명/스킬 선택/던전 제목의 왼쪽 시작선을 문맥별로 유지한다.

실제 번역·스킬 데이터·긴 이름/최대값, 두 화면 비율, 반복 팝업·적용 상태 복제·씬 이동·언어 왕복,
추가 아틀라스·공유 머티리얼·Builder 반복 실행을 Unity에서 검사했다. Edit 130/130, Play 50/50 통과다.
영어는 두 캡처 세트 각 62장에 실제 표시 글자의 잘림·넘침 0이며, 고정 크기 fixture도 포함한다.
결과와 예외는 최종 XML/JSON과 실제 캡처에 기록했다.
실기기·온라인 서버 동선·모바일 플레이어 빌드는 미확인으로 남긴다. 한국어는 별도 회귀 결과로 보존한다.

룬 퓨전 후속 보정과 버튼 경계 검사는 [후속 기록](MultilingualImplementation/ButtonContainment/README.md)에 있다.

2026-11-01 일일퀘스트 후속 수정: 런타임 행이 카탈로그의 한국어 `title`을 직접 표시하던 경로에
`localizedTitle`의 `dailyquest/daily.objective.*` 키를 연결했다. 7개 정의·5종 목표의 실제 영어 번역을
추가하고 행의 Bind·언어 변경·재활성화에서 항목명과 이동/수령 버튼을 갱신한다. 기존 역할·영역·폰트 에셋은 보존했다.
원본 Editor의 Edit Mode 18/18 통과(진행도 저장 회귀 16개 포함). 실제 Main의 행 생성/바인딩 경로와
1170×2532·1170×2080에서 번역·글리프·글자 경계·언어 왕복·재열기·복제를 검사했다.
일반 MonoBehaviour의 OnEnable/OnDisable은 Edit Mode fixture에서 명시 호출했으며 실제 Play Mode 동선으로 간주하지 않는다.
영어 캡처 `Logs/DailyQuestLocalization/en-2532.png`를 시각 확인했다. 결과는 `Logs/DailyQuestLocalizationTests.xml`,
소스 해시는 `Logs/DailyQuestLocalization/verification.json`이다. 한국어는 별도 복원·화면 회귀를 통과했고,
일본어도 별도 번역·두 화면 비율 검사를 통과했다. 온라인 실제 플레이 및 실기기는 미검증이다.


2026-11-01 런타임 레벨 후속 수정: 사용자 지시에 따라 Main의 `InGameTopSlider.lv`(`Text_LV`)만
`UiTextStyle` 대신 `LocalizedFontIgnore`를 연결했다. 씬 원본 Cairo_Line_Black SDF·공유 머티리얼·52 크기·위치를 보존한다.
원본 Unity Editor의 Main HUD 격리 복사에서 en→ja→ko→en 전환, 재활성화·복제 8회 검사와
ko/en/ja `20/20` 렌더 캡처 3장을 통과했다. 세 캡처의 대상 숫자를 시각 확인했으며 잘림·넘침이 없다.
영어·일본어 검사는 각각의 캡처와 속성 대조 결과이고 한국어도 별도 복원·시각 회귀를 확인했다.
인접 스테이지명·타이머의 명시 역할은 보존했다. 소스 감사의 이 예외는 실제 HUD 소유자의 lv 참조로 식별한다.
결과·소스 해시·캡처는 `Logs/RuntimeLevelFont/`에 있다. 실제 Play Mode 전투·온라인 동선·실기기는 미검증이다.


2026-11-01 보상 수량 후속 수정: 사용자 지시에 따라 수령 카드 `ItemFrameData.count`의 씬 템플릿과
실제 생성 프리팹에서만 `UiTextStyle`을 `LocalizedFontIgnore`로 교체했다. 원본 TMP의 폰트·공유
머티리얼·자동 크기·배치는 그대로 보존하며 Bind의 실제 지급 수량 갱신은 유지한다. 상점 확률 행과 다른
Numeric은 기존 역할을 유지한다. 검증 도구는 Ignore 표시와 실제 ItemFrameData.count 참조를 함께 확인한다.
소스 감사에서 예외 2개·미분류 0개 및 원본 TMP/RectTransform 보존을 확인했다. 영어·일본어·한국어의
Unity 화면/언어 왕복·복제 검증은 Editor 검증 콜백이 실행되지 않아 미완료다. 기존 수량 회귀 테스트는
새 원본 유지 계약으로 갱신했지만 실행 결과를 통과로 표시하지 않는다. 소스 및 미검증 기록은
`Logs/RewardCountFont/verification.json`에 있다. Play Mode·온라인 수령·실기기도 미검증이다.


2026-11-01 스킬 선택 등급 범례 후속 수정: Main의 `LabelLayer`를 번역 제목 아래의 고정 폭에서
화면 폭을 따르는 선택 패널의 직접 자식으로 옮겼다. 좌우 64 Canvas 단위 여백을 확보하고
HorizontalLayoutGroup이 배율을 포함해 라벨 너비·높이를 배분한다. 화살표는 46 너비를 유지하고
간격은 8로 줄였다. 해당 네 라벨의 씬 인스턴스에서만 ContentSizeFitter를 제거해 부모와의
폭 제어 충돌을 없애고, ko/en/ja 각각의 localeOverrides에 줄바꿈을 명시했다. 각 언어의 기존
서체·크기·공유 머티리얼은 유지한다. 긴 번역은 배지 내부에서 여러 줄로 표시한다.
현재 소스 구조 검사와 회귀 테스트 코드 컴파일만 통과했다. `SkillRarityLegendLayoutTests`는 실제
Main 범례·Localization 테이블로 3개 화면 비율, en→ja→ko→en, 재활성화·복제를 검사하도록 추가했다.
ProjectS Editor의 새로고침/캡처가 응답하지 않아 테스트 실행·해당 언어의 실제 화면은 미검증이다.
한국어의 글꼴 자산·언어 프로필은 보존했으나 이번 배치 변경의 한국어 화면 회귀 역시 미검증이다.
소스 대조와 미검증 범위는 `Logs/SkillRarityLegend/verification.json`에 기록했다.


2026-11-01 후속 사용자 지시: Main의 `Group_ResourceBar` 내부 재화 수량·에너지 회복 시간은 씬 원본 폰트·공유 머티리얼·크기·배치를 언어와 관계없이 유지한다. 해당 5개 그룹의 텍스트 14개에만 `UiTextStyle` 대신 `LocalizedFontIgnore`를 사용하며 실제 값 갱신은 유지한다. 다른 가격·타이머·Numeric에는 확대하지 않는다.
소스에서 대상 14개의 원본 TMP·RectTransform 및 CurrencyManager의 5개 값 참조를 보존했다.
이 변경의 해당 언어 화면·언어 왕복·복제 검증은 아직 미완료이며, 한국어 화면 회귀도 미검증이다.
현재 검증 근거와 한계는 `Logs/ResourceBarFont/verification.json`에 기록한다.


2026-11-01 등급 순서의 연결 기호 후속 조정: 네 배지를 읽는 흐름에 맞춰 Main 범례의 세 화살표를
46×76에서 30×50 Canvas 단위로 줄이고 스프라이트 비율을 유지한다. 아이콘의 위쪽 +18 오프셋을
제거해 배지 배경과 같은 세로 중심에 놓는다. 화살표 슬롯은 너비 46을 유지하되 높이 제약을 50으로
맞추고, 기존 부모 HorizontalLayoutGroup의 Middle Center 정렬이 배지와 슬롯을 함께 배치한다.
따라서 번역이 여러 줄이 되어 배지 높이가 달라져도 화살표는 같은 중심선을 따른다. 아이콘의 슬롯 내
좌우 여유 8과 슬롯 사이 간격 8은 세 곳 모두 동일하다. 기존 등급 순서·각 언어의 서체와 번역·좌우
64 여백·줄바꿈 설정은 보존했다. 이번 조정의 소스 구조 검사는 통과했으며 이 언어의 실제 Unity 화면,
언어 왕복 및 한국어 화면 회귀는 미검증이다. 근거는 `Logs/SkillRarityArrows/verification.json`이다.


2026-11-01 iOS 빌드 사전 검사 수정: 일일퀘스트 한국어 문구 `엘리트 몬스터 처치`의
U+C5D8(엘)이 미준비 상태였으므로 기존 Font Builder를 원본 Unity Editor에서 실행해 Gmarket
Bold/Medium 두 TMP에 해당 글리프만 추가했다. 새 폰트/TMP를 생성하지 않았고 GUID·원본 폰트·
아틀라스 설정·다국어 테마와 나머지 폰트 에셋을 작업 전 상태와 대조해 보존했다.
Localization Settings에는 Apple App Info를 등록해 iOS의 en/ja/ko 지역 정보를 생성한다. 앱 이름과
미사용 권한 설명은 기존 PlayerSettings 값을 유지한다. 참조 검증기는 등록된 Apple AppInfo의
정확한 6개 선택 필드가 모두 빈 경우만 허용한다. 부분 바인딩·없는 테이블/키·일반 UI의 빈 참조는
계속 오류다. 원본 Editor의 참조/포맷 회귀 검사 29/29, 전체 번역 2499개·참조 894개의 오류 0건,
ko/en/ja 실제 폰트 preflight 통과 및 iOS 내보내기 성공(48.67초·오류 0건)을 확인했다.
생성 Xcode Info.plist의 en/ja/ko와 `Project_S Dev` 이름을 검사했다. 별도 Addressables의
`ProfileValueReference: GetValue called with empty id` 경고 1건은 남아 있다. 이번 검증은 Unity의
Xcode 프로젝트 내보내기까지이며 Xcode 컴파일·서명·실기기·UI 화면/언어 왕복 검증은 포함하지 않는다.
기존 Xcode 출력 `ios41`은 보존하고 검증 출력은 `Temp/TypographyBuildFix-iOS`에 생성했다.
근거는 `Logs/TypographyBuildFix/verification.json`, `native-preflight.txt`, `player-build.txt`,
`ReferenceValidationTests.xml`, `localization-validation.json`, `asset-preservation.json`에 있다.


2026-11-01 Xcode 열기 후속 수정: Apple App Info 내보내기가 Unity 템플릿의 테스트용
`InfoPlist.strings` PBXVariantGroup을 앱에서도 재사용하면서 루트와 테스트 Supporting Files에
중복 소속시키고 en 참조도 중복 생성했다. Unity 내보내기 성공 후 Xcode 27.2가 프로젝트를 거부한
실제 원인이다. `ProjectSIosLocalizationProjectPostprocessor`가 Localization 후처리 뒤(order 1000)
앱용 SOURCE_ROOT의 en/ja/ko 파일과 기존 테스트용 상대 경로 en 파일을 별도 variant group으로
분리하고 앱 resources 참조만 갱신한다. 서명·타깃·테스트 리소스 설정은 보존하며 반복 적용은 동일한
결과를 유지한다. 현재 ios41을 백업 후 복구했고 재빌드(25.00초·오류 0건)에도 자동 적용을 확인했다.
기존·신규 프로젝트 모두 `xcodebuild -list -json`이 통과했으며 중복 부모 연결 0건, 관련 회귀 3/3이다.
Xcode 컴파일·서명·실기기와 언어별 게임 UI 화면은 이번 검증에 포함하지 않는다. 이전 기록의
Unity 내보내기 성공은 Xcode 프로젝트 읽기 검증을 포함하지 않았으며 이 후속 검사로 보완했다.
근거와 원본 백업은 `Logs/IosLocalizationGroupFix/`에 있다.
