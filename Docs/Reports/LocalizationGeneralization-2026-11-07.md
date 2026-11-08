# 네 번째 언어 출시 전 로컬라이제이션 일반화 구현 보고서

후속: 아래에 당시 미통과로 기록한 Unity 2건과 관리자 API 7건은 [별도 원인 분석·수정 보고서](/Users/kimseungki/Unity/ProjectS/Docs/BugReports/BUG-2026-11-07-001-LocalizationRegressionFailures.md)에서 해결했다. 아래 본문과 기존 증거는 일반화 완료 당시 기록으로 보존한다.

작성일: 2026-11-07 KST  
대상 기준: `d7dc3cded8e9007de55ce9f3af64a69bb355f552` 이후 작업 트리  
선행 자료: [확장성 분석과 개선안](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationScalabilityAnalysis-2026-11-07.md)

## 1. 구현 결과와 적용 경계

새 언어마다 UI 실행 코드, 폰트 필드, 서버 허용 목록과 메시지 필드를 늘리던 주요 경로를 공통 데이터로 전환했다. 현재 출시 언어는 한국어·영어·일본어 세 개를 유지한다. 실제 네 번째 언어의 번역이나 새 TMP 에셋은 만들지 않았다.

| 영역 | 구현한 결과 |
| --- | --- |
| 타이포그래피 | `localeProfiles`에서 코드별 폰트·역할·색상·compact 한도를 조회한다. 새 언어의 보정은 영어와 독립적이다. |
| 고정 문구 | 런타임 문구·TIP을 String Tables로 옮기고 튜토리얼·시스템 문구의 중복 C# 원문을 제거했다. |
| 초기화 전 안내 | 같은 테이블에서 로컬 snapshot을 생성한다. 안내를 그리기 위해 Addressables 완료를 동기 대기하지 않는다. |
| 준비 도구 | 출시 카탈로그와 등록된 모든 컬렉션을 순회하고 기존 TMP에 부족한 문자만 준비한다. |
| 서버·관리자 | Unity 카탈로그에서 생성한 계약을 공통으로 읽는다. 새 언어 메시지는 `entries`로 전달하고 구형 필드도 유지한다. |
| 차단 검사 | 출시 프로필 누락, 오래된 생성 자료, 명시적인 런타임 키 누락과 미지원 RTL 출시를 오류로 보고한다. |

게임 씬·프리팹·기존 번역·폰트 GUID와 승인된 역할 수치를 보존했다. 실제 서버 배포, Addressables 콘텐츠 빌드, iOS 플레이어 빌드·실기기 검증은 수행하지 않았다. 전체 UI 품질을 새로 인증한 상태도 아니다. 아래에 미통과 검사와 화면 위험을 따로 기록한다.

## 2. 실행 코드와 언어 데이터의 분리

### 타이포그래피 프로필

[UiTypographyTheme](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTypographyTheme.cs)는 세 언어의 직렬화 필드 대신 `List<LocaleProfile>`을 사용한다. 각 항목은 다음을 소유한다.

- canonical 언어 코드와 기존 `FontSet`, 역할별 스타일 및 필요한 역할별 폰트 지정.
- 서체·크기·최소/최대 크기·외곽선·행간, 색상, compact 한도와 글리프 메트릭 공간 확보 여부.
- 기존 한국어 표현을 유지하기 위한 명시적인 호환 플래그.

기존 `english/korean/japanese` 접근자는 기존 도구를 위한 읽기 전용 호환 API다. 실제 직렬화 원본은 프로필 목록 하나다. 새 언어용 이름 필드를 추가하지 않는다. 과거 에디터 코드가 읽는 공용 색상 필드도 호환용으로 남아 있지만 런타임 스타일은 각 프로필의 색상을 사용한다.

[UiTextStyle](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs)의 `EditLocale("fr")`는 `en`을 수정하지 않는다. 등록된 별칭만 canonical 코드로 통합한다. 현재 `en-US/en-GB`, `ko-KR`, `ja-JP`는 기존 세 언어에 명시적으로 연결했다. 미등록 코드의 정체성을 영어로 바꾸지 않는다.

