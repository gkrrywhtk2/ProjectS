# 영어·일본어 폰트 구현 기록

2026-10-31 · 원본 ProjectS / Unity 6000.3.13f1 · 한국어 완료본을 기준으로 적용.
상태: 영어·일본어 적용 및 원본 Unity Editor/Play Mode 검증 완료. 실제 기기·온라인 서버 동선·모바일 플레이어 빌드는 미검증이다.

후속 룬 퓨전 버튼 누락과 검사 보완은 [버튼 경계 후속 기록](ButtonContainment/README.md)을 참고한다.
현재 결과는 Edit 130/130, Play 50/50, 캡처 372장이다. 프레임 기반 테스트 3개는 별도 테스트 어셈블리의 실제 플레이어 루프에서 실행한다.
아래의 최초 적용 회귀 분류와 후속 수정 직전 기준 한국어 61/62장 픽셀 일치는 서로 다른 체크포인트다. 합성 결과 1장은 실제 누락을 수정했다.

## 적용 범위

빌드 씬·자체 프리팹/Resources와 참조된 외부 프리팹을 재조사했다. 최신 정적 범위는 570개 의존성,
73개 씬/프리팹, TMP 직접 정의 881개다. 모두 명시 역할이 있고 다른 uGUI Text/TextMesh 정의는 없다.
Main의 상속까지 해석한 실제 TMP 1,302개에 ko/en/ja 각각 역할·프로필 폰트가 연결된다.
`source-audit-after.json`, `resolved-ko.json`, `resolved-en.json`, `resolved-ja.json`을 참고한다.

로비·상점·영웅·장비·룬·스킬 선택·스킬 상세·던전·보상·우편·설정·확인창·전투 HUD·결과·로딩을 포함한다.
가격·수량·레벨·타이머·퍼센트·피해/회복 수치도 같은 정책을 적용한다. 런타임 생성은
PlayerContentGate, StageEntryLoading, BackendStartupLoadingView, PlayerProgressionPresentation,
BossRankingPopup/BossRankRewardPopup, ItemFrameData, PublicProfile의 실제 생성/바인딩 경로를 확인했다.
플레이어용 IMGUI 두 경로도 언어별 실제 원본 서체를 사용한다. SkillProgressDebugPanel은
`IsPanelAllowed()`가 Editor/Development Build로 제한하는 개발 도구이므로 출시 UI 범위에서 제외한다.
게임용 UI Toolkit 문서는 없다.

## 구현 구조

- 영어 Sen 800/700/500, 일본어 Noto Sans JP 800/700/500 기존 에셋을 사용했다. 6개 TMP GUID와 원본 해시를 보존했다.
  한국어 Gmarket의 서체·Sampling 90·Padding 9·2048²·공유 연결을 유지했다. 새 폰트 다운로드나 TMP 제작은 필요하지 않았다.
- UiTypographyTheme의 ko/en/ja 역할 프로필과 머티리얼 캐시를 분리했다. Body/Label/Numeric은 실제 Bold,
  Caption은 Medium, Title/Display/전투 강조는 실제 ExtraBold다. 일본어 Action은 Bold, 영어 Action은 ExtraBold다.
- UiTextStyle의 `presentation`은 정렬·표면·열/행·아이콘과 버튼/배지 관계를 공유하고 `localeOverrides`로 언어 차이를 관리한다.
  기존 한국어 필드는 호환 경로로 유지해 승인된 한국어 수치를 바꾸지 않는다. 881개 정의와 Main의 상속 보정을 마이그레이션했다.
- Numeric 건너뛰기와 비한국어 원본 폰트 복원 예외를 제거했다. 원본 매핑/Ignore보다 명시 역할이 우선한다.
  언어 왕복 시 작성 상태, 마지막 적용 상태, LayoutElement 제약, 최대 줄 수를 구분해 복제/풀링에도 누적되지 않는다.
- 새 언어의 폰트 행 높이와 외곽선 좌우 여백을 확보한다. LayoutGroup이 소유한 크기는 재사용하는 LayoutElement로 전달한다.
  전체 중앙 정렬이나 무제한 Auto Size를 사용하지 않는다. 자동 축소는 문맥 최소값과 목표 크기의 90% 중 큰 값까지다.
