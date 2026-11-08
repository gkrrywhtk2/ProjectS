# ProjectS 8개 이상 언어 지원을 위한 로컬라이제이션 분석과 개선안

후속 구현과 검증은 [네 번째 언어 출시 전 일반화 구현 보고서](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07.md)를 참고한다. 아래 분석은 변경 전 구조를 조사한 기록이다.

작성일: 2026년 11월 7일 KST  
분석 기준: 커밋 `d7dc3cded8e9007de55ce9f3af64a69bb355f552`, 작업 시작 시 Git 변경 사항 없음  
환경: Unity `6000.3.13f1`, Unity Localization `1.5.11`  
범위: 클라이언트 코드와 직렬화 에셋, 번역 데이터, 에디터 도구, 서버와 관리자 화면의 언어 계약. 개선안까지 작성하며 게임 구현은 변경하지 않는다.

**우려는 현실적이다. 현재 설정량이 이미 감당할 수 없는 수준은 아니지만, 지금 구조로 언어를 계속 추가하면 여러 곳의 코드를 반복해서 고치게 된다. 네 번째 언어를 본격적으로 추가하기 전에 확장 지점을 정리하는 것이 적절하다.**

기존 Unity Localization, 역할 기반 UI 스타일, 언어 카탈로그는 유지할 가치가 있다. 필요한 작업은 이 기반에 남아 있는 세 언어 전용 분기와 중복된 관리 지점을 정리하는 것이다. 언어마다 필요한 서체와 줄바꿈 차이는 보존해야 한다.

## 1 현재 상태에 대한 판단

| 질문 | 판단 | 이유 |
| --- | --- | --- |
| 언어별 폰트와 크기 설정이 있는 것 자체가 문제인가 | 필요한 설정이다 | 서체의 실제 글자 높이와 폭, 굵기, 행간, 줄바꿈이 다르다 |
| 현재 화면마다 과도한 보정을 넣고 있는가 | 전체가 그런 상태는 아니다 | 조사 범위의 스타일 894개 중 63개에 명시적 언어별 보정이 있다 |
| 새 언어를 번역과 설정만으로 추가할 수 있는가 | 전체 경로에서는 아직 어렵다 | 폰트 선택, 일부 문구, 서버 허용 코드, 우편 형식, 준비 도구에 세 언어 전용 구현이 남아 있다 |
| 8개 언어를 지원하려면 전면 재작성해야 하는가 | 전면 재작성의 근거는 없다 | 카탈로그, 번역 테이블, 역할 스타일, 검증기를 확장할 수 있다 |
| 앞으로 비용이 계속 늘어나는 부분은 무엇인가 | 번역과 언어별 화면 검수다 | 데이터 중심 구조로 바꿔도 실제 문구와 조판의 검수는 언어마다 필요하다 |

현재 필요한 작업은 **언어별 차이를 관리할 위치를 정하고, 새 언어마다 고치는 코드의 수를 줄이는 것**이다.

## 2 현재 설정 규모

기존 소스 감사 스크립트를 읽기 전용으로 불러와 빌드 씬, 자체 프리팹과 Resources, 참조된 의존성을 다시 조사했다. 아래 수치는 현재 직렬화된 소스 정의 기준이다.

| 항목 | 현재 수치 | 해석 |
| --- | --- | --- |
| 카탈로그의 출시 언어 | 한국어, 영어, 일본어 | 기본 표시 언어는 영어 |
| String Table 묶음 | 26개 | 언어별 테이블이 같은 키 집합을 공유한다 |
| 공통 번역 키 | 914개 | 테이블 밖 문구는 이 수치에 포함되지 않는다 |
| 언어별 String Table 에셋 | 78개 | 26개 묶음 × 3개 언어 |
| 직렬화된 번역 항목 | 2,742개 | 언어마다 914개 |
| 조사된 TMP 정의 | 921개 | 상속 프리팹을 펼친 실제 화면 인스턴스 수와는 다르다 |
| 조사된 `UiTextStyle` 컴포넌트 | 894개 | 역할과 배치 의도를 공통 구조로 보관한다 |
| `localeOverrides`가 있는 스타일 | 63개 | 894개 중 약 7.05% |
| 직접 직렬화된 언어별 보정 행 | 121개 | 영어 62개, 일본어 48개, 한국어 11개 |
| 역할 프로필 행 | 30개 | 10개 역할 × 3개 언어 |
| 테마가 직접 참조하는 고유 TMP 폰트 | 8개 | 역할마다 같은 굵기의 폰트를 중복 제작하지 않는다 |

**숫자만 보면 화면별 보정이 이미 폭증했다는 판단은 과하다.** 다수의 UI가 공통 역할과 배치를 쓰고, 일부에만 언어별 차이를 저장하고 있다. 다만 보정 행의 존재가 모두 필요한 보정이라는 뜻은 아니며, 7.05%를 앞으로의 합격 기준으로 삼을 이유도 없다.