출시 언어가 프로필 없이 실행되는 것은 오류다. 기존 도구의 `en-XX/ja-XX` 호환을 위한 미등록 지역 변형 허용은 기존 프로필의 명시 옵션으로 남겼다. 카탈로그에 별도 언어로 등록한 지역 변형은 반드시 독립 프로필이 필요하다.

한국어의 `korean*` 화면 보정과 기존 한국어 override 11행은 이번에 재해석하지 않았다. 승인본을 보존하면서 신규 언어를 공통 `presentation + localeOverrides`에 연결할 수 있게 한 범위다. 해당 호환 필드를 완전히 없앤 것으로 보고하지 않는다.

### 문구·포맷·표시 fallback

새 공통 경계는 [ProjectSLocalization](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/ProjectSLocalization.cs)이다.

```csharp
ProjectSLocalization.Runtime("content.unlock_level", requiredLevel);
ProjectSLocalization.Get("Tutorial", "wave.1");
ProjectSLocalization.GetForLocale("RuntimeUI", key, localeCode, arguments);
```

숫자·날짜와 Smart Strings는 게임에서 선택한 언어의 `CultureInfo`로 포맷한다. 상점·공개 프로필의 기존 테이블 조회는 유지하면서 포맷 경계를 공통화했다. 서버 타임스탬프 파싱과 저장·통신용 불변 포맷은 유지했다. 실제 결제 가격을 언어로 추정하는 기능은 추가하지 않았다.

`SelectedCode`는 지원하지 않는 저장/선택 코드를 표시 가능한 출시 언어로 해석한다. 저장된 선호 자체를 덮어쓰지 않는다. 초기화 중에는 `SelectedLocaleAsync`의 완료 상태만 확인하며 폰트 적용과 문구 표시에 동기 초기화 대기를 추가하지 않는다. 동적 콘텐츠 레이블과 입장 TIP도 같은 표시 코드를 사용한다.

이관 내역은 다음과 같다.

| 원본 위치 | 현재 원본 |
| --- | --- |
| `PlayerContentGate.L`과 콘텐츠·진행·보스·결과의 고정 문구 | 새 `RuntimeUI` 컬렉션 |
| 스킬 해금, 시즌 카운트다운, 언어 제목, 입장 TIP | `RuntimeUI` 키와 인자 |
| `TutorialText.Entries`의 중복 원문 | 기존 `Tutorial` 컬렉션 |
| `SystemUiCopy`의 수동 fallback 사전 | 기존 `ButtomUI`와 생성 snapshot |
| 관리자 기본 보상 우편 제목·본문 | `RuntimeUI`에서 생성한 서버 기본 문구 |

`RuntimeUI`는 72키다. 기존 `ButtomUI`에는 C# fallback에만 있던 5키를 추가했다. 원래 키의 ID·GUID·번역은 바꾸지 않았다. 전체 검증 집계는 **27컬렉션, 81테이블, 991키, 2,973번역, 932개 정적 참조**다. 테이블 밖 문구를 안으로 옮겨 집계가 증가한 것이며 새 콘텐츠 번역을 추가한 수치로 해석하지 않는다.

### 생성 자료와 검증

[ProjectSLocalizationContentBuilder](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLocalizationContentBuilder.cs)의 메뉴 `Tools > ProjectS > Localization > Generate Bootstrap and Deployment Data`가 아래 세 파일을 생성한다.

1. [초기화 전 snapshot](/Users/kimseungki/Unity/ProjectS/Assets/Resources/Localization/ProjectSLocalizationFallbacks.json): ButtomUI 101키 + RuntimeUI 72키 + Tutorial 27키, 총 200키.
2. [서버 언어 계약](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_languages.json): 출시·개발 목록, 기본 언어, 별칭과 fallback.
3. [우편 기본 문구](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_localized_defaults.json): 같은 테이블에서 가져온 기본 제목·본문.

이 파일들은 파생 자료다. 번역을 고칠 때는 테이블을 편집한 뒤 다시 생성한다. 빌드 검증은 자료의 원본 일치를 확인하고 자동 수정하지 않는다. `ProjectSLocalization.Runtime/RuntimeForLocale("명시적 키")`의 없는 키도 검사한다. 동적 문자열 조합이나 모든 임의 C# API 호출을 포괄하는 정적 분석기는 아니다.

