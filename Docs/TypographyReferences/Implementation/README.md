# 한국어 폰트 리메이크 구현·검증

2026-10-31 · Unity 6000.3.13f1 · 한국어 UI 적용 완료

Gmarket Sans Bold를 제목·카드명·버튼·일반 설명·항목·숫자에, Medium을 긴 보조 설명에 연결했다.
사용자가 만든 두 TMP의 GUID, Dynamic / 2048 / Sampling 90 / Padding 9 / Multi Atlas 설정을 유지했다.
영어·일본어의 주 폰트와 기존 폰트 에셋 파일은 유지했다. 두 언어의 새 정책은 이번 작업 범위에 포함하지 않았다.

[최신 누락 점검](KoreanLocalizationFollowup.md) · [수정 화면](LocalizationSweep.png) · [이전 보정 화면](TypographyCorrections.png) · [정렬 조정 비교](CenterAlignmentComparison.png) · [폰트 적용 전후 비교](Comparison.png) · [검증 요약 JSON](validation-summary.json) · [폰트 불변 조건](font-invariants.json)

## 적용 범위

- 빌드 씬, Scripts / Prefabs / Resources 및 참조된 외부 프리팹의 의존성 571개를 조사했다.
- 73개 씬·프리팹의 직접 TMP 정의 881개에 역할이 있다. 기존 목록 862개에서 19개를 보완했고,
  실제로 역할이 없었던 확률표 텍스트 9개도 연결했다.
- Main의 프리팹 상속을 해석한 TMP 인스턴스 1,302개 모두 역할과 한국어 서체가 연결된다.
  누락 역할 0, 잘못된 한국어 서체 0이다.
- 로비, 상점·가격·확률표·에너지, 영웅·장비·룬·합성, 스킬 선택·상세,
  보상·우편·일일 보너스·퀘스트, 설정·확인·초기화, 전투 HUD·결과·보스·랭킹을 포함한다.
- 런타임 생성 경로는 스킬 선택, 로딩·시작·오류 안내, 레벨업·잠금 해제, 결과 점수,
  에너지 소비 숫자, 보상 행과 피해 수치의 프리팹 복제를 확인했다.
- uGUI Text / 기존 TextMesh / UI Toolkit 게임 UI는 발견되지 않았다. 서버 시작·서비스 제어의
  IMGUI 두 경로는 한국어에서 원본 Gmarket TTF를 사용한다.
- 별도 자체 튜토리얼 화면은 발견되지 않았다. 현재 안내·확인·로딩·콘텐츠 잠금 해제 UI에 정책을 적용했다.

[변경 전 조사](source-audit-before.json) · [최신 조사](source-audit-after.json) · [역할과 한국어 설정](applied-korean-roles.json) · [Main 상속 검증](resolved-audit.json)

## 구조와 레이아웃

기존 역할 번호를 유지하면서 Caption / Display / Timer / CombatNumeric을 추가했다.
한국어 크기 범위·줄 간격·팔레트·표면·머티리얼을 기존 언어 설정과 분리했다.
Numeric도 한국어에서는 서체·머티리얼·크기·줄바꿈 정책을 따른다.

정렬은 화면 문맥에 따라 지정한다. 제목·버튼과 확인/완료 팝업·토스트·독립 상태 안내는
중앙 정렬한다. 후자의 18개 원본 텍스트에는
`koreanCenterAlignment`를 명시했다. 스킬 선택 이벤트 카드의 스킬명과 설명은 왼쪽
정렬한다. 긴 상세 설명·효과 목록·입력란과 항목/수치 행의
기존 정렬은 유지한다. 정렬을 전체 역할에 일괄 강제하거나 문자 수로 자동 전환하지 않는다.
[정렬 조정 비교](CenterAlignmentComparison.png)에는 스킬 선택 카드의 중앙→왼쪽 정렬 변경,
확인창의 중앙 정렬 적용과 룬 항목/수치 행의 정렬 유지를 담았다.