63개와 121개는 컴포넌트의 직접 정의를 센 값이다. 별도로 Main의 상속 프리팹 10개 대상에 `localeOverrides` 속성 변경 60개가 있다. 속성 변경과 보정 행은 단위가 달라 합산하지 않았으며, 7.05%는 실제 화면 인스턴스 전체에서 보정이 필요한 비율을 뜻하지 않는다.

테이블의 직렬화 ID를 대조했을 때 세 언어 모두 공통 키에 대응하는 항목이 있었고, 단순한 빈 값 표기는 없었다. 이는 번역의 의미, Unity 참조 연결, 포맷, 글리프와 실제 화면이 모두 통과했다는 뜻은 아니다.

집계 범위, 에셋별 수치와 주요 분석 소스의 SHA-256은 [소스 집계 자료](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationScalability-2026-11-07/source-metrics.json)에 남겼다.

## 3 이미 갖춰진 확장 기반

### 언어 카탈로그

`ProjectSLanguageCatalog`는 코드, 모국어 표기명, Unity Locale 연결, 개발 중인지 출시 상태인지, 별칭, 표시 언어 폴백을 데이터로 관리한다. 새 언어를 등록하기 위해 이 클래스에 언어별 `switch`를 추가할 필요는 없다.

또한 `zh-Hans`와 `zh-Hant`, `pt-BR`과 다른 포르투갈어 지역을 무조건 같은 코드로 합치지 않도록 명시적 별칭을 사용한다. 다른 버전의 클라이언트가 저장한 언어 선호를 표시용 폴백으로 덮어쓰지 않는 검사도 작성되어 있다. 이 설계는 유지하는 것이 좋다. [카탈로그 구현](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/ProjectSLanguageCatalog.cs:83), [확장과 호환성 테스트 소스](/Users/kimseungki/Unity/ProjectS/Assets/Tests/Editor/ProjectSLanguageCatalogTests.cs:52)

### 역할 기반 스타일과 공통 UI

제목, 본문, 버튼, 수치, 타이머 등의 의미를 `UiTextRole`로 분리하고, `UiTextStyle`이 공통 배치 의도와 언어별 보정을 적용한다. 동일 화면의 언어별 복사본을 만드는 방식보다 확장에 유리하다.

원본 상태와 마지막 적용 상태를 나눠 보관하는 부분도 있다. 이 자료는 언어 전환과 적용된 객체의 복제 후 복원을 위한 것이므로, 필드가 많아 보인다는 이유만으로 제거하면 안 된다. 두 상태가 언어 수만큼 각각 늘어나는 구조도 아니다. [스타일 데이터](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:53), [원본과 적용 상태](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:116)

### 언어 목록을 순회하는 번역 검증기

번역 검증기는 이미 카탈로그를 순회한다. 출시 언어의 누락은 오류로, 개발 중 언어의 누락은 경고로 구분하며, 테이블과 공유 키, Addressables 등록, 참조와 포맷을 검사하는 구조가 있다.

표시 언어 선택용 폴백과 번역 항목의 누락 검사를 구분하고, 영어 폴백이 누락을 가려서 출시 검사를 통과시키지 않도록 한 점도 적절하다. 이 검증기를 새로 만드는 대신 적용 범위를 넓히면 된다. [번역 검증기](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLocalizationValidator.cs:70), [포맷 검증기](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLocalizationFormatValidator.cs:30), [빌드 차단과 CI](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLocalizationBuildProcessor.cs:17)

## 4 언어 확장을 어렵게 만드는 지점

### 폰트 테마와 보정 선택이 세 언어에 고정되어 있다

`UiTypographyTheme`는 `english`, `korean`, `japanese` 필드와 세 개의 역할 배열을 직접 가지고 있다. `ProfileCode`는 한국어와 일본어를 제외한 코드를 영어 프로필로 처리한다. `UiTextStyle.FindOverride`와 `EditLocale`도 이 결과를 사용한다.

예를 들어 프랑스어 Locale과 번역을 준비해 카탈로그에 등록해도, 현재 코드 경로는 다음과 같다.

| 처리 | 현재 코드에서 도출되는 동작 |
| --- | --- |
| 카탈로그의 `fr` 선택 | 출시 상태와 Locale이 갖춰지면 처리할 수 있다 |
| 테이블의 프랑스어 문구 | 번역 테이블 경로는 프랑스어를 조회할 수 있다 |
| `GetFont`와 `GetStyle` | 영어 폰트와 역할 프로필을 선택한다 |
| `FindOverride("fr")` | 영어 보정을 찾는다 |
| `EditLocale("fr")` | 프랑스어 전용 보정을 만들지 않고 영어 보정을 반환하거나 생성한다 |