[Font Builder](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSTypographyFontBuilder.cs)는 고정 폴더 대신 등록된 전체 String Table Collection을 읽고 Unicode scalar 단위로 문자를 수집한다. Tutorial과 TIP도 포함한다. 출시 프로필의 기존 에셋을 재사용하며 폴백·굵기·빌드 보존·레이아웃 설정을 초기화하지 않는다. 정적 TMP에 문자가 부족하거나 원본 폰트가 문자를 제공하지 못하면 사용자 준비가 필요한 오류로 보고한다.

튜토리얼 설치 도구는 번역 테이블이 있어야 실행되며, 설치를 다시 해도 번역이나 `victory.title`을 영어로 덮어쓰지 않는다. 이번 검증에서 씬을 재설치하지는 않았다.

## 3. 서버와 관리자 호환

[project_s_localization.py](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_localization.py)가 게임 API와 관리자 API의 출시 코드 판정과 fallback·메시지 출력을 담당한다. 두 API의 프로필 저장 allowlist를 계약 소비로 바꿨다. canonical Released 코드만 받으며 개발·미등록 코드는 계속 거부한다.

[RemoteLocalizedText](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/RemoteLocalizedText.cs)는 JsonUtility가 읽을 수 있는 아래 형식을 공통으로 처리한다. 우편과 서비스 안내가 같은 기반 클래스를 사용한다.

```json
{
  "ko": "기존 한국어 필드",
  "en": "Legacy English field",
  "ja": "既存フィールド",
  "entries": [{ "locale": "추가 언어 코드", "text": "해당 문구" }]
}
```

새 언어를 위해 DTO 필드를 추가하지 않는다. 구형 클라이언트용 필드는 계속 제공한다. 서비스 제어의 기존 ko/en 요청 정규화와 멱등 해시도 보존한다. 추가 언어 메시지는 입력된 경우에 포함한다. 우편의 공통 문구 한 번 입력 UX와 기존 ko→en→ja 우선순위는 유지하고 추가 출시 코드를 뒤에 연결한다.

관리자 UI의 언어 목록·표시 이름·기본 우편은 생성 계약에서 읽는다. 서버가 보내는 미래 언어 코드도 조회 화면에서 거부하지 않는다. 서비스 안내 폼은 출시 언어별 입력란을 구성한다. 현재 세 언어를 실제 브라우저의 모의 API로 확인했으며, 8언어 목록은 별도 계약 주입 테스트로 확인했다.

공용 도메인 ZIP에 JSON 두 개가 포함되도록 패키징을 수정하고 테스트했다. **운영 서버에는 아직 적용하지 않았다.** 이 모듈을 import하는 게임/관리자 Lambda는 반드시 새 공용 레이어와 함께 배포해야 한다. 클라이언트 출시 전에 서버의 새 코드 저장과 구형 응답 호환을 먼저 검증한다. [운영 문서](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/README.md)

## 4. 보존 확인

[보존 감사 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07/preservation-audit.json)를 작업 전 자료·기준 커밋과 비교했다.

- 세 언어의 FontSet 참조, 역할별 크기·최소/최대·외곽선·행간, 기존 적용 팔레트가 동일하다.
- 게임 `.unity`·`.prefab`과 폰트 원본 `.ttf/.otf`는 변경하지 않았다. 지정 Numeric 예외의 컴포넌트·폰트·머티리얼·배치도 수정하지 않았다.
- 기존 `.meta`와 TMP GUID를 보존했다. 같은 굵기의 역할별 TMP를 새로 만들지 않았다.
- 기존 TMP 6개에 부족한 문자를 준비했다. 기존 glyph·character 레코드와 폰트 설정·fallback·굵기·아틀라스 크기를 보존했고 glyph/character 및 사용·빈 사각형 기록과 atlas 픽셀만 확장했다.
- 기존 ButtomUI 번역 레코드는 동일하며 언어별 5키만 추가했다. StageEntryLoadingStyle은 기존 artwork·시간·폰트 참조를 유지하고 TIP 원문 필드를 table/key로 바꿨다.
- 생성·폰트 준비를 다시 실행한 뒤 기존 폰트·프로필·입장 스타일·생성 계약 등 감시 파일 45개의 해시가 모두 동일했다. [반복 실행 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07/repeat-prepare.json)

