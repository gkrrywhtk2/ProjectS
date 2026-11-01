# ProjectS UI Typography

2026-11-01 후속 사용자 지시: Main의 `Group_ResourceBar` 내부 재화 수량·에너지 회복 시간은 씬 원본 폰트·공유 머티리얼·크기·배치를 언어와 관계없이 유지한다. 해당 5개 그룹의 텍스트 14개에만 `UiTextStyle` 대신 `LocalizedFontIgnore`를 사용하며 실제 값 갱신은 유지한다. 다른 가격·타이머·Numeric에는 확대하지 않는다.

2026-11-01 후속 사용자 지시: 보상 획득 카드의 수령 수량(`ItemFrameData.count`)은 원본 씬·프리팹의 폰트·공유 머티리얼·자동 크기·배치를 모든 언어에서 유지한다. 수량 값은 Bind에서 계속 갱신한다. 해당 텍스트만 `UiTextStyle` 대신 `LocalizedFontIgnore`로 명시하며 제목·안내·상점 확률 행·다른 Numeric에 확대하지 않는다.

2026-11-01 후속 사용자 지시: 전투 HUD 런타임 레벨 `InGameTopSlider.lv`(Main의 `Text_LV`, 예: `20/20`)은 씬에서 작성한 폰트·공유 머티리얼·배치를 모든 언어에서 유지한다. 이 텍스트에만 `LocalizedFontIgnore`를 사용하고 `UiTextStyle`을 연결하지 않는다. 다른 Numeric과 타이머에는 확대하지 않는다.

공통 작업 규칙은 `Docs/TypographyReferences/MultilingualTypographyPolicy.md`를 따른다.
실제 프로필은 `Assets/Resources/UI/UiTypographyTheme.asset`, 화면 의미와 언어별 보정은
각 TMP의 `UiTextStyle`에 저장한다. 번역 문구는 Localization 테이블과 해당 UI 소유 코드가 관리한다.
검증 기록은 `Docs/TypographyReferences/MultilingualImplementation/`을 참고한다.

## 언어별 서체와 역할

| 역할 | 한국어 | 영어 | 일본어 |
| --- | --- | --- | --- |
| Title / Display | Gmarket Sans Bold | Sen ExtraBold 800 | Noto Sans JP ExtraBold 800 |
| SectionTitle / Body / Label / Numeric | Gmarket Sans Bold | Sen Bold 700 | Noto Sans JP Bold 700 |
| Action | Gmarket Sans Bold | Sen ExtraBold 800 | Noto Sans JP Bold 700 |
| Timer / CombatNumeric | Gmarket Sans Bold | Sen ExtraBold 800 | Noto Sans JP ExtraBold 800 |
| Caption | Gmarket Sans Medium | Sen Medium 500 | Noto Sans JP Medium 500 |

숫자·가격·타이머도 프로필 전체를 적용한다. Numeric 전체를 원본 폰트로 복원하는
예외는 없다. `ko-*`, `ja-*`, `en-*`는 해당 기본 프로필로 연결하고 미등록 코드는 영어를 사용한다.
원본 TTF와 기존 TMP GUID를 유지한다. 같은 굵기의 역할별 아틀라스를 추가하지 않는다.

2026-11-01 사용자 지시: 몬스터 피격과 박스 HP 피해 숫자는 언어 독립이다.
`Assets/Prefabs/UI/DamageFont_Root.prefab`과 `Assets/Scripts/UI/BoxDamage/BoxDamageText.prefab`은
기존 폰트·공유 머티리얼과 연출 크기를 그대로 사용한다. 두 프리팹에서 `UiTextStyle`을 제거하고
`LocalizedFontIgnore`와 `DamageText`/`HpDamageText`로 소유권을 명시한다. 언어 변경 이벤트를 구독하지
않으며 문자열 변환 대신 재사용 문자 버퍼에 정수를 기록한다. CombatNumeric 열은 일반 역할 계약이며
이 두 프리팹에 재적용하지 않는다. 검사 도구는 이 예외를 별도 집계하고 누락 역할을 대신 생성하지 않는다.

한국어의 승인된 크기·정렬·레이아웃은 기존 `korean*` 직렬화 필드에서 읽어 호환성을 유지한다.
영어·일본어는 독립된 `englishStyles` / `japaneseStyles`의 크기·최소/최대·외곽선·행 높이를 사용한다.
크기는 픽셀이 아닌 기준 Canvas 단위이며 `referenceScale`은 작성 배율을 보정한다.
애니메이션의 현재 배율이나 Auto Size가 계산한 현재 fontSize를 새 원본으로 흡수하지 않는다.
월드 TMP는 기존 월드 단위를 유지한다.