이는 프랑스어를 실제 추가해 실행한 결과가 아니라 현재 분기를 추적한 결과다. **언어 목록은 확장 가능하지만, 화면 스타일은 별도의 세 언어 체계에 묶여 있다.** 특히 새 언어의 보정을 편집하다 영어 설정을 바꿀 수 있는 점은 먼저 해결해야 한다. [폰트 선택](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTypographyTheme.cs:103), [프로필 코드](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTypographyTheme.cs:117), [보정 조회와 편집](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:100)

### 테이블 밖에 세 언어 문구가 남아 있다

| 경로 | 현재 방식 | 새 언어 추가 시 영향 |
| --- | --- | --- |
| 스킬 해금 안내 | `ja`, `en` 외에는 한국어를 반환 | 테이블을 채워도 새 언어 안내가 한국어로 남는다 |
| 콘텐츠 잠금과 성장 안내 | `L(ko, en, ja)` 형태 | 호출부마다 문구 관리가 필요하다 |
| 보스 안내와 시즌 종료 | 세 언어 분기와 단위 조합 | 다른 언어와 복수형을 추가하려면 코드를 수정해야 한다 |
| 입장 TIP | `korean / english / japanese` 필드 | 언어마다 필드와 조회 코드를 추가하게 된다 |
| 시스템 안내 | 테이블과 세 칸짜리 fallback 배열 | 동일 키의 문구를 중복 관리한다 |
| 튜토리얼 | 테이블과 세 언어 원본 배열 | 설치 도구까지 같은 언어 수에 의존한다 |
| 설정 화면 제목 | 한국어와 일본어 외에는 `Language` | 별도의 번역 경로가 남는다 |

`PlayerContentGate.L`의 외부 호출만 현재 3개 파일에 24곳이다. 이 숫자는 전체 하드코딩 문구 수가 아니라 해당 API의 호출 지점 수다. `Assets/Scripts`와 `Assets/_Locale`의 C# 파일 22개에서 언어 코드나 세 언어 프로필 식별자를 발견했지만, 정상적인 기본값과 등록 코드도 포함하므로 22개를 결함 개수로 해석하면 안 된다.

초기화 전 안내에 fallback을 두는 목적은 필요하다. 다만 `SystemUiCopy.Get`은 fallback 사전에 키가 없으면 테이블 조회도 하지 않고 키를 반환한다. 따라서 현재는 테이블에 키를 추가하는 것만으로 모든 시스템 문구를 사용할 수 없다. [스킬 안내](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillPage/SkillUnlockText.cs:5), [공통 콘텐츠 문구](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/PlayerContentGate.cs:51), [입장 TIP](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/StageEntryLoadingStyle.cs:6), [시스템 문구 조회](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/SystemUiLocalizedLabel.cs:108), [튜토리얼 문구](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Tutorial/Presentation/TutorialText.cs:5)

### 서버와 관리자 화면도 세 언어를 전제로 한다

게임 API의 프로필 입력은 `en / ko / ja`만 허용한다. 클라이언트에 새 언어를 등록해도 서버 허용 목록을 바꾸지 않으면 해당 언어 코드의 저장이 거부된다. 이번에 기존 프로필 언어 테스트 3개를 실행했으며, 그중 `fr` 거부 검사가 통과했다. 현재 계약이 실제로 세 언어라는 근거다. [게임 API 입력 검사](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:1786), [실행한 테스트](/Users/kimseungki/Unity/ProjectS/Infrastructure/tests/test_profile_language.py:68)

우편의 클라이언트 응답 클래스는 `ko / en / ja` 필드를 가지고, 관리자 API도 동일한 세 코드만 허용한다. 관리자 화면의 유저 언어 스키마와 우편 스키마 역시 고정되어 있다. 서비스 안내 메시지도 클라이언트와 서버에서 별도 필드로 관리한다. 따라서 폰트만 일반화해도 운영 기능까지 8개 언어가 준비되는 것은 아니다. [우편 응답 클래스](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/PlayerData/Remote/RemoteMailModels.cs:4), [우편 입력 검사](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/src/mail.py:12), [관리자 언어 스키마](/Users/kimseungki/Unity/ProjectS/AdminPortal/src/types/api.ts:50), [서비스 안내 입력](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/src/validation.py:124)

`ProjectSLanguageContractExporter`는 이미 카탈로그를 JSON 계약으로 내보낼 수 있다. 다만 확인한 서버와 관리자 경로가 이 산출물을 소비하는 구현은 발견되지 않았다. 내보내기 기능의 존재와 전체 시스템의 연동 완료를 구분해야 한다. [계약 내보내기](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLanguageContractExporter.cs:33)

### 폰트 준비와 설치 도구의 범위가 고정되어 있다

번역 검증기는 카탈로그를 순회하지만, Font Builder의 국제 폰트 준비는 `en / ja`를 직접 순회하고 전역 폰트 검사도 `ko / en / ja`를 직접 순회한다. 새 언어의 테이블 검사가 통과해도 새 언어 폰트의 준비 상태까지 확인된 것은 아니다.