언어 전환 시 텍스트를 찾는 매 프레임 전체 씬 검색을 추가하지 않았다. 동적 레이블 생성 시의 불필요한 폰트 관리자 전체 검색 한 번을 제거했다. 이번 작업으로 실제 기기 프레임 성능이나 메모리 개선율을 측정한 것은 아니다. Resources 테마가 여러 언어 폰트를 직접 참조하는 메모리 구조는 유지된다.

## 5. 검증 결과

원본 프로젝트의 Unity 6000.3.13f1 편집기를 사용했다. Unity 복제본은 실행하지 않았다. 서버 검사는 로컬 Python과 모의 저장소, 관리자 브라우저 검사는 가로챈 모의 API를 사용했다. AWS·실제 우편 발송·운영 서비스 변경은 호출하지 않았다.

| 검사 | 결과 | 해석 |
| --- | --- | --- |
| Unity Localization 전수 검사 | 오류 0, 경고 52 | 경고는 선택적 legacy 텍스트 fallback 참조다. 누락 번역 합격을 뜻하지 않는다. |
| C# 런타임·Editor 컴파일 | 통과 | Unity 제공 컴파일러와 원본 Editor 반영 확인. Player 빌드는 아님. |
| 관련 EditMode 14개 스위트 | 184개 중 182통과, 2실패 | 신규 일반화 계약 14개 포함. 아래 실패를 제외하지 않았다. |
| 종료·결과·시작 추가 EditMode 3개 스위트 | 29통과, 실패 0 | 수정한 보스 종료 검사와 결과·시작 경계 회귀. |
| 관련 PlayMode 5개 스위트 | 50통과, 실패 0 | 복제·재활성·언어 왕복·입장/시작 화면과 실제 프레임 경로. |
| Infrastructure | 176통과 | 프로필 언어·메시지·계약·패키지 포함. |
| 공용 도메인 | 62통과 | 기존 도메인 회귀. |
| Admin API 전체 | 79개 중 72통과, 5실패·2오류 | 변경 전 HEAD에서도 같은 7건 재현. |
| AdminPortal | 35단위 테스트·typecheck·production build 통과 | 8언어 계약 주입 포함. |
| 관리자 브라우저 모의 API | 2통과 | 서비스 메시지·기존 우편 기본값. 실제 API 왕복 아님. |
| 보상 catalog 동기 검사 / Admin API ZIP | 통과 | 배포는 하지 않음. |

관련 테스트와 도구 위치는 [테스트 안내](/Users/kimseungki/Unity/ProjectS/Assets/Tests/README.md), 요약 증거는 [verification.json](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07/verification.json)에 남긴다. 원본 XML·로그·캡처는 `Logs/LocalizationGeneralization`에 있다.

### 남은 Unity 실패 2건

1. `ReviewedStaticLabelsHaveLiveLocalizationCallbacksIncludingInheritedPrefabs`: Settings 도움말 텍스트에서 테스트가 기대하는 직접 `LocalizeStringEvent`를 찾지 못했다. 씬에는 해당 키와 콜백 직렬화가 있으므로 실제 소유 GameObject·target 연결과 텍스트 직접 부착을 요구하는 테스트의 관계를 확인해야 한다. 해당 씬과 검사 코드는 이번에 변경하지 않았다.
2. `RewardCountsStayInsideAdjacentCardsAfterDeferredGridSizing`: 고정 원본 수량 `1000`, 크기 38, Right 정렬에서 측정한 하단 -109.306이 카드 허용 하단 -107을 넘었다. 원본 보존 지시가 있는 수량 UI를 임의로 축소하거나 배치 변경해 검사를 통과시키지 않았다.

두 Unity 실패를 변경 전 코드 전체의 실행으로 재현한 것은 아니다. 입력 에셋과 승인 프로필 수치의 보존은 확인했지만, 이를 근거로 변경 전 전체 Unity 테스트 통과/실패를 단정하지 않는다.

Admin API의 7건은 트랜잭션 guard 개수·순서 기대값과 withdrawal 조회 fixture 관련이다. 별도 Python 디렉터리에 HEAD 소스와 동일 fixture·공용 의존성을 준비해 **실패 목록이 정확히 같음**을 확인했다. [대조 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07/admin-baseline-comparison.json)

### 화면 검증의 범위