## 화면 의미와 언어별 보정

`presentation`은 표면·강조색·정렬·열/행·아이콘과 비용 행·배속 배지 같은 공통 배치 의도다.
`localeOverrides`는 언어별 pointSize, 실제 너비/높이, 위치 차이, 값 열, 정렬, 여러 줄 허용과
최대 줄 수, LayoutGroup 안의 최소 너비를 저장한다. 일반적인 새 UI는 공통 의도를 먼저 지정하고
실제 번역이 맞지 않는 문맥만 보정한다. 오래된 필드는 런타임에 한 번 마이그레이션한다.

제목·버튼·독립 상태 안내는 중앙, 스킬 선택 카드의 이름/설명과 던전 제목/본문은 같은 왼쪽 시작선을 쓴다.
능력치 항목과 값은 열을 나눈다. 증가 값이 있을 때만 현재 값과 증가 값을 위/아래로 나눈다.
보상 수량은 카드 내부 하단, 배속은 재생 버튼 오른쪽 아래 모서리다. 모든 텍스트를 중앙으로 바꾸지 않는다.

Compact는 작은 반복 컨트롤에만 사용한다. 자동 축소는 역할 최소값과 목표 크기의 90% 중 큰 값까지다.
넘침은 영역·열·여백·줄 수부터 조정한다. 영어·일본어에는 실제 폰트 행 메트릭에 필요한 최소 높이와
SDF 외곽선의 좌우 내부 여백을 확보한다. LayoutGroup 자식은 재사용하는 LayoutElement로 제약을 전달한다.
언어 왕복 때 원본 제약을 복원한다. 스킬 스탯의 en/ja 이름은 48%, 값은 52% 열을 사용한다.
짧은 영어 단어는 한 줄을 유지하고 긴 항목명은 단어 사이에서 여러 줄을 허용한다.

## 공유 머티리얼과 상태

캐시 키는 (폰트, 역할, 언어 프로필 코드, 표면)이다. 같은 조합은 같은 Material을 재사용한다.
텍스트마다 `fontMaterial`을 생성하지 않는다. 흰 글자와 #151018 외곽선이 기본이며 Light는
#182030 글자와 무외곽선이다. 등급·피해·회복·부족·비활성 알파 등 게임 상태색을 보존한다.
장식 그라데이션과 합성 Bold/Italic/UpperCase/SmallCaps는 제거한다.

TMP의 글자 면을 보존하도록 Face Dilate와 외곽선을 함께 적용한다. 영어·일본어의 모바일 SDF
셰이더는 `OUTLINE_ON` 키워드도 활성화한다. 밝은 표면에서는 끈다. 추가 아틀라스와 폴백의
서브메시에는 TMP Match Material Preset을 사용해 해당 아틀라스 텍스처와 표현을 유지한다.
실제 700/800 에셋을 weight table에 연결하며 합성 boldStyle/boldSpacing은 0이다.

영어는 역할에 맞는 JP Bold/Medium, 그다음 KR Bold/Medium을 폴백으로 사용한다.
JP는 KR을 종단 폴백으로 사용한다. Gmarket→JP 경로가 있으므로 JP→Gmarket 순환을 만들지 않는다.
고정 문구는 기본 폰트에 예열하며 폴백은 혼합 닉네임 등 지원 문자군의 보완에 사용한다.

## 런타임 적용

```csharp
// 실제 영역과 데이터 바인딩 후 의미를 지정한다.
var style = UiTextStyle.SetRole(text, UiTextRole.Body);
style.Configure(UiTextSurface.Default);
style.SetAlignment(TMPro.TextAlignmentOptions.MidlineLeft);
style.Apply();
```

`SetValueRow()`는 값의 위/아래 영역을 갱신한다. 기존 `ConfigureKorean`, `SetKoreanAlignment`,
`SetKoreanRow` API도 공통 의도를 함께 갱신한다. `SetKoreanRole`의 이름은 이전 API 호환을 위해
남아 있으나 명시한 역할은 모든 활성 언어 프로필에 적용한다. 사용하지 않는 legacyRole/koreanOnly로
Numeric이나 다른 언어의 명시 역할을 막지 않는다.