문자 수집은 `Assets/_Locale/Tables` 바로 아래만 읽는다. 현재 `Tutorial`의 세 언어 테이블은 다른 디렉터리에 있으므로 이 수집 경로에 포함되지 않는다. 이 사실만으로 지금 튜토리얼에 누락 글리프가 있다고 단정할 수는 없지만, 빌드 전 문자를 준비하는 검사 범위에는 빈틈이 있다. [폰트 준비 순회](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSTypographyFontBuilder.cs:70), [문자 수집](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSTypographyFontBuilder.cs:145), [폰트 검사 순회](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSGlobalTypographyAudit.cs:89)

튜토리얼 설치 도구는 한국어·일본어 외 테이블에 영어 열을 선택하고, `victory.title`은 기존 값도 덮어쓴다. 나중에 다른 언어 테이블을 연결한 상태로 재실행하면 해당 키의 실제 번역을 영어로 바꿀 수 있다. 확장 시 설치 도구가 번역과 승인된 스타일을 되돌리지 않는 검사도 필요하다. [튜토리얼 설치](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSTutorialInstaller.cs:468)

### 한국어 호환 필드와 공통 설정의 적용 경로가 다르다

현재 `UiTextStyle`의 한국어는 기존 `korean*` 필드를 읽고, 영어·일본어는 `presentation`과 `localeOverrides`를 읽는다. 또한 `Compact`의 크기 상한에는 영어인지 여부를 직접 구분하는 코드가 남아 있다.

직렬화된 한국어 보정 행 11개도 현재 `Apply`에서 한국어 calibration을 `null`로 넘기므로 읽히지 않는다. 이러한 경로는 설정 화면에서 보이는 값과 실제 적용되는 값의 관계를 이해하기 어렵게 만든다. 현재 승인된 한국어 화면이 잘못됐다는 뜻은 아니며, 호환성 경로를 정리할 때 구분해야 할 관리 부채다. [한국어와 공통 경로](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:283), [한국어 보정 미사용](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:303), [Compact 분기](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTextStyle.cs:348)

### 언어 선택 화면이 카탈로그에서 자동으로 구성되지는 않는다

언어 버튼의 선택 가능 여부는 카탈로그를 확인하지만, `SettingUI.buttons`는 직접 연결된 배열이다. Main에는 영어 기본 프리팹과 한국어·일본어 인스턴스 보정이 있으며, 버튼은 국가명과 국기 이미지 참조도 가진다.

8개 버튼을 수동으로 만드는 작업 자체는 크지 않다. 다만 카탈로그에는 출시 언어가 있는데 설정 화면에는 버튼이 없는 식의 불일치를 검사하거나, 카탈로그를 기준으로 목록을 구성할 필요는 있다. [설정 UI](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/SettingUI/SettingUI.cs:9), [언어 버튼](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/SettingUI/LanguageList_Button.cs:9), [기본 버튼 에셋](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/SettingUI/Button.prefab:214)

## 5 8개 언어에서 실제로 늘어나는 비용

현재 914개 키와 26개 묶음이 그대로 유지된다는 가정으로 계산하면 다음과 같다.

| 항목 | 현재 3개 언어 | 8개 언어 | 증가분 |
| --- | --- | --- | --- |
| 번역 항목 | 2,742개 | 7,312개 | 4,570개 |
| 언어별 String Table 에셋 | 78개 | 208개 | 130개 |
| 언어별 10개 역할 프로필 | 30행 | 80행 | 50행 |

이 수치는 계획을 비교하기 위한 계산이며, 테이블 밖 문구의 이관과 앞으로 추가할 콘텐츠는 제외한다. 테이블과 번역 항목이 늘어나는 것은 정상적인 선형 증가다. 역할 프로필 80행도 각 화면을 8번 따로 구현하는 규모와는 다르다.

반복 비용을 크게 만드는 것은 새 언어마다 여러 코드 파일에 분기를 넣고, 화면별 수치를 전부 복사하고, 설치 도구와 서버 목록을 각각 맞추는 방식이다. 공통 구조를 정리하면 같은 조판 기능을 사용하는 언어의 추가 작업을 번역·프로필·필요한 보정·검수 중심으로 바꿀 수 있다.

**8개 언어가 같은 난이도를 뜻하지는 않는다.**

| 추가 언어의 특성 | 주요 추가 작업 |
| --- | --- |
| 현재 렌더러와 방향이 같은 문자군 | 악센트와 기호, 긴 문구, 복수형, 실제 번역의 화면 수용 |
| 새로운 CJK 범위나 지역 자형 | 글리프와 지역별 자형, 금칙, 아틀라스와 폴백 확인 |
| 결합 부호나 분절 처리가 중요한 문자군 | 조합과 줄바꿈, 부호 위치, 폰트와 렌더러의 실제 조판 확인 |
| RTL과 혼합 방향이 필요한 언어 | 조판, 읽기 방향, 미러링 범위, 숫자·입력·커서의 별도 검증 |