- 9개 에셋의 40개 정의에 좁은 로비 버튼, 알림 배지, 큰 경험치 분수, 보상 제목, 스탯 열, 던전 설명 등의 언어 보정을 저장했다.
  `layout-calibrations.json`이 경로·스타일 ID·이유·값의 계약이다. 영어·일본어 스탯명은 48%, 값은 52% 열을 쓴다.
  짧은 영어 단어가 중간에서 갈라진 Penetration 사례를 실제 프리팹 테스트로 재현해 고쳤다.
- 로딩·연결 오류·서비스 안내 27개를 ButtomUI의 안정 키로 연결했다. 테이블 초기화 전 fallback과 열린 상태의 언어 변경을 지원한다.
  기존 한국어 문구를 보존하고 서버 메시지는 ko/en/ja를 선택한다. Rune의 좁은 비용 라벨은 Fusion Cost / 合成費用으로 다듬었으며
  Stage 영어 확인문의 `ou will` 오탈자를 고쳤다. 번역은 스타일 코드가 추측해 치환하지 않는다.
- 실제 4스테이지에 등장하는 실드 에그의 이름·설명 2개 키를 Unity Localization API로 연결했다.
  MonsterPopupUI는 팝업이 열린 상태의 언어 변경과 재개방 때 실제 몬스터 데이터에서 문구를 갱신한다.

## Unity의 글로벌 대응 기능

| 기능 | 실제 반영과 증거 |
| --- | --- |
| TMP Dynamic + Multi Atlas | 고정 UI 문자를 예열하고 혼합 닉네임은 동적으로 보완. 임시 테스트 폰트의 추가 아틀라스로 실제 서브메시 텍스처/외곽선을 검사한다. 프로덕션 아틀라스를 역할별로 복제하지 않는다. |
| 직접 글리프와 폴백 구분 | 빌드 전 모든 ko/en/ja 고정 문자의 직접 포함을 검사한다. 영어→JP→KR, JP→KR의 종단 폴백으로 순환을 막고 일본어 고정 한자는 JP 자형으로 유지한다. |
| 빌드에서 예열 보존 | en/ja의 Clear Dynamic Data on Build를 끈다. 사용자 이름용 Dynamic은 유지하며 원본 폰트 데이터 포함도 검사한다. 한국어의 기존 Clear=false는 유지하고 새 안내에 필요한 글리프만 추가했다. |
| 셰이더 변형 보존 | 모바일 SDF의 OUTLINE_ON을 활성화하고, outline/light × clip × alpha clip 8개 조합을 ShaderVariantCollection 및 Graphics > Preloaded Shaders에 등록한다. 런타임 키워드가 빌드에서 제거되지 않게 한다. |
| CJK 금칙 처리 | 기존 TMP Leading/Following Characters를 유지하고 실제 일본어 메시로 행두의 、。）」』와 행말의 （「『를 검사한다. 숫자·단위·타이머는 Numeric/Timer의 NoWrap으로 묶는다. |
| Pseudo Localization | Native PseudoLocale/Expander로 실제 UI 4개를 30% 확장해 캡처한다. `pseudo-en/`은 향후 문구 변경의 공간 탐색용이다. 이 스트레스 결과를 현재 실제 en/ja의 실패나 추가 언어 지원 완료로 해석하지 않는다. |
| Device Simulator | UnityEngine.Device.Screen으로 런타임 Safe Area를 읽는다. 1284×2778, safeArea (0,102,1284,2535)의 로딩 UI를 3개 언어에서 실제 Game/Simulator 화면으로 캡처했다. |
| Unity Profiler API | 핵심 8개 폰트의 아틀라스 수·Editor 메모리를 기록한다. `unity-global-readiness.json`의 Editor 수치는 실기기의 GPU/전체 앱 메모리 측정이 아니다. |
| 빌드 전 게이트 | IPreprocessBuildWithReport가 글리프·Dynamic/Multi Atlas·합성 Bold·원본 데이터·셰이더 변형 누락을 검사한다. 누락 시 명확히 빌드를 중단하고 Builder 실행을 안내하며 새 폰트를 임의 생성하지 않는다. |