명시적 UiTextStyle은 LocalizedFontIgnore와 원본 폰트 매핑보다 우선한다. 역할 없는 외부 UI에만
이전 매핑을 쓴다. OnEnable·번역 변경·데이터 Bind 후 적용하고, 생성 상태가 0폭인 보상 Grid에서는
카드 비례 영역을 사용해 최종 배치 후 옆 카드로 밀리지 않게 한다.

원래 작성 상태와 마지막 적용 상태를 직렬화해 적용 상태에서 복제해도 한국어→영어→일본어→한국어로
돌아올 수 있다. 외부에서 갱신한 상태색과 텍스트는 보존한다. 무료/숫자 가격 전환 등에는
`AuthoredFont` / `AuthoredMaterial`, 다른 텍스트를 상속할 때는 `InheritTypeface()`를 사용한다.
상점 확률표의 Light 표면과 IMGUI 서비스 안내에도 현재 언어의 실제 굵기를 적용한다.

로딩·연결 오류·서비스 상태 문구는 `SystemUiLocalizedLabel`과 `ButtomUI/system.*` 키로 관리한다.
테이블 초기화 전에는 같은 키의 명시적 3개 언어 fallback을 쓴다. 열린 안내는 언어 변경에 갱신된다.
서버가 제공한 메시지는 `SetRaw`로 별도 소유하며 서버의 ko/en/ja 메시지 중 현재 언어를 선택한다.

## 도구와 검증

`Tools > ProjectS > Typography > Create Missing Font Assets`는 기존 Gmarket/Sen/Noto JP를 연결한다.
승인된 역할 프로필과 화면 보정은 덮어쓰지 않는다. en/ja TMP가 없으면 새로 만들지 않고 오류로 알린다.
`PrepareInternational()`은 실제 누락 문자만 추가하고 모든 문자의 직접 포함을 검사한다.
TMP가 이미 있는 글자 전체를 missing으로 반환하는 경우를 실제 누락으로 오판하지 않는다.

- `Run Typography Tests`: 실제 프리팹·언어별 역할·모바일 외곽선·최대값·추가 아틀라스·Builder 반복 실행.
- `Run Korean Lifecycle Tests`: 이름은 호환용이며 ko/en/ja 반복 팝업·언어 왕복·복제·씬 이동·로딩 안내를 검사한다.
- `Library/KoreanTypography.request`: 원본 Editor에서 격리 렌더링을 요청하는 검증용 브리지다.
  `multi-*` 캡처는 원본 Main을 preview scene에서 읽고 실제 UI/번역/소유 코드로 3개 언어를 렌더링한다.
  `multi-audit`, `tests`, `play-tests`, `validate-localization`도 지원한다.
- `python3 Docs/UiTypographyAudit/refresh_source_audit.py`: 빌드 씬·자체 프리팹·참조된 외부 의존성의 최신 TMP 정의와 역할을 다시 조사한다.

검증은 원본 ProjectS Editor에서 수행한다. 프로젝트 복사본을 실행하지 않는다.
격리 UI 캡처·실제 Play Mode 콜백·온라인 게임 동선·물리 기기 검증을 구분해 보고한다.
결과 보고서의 미검증 항목을 통과로 해석하지 않는다.

`Audit Button Label Containment`는 Main과 최신 소스 감사에 포함된 프리팹의 버튼을 비활성 화면까지
격리해 ko/en/ja로 검사한다. 글리프+SDF 경계를 버튼 좌표로 변환하므로 TMP Rect 자체가 버튼보다 큰 경우도 드러난다.
투명 CanvasGroup의 텍스트는 실제 표시로 세지 않는다. 뱃지·외부 설명·아이콘 옆 캡션은 버튼 Rect 밖이
의도된 구성일 수 있으므로 경고 경로와 실제 UI 소유자를 확인한다. 모든 경고를 기계적으로 안쪽으로 옮기지 않는다.
Grid/화면 부모가 크기를 제공하는 0 Rect 프리팹은 unresolvedControls로 남기고 실제 부모에서 별도로 검사한다.
현재 룬 탭은 `rune-inventory`, 합성 결과는 `rune-fusion-result` 캡처에 포함된다.
룬 퓨전 버튼은 영어 두 줄·일본어 한 줄의 언어 보정이 있으며 한국어 설정은 그대로다.

프레임을 기다리는 검증은 별도 `ProjectS.Typography.FrameTests` 테스트 어셈블리의 실제 Play Mode에서 실행한다.
프로젝트의 기존 Assembly-CSharp 픽스처는 반사 호출로 연결한다. 일반 게임 어셈블리에 UnityTest 참조를 추가하지 않으며,
일반 편집/빌드 준비에서 playModeTestRunnerEnabled를 켤 필요가 없다. Simulator 캡처는 플레이어 루프의 프레임 끝에서 읽는다.


