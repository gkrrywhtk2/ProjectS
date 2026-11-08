# ProjectS 포르투갈과 브라질 포르투갈어 구현 계획

이 문서는 구현 전 기획 기준이다. 이후 실제 구현·검증 결과는 [구현 보고서](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07.md)에 기록했다.

작성일: 2026-11-07 KST · 단계: 기획  
기준: [일반화 구현](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07.md), [잔여 회귀 해결](/Users/kimseungki/Unity/ProjectS/Docs/BugReports/BUG-2026-11-07-001-LocalizationRegressionFailures.md)

## 지원 구조

포르투갈 포르투갈어 `pt-PT`와 브라질 포르투갈어 `pt-BR`를 독립 Locale로 추가한다. 실행 코드와 기존 Sen TMP는 공유하고, 번역·지역 포맷·프로필·필요한 화면 보정과 검수 결과는 분리한다. 현재 세 개에서 다섯 개의 Locale이 되며, 포르투갈어 안에서는 두 지역 버전을 제공하는 구조다.

| 항목 | 포르투갈 | 브라질 |
| --- | --- | --- |
| canonical code | `pt-PT` | `pt-BR` |
| 언어 선택 표시 | Português (Portugal) | Português (Brasil) |
| 초기 상태 | Development | Development |
| 기본 fallback 제안 | en | en |
| CultureInfo | pt-PT | pt-BR |
| 폰트 | 기존 Sen 500/700/800 공유 | 같은 TMP 공유 |
| 프로필·번역 | 독립 항목·테이블 | 독립 항목·테이블 |

두 지역을 서로의 alias로 묶지 않는다. `pt` 같은 지역 없는 코드를 수용할 경우에는 기본 지역을 한 곳으로 명시한다. 이 계획의 기본안은 `pt → pt-BR`이지만, 현재 앱은 명령행·저장 선호·영어 기본값의 선택 경로를 쓰므로 해당 alias나 기기 자동 감지를 이미 구현한 것으로 보지 않는다. 명시적으로 고른 pt-PT/pt-BR와 저장된 선호를 국가 정보로 덮어쓰지 않는다.

## 먼저 확인한 리소스

### 기존 Sen 원본을 재사용한다

기존 [폰트 폴더](/Users/kimseungki/Unity/ProjectS/Assets/FontDownload/Typography)에는 Sen Medium 500, Bold 700, ExtraBold 800과 variable 원본·OFL이 있다. 실제 OS/2 weight class가 각각 500/700/800임을 확인했다.

세 원본 모두 기획용 악센트 26자와 표본 문구·분해형 표본의 cmap 검사에서 누락이 없었다. 반면 현재 Sen TMP 세 개의 직렬화 문자 목록에는 이 악센트 26자가 아직 준비되지 않았다. **새 원본을 받는 작업보다 기존 TMP에 실제 번역 문자를 준비하는 작업이 필요하다.** 원본의 문자 지원 확인은 Unity 조판·화면 통과를 뜻하지 않는다. [검사 자료](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationPlan-2026-11-07/font-readiness.json)

역할의 초기 서체 구성은 다음과 같다. 크기와 행간은 영어를 출발점으로 대표 화면에서 비교하되 두 지역의 독립 프로필로 승인한다.

| 역할 | 재사용할 실제 굵기 |
| --- | --- |
| Title, SectionTitle, Action, Display, Timer, CombatNumeric | Sen ExtraBold 800 |
| Body, Label, Numeric | Sen Bold 700 |
| Caption | Sen Medium 500 |

같은 서체·굵기의 새 TMP를 지역별로 복제하지 않는다. 폰트의 글리프 준비가 영어와 공유하는 에셋에 영향을 주므로 기존 en/ko/ja의 머티리얼·추가 아틀라스와 렌더링 회귀를 함께 확인한다. Numeric의 기존 정책과 명시된 원본 유지 예외는 그대로 유지한다.

표본 검사에서 Sen 원본과 공식 현재 원본 모두 U+202F 좁은 줄바꿈 방지 공백은 지원하지 않았다. U+00A0은 지원한다. 실제 지역 포맷이나 번역에서 U+202F가 출력되는지 검사하고, 필요하면 출력 경계의 공백 정책이나 명시적인 fallback을 정한다. 새 파일을 다운로드하거나 TMP 예열만 실행하면 원본에 없는 문자가 생기는 것은 아니다.

### 공식 다운로드는 직접 처리할 수 있다

