# BUG-2026-11-08-001 — 미보유 영웅이 프로필 최고 전투력에 포함됨

기록일: 2026-11-08. 상태: 원인 확인·수정·Unity Edit Mode 관련 44개 검사 통과. iOS 실기기 미검증.

사용자 화면에서 스테이지 선택 영웅은 1255, 본인 프로필의 최고 전투력은 1812로 표시됐다. 스크린샷 계정의 dev 서버 전투력 계산 입력을 읽기 전용으로 확인하고, 동일한 보유 상태·현재 콘텐츠 에셋으로 Unity 계산 결과를 재현했다. 계정 원본 snapshot과 UID는 검증 산출물에 복사하지 않았다.

## 원인과 올바른 값

`HeroStatusFrameRoot.RefreshCombatPower(HeroData)`는 선택한 보유 영웅 한 명의 전투력을 표시한다. 반면 `UserProfileUI.RefreshBestCombatPower`와 `UserProfile_Lobby.RefreshCombatPower`는 `CPManager.GetHighestCombatPowerValue()`를 호출한다. 이 메서드가 영웅 카탈로그 전체를 순회하면서 `HeroProgressData.isOwned`를 검사하지 않아 미보유 영웅의 수치까지 최고값 후보에 포함했다.

| 영웅 | 현재 보유 | 전투력 | 의미 |
| --- | --- | ---: | --- |
| `hero_shuri` | 보유·현재 선택 | 1255 | 스테이지 선택 화면의 값 |
| `hero_enerzen` | 보유 | 1536 | 보유 영웅 중 실제 최대값 |
| `hero_firero` | 미보유 | 1812 | 기존 코드가 잘못 포함한 최고값 |

현재 계정은 두 영웅을 보유하므로 프로필의 **최고 전투력은 1536**이다. 스테이지의 1255는 선택 영웅의 전투력이므로 최고값과 달라도 정상이다. 1255를 프로필에 고정하거나 선택 영웅 값으로 기준을 바꾸지 않았다. 영웅 레벨은 1, 보유 스킬 레벨 합계는 8, 선택 영웅의 1등급 장착 룬은 3개, 상자 레벨은 1, 전역 능력치 보너스는 0인 입력으로 세 값을 모두 재현했다.

프로필 화면은 저장된 `UserProfileData.highestCombatPower`를 직접 읽지 않고 계산기를 호출하므로, 이번 화면 불일치는 저장값 표시나 번역 문제에서 발생한 것이 아니다.

## 수정

`Assets/Scripts/Hero/CPManager.cs`의 최대값 집계에서 진행 데이터가 존재하고 `isOwned=true`인 영웅만 계산한다. 개별 `GetCombatPowerValue`는 미보유 영웅의 미리보기에도 계속 사용할 수 있다. 최고값을 캐시하지 않아 영웅 획득·보유 변경·계정 데이터 교체 시 현재 보유 상태로 다시 계산한다. 기존 폰트·레이아웃·능력치·선택 영웅·서버 데이터는 변경하지 않았다.

기존 누적 달성 기록인 `highestCombatPower`와 이미 해금된 프로필 아이콘은 이번 표시 계산 수정에서 강제로 되돌리지 않았다. 이후 최고값 집계에는 미보유 영웅이 포함되지 않는다.

## 검증

- 실제 영웅 에셋과 격리된 메모리 진행 데이터에서 1255·1536·1812 재현.
- 프로필·로비 표시 1536, 스테이지 선택 표시 1255의 실제 컨트롤러 바인딩 확인.
- 선택하지 않은 보유 영웅도 최대값에 포함하고, 미보유·진행 데이터 누락 영웅은 제외.
- 해당 강한 영웅을 획득하면 1812로 반영. 계정 데이터를 보유 영웅 한 명으로 교체하면 1255, 아무도 없으면 0으로 계산.
- null 카탈로그와 항목 처리, 선택·영웅 성장 데이터 불변 확인.
- 영웅 구매·성장 등 Core manager 규칙, server-only projection, 프로필 projection 및 앞서 수정한 튜토리얼 로컬 저장 회귀 포함 **44/44 통과**.

[검사 XML](../Reports/CombatPowerOwnership-2026-11-08/EditModeTests.xml) · [재현 입력·수치·소스 해시](../Reports/CombatPowerOwnership-2026-11-08/Verification.json).

검증은 Unity 6000.3.13f1 Edit Mode의 계산·텍스트 바인딩 범위다. 온라인 전체 플레이 동선과 iOS 실기기 화면은 이번 검사에 포함하지 않았다. 검사는 `Tools > ProjectS > Hero > Run Combat Power Ownership Tests`에서 다시 실행할 수 있다.