## 글로벌 출시 전 Unity 검사

- `Audit Global Font Readiness`: 직접 글리프·폴백·원본 데이터 포함·빌드 시 예열 유지·아틀라스 Editor 메모리·TMP 금칙 데이터 검사.
- `Capture Expanded English UI`: Unity PseudoLocale로 현재 실제 UI의 문구를 30% 확장해 공간 위험을 탐색한다. QA용이며 실제 en/ja 통과 결과와 별도로 관리한다.
- Font Builder는 ko/en/ja의 현재 문자를 기존 에셋에 예열한다. en/ja의 Clear Dynamic Data on Build를 끄고 한국어의 승인된 false 설정을 유지한다.
- `ProjectSFontShaderVariants.shadervariants`의 outline/light × clip × alpha clip 8개를 Graphics의 Preloaded Shaders에 보존한다.
  현재 UI에서 런타임에 켜는 OUTLINE_ON이 플레이어 빌드에서 제거되는 것을 막는다.
- IPreprocessBuildWithReport는 준비 누락 시 명시적으로 실패한다. 새 폰트/TMP를 임의 생성하지 않는다.
- Simulator 대응 런타임 Safe Area는 UnityEngine.Device.Screen을 사용한다. 현재 설정과 실제 기기 동작이 같은 경로를 쓰며,
  실기기 성능·메모리·온라인 동선의 통과 여부는 별도 기록한다.


2026-11-01 스킬 선택의 등급 범례는 화면 폭을 따르는 `LabelLayer`가 좌우 64 단위 여백과
라벨/화살표의 배치를 소유한다. 해당 네 배지는 씬에서만 ContentSizeFitter를 제거하고 부모
HorizontalLayoutGroup이 배율을 반영해 폭·높이를 배분한다. 각 언어의 UiTextStyle은 기존 서체와
크기를 유지하며 이 화면의 ko/en/ja override는 배지 내부 줄바꿈을 허용한다. 이 설정을 공용
라벨 프리팹 전체에 확대하지 않는다. 이번 배치 변경의 실제 Unity 화면 검증은 아직 미완료다.


스킬 선택 범례의 화살표는 등급 간 순서를 연결하는 보조 기호다. 아이콘은 30×50, 슬롯은
46×50 Canvas 단위로 통일하고 배지와 같은 Middle Center 기준을 따른다. 아이콘의 세로 오프셋은
0이며 비율을 보존한다. 언어별 배지 높이가 바뀌어도 별도 위치 덮어쓰기 없이 부모 레이아웃이
공통 중심선을 유지한다. 해당 변경의 실제 Unity 렌더 검증은 아직 미완료다.


번역에 새 글자가 추가되면 기존 TMP의 아틀라스도 준비해야 한다. `Typography preflight`에
`unprepared codepoints`가 나오면 `Tools > ProjectS > Typography > Create Missing Font Assets`를
실행하고 `Audit Global Font Readiness`로 확인한다. 기존 에셋에 빠진 글리프만 추가하며 검사를
비활성화하거나 새 GUID로 교체하지 않는다. 2026-11-01에는 일일퀘스트의 U+C5D8을 두 한국어
폰트에 준비한 뒤 실제 iOS 내보내기로 확인했다. Apple App Info의 빈 선택 항목은 기존
PlayerSettings를 유지하는 정상적인 값이며, 등록된 해당 메타데이터의 정확한 6개 필드에 한해
참조 검증기가 이를 구분한다. 근거·남은 검증 범위는 `Logs/TypographyBuildFix/verification.json`이다.


iOS 내보내기는 생성된 Xcode 프로젝트에 `xcodebuild -list -json`도 실행해 프로젝트 읽기를
검증한다. Unity 6000.3.13f1의 Apple App Info 내보내기가 테스트용 InfoPlist.strings 그룹을 앱과
공유하는 문제는 `ProjectSIosLocalizationProjectPostprocessor`에서 앱/테스트 그룹을 분리해
보정한다. Localization 다음에 실행하며 기존 타깃·상대 경로 테스트 파일을 유지한다. 예상 밖의
그룹 중복이나 언어 중복은 빌드 오류로 보고한다. 회귀·기존 출력 복구·신규 출력 검증 기록은
`Logs/IosLocalizationGroupFix/verification.json`에 있다.