공유 머티리얼은 폰트·역할·한국어 여부·표면으로 재사용한다. 본문에도 외곽선을 주고,
밝은 면은 어두운 글자로 표시한다. 외곽선이 원본 Bold의 글자 면을 깎지 않도록 바깥쪽을 보정했다.
한국어 장식 그라데이션과 합성 Bold/Italic은 제거하며 기존 등급·피해·회복·상태색과 알파는 보존한다.

원래 상태와 마지막 적용 상태를 보관해 한국어 상태의 복제, 반복 활성화와 다른 언어 전환을 처리한다.
폰트 매핑 스위치와 오래된 Ignore가 명시적 역할을 막지 않는다. 자동 축소의 계산 결과가 원래 크기로
누적되지 않으며, 크기·색·간격·정렬·랩·RectTransform과 레이아웃 최소 폭도 복원한다.

작은 탐색 라벨, 상점 타이머·가격·상품 수량, 영웅 구매 가격, 우편 수량·삭제 버튼,
설정의 긴 버튼과 보상 수량 영역을 확보했다. HUD 타이머는 기존 오른쪽 정렬을 유지해 스테이지명과 겹치지 않는다. 스킬 스탯은 왼쪽 항목명과 오른쪽 위 현재 값 /
아래 증가 값으로 배치해 999.9%와 +999.9%가 겹치지 않게 했다.
월드 피해 글자는 월드 단위를 유지하고, 큰 결과 제목과 레벨업 숫자는 Display를 사용한다.

Font Builder는 기존 Gmarket 에셋을 재사용하며 예전 한국어 서체로 되돌리지 않는다.
확률표 설치 도구도 한국어 역할을 보존한다. 자세한 사용법은
[FontManagerGuide](../../../Assets/_Locale/FontManagerGuide.md)에 있다.

## 검증 결과

| 검증 | 결과 |
| --- | --- |
| Edit Mode | 109 / 109 통과 (우편 상태와 Grid 배치 전 보상 바인딩 검증 포함) |
| Play Mode | 43 / 43 통과 (이번 배치 보정 후 재실행) |
| 앞선 전체 검증: 기준 비율의 씬 UI + 공통 프리팹 | 41개 캡처, 넘침·잘림·글자 경계 초과 각 0 |
| 앞선 전체 검증: 짧은 비율의 씬 UI + 공통 프리팹 | 41개 캡처, 넘침·잘림·글자 경계 초과 각 0 |
| 번역 누락 재점검 | 두 비율 × 43개 캡처, 넘침·잘림·글자 경계 초과 각 0 |
| 최신 다섯 항목 보정 | 두 비율 × 6개 시나리오, 넘침·잘림·글자 경계 초과 각 0 |
| 혼합 문자·추가 아틀라스 | 글리프 누락 및 텍스처/머티리얼 불일치 없음 |
| 다른 언어 회귀 | 기존 제목·숫자 서체, 머티리얼, 간격, 배치 복원 통과 |

[EditMode 결과](EditModeTests.xml) · [PlayMode 결과](PlayModeTests.xml)

실제 확인창·스킬 카드·프로필·스탯 프리팹, 한국어 상태의 팝업 반복 생성과 복제,
새 씬 진입 후 한국어 유지, 언어 왕복, 공유 머티리얼 재사용과 생성 UI를 검사했다.
시작 화면, 로딩의 모든 한국어 팁, 일시정지 중 로딩과 레벨업의 기존 동작도 검사했다.

샘플에는 `김승기Player日本語123`, `9,999,999`, `999.9%`, `+999.9%`, `4.0초`,
`100%`, 통화 기호와 여러 줄 한국어 문장을 사용했다.
TMP의 넘침 플래그 외에 실제 글자 경계도 RectTransform과 대조했다.
스크롤 영역의 아래 행이 마스크에 가려지는 기존 스크롤 동작은 유지한다.

Play Mode에서 생성된 실제 UI 계층을 390px 폭으로 렌더링한
[프로필](runtime/profile-runtime.png)과 [로딩](runtime/loading-runtime.png)도 확인했다.