카탈로그의 `RightToLeft`는 현재 조사한 런타임 경로에서는 선언과 조회 속성만 있고, UI 방향 처리에 사용하는 코드를 찾지 못했다. 플래그가 있다는 사실로 RTL 지원이 구현됐다고 보면 안 된다. 추가할 다섯 언어가 아직 정해지지 않았으므로 이 부분의 구현 범위와 일정은 확정할 수 없다.

## 6 권장 구조와 해결법

### 공통 실행 코드와 언어별 데이터를 연결한다

다음 구조로 기존 책임을 정리하는 것을 권한다. 아래의 프로필 레지스트리와 공통 문구 조회 경로는 개선안이며 현재 구현 완료 상태가 아니다.

```mermaid
flowchart TD
    A["언어 카탈로그"] --> B["Unity Locale과 번역 테이블"]
    A --> C["언어별 타이포그래피 프로필"]
    B --> D["공통 문구 조회와 포맷"]
    C --> E["공통 UiTextStyle"]
    F["컴포넌트의 역할과 배치 의도"] --> E
    G["필요한 언어별 화면 보정"] --> E
    A --> H["버전이 있는 서버와 관리자 언어 계약"]
    A --> I["출시 언어를 순회하는 검증"]
```

| 책임 | 권장 관리 위치 |
| --- | --- |
| 어떤 언어를 출시하는가 | 기존 언어 카탈로그 |
| 어떤 문구를 보여주는가 | 기존 String Tables와 문구 소유자 |
| 어떤 서체와 역할 수치를 쓰는가 | 언어별 타이포그래피 프로필 |
| 제목인지 값 열인지 등 의미 | 공통 UI 컴포넌트와 `UiTextStyle` |
| 이 화면에서만 필요한 차이 | 최소한의 언어별 보정 |
| 서버가 어떤 코드를 받는가 | 카탈로그에서 만드는 버전별 계약과 서버 호환 정책 |

프로필은 언어별 에셋 또는 직렬화 목록으로 등록하고, 언어 코드로 조회하도록 한다. `french`, `german` 같은 필드를 계속 추가하는 방식은 피한다. 기존 세 언어의 폰트 GUID와 승인된 실제 수치를 그대로 옮기는 마이그레이션을 먼저 마련한다.

언어별 크기와 행간은 독립적으로 승인한다. 같은 폰트가 필요한 글리프와 굵기를 지원하면 TMP 에셋은 재사용할 수 있지만, 같은 에셋을 쓴다는 이유로 언어별 화면 검수를 합치지는 않는다.

### 문구의 원본을 테이블로 모은다

고정 UI 문구와 동적 문장 템플릿을 String Tables로 이관한다. UI 소유 코드는 키와 값만 넘기고, 언어마다 문장의 순서와 단위를 코드로 조립하지 않도록 한다.