기존 ko/en/ja 캡처 도구로 1170×2532, 1170×2080 두 규격에서 언어별 62장, 총 372장을 생성했다. 캡처 예외와 unresolved control은 0이었다. 설정 세 언어, 입장 TIP 세 언어, 영어 보스 입장·확률 팝업, 일본어 공개 프로필과 관리자 서비스 화면을 직접 확인했다. 모든 캡처를 눈으로 전수 검수한 결과는 아니다.

캡처 도구의 후보 탐지는 각 규격에서 ko control/bounds 5건, en overflow 4·truncated 2·metric 7건, ja overflow/truncated 3·metric 81건 등을 기록했다. 이는 중복과 숨김·스크롤·기존 컨트롤 경계가 포함된 측정값이므로 결함 수로 합산하지 않는다. 공개 프로필의 스크롤 아래 제목과 긴 확률 행, HUD·합성 비용 등의 실제 표시를 추가 확인해야 한다. 설정 도움말도 isolated 캡처에서는 세 언어 모두 영어로 보이므로 실제 활성화 경로와 함께 확인할 항목으로 남긴다. [후보 집계](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07/capture-summary.json)

이 캡처 도구는 기존 세 언어의 회귀 fixture다. 미래 언어의 실제 번역·조판·온라인 생성 순서를 검증했다고 해석하지 않는다. iOS·Android 실기기, 실제 서버의 우편·서비스 안내와 사용자 저장 언어 왕복도 미검증이다.

## 6. 네 번째 언어를 추가하는 절차

1. 카탈로그와 Unity Locale에 canonical 코드·별칭·fallback·표시 이름을 등록한다. 초기 상태는 Development로 둔다. 언어 코드와 국가를 같은 개념으로 취급하지 않는다.
2. 등록된 27개 컬렉션에 실제 번역을 준비한다. 특히 RuntimeUI·ButtomUI·Tutorial의 초기 안내, 포맷 인자와 Smart 복수형을 함께 검수한다. 복사한 영어로 완성도를 숨기지 않는다.
3. 기존 폰트의 문자·실제 굵기 지원을 확인하고 독립 `LocaleProfile`을 등록한다. 10개 역할의 승인 수치를 넣고 공통 presentation으로 해결되지 않는 화면에만 localeOverrides를 추가한다. 새 원본/TMP가 필요하면 정확한 요구를 사용자에게 전달한다.
4. Main 설정 화면에 새 선택 행과 필요한 표시 자료를 연결한다. 현재 목록 생성은 수동이다. 출시 목록과 선택 행의 일치 테스트가 누락·중복을 잡는다. 행 수 증가에 따른 스크롤·터치 영역도 검수한다.
5. 배포하지 않는 출시 후보 브랜치에서 상태를 Released로 전환하고, 생성 메뉴 → 폰트 준비 → Localization/폰트 전수 검사를 실행한다. 준비 도구는 Released 프로필을 순회하므로 이 상태는 로컬 후보 검증에 필요하다. 실제 출시 여부는 배포로 결정한다.
6. 네 번째 언어의 실제 전체 동선, ko/en/ja 회귀, 반복 활성·복제·풀링·언어 왕복, 실제 플레이어의 문자·시작 시간·전환 시간·메모리를 확인한다. 위 미통과 검사를 구분해 출시 판단에 반영한다.
7. 생성 JSON과 공용 모듈을 포함한 레이어 및 게임/관리자 API를 먼저 배포하고 실제 서버 계약을 검증한다. 관리자 UI를 같은 계약으로 빌드한다. 그 뒤 새 언어가 노출되는 클라이언트를 출시한다.

현재 렌더러로 처리하기 어려운 조판·결합 문자군은 별도의 대표 화면 검증이 필요하다. RTL은 플래그 등록만으로 출시할 수 없고, 현재 사전 검사가 출시를 차단한다. 방향·조판·혼합 숫자·배치 어댑터를 실제 구현한 뒤 차단 조건을 검증과 함께 갱신해야 한다.

이번 작업은 프로필 선택·문구 원본·준비 도구·서버 계약의 일반화까지다. 한국어 호환 필드의 전면 정리, 언어 선택 UI의 자동 생성, 언어별 폰트의 독립 다운로드·해제는 남아 있다. 필요한 경우 실제 언어와 기기 측정을 근거로 진행한다.