씬 UI 31개는 기준 Canvas 1170 × 2532와 9:16 Canvas 1170 × 2080에서 비교했다.
공통 프리팹 10개는 각 컨트롤에 맞는 같은 렌더링 영역에서 함께 검사했다.

## 캡처 방식과 남은 확인 범위

### 사용자 제보 화면의 배치 보정

#### 일일 던전 입장 버튼

노란 버튼의 누락된 `LocalizeStringEvent`를 기존 `Stage/stage.enter` 항목에 연결했다.
한국어는 **입장**, 기존 영어·일본어 번역은 Enter / 入場을 표시한다. 골드·젬 던전은 같은 팝업을 사용한다.
한국어 문구를 위쪽 중앙에 놓고, 열쇠 아이콘과 수량을 아래 배지 안에서 한 줄로 맞췄다.
버튼 전체도 팝업 중앙에 맞췄다. 폰트 파일과 다른 언어의 서체 정책은 유지한다.

[버튼 확대](DungeonEntryButton.png) · [한국어 전체 팝업](dungeon-entry/dungeon-entry-ko.png) · [짧은 비율](dungeon-entry-compact/dungeon-entry-ko.png)

한국어 두 비율의 넘침·잘림·글자 경계 초과는 각 0이며, Edit Mode 104개가 통과했다.
캡처 복사본에서 번역 이벤트의 실제 콜백을 실행해 영문 원문으로 추정 번역되는 일을 막았다.
영어·일본어의 버튼 번역도 확인했다. 일본어 난이도 라벨에는 경계 초과가 남아 있으며,
해당 라벨의 원본은 이번 변경에서 수정하지 않았다. 실기기와 서버 기반 전체 플레이는 재검증하지 않았다.

최신 요청은 `polish2-after/`와 `polish2-compact/`에 화면 비율별 6장씩 검증했다.
[최신 다섯 항목](TypographyCorrections.png)은 다음을 반영한다.

- 실제 `MailUI.ShowStatus`로 생성한 빈 우편 안내는 목록 레이아웃의 폭 제한을 받지 않고 중앙 정렬한다.
- 일일 퀘스트 남은 시간은 한국어 크기 26과 190 × 46 영역을 사용한다. `7h 48m 44s`와 `23h 59m 59s`를 확인했다.
- 골드/젬 던전 제목은 크기 48로 소폭 확대하고 본문 시작선에 맞춰 왼쪽 정렬한다.
- 보상 개수는 0 크기의 프리팹에 최소 폭을 강제하지 않는다. `Bind`에서 스타일을 적용한 뒤 Grid가 카드 크기를 정하도록 검증했고, 1,000 / 50 / 9,999,999 수량이 카드 안에 유지된다.
- 배속 수치는 첨부된 기준 이미지에 맞춰 재생 버튼의 오른쪽 아래 모서리에 겹쳐 배치한다.

보상 캡처는 실제 `MailRewardOpenView.Show`로 Gold와 스킬 조각을 생성한다.
생성된 카드에는 캡처 직전 스타일 재적용을 생략해 초기 바인딩 이후의 배치를 확인한다.

대화에 첨부된 다섯 화면을 기준으로 보정했다. `polish-after/`와 `polish-compact/`는
해당 UI의 Unity 렌더링 검증이다. 스탯 단일 값과 증가 값 표시를 별도 검사해 비율별
6장씩 저장했다. 계정 값과 화면 자르기 범위가 달라 픽셀 단위 비교는 아니다.
[보정한 다섯 화면](PolishedScreens.png)을 모아서 확인할 수 있다.

- 스킬 스탯: 증가 값이 없으면 항목명과 현재 값을 세로 중앙에 맞춘다. 증가 값이 있을 때만 두 줄로 나눈다.
- 간단한 스킬 정보 팝업: 아래 설명 영역의 여백을 맞추고 중앙 정렬한다.
- 던전 카드: 제목과 본문 크기·폭을 구분하고, 부모 레이아웃의 좌우 여백을 맞춰 입장 버튼과 분리한다.
- 상점 상자: 네 개의 광고/가격 버튼에서 아이콘·라벨·테두리 사이의 공간을 확보한다.
- 전투 HUD: 스테이지명과 타이머 높이·크기를 맞추고 카운트 영역을 진행 막대에서 분리한다.