Unity 공식 근거: [TMP Font Assets](https://docs.unity.cn/Packages/com.unity.textmeshpro%404.0/manual/FontAssets.html),
[TMP Fallback](https://docs.unity.cn/Packages/com.unity.textmeshpro%404.0/manual/FontAssetsFallback.html),
[Localization Pseudo Localization](https://docs.unity3d.com/Packages/com.unity.localization@1.5/manual/Pseudo-Localization.html),
[Smart Strings](https://docs.unity3d.com/Packages/com.unity.localization@1.5/manual/Smart/SmartStrings.html),
[Shader keyword inclusion](https://docs.unity3d.com/cn/2022.3/Manual/shader-conditionals.html),
[Device.Screen](https://docs.unity3d.com/jp/current/ScriptReference/Device.Screen.html).
구현 API의 실제 가용성은 설치된 패키지 코드와 원본 Editor 컴파일/테스트로 확인했다.

## 검증과 캡처

- EditModeTests.xml: 130/130 통과. PlayModeTests.xml: 50/50 통과. 실패·건너뜀 0. 실제 프레임 시나리오 3개는 별도 Play Mode 테스트 어셈블리에서 실행한다.
- final/, final-compact/: 페이지 기준 1170×2532와 짧은 1170×2080. 각 186장, 총 372장.
  실제 번역/소유 코드, 11개 스킬 데이터, 실드 에그, 룬 탭·합성 결과, 최대값 스트레스를 포함한다.
  독립 카드·월드 수치·확인창 등의 고정 크기 fixture는 같은 크기로 두 폴더에 포함된다.
  파일별 실제 해상도는 verification-summary.json에 기록했다.
- runtime/: 390×844의 실제 생성 로딩/프로필과 1284×2778 Device Simulator 캡처. locale가 붙은 9개 PNG가 이번 결과다.
- before-ko/, before-enja/: 작업 전 캡처. 데이터 바인딩이 보강된 화면은 픽셀 회귀와 같은 기준으로 비교하지 않는다.
- 검사는 overflow/truncated와 실제 글리프+SDF 경계를 함께 기록한다. 폰트 메트릭의 비어 있는 ascender/descender는
  실제 글자 잘림과 구분하며 원래 metricBoundsOverflow도 남긴다. 스크롤에 의해 culled된 항목은 별도로 기록한다.
- en/ja의 표시 중인 텍스트는 두 캡처 세트 모두 overflow·truncated·실제 글리프/SDF 경계 넘침 0이다.
  Main의 실제 1,302개 TMP는 각 언어에서 미지정 역할·잘못 연결된 폰트 0이다.
- Localization 검증은 25개 컬렉션, 75개 테이블, 828개 키, 2,484개 번역에서 오류 0이다.
  남은 경고 22개는 빈 몬스터 설명 3개, 현재 표시 목록에 없는 분열 자식의 개발용 필드 2개,
  현지화된 RuneData에서 문구를 얻는 선택적 RewardItem 필드 17개다.
  경고를 숨기지 않고 localization-warning-classification.json에 현재 사용 경로와 재검토 조건을 남겼다.
- 한국어 기준 41장은 34장 픽셀 일치다. 차이가 있는 7장은 실제 데이터로 바뀐 일일 보상·룬 합성·확률표·언어 선택,
  preview stretch 영역을 명시한 로비, dim 배경이 달라진 확인창·프로필이다. 같은 배경/데이터의 픽셀 회귀로 통과시키지 않았다.
  로비의 문구·서체·크기·하한·정렬·Rect 크기는 동일하며, 승인된 한국어 스타일/레이아웃 설정 보존도 별도로 검사했다.
  세부 비교는 korean-regression-pixels.json 및 korean-regression-review.png에 있다.
- Gmarket Bold는 486→493자, Medium은 469→488자로 현재 고정 안내에 필요한 글리프만 추가했다.
  샘플·아틀라스·굵기 설정은 보존했다. 검증 중 생긴 종단 Noto KR의 동적 캐시는 시작 상태로 되돌렸다.
- Native global audit 오류 0, 핵심 8개 폰트 아틀라스의 Editor 메모리는 65,021,345바이트(약 62.01 MiB)다.
  ShaderVariantCollection 8개 조합의 보존 및 직접 글리프·원본 데이터·빌드 예열 설정을 확인했다.

[검증 집계](verification-summary.json) · [대표 화면 비교](overview.png) · [소스 입력 해시](final-inputs.json)

## 남은 확인과 의도된 예외

온라인 서버 데이터를 바꾸는 실제 보상 수령·구매·우편 처리, 모든 튜토리얼 진행 동선, iOS/Android 플레이어 빌드,
물리 기기의 GPU/폰트 메모리와 첫 실행 성능은 검증하지 않았다. 격리 UI와 실제 Play Mode 콜백 검증은 이 동선들의 대체 증거가 아니다.
현재 지원/검증 언어는 ko/en/ja다. 아랍어·인도계 등 새 문자권의 shaping/RTL/입력, 중국어 지역 자형,
모든 사용자 입력 문자·결합 이모지까지 지원 완료로 표시하지 않는다. 새 언어는 문자 지원·조판·테이블 형식·실제 화면을 별도 통과해야 한다.

한국어 상점 가격 5개의 SDF/음수 side bearing이 content-sized 텍스트 자체 Rect를 조금 벗어난다.
기존 한국어 캡처와 동일하고 가격 컨테이너 내부의 마스크 없는 여유 영역에 표시되며 잘림은 없다.
한국어 승인본 보존을 위해 이 기존 배치는 유지했다. 경고 원본과 판정은 `verification-summary.json`에서 추적한다.

## 2026-11-02 스테이지 입장 TIP 확장

사용자가 채택한 후보 1·2·5·7·9·12·14만 `StageEntryLoadingStyle.tips`의 7개 항목으로 반영했다.
한국어는 채택 문구를 유지하고 영어·일본어 번역을 함께 등록했다. 기존 Body 역할, 언어별
폰트·크기 범위·공유 머티리얼과 화면 영역은 유지한다. 일본어 치명타 설명은 단어가 잘리지 않도록
그 문구에만 의미 단위 줄바꿈을 넣었다. TIP 제목·로딩 상태·에너지 수량의 기존 역할도 유지한다.

그림은 기존 HeroData의 수리·모키·덩크·펑키·이그니·캐논·테코·피코 CardImage 8개를 연결했다.
모두 AssetDownloads의 기존 스프라이트이며 새 그림이나 TMP를 만들지 않았다. TIP 7개와 그림 8개는
독립적인 순환 목록에서 각각 한 번씩 표시한 뒤 다시 섞는다. 목록 경계의 연속 중복도 방지한다.
전투와 독립된 System.Random을 사용하며, 화면을 재사용하고 새 입장 및 기존 6초 교체 시점에만
항목을 바꾼다. 언어만 변경할 때는 같은 TIP·그림을 유지한다. 기존 최소 표시 시간·덮기/열기·입력 차단·
취소 세대 처리는 유지하며, 영웅 소유자 검색은 이 표시 경로에서 제거했다.

Font Builder의 문자 수집에 실제 TIP 카탈로그를 포함해 빌드 preflight도 새 문구를 검사한다.
기존 Gmarket Bold/Medium, Noto Sans JP 800/700/500에 빠진 글리프만 추가했다. GUID·원본
서체·아틀라스 크기·Padding·Dynamic/Multi Atlas·Clear on Build 설정을 유지하고 기존 글리프는
제거하지 않았다. Main과 StageEntryLoading 프리팹은 작업 전 해시를 유지한다.

원본 Unity Editor의 Edit Mode 23/23, Play Mode 14/14를 통과했다. 순환 목록 100회 반복의 공정성·경계 중복,
56회 입장/장기 대기 교체·계층 재사용·전투 RNG 보존·언어 왕복·빈 그림 목록 폴백·입장 비용·취소·
timeScale 0에서 종료·기존 로비 집계 지연 회귀를 검사했다. Play Mode 결과는 기존 로딩 lifecycle
검사이며 새 그림의 장기 대기 전환 자체는 Edit Mode에서 실제 Update 경로를 명시 호출한 검증이다.

한국어: 실제 승인된 7개 문구를 1170×2532와 1170×2080으로 14장 렌더했다. 영역 초과·잘림 0,
두 비율의 대표 긴 문구를 시각 확인했다. 영어: 실제 번역 7개·두 비율 14장, 영역 초과·잘림 0 및
대표 화면 시각 검사를 확인했다. 일본어: 실제 번역 7개·두 비율 14장, 영역 초과·잘림 0 및
두 비율 대표 화면과 치명타 설명의 의미 단위 줄바꿈을 확인했다. 전체 카탈로그의 폰트 preflight
오류 0이며 캡처 중 서로 다른 영웅 8종을 모두 표시했다. 캡처는 실제 프리팹을 복제한 Editor
렌더이며 저장된 100×100 overlay 루트에 런타임 Canvas가 제공하는 viewport를 fixture에서 부여했다.
실제 온라인 스테이지 입장 완료 동선·실기기·모바일 빌드는 미검증이다. FPS 개선 측정은 수행하지 않았다.

결과·작업 전 폰트 백업·추가 글리프·원문 목록·소스 해시·렌더 42장은 `Logs/StageEntryTips/`에 있다.