예를 들어 스킬 해금 안내는 `skill.unlock.player_level` 같은 키에 레벨 값을 전달한다. 번역자가 문장 순서를 바꾸거나 단위를 선택할 수 있고, 필요한 문장은 Smart Strings의 복수형과 지역 포맷을 사용한다. Unity Localization은 이러한 포맷 기능을 제공한다. [Unity Smart Strings 공식 문서](https://docs.unity3d.com/Packages/com.unity.localization@1.5/manual/Smart/SmartStrings.html)

초기화 전·오프라인 오류 안내는 작은 로컬 fallback 자료를 유지한다. 이 자료는 같은 번역 원본에서 생성하고, 키와 출시 언어의 일치를 검사한다. 실행 중 번역을 추측하거나 누락 문구를 임의 번역해 채우지 않는다.

현재 `ShopLocalization`은 `InvariantCulture`, `PublicProfileLocalization`은 `CurrentCulture`로 값을 포맷한다. 선택한 게임 언어와 기기 문화권이 다를 수 있으므로, 플레이어용 숫자·날짜·단위의 문화권을 공통 문구 경계에서 명시한다. 저장·통신용 불변 포맷은 별도 책임으로 유지한다. [상점 포맷](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Shop/ShopLocalization.cs:33), [프로필 포맷](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/PublicProfile/PublicProfileLocalization.cs:26)

실제 결제 가격은 게임 언어로 화폐를 추정하지 않고 스토어가 돌려준 현지 가격을 표시하는 경계를 사용한다. 프로젝트에는 이를 위한 `ShopStorePriceFeed`가 있지만, 주석상 실제 스토어 어댑터를 위한 경계이며 이 분석에서 결제 연동 완료를 확인한 것은 아니다. [가격 표시 경계](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Shop/ShopStorePriceFeed.cs:17)

### 공통 배치 의도와 언어별 차이를 분리한다

모든 텍스트에 8개 언어의 폭·높이·위치를 미리 채우지 않는다. 제목, 버튼, 설명과 값 열 같은 공통 관계를 먼저 적용하고 실제 번역이 맞지 않는 곳에만 보정을 둔다.

반복되는 문제는 소유 컴포넌트에서 해결한다. 같은 형태의 스탯 행 30개에 같은 열 보정을 넣고 있다면 행 컴포넌트가 열을 소유하도록 하고, 특정 언어에서만 필요한 폭 차이는 해당 언어의 문맥 설정으로 둔다. 한국어의 RectTransform 수치를 다른 언어에 그대로 복사해서는 안 된다.

현재의 한국어 호환 필드는 승인 화면을 비교하는 버전이 있는 마이그레이션으로 공통 경로에 합친다. 한국어 보정 행 11개는 실제 적용 경로와 대조한 후 정리한다. `authored / applied` 복원과 게임 상태색 보존은 그대로 검증한다. 무제한 상속 구조를 새로 만드는 것보다 적용 우선순위가 분명한 적은 계층이 적합하다.

### 서로 다른 폴백의 목적을 구분한다

| 폴백 종류 | 해결할 문제 | 관리 원칙 |
| --- | --- | --- |
| 표시 언어 선택 | 저장된 선호 언어를 현재 앱이 지원하지 않음 | 선호는 보존하고 표시 가능한 언어만 선택 |
| 번역 항목 | 현재 키의 번역이 없음 | 출시 검사는 누락을 그대로 검출 |
| 스타일 프로필 | 해당 언어의 승인된 프로필이 없음 | 출시 언어에서는 빌드 오류로 드러냄 |
| 폰트 글리프 | 현재 폰트에 특정 문자가 없음 | 문자군과 역할에 맞는 폰트 체인 사용 |

카탈로그의 표시 언어 폴백은 Unity의 키별 번역 폴백을 자동 설정하지 않는다. Unity의 번역 폴백은 Locale의 별도 설정이며, 글리프 폴백과도 다르다. 이 구분을 유지해야 누락을 영어로 덮어 통과시키는 일을 막을 수 있다. [현재 검증기의 구분](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSLocalizationValidator.cs:74), [Unity Locale 폴백 공식 문서](https://docs.unity3d.com/Packages/com.unity.localization@1.5/manual/Locale.html#fallbacks)

### 서버와 관리자 언어 계약을 함께 확장한다

기존 계약 내보내기를 활용해 클라이언트 출시 코드, 서버 허용 목록, 관리자 표시와 입력 검사의 관계를 빌드에서 검사한다. 모든 버전의 목록을 무조건 같게 만드는 규칙은 적절하지 않다. 구버전 앱보다 서버가 더 많은 언어를 알아야 하는 배포 기간도 있기 때문이다.

운영 원칙은 다음과 같이 정한다.

1. 서버가 새 언어 코드와 메시지 형식을 먼저 수용한다.
2. 해당 클라이언트의 출시 언어가 서버 지원 범위에 포함되는지 검사한다.
3. 구버전 앱이 모르는 선호 언어를 표시용 기본값으로 덮어쓰지 않는다.
4. 우편과 서비스 메시지는 언어 수만큼 클래스 필드를 늘리지 않는 형식으로 확장한다.
5. 기존 `ko / en / ja` 응답을 읽는 앱과 관리자 동선의 호환 기간을 둔다.

클라이언트의 통신 파서는 `JsonUtility`를 사용하므로 응답 클래스를 `Dictionary<string, string>`으로 바꾸는 것만으로는 완료되지 않는다. `JsonUtility`는 해당 사전 타입을 직접 지원하지 않는다. 예를 들어 기존 세 필드를 유지하면서 `entries: [{ locale, text }]`를 추가하고, 새 클라이언트가 목록을 조회하도록 하는 호환 가능한 전환을 검토할 수 있다. 최종 API 형식은 기존 소비자와 함께 검증해야 한다. [현재 응답 파서](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/PlayerData/Remote/RemotePlayerDataStore.cs:518), [Unity JSON 직렬화 공식 문서](https://docs.unity.com/en-us/engine/6000.3/manual/programming-environment/code-reload-serialization/script-serialization/json-serialization)

관리자가 우편의 공통 문구를 한 번 입력하는 현재 사용성은 보존한다. 8개 언어 필드를 항상 직접 입력하게 만들 필요는 없다. 공통 문구와 언어별 문구의 소유 방식, 누락 시 표시 순서를 데이터 계약에서 명시하면 된다.

### 도구가 등록된 전체 범위를 검사하도록 바꾼다

폰트 준비와 감사는 카탈로그의 출시 언어 및 연결된 프로필을 순회하도록 한다. 문자 집합은 고정 폴더의 파일명 대신 등록된 String Table Collection, 명시된 동적 문구와 초기화 전 자료에서 수집한다.

설치 도구는 새 언어의 실제 번역을 영어로 덮어쓰거나 승인된 프로필을 과거 기본값으로 되돌려서는 안 된다. 같은 도구를 두 번 실행한 뒤 폰트 GUID, 번역과 프로필, 폴백이 유지되는지 검사한다.

언어 선택 목록은 카탈로그에서 에디터 단계 또는 초기화 한 번으로 구성하거나, 수동 배열과 카탈로그의 일치를 자동 검사한다. UI를 반복해서 열 때마다 전체 계층을 새로 만드는 방식은 필요하지 않다.

## 7 구현 순서와 완료 조건

아래 단계는 권장 작업 순서이며, 이번 분석에서 구현하거나 배포한 내역이 아니다.

| 순서 | 작업 | 완료 조건 |
| --- | --- | --- |
| 1 | 기존 세 언어 기준 확보 | 승인된 한국어와 현재 영어·일본어 에셋 해시, 대표 화면, 복제·언어 왕복 기준 확보 |
| 2 | 프로필과 보정 선택 일반화 | 새 언어 프로필을 데이터로 등록하고, 그 보정이 다른 언어의 설정을 바꾸지 않음 |
| 3 | 문구와 준비 도구 통합 | 테이블 밖 고정 문구를 이관하고, TIP·튜토리얼·초기 안내와 문자 수집까지 연결 |
| 4 | 서버와 관리자 호환 확장 | 새 언어 저장·우편·서비스 안내가 동작하고 구버전의 선호와 응답 호환 보존 |
| 5 | 실제 네 번째 언어로 검증 | 번역·프로필·최소 보정으로 추가하고, 해당 언어의 화면과 기존 세 언어 회귀 통과 |
| 6 | 나머지 언어 확장 | 새 문자군은 조판 검증부터 수행하고 각 언어의 통과 결과를 별도로 관리 |

2~4는 네 번째 언어를 전체 기능으로 출시하기 전에 다뤄야 할 범위다. 언어 선택 목록 자동화와 한국어 직렬화 필드의 정리는 이 과정에서 병행하되, 한국어 마이그레이션을 무리하게 한 번에 끝낼 필요는 없다.

다음 목표 언어 중 현재 렌더러와 방향이 같은 언어 하나를 먼저 적용하면, 구조 일반화의 효과와 실제 번역 검수량을 확인하기 쉽다. RTL이나 복잡한 조판이 필요한 언어를 목표에 포함한다면 대표 화면에서 조판 가능 여부를 일찍 확인해 일정의 불확실성을 줄인다.

## 8 개선 후 확인할 기준

### 새 언어 추가 작업의 범위

현재와 같은 조판 기능을 쓰는 언어라면 카탈로그, 번역, 승인된 프로필과 필요한 보정을 등록하는 것으로 추가할 수 있어야 한다. 일반 UI 기능마다 새 언어 분기를 추가하는 일이 반복되면 개선이 충분하지 않은 것이다.

출시 언어의 프로필이 빠졌을 때 영어 프로필로 조용히 처리하지 않고 검사에서 실패해야 한다. 개발 중 언어의 번역 경고와 출시 차단은 기존 카탈로그 정책을 유지한다.

### 언어별 화면과 생명주기

제목·긴 설명·스탯 열·아이콘과 가격 버튼·보상 Grid·HUD·초기화 전 오류·튜토리얼·우편을 실제 문구와 동적 값으로 확인한다. 반복 활성화, 적용 상태 복제, 풀 재사용, 씬 이동과 언어 왕복을 포함한다.

8개 언어의 서로 다른 언어 간 전환은 방향을 구분하면 56개 조합이다. 자동 상태 검사는 이 조합을 활용할 수 있고, 모든 조합의 모든 화면을 사람이 같은 깊이로 캡처할 필요는 없다. 각 언어의 전체 화면 검수와, 원본 복원·복제·다른 문자군 전환의 자동 검사를 나누어 운영한다.

PseudoLocale의 문구 확장 검사는 새 UI의 공간 위험을 조기에 찾는 데 쓴다. 실제 번역과 조판의 합격을 대신하지 않는다. 기존 30% 확장 도구를 활용하되 실제 긴 문구도 검사한다. [프로젝트의 확장 검사](/Users/kimseungki/Unity/ProjectS/Assets/Editor/ProjectSGlobalTypographyAudit.cs:73), [Unity Pseudo Localization 공식 문서](https://docs.unity3d.com/Packages/com.unity.localization@1.5/manual/Pseudo-Localization.html)

### 성능과 메모리

언어 수가 3개에서 8개가 된다고 매 프레임 UI 처리량이 그 비율로 늘어나는 것은 아니다. 현재 문자열 준비도 선택된 Locale의 테이블을 대상으로 한다. 반면 폰트 테마는 Resources에서 로드되며 여러 언어의 폰트를 직접 참조하므로, 선택한 언어의 폰트만 독립적으로 로드하고 해제하는 구조로 보기는 어렵다. [선택 언어 테이블 준비](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/LocalizationWarmup.cs:55), [테마 로드](/Users/kimseungki/Unity/ProjectS/Assets/_Locale/UiTypographyTheme.cs:97)

새 문자군의 아틀라스와 폴백이 늘어날 때 실제 플레이어의 시작 시간, 언어 전환 시간과 폰트 메모리를 측정한다. 예산을 넘는 경우 언어별 Addressables 폰트 로드와 해제를 도입한다. 라틴 문자권에서 기존 폰트를 재사용할 수 있는 경우까지 처음부터 별도 다운로드 체계를 강제할 필요는 없다.

공유 머티리얼은 필요한 조합 수 안에서 안정화되어야 하며, 반복 전환이나 팝업 재사용으로 계속 늘어나면 실패다. 언어 누락을 보완하려고 매 프레임 씬 전체 텍스트를 검색하는 방식은 도입하지 않는다.

## 9 유지해야 할 품질과 예외

설정 수를 줄이기 위해 다음 계약을 훼손해서는 안 된다.

- 한국어 승인본과 기존 폰트 GUID를 보존한다. 다른 언어의 크기와 행간을 한국어 값으로 통일하지 않는다.
- 같은 서체와 실제 굵기의 TMP를 역할마다 새로 만들지 않는다.
- 숫자라는 이유로 일반 가격·타이머·스탯의 언어별 정책을 생략하지 않는다.
- Main 재화 바의 지정된 14개 텍스트, 두 피해 숫자 프리팹, 런타임 플레이어 레벨, 보상 카드 수량의 원본 유지 예외는 유지한다. 예외를 다른 숫자 UI로 확대하지 않는다.
- 자동 축소·자간 압축으로 모든 넘침을 해결하지 않는다. 영역과 열, 허용 줄 수, 역할의 최소 크기를 먼저 확인한다.
- 번역 연결과 폰트 적용을 따로 검사하고, 영어 폴백이나 추측 번역으로 누락을 숨기지 않는다.
- 새 폰트 원본이나 TMP가 필요하면 사용자가 다운로드와 제작을 맡는 현재 절차를 따른다. 기존 Sen과 Noto Sans JP를 먼저 확인하며 새 에셋을 임의 제작하지 않는다.

공통 역할과 UI 의도는 공유하되, 실제 서체·크기·행간·필요한 배치 차이와 통과 결과는 언어별로 관리한다. [다국어 공통 정책](/Users/kimseungki/Unity/ProjectS/Docs/TypographyReferences/MultilingualTypographyPolicy.md:15), [프로젝트 작업 지침](/Users/kimseungki/Unity/ProjectS/AGENTS.md:7)

## 10 분석의 확인 범위

현재 파일을 직접 조사하고 과거 문서의 집계값을 현재 수치로 재사용하지 않았다. 소스 감사는 597개 의존 경로를 확인했으며, 그중 80개 에셋에서 TMP 정의를 집계했다. 외부 프리팹의 원본 정의와 상속·런타임 생성 결과는 같은 단위가 아니므로, 921개를 화면의 전체 텍스트 수나 역할 적용률로 해석하지 않는다.

직렬화상 역할이 없는 정의 34개 중 19개는 소스 감사에서 명시된 원본 유지 예외였다. 나머지 15개에는 외부 프리팹 정의 12개와 Main 정의 3개가 포함되므로, 상속 보정과 런타임 소유자를 확인하지 않고 15개의 실제 표시 결함으로 집계하지 않았다.

확인한 사항은 다음과 같다.

- 현재 카탈로그, 프로필과 보정 선택, 번역 테이블, 초기화 전 fallback, 동적 문구와 생성·복원 경로의 소스.
- 폰트 준비와 검증 범위, 튜토리얼 설치 도구, 언어 선택 UI의 연결 방식.
- 게임 API, 관리자 API와 관리자 UI의 언어 코드 및 다국어 메시지 형식.
- `python3 -B Infrastructure/tests/test_profile_language.py -v` 실행 결과 3개 통과. CloudFormation의 Python 함수를 추출한 로컬 테스트이며 실제 API 호출이나 배포는 수행하지 않았다.
- 주요 분석 소스의 SHA-256과 현재 집계 자료 저장.

이번 작업은 구조 분석과 보고서 작성이다. Unity 렌더링, 현재 소스의 C# 테스트 전체, 실제 서버 왕복, 플레이어 빌드와 iOS 실기기 검사를 새로 수행하지 않았다. 따라서 현재 세 언어의 화면 완전성이나 성능, 향후 언어의 조판 통과를 새로 인증하는 보고서는 아니다.

**권고는 기존 구조를 유지하면서 네 번째 언어 출시 전에 프로필 선택, 테이블 밖 문구, 준비 도구와 서버 계약을 정리하는 것이다.** 이 작업을 먼저 하면 이후의 언어 추가는 데이터와 검수 중심으로 진행할 수 있다. 실제 번역과 문자군별 품질 확인에는 계속 비용을 배정해야 한다.