이 설정은 한국어에만 적용하며 부모 레이아웃·아이콘의 원래 영역도 다른 언어에서 복원한다.
기존 TMP GUID와 폰트 아틀라스는 유지한다.

`before/` 10장은 구현 초기의 기존 정책 캡처다. 비교 모음에는 같은 영역에서 캡처한 확인창·우편함을 사용했다.
초기 Shop 캡처는 탐색 탭, skill-choice 캡처는 좁은 캔버스이며 로비의 캐릭터 출력 상태도 달라 전후 비교 모음에서 제외했다. `after/`와 `compact/`는 전체 정책 적용 당시의 실제 씬·프리팹
복사본을 격리된 Unity 카메라로 렌더링한다. 게임 소유자 컴포넌트와 애니메이터를 중지하고,
기존 번역 테이블 및 고정 샘플 값을 넣었다. 일부 화면에는 기존 작성 영문·수치가 포함된다.

물리 iOS/Android 기기, OS 글자 스케일, 서버 계정으로 진행하는 전체 플레이 및
피해 숫자가 많이 겹치는 실전 전투의 판독성은 확인하지 않았다.
폰트 정책이 적용된 범위와 이 검증 범위를 구분해 후속 기기 검수를 진행하면 된다.

## 화면별 캡처

| 화면 / 프리팹 | 기준 비율 | 다른 비율 |
| --- | --- | --- |
| Home_Basic | [기준 비율](after/Home_Basic-ko.png) | [9:16](compact/Home_Basic-ko.png) |
| Shop | [기준 비율](after/Shop-ko.png) | [9:16](compact/Shop-ko.png) |
| PauseSafeArea | [기준 비율](after/PauseSafeArea-ko.png) | [9:16](compact/PauseSafeArea-ko.png) |
| Play_Result | [기준 비율](after/Play_Result-ko.png) | [9:16](compact/Play_Result-ko.png) |
| Hero_HomeAndRune | [기준 비율](after/Hero_HomeAndRune-ko.png) | [9:16](compact/Hero_HomeAndRune-ko.png) |
| Popup_Mailbox_List | [기준 비율](after/Popup_Mailbox_List-ko.png) | [9:16](compact/Popup_Mailbox_List-ko.png) |
| TOP_Slider | [기준 비율](after/TOP_Slider-ko.png) | [9:16](compact/TOP_Slider-ko.png) |
| BossStageEntry | [기준 비율](after/BossStageEntry-ko.png) | [9:16](compact/BossStageEntry-ko.png) |
| Settings | [기준 비율](after/Settings-ko.png) | [9:16](compact/Settings-ko.png) |
| Daily_Bonus_7Day | [기준 비율](after/Daily_Bonus_7Day-ko.png) | [9:16](compact/Daily_Bonus_7Day-ko.png) |
| Mission_List | [기준 비율](after/Mission_List-ko.png) | [9:16](compact/Mission_List-ko.png) |
| Popup_EnergyPurchase | [기준 비율](after/Popup_EnergyPurchase-ko.png) | [9:16](compact/Popup_EnergyPurchase-ko.png) |
| Popup_ShopBoxDropInfo | [기준 비율](after/Popup_ShopBoxDropInfo-ko.png) | [9:16](compact/Popup_ShopBoxDropInfo-ko.png) |
| AbilityPage | [기준 비율](after/AbilityPage-ko.png) | [9:16](compact/AbilityPage-ko.png) |
| Hero_Detail | [기준 비율](after/Hero_Detail-ko.png) | [9:16](compact/Hero_Detail-ko.png) |
| Inventory_Fusion | [기준 비율](after/Inventory_Fusion-ko.png) | [9:16](compact/Inventory_Fusion-ko.png) |
| Equipment | [기준 비율](after/Equipment-ko.png) | [9:16](compact/Equipment-ko.png) |
| World_Dungeon_List | [기준 비율](after/World_Dungeon_List-ko.png) | [9:16](compact/World_Dungeon_List-ko.png) |
| Stages | [기준 비율](after/Stages-ko.png) | [9:16](compact/Stages-ko.png) |
| ContentsPage | [기준 비율](after/ContentsPage-ko.png) | [9:16](compact/ContentsPage-ko.png) |
| BossRanking | [기준 비율](after/BossRanking-ko.png) | [9:16](compact/BossRanking-ko.png) |
| Reward_Open | [기준 비율](after/Reward_Open-ko.png) | [9:16](compact/Reward_Open-ko.png) |
| Reward_NormalBox | [기준 비율](after/Reward_NormalBox-ko.png) | [9:16](compact/Reward_NormalBox-ko.png) |
| Reward_Chest_Special | [기준 비율](after/Reward_Chest_Special-ko.png) | [9:16](compact/Reward_Chest_Special-ko.png) |
| DataResetConfirmUI | [기준 비율](after/DataResetConfirmUI-ko.png) | [9:16](compact/DataResetConfirmUI-ko.png) |
| DataResetCompleteUI | [기준 비율](after/DataResetCompleteUI-ko.png) | [9:16](compact/DataResetCompleteUI-ko.png) |
| SellUI | [기준 비율](after/SellUI-ko.png) | [9:16](compact/SellUI-ko.png) |
| GlobalStat_PopUp | [기준 비율](after/GlobalStat_PopUp-ko.png) | [9:16](compact/GlobalStat_PopUp-ko.png) |
| Popup_Toast | [기준 비율](after/Popup_Toast-ko.png) | [9:16](compact/Popup_Toast-ko.png) |
| Character_Skill | [기준 비율](after/Character_Skill-ko.png) | [9:16](compact/Character_Skill-ko.png) |
| SkillInfoUI | [기준 비율](after/SkillInfoUI-ko.png) | [9:16](compact/SkillInfoUI-ko.png) |
| confirm | [기준 비율](after/confirm-ko.png) | [9:16](compact/confirm-ko.png) |
| skill-choice | [기준 비율](after/skill-choice-ko.png) | [9:16](compact/skill-choice-ko.png) |
| profile | [기준 비율](after/profile-ko.png) | [9:16](compact/profile-ko.png) |
| hero-card-stress | [기준 비율](after/hero-card-stress-ko.png) | [9:16](compact/hero-card-stress-ko.png) |
| mail-row-stress | [기준 비율](after/mail-row-stress-ko.png) | [9:16](compact/mail-row-stress-ko.png) |
| rune-detail | [기준 비율](after/rune-detail-ko.png) | [9:16](compact/rune-detail-ko.png) |
| skill-stat-stress | [기준 비율](after/skill-stat-stress-ko.png) | [9:16](compact/skill-stat-stress-ko.png) |
| reward-stress | [기준 비율](after/reward-stress-ko.png) | [9:16](compact/reward-stress-ko.png) |
| combat-world | [기준 비율](after/combat-world-ko.png) | [9:16](compact/combat-world-ko.png) |
| combat-hud | [기준 비율](after/combat-hud-ko.png) | [9:16](compact/combat-hud-ko.png) |

## 재현

Unity 메뉴 `Tools > ProjectS > Typography`의 Capture Korean UI / Run Typography Tests /
Run Korean Lifecycle Tests를 사용한다. 전체 소스 조사는 다음 명령으로 갱신한다.

```sh
python3 Docs/UiTypographyAudit/refresh_source_audit.py
```

테스트의 Play Mode 폰트 검증은 실제 Locale·String Table을 격리한 설정으로 읽는다.
Addressables 전체 카탈로그의 사전 빌드 상태와 무관하게 실제 스타일·생성·언어 변경 이벤트를 검증한다.