원본 출처·라이선스를 확인한 뒤 다운로드하고 프로젝트의 정해진 폴더에 배치하는 작업은 제가 수행할 수 있다. 이번에는 공식 원본과 라이선스를 `/private/tmp/project-s-portuguese-planning`에 내려받아 비교했다. **현재 프로젝트의 Sen variable 원본 및 라이선스와 바이트가 동일**하여 프로젝트에 중복 파일을 추가할 필요가 없다.

- [Google Fonts Sen 소개](https://fonts.google.com/specimen/Sen)
- [공식 TTF 다운로드](https://raw.githubusercontent.com/google/fonts/main/ofl/sen/Sen%5Bwght%5D.ttf)
- [공식 라이선스](https://raw.githubusercontent.com/google/fonts/main/ofl/sen/OFL.txt)
- [Google Fonts 원본·메타데이터](https://github.com/google/fonts/tree/main/ofl/sen)

공식 배포본은 400–800 범위의 variable TTF이며, 프로젝트의 기존 500/700/800 static 원본을 우선 사용한다. 배포 라이선스는 SIL OFL 1.1이고 저작권·라이선스 고지를 함께 보관하는 조건을 확인한다. 기존 `Sen-OFL.txt`를 유지한다. [공식 메타데이터](https://raw.githubusercontent.com/google/fonts/main/ofl/sen/METADATA.pb), [OFL 조건](https://raw.githubusercontent.com/google/fonts/main/ofl/sen/OFL.txt)

새 폰트가 필요해질 때도 공식 출처 → 파일·굵기·해시 확인 → 라이선스 동봉 → 문자 지원 검사 → 프로젝트 배치 순서로 진행한다. OS 전체 폰트 설치는 프로젝트에 TTF를 가져오는 작업에 필요하지 않다. 추가 TMP 제작이 꼭 필요하면 기존 제작 분담에 맞춰 정확한 설정과 문자 목록을 별도로 정한다. 이번 기본안에는 새 TMP 제작이 없다.

### 국기도 기존 에셋을 쓴다

[PT.png](/Users/kimseungki/Unity/ProjectS/Assets/Resources/CountryFlags/PT.png)와 [BR.png](/Users/kimseungki/Unity/ProjectS/Assets/Resources/CountryFlags/BR.png)가 이미 있다. 새 국기 다운로드보다 현재 에셋의 비율을 보존해 선택 UI에 연결한다. 언어 선택용 지역 표시는 명시적으로 지정하며 플레이어 계정의 국가·랭킹 국기와 자동으로 묶지 않는다.

## 구현 순서와 완료 조건

### 1 지역 포맷과 복수형을 먼저 검증한다

현재 Localization 1.5.11의 `PluralLocalizationFormatter`는 CultureInfo의 `TwoLetterISOLanguageName`을 사용하고, 내장 `pt` 규칙은 두 지역을 구분하지 않는다. `CultureFor("pt-BR")`와 `CultureFor("pt-PT")`가 분리돼 있다는 사실만으로 Smart plural도 분리되는 것은 아니다. [설치된 formatter](</Users/kimseungki/Unity/ProjectS/Library/PackageCache/com.unity.localization@2baf2a27280b/Runtime/Smart Format/Extensions/PluralLocalizationFormatter.cs>)

CLDR는 일반 Portuguese와 European Portuguese의 복수 분류를 다르게 정의한다. 실제 UI에서 요구하는 문장과 인자 형식을 먼저 정한 뒤 지역 코드를 보존하는 프로젝트 소유 formatter adapter를 검토한다. PackageCache를 직접 고치는 방식은 사용하지 않는다. [CLDR 복수 규칙](https://unicode.org/cldr/charts/49/supplemental/language_plural_rules.html)

검사 값은 0, 1, 2, 1.0, 1.5, 큰 수와 소수점이다. 문법상 분류와 화면에 표시하는 자릿수의 계약도 구분한다. 우선 적용할 formatter는 Unity 테이블 조회·LocalizeStringEvent와 초기 snapshot 포맷 양쪽에서 같은 결과를 내야 한다. 테이블의 명시적인 조건 분기로 해결하는 키가 있으면 그 계약을 기록한다.

숫자·날짜는 각 CultureInfo의 실제 출력과 공백·쉼표·마침표를 검사한다. 원시 템플릿뿐 아니라 실제 인자 포맷에서 생기는 문자도 폰트 준비 집합에 포함한다. 저장·통신 날짜 형식은 그대로 유지하고, 실제 결제 가격은 언어로 통화를 추정하지 않고 스토어 제공 문자열을 사용한다.

**완료 조건:** 두 지역의 숫자·복수형 표본이 합의된 문장으로 나오고, 기존 세 언어 결과와 초기화 전/후 포맷이 유지된다.

### 2 두 Locale과 개발용 번역 테이블을 등록한다

Unity Locale, 카탈로그의 Development 항목, 명시적인 fallback·별칭 정책을 연결한다. 기존 27개 컬렉션에 두 지역의 테이블을 만들되 기존 Shared Data GUID와 Entry ID를 재생성하지 않는다. Addressables의 Locale·table·Shared Data 연결을 확인한다. 생성 계약도 갱신하되 출시 코드는 기존 세 개로 유지한다.

현재 991키를 유지한다는 가정에서는 새 테이블 54개와 새 번역 항목 1,982개가 필요하다. 전체는 135테이블·4,955번역이 된다. 두 지역의 초기 안내 snapshot은 출시 후보 전환 후 생성한다. 이 수치는 새 콘텐츠나 스토어 메타데이터를 제외한 계획 기준이다.

**완료 조건:** 개발 언어가 출시 UI에 노출되지 않고, catalog·테이블·Addressables 구조가 유효하다. 번역 미완성과 구조 오류를 구분한다.

### 3 두 지역의 같은 대표 화면을 먼저 완성한다

20–40개 정도의 핵심 키를 두 지역에 실제 번역해 작은 범위로 먼저 비교한다. 로그인·초기 오류, 설정, 확인창, 긴 스킬 설명, 가격+아이콘 버튼, 보상 카드, 시즌 타이머·스탯 열을 포함한다.

Sen 기존 TMP를 연결한 독립 pt-PT/pt-BR 프로필을 등록한다. 실제 악센트·숫자·통화 기호와 대문자 제목에서 외곽선·윗부분 잘림을 확인한다. 기본 역할·레이아웃 관계를 적용한 뒤 필요한 화면에만 각 지역의 localeOverrides를 둔다. 영어의 모든 위치 보정을 그대로 복사하지 않는다.

현재 기본 Font Builder는 Released 프로필을 순회하고, 런타임 `SelectedCode`도 Development 항목을 표시 fallback으로 바꾼다. 따라서 개발 중 대표 화면은 명시 Locale의 테이블 조회와 `UiTextStyle.Apply(code)`로 격리 렌더링한다. 같은 준비 로직으로 등록된 개발 프로필을 명시적으로 예열할 수 있는 Editor 진입점도 추가한다. 이 준비 API는 구현할 항목이며 현재 완료된 기능이 아니다. 공개 런타임의 출시 차단은 유지한다.

**완료 조건:** 원본 Editor의 명시 Locale 격리 렌더에서 두 지역 대표 화면을 각각 통과하고, 기존 ko/en/ja의 기준 화면과 폰트 참조가 보존된다. 실제 OnEnable·언어 선택·왕복 검사는 전체 번역을 채운 뒤 단계 6에서 통과시킨다.

### 4 용어집을 확정하고 전체 번역을 채운다

공통 게임 용어와 고유명 표기를 먼저 정하고 pt-BR·pt-PT를 각각 검수한다. 한 지역 번역의 단어 몇 개만 바꿔 다른 지역의 완료본으로 취급하지 않는다. 같은 번역이 자연스러운 키는 같게 사용할 수 있지만 두 테이블에 명시적으로 기록한다.

RuntimeUI, ButtomUI, Tutorial, 상점·스킬·몬스터·메일·공개 프로필을 모두 포함한다. 제가 두 지역의 초안과 키 연결을 작성할 수 있으며, 자연스러움·용어·튜토리얼 전달은 지역별 언어 검수를 출시 조건으로 둔다. Rich Text, 포맷 인자와 복수형도 함께 검토한다.

**완료 조건:** 각 지역의 991키가 실제 번역으로 채워지고 인자·Smart flag·태그 계약이 맞는다. 영어 fallback으로 번역 완성도를 숨기지 않는다.

### 5 언어 선택 화면을 다섯 항목으로 연결한다

현재 `SettingUI.buttons`는 수동 배열이다. 두 선택 행을 명시적으로 연결하고, 출시 목록과 행의 누락·중복 검사를 실행한다. 포르투갈어 지역 이름이 길어지는 만큼 native name을 TMP로 표시할 수 있는 행 구성을 확인한다. 지역 이름 이미지 두 개를 새로 다운로드하는 방법을 기본으로 삼지 않는다.

최종 8개 이상 항목을 수용하도록 목록 높이·스크롤·터치 영역을 준비하는 것을 권한다. 긴 선택 표시명은 언어와 지역을 두 행으로 나누거나 지역 Caption을 두어 구분을 유지한다. 자동 생성으로 바꿀 경우에도 기존 세 항목의 선택 표시·폰트·동작을 회귀 기준으로 유지한다. 현재 원본 국기의 비율이 서로 다르므로 `preserveAspect`와 공통 아이콘 슬롯으로 맞춘다.

**완료 조건:** Português (Portugal)와 Português (Brasil)를 구분해 선택·재실행할 수 있고, 저장 선호와 표기·아이콘이 일치한다. 국가·결제 통화 설정은 바뀌지 않는다.

### 6 출시 후보 생성과 다섯 Locale 회귀를 통과한다

작업 브랜치에서 두 항목을 Released로 전환한 뒤 다음 순서로 준비한다. 이 상태 변경 자체가 운영 배포는 아니다.

1. `Generate Bootstrap and Deployment Data`로 snapshot·서버 언어 계약·우편 기본 문구 생성.
2. 기존 TMP에 실제 번역·동적 포맷 문자를 준비하고 glyph·font readiness 검사.
3. 전체 번역·참조·generated data 검증과 언어 선택 행 검증.
4. 각 지역 전체 화면·동적 값·재열기·풀링·복제·씬 이동 검수와 기존 세 언어 회귀.

다섯 Locale 간 전환은 방향을 구분한 20조합을 자동 상태 검사에 활용한다. pt-PT↔pt-BR은 같은 폰트여도 문구·포맷·독립 보정이 바뀌는지 확인한다. 실제 번역의 넓이·높이와 glyph+SDF 경계를 측정하며 빈 행 메트릭을 실제 잘림으로 오인하지 않는다.

**완료 조건:** 각 지역의 화면과 생명주기 결과를 따로 남기고, 공유 폰트 예열 뒤 기존 언어의 변경이 없다. 언어가 두 개 늘었다는 이유로 측정 없이 폰트 메모리·시작 시간이 같다고 가정하지 않는다.

### 7 서버와 관리자 계약을 먼저 배포한다

두 지역을 포함한 생성 JSON과 공용 모듈을 domain layer에 포함한다. 게임·관리자 API가 해당 layer를 읽게 배포하고, 관리자 UI를 같은 계약으로 빌드한다. 코드별 프로필 저장, 대상/공통 우편, 점검 메시지의 entries와 기존 필드 호환을 검사한다.

앞선 일반화 소스가 아직 운영에 배포되지 않았다면 그 변경도 함께 포함한다. 서버가 pt-PT/pt-BR를 받지 못하는 상태에서 새 클라이언트를 먼저 배포하지 않는다. 구형 세 언어 앱의 표시 fallback이 서버의 포르투갈어 선호를 덮어쓰지 않는지 확인한다.

**완료 조건:** 실제 스테이징 왕복에서 새 코드·메시지와 구형 클라이언트 호환이 확인된다. API에 언어별 새 DTO 필드나 별도 enum 분기를 추가하지 않는다.

### 8 플레이어 빌드와 스토어 자료를 확인하고 출시한다

Addressables 콘텐츠 빌드, iOS 내보내기와 Xcode 프로젝트 읽기, 실제 모바일 Player에서 glyph·언어 전환·시작 시간·메모리를 확인한다. 초기 오류·로그인·우편·서비스 안내를 실제 생성 순서로 검수한다.

앱 내부 번역과 스토어 설명·스크린샷은 별도 산출물이다. App Store Connect는 Portuguese (Brazil)와 Portuguese (Portugal)를 별도 메타데이터로 지원하므로 두 지역의 소개·스크린샷도 각각 준비한다. [Apple 공식 목록](https://developer.apple.com/help/app-store-connect/reference/app-information/app-store-localizations)

**완료 조건:** 실제 번역·기기·온라인 결과를 언어별로 기록하고, 서버가 먼저 준비된 상태에서 클라이언트를 출시한다.

## 권장 실행 묶음

첫 구현은 **지역 포맷·복수형 검사 → 두 Locale Development 등록 → 기존 Sen을 쓴 대표 화면 두 지역 검증**까지로 묶는다. 이 단계에서 조판·문구 길이·지역 포맷 위험을 해결한 뒤 전체 번역과 목록 UI, 서버·클라이언트 출시를 이어간다.

이번 기획에서는 공식 파일을 임시 다운로드하고 기존 리소스를 읽어 검사했다. 게임 코드·씬·프리팹·Locale·TMP를 바꾸지 않았다. 실제 번역·TMP 예열·Unity 화면·두 지역의 출시 통과는 위 구현 단계에서 검증할 작업이다. [기획 기준과 소스 해시](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationPlan-2026-11-07/planning-context.json)
