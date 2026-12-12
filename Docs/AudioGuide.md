# 공통 사운드 관리와 연결 방법

공통 오디오 기반과 관리 창의 사용법이다. 관리 창은 Unity의 **Tools > ProjectS > Audio > Open Manager**에서 연다. 2026-11-09 사용자가 승인한 12개 음원을 Common의 13개 ID에 연결했다. UiBack·UiPopupClose는 같은 클립을 공유한다. 공통 UI, 보상 수령, 구매·강화, 계정 레벨업에 적용했으며 [연결·검증 보고서](Reports/AudioGameplayIntegration-2026-11-09.md)에 범위를 기록한다.

후속 범위로 경고·결과·전투 시작음 6개를 GameplaySignals 뱅크에 연결했다. 이 선택은 파일 용도 표기와 길이·파형 측정 기준이며 직접 청음 확정은 아니다. [현재 연결과 미리 듣기](Reports/GameplaySignalAudio-2026-11-09.md).

이후 사용자 지시에 따라 **수리검 발사·명중음**을 Agent Audio로 제작해 Combat 뱅크에 연결했다. 각각 두 변형이며 `ShurikenCast`·`ShurikenHit`로 관리한다. 발사 묶음당 한 번, 양수의 실제 적용 피해만 요청하며 관통·다중 명중은 공통 프레임 집계와 재생 제한을 따른다. 이후 나머지 스킬의 발동·명중(강화 마법진은 종료) 효과음도 제작해 Combat에 연결했다. [전체 스킬 기록](Reports/AllSkillAudio-2026-11-09.md). 공통 몬스터·박스 타격/파괴음은 후속 범위다. [수리검 음원·연결·검증 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09.md).

`Assets/Sounds`에 효과음 파일을 추가하면 Unity 임포트 이후 라이브러리에 자동 반영한다. 기존 용도의 음원 교체는 관리 창에서 끝나며 Editor 코드를 수정하지 않는다. 게임에서 사용할 ID와의 연결은 직접 선택하고, 완전히 새로운 게임 동작을 만들 때만 ID와 호출 지점을 추가한다.

## 음원 교체

1. **카탈로그** 탭에서 Common, GameplaySignals 또는 Combat 뱅크와 바꿀 ID를 선택한다.
2. **음원 라이브러리** 탭에서 파일명이나 폴더명으로 검색하고 후보를 선택한다. 검색창이 비어 있으면 보유 음원을 모두 탐색할 수 있다.
3. **원본 청음**으로 확인하고 **선택 항목의 첫 클립 교체**를 누른다. 여러 변형 중 다른 위치를 바꾸려면 카탈로그의 Clips 목록에서 직접 교체한다.
4. 카탈로그에서 Gain, Pitch, Cooldown Seconds, Max Concurrent, Family를 조정한다. 교체·수정·제거는 Undo를 지원한다.
5. **이 뱅크 저장** 후 **검증**을 실행한다. 새 클립의 로딩 설정이 부적절하면 해당 클립만 선택해 임포트 설정을 조정한다.

원본 WAV를 덮어쓰거나 이름을 변경할 필요가 없다. 원본 경로와 GUID를 그대로 사용한다. 라이브러리의 전체 목록은 Editor에서만 검색하고 런타임 카탈로그에는 사용할 클립만 등록한다.

2026-11-11 사용자 요청으로 Common의 UiBack과 UiPopupClose는 Intentionally Silent를 켜서 임시 무음으로 두었다. 두 항목의 기존 menu_close_01 참조는 보관한다. 새 음원으로 교체한 뒤 해당 항목의 Intentionally Silent를 끄고 뱅크를 저장하면 다시 재생된다.

**원본 청음**은 Unity Editor의 원본 미리 듣기이므로 게임의 게인·상태·재생 제한을 적용하지 않는다. Play 중 **게임 정책으로 재생**하면 공통 재생기를 사용하며, 로딩 중·전투 외 상태·쿨다운 등에 걸린 소리는 생략된다.

수리검은 Combat의 `ShurikenCast`·`ShurikenHit`에서 Clips 두 변형과 Gain을 바꾼다. 새 음원을 `Assets/Sounds`에 넣으면 라이브러리에 자동 반영된다. **Create Missing Shuriken SFX**는 빠진 ID만 추가하며 기존 클립 교체·게인·정책은 보존한다. 비행·관통 횟수마다 별도 AudioSource나 지속음을 추가하지 않는다.

## 새 사운드 등록

뱅크의 ID 선택 목록에서 용도를 고르고 **이 ID 항목 추가**를 누른다. 다른 뱅크에 이미 등록한 ID는 중복 등록하지 않는다. 클립을 배정한 뒤 그룹과 실제 재생 순간에 맞는 정책을 지정한다.

| 항목 | 설정 기준 |
| --- | --- |
| Group | Music, UI, Important, Combat 중 선택한다. 재생 슬롯과 믹서 출력이 함께 결정된다 |
| Allowed Contexts | Lobby, Title, Entry, Playing, Paused, Result 중 실제 허용 구간을 선택한다. Combat은 Playing에서만 새로 재생한다 |
| Family | 서로 다른 ID도 같은 Impact·Cast 등의 쿨다운과 동시 수 제한을 공유하도록 묶는다 |
| Gain | 원본에 곱하는 0~1 값. 승인된 공통 음원은 0.4를 사용한다 |
| Pitch Min·Max | 같은 값을 쓰면 고정 피치다. 음악·경고의 기본값은 1이다 |
| Cooldown Seconds | 실제 시간 기준 최소 간격. 배속·timeScale 0에 영향받지 않는다 |
| Max Concurrent | 해당 ID와 같은 Family의 동시 수 상한. 풀의 전체 상한도 함께 적용된다 |
| Priority | 작은 수가 우선이다. 가득 찬 같은 풀에서 더 낮은 우선순위의 소리만 교체한다 |
| Loop | 음악은 켠다. 효과음 반복은 소유 컴포넌트와 핸들을 연결해야 한다 |
| Intentionally Silent | 의도한 무음이다. 단순 누락과 구분하며 빈 클립을 채워 넣지 않는다 |

SoundId에 없는 새 게임 동작은 `Assets/Scripts/Audio/Runtime/AudioTypes.cs`에 명시적 숫자로 추가한다. 기존 값을 바꾸거나 삭제한 값을 다른 용도로 재사용하지 않는다. ID는 현재 1~127 범위를 사용한다.

새 뱅크는 **Assets > Create > ProjectS > Audio > Sound Bank**로 만든다. 관리 창의 **설정 선택**에서 Runtime Configuration의 Banks 목록에 등록하고 관리 창에서 선택한다.

- Load On Startup: 공통 UI처럼 앱 수명 동안 유지할 뱅크에 사용한다.
- Active Contexts: 나머지 뱅크를 준비·유지할 문맥이다. Combat의 기본값은 Entry·Playing·Paused·Result이며 로비 복귀 때 해제한다.
- 여러 뱅크에서 같은 클립을 써도 서비스 내부에서 표본 데이터의 사용권을 공유한다. 마지막 사용권을 반환할 때만 관리 대상 데이터를 해제한다.

## 임포트 설정

선정한 짧은 효과음에는 **선택한 원본에 짧은 SFX 임포트 적용**을 사용할 수 있다. 해당 클립 하나에만 다음을 적용한다.

- Decompress On Load, Load In Background ON, Preload Audio Data OFF.
- 1초 이하 PCM, 1초 초과 ADPCM. 최종 압축은 실제 청음으로 결정한다.
- 채널, 샘플레이트, 기존 플랫폼 override, GUID는 유지한다.

이 프리셋은 음악이나 긴 연출음에 일괄 적용하는 도구가 아니다. 플랫폼 override가 이미 있으면 iOS 탭의 실제 설정도 확인한다. 검증은 누락된 로딩 설정과 짧은 SFX의 Streaming 사용을 검사한다.

## 재생 API

런타임 API는 `ProjectS.Audio` 네임스페이스에 있다. 초기화는 Resources의 GameAudioRoot를 한 번 생성해 수행하며, AudioListener는 씬의 기존 리스너를 사용한다.

```csharp
using ProjectS.Audio;

UiAudioFeedback.Input(SoundId.UiConfirm); // 같은 프레임의 성공·실패 피드백과 중재한다
GameAudioService.Instance?.ReportImpact(SoundId.HitSmall, .8f);
GameAudioService.Instance?.PlayPresentation(SoundId.StageClear, presentationToken);
```

`ReportImpact`는 같은 프레임·Family의 요청을 모은다. 스킬 발동은 투사체마다 요청하지 않고 발동 묶음의 소유자가 한 번 보고한다. 피해·처치는 실제 적용 성공 지점에서 보고하고, 피해 숫자·라벨 갱신·카드 Bind에서는 요청하지 않는다.

지속음은 소유 컴포넌트를 넘기고 종료할 때 핸들을 반환한다.

```csharp
AudioHandle loop = GameAudioService.Instance.StartLoop(SoundId.SkillLoop, this);
// 실제 연출 종료 시
GameAudioService.Instance.Stop(loop);
```

소유자의 Disable·파괴, 전투 종료, 뱅크 해제에서도 정리한다. 오래된 핸들로 다른 소리를 끊을 수 없도록 슬롯 세대와 서비스 인스턴스를 검사한다.

일반 뱅크는 AudioStateBridge가 문맥에 맞게 준비한다. 별도 연출 소유자가 직접 준비할 때는 `AcquireBank` 또는 `PrepareBankAsync(bank, cancellationToken)`의 사용권을 보관하고, 취소·종료 시 Dispose한다. 준비 실패·미준비 소리는 생략되며 뒤늦게 재생하지 않는다.

## 화면과 설정 연결

Main과 프로젝트 소유 UI 프리팹의 버튼에는 `UiSoundEmitter`를 미리 배치했다. 포인터 클릭·키보드 Submit을 처리하며 프로그래밍으로 호출한 Button.onClick.Invoke는 무음이다. 구매·수령 성공음은 성공 결과를 받은 동작 또는 보상 표시 소유자가 요청한다. 카드 Bind, 라벨 갱신, OnEnable, 언어 갱신에서는 요청하지 않는다.

새 UI 버튼은 선택 후 **Tools > ProjectS > Audio > Add Missing Feedback to Selected UI**로 연결할 수 있다. 등록된 onClick 동작으로 열기·닫기·탭 역할을 고르고, 그 외는 UiConfirm으로 둔다. Inspector의 Sound 값으로 조정한다. 런타임에서 새로 만드는 버튼은 생성 시 한 번 `UiSoundEmitter.Bind(button, SoundId.UiTab)`처럼 지정한다. 프리팹 복제는 기존 연결을 이어받는다.

성공·보상 연출은 동작 시작에 `UiAudioTicket ticket = UiAudioFeedback.Begin(receiptId)`를 만들고, 실제 성공/표시 지점에서 `UiAudioFeedback.Present(SoundId.RewardClaim, ticket)`을 호출한다. 저장 재시도·같은 영수증 재표시에는 같은 ticket을 사용한다. 씬·계정·전투 세션 교체 후 이전 ticket은 무효다. 음소거·프레임 중재로 생략된 과거 요청도 뒤늦게 재생하지 않는다.

`UiAudioFeedbackFlush`가 LateUpdate 마지막에 프레임당 대표 UI·상태 피드백 한 개를 선택한다. 클리어·패배, 박스 HP 위험, 보스 등장, 보스 공격 예고, 레벨업, 전투 시작, 아이템 획득, 상자 개봉, 구매·강화, 보상 수령, 거절, 열기·닫기, 탭·설정, 일반 클릭 순이다. 동일 이벤트의 버튼음과 성공음을 겹치지 않게 하며 각 ID의 쿨다운·동시 재생 상한도 적용한다. 토큰 이력은 고정 32개다. 개별 거래의 수령 완료 상태·진행 가드도 유지하며 오디오 이력을 재화 중복 지급 방지 수단으로 쓰지 않는다.

박스 HP 경고는 실제 피해 후 HP가 25% 이하일 때 한 번 요청하고 35% 이상 회복하면 재무장한다. 같은 경고음의 최소 간격은 8초다. 보스 등장 패널을 표시 중에 다시 갱신해도 반복 요청하지 않으며, 보스 공격 예고는 기존 공격 주기의 마지막 구간에서 한 번 요청하고 최소 4초 간격으로 재생한다. 전투 시작음은 입장 팁이 끝난 첫 Playing 진입에만 요청하며 일시정지 복귀에는 반복하지 않는다. 결과음은 실제 결과 화면의 최초 표시 지점에 연결한다.

승리·패배 상태로 전환되면 전투 BGM을 즉시 정지한다. 결과 화면이 표시되면 오디오 문맥을 Result로 확정하고 StageClear 또는 StageDefeat를 한 번 재생한다. 포기 결과도 같은 패배음을 사용한다. 보상 저장이 필요한 경우에는 저장 확인과 결과 화면 표시가 끝난 시점에 효과음을 요청한다.

Main의 Settings에 `AudioSettingsBinder`를 배치하고 기존 Music·SFX 슬라이더를 연결했다. 값은 기기에 보존하며 SFX 0은 보상·레벨업까지 함께 음소거한다. `UiSliderSoundEmitter`는 사용자 조작 종료 때 설정 피드백을 요청하고, 설정 바인딩·외부 변경은 무음이다. 저장은 조작 종료·패널 종료·Commit·앱 중단에 수행한다. 선택적 Toggle에는 `UiToggleSoundEmitter`를 사용한다.

AudioStateBridge는 씬 경계에서 GameStateManager·UserProfileManager를 연결하고, 게임 상태·입장 팁·광고·계정 교체를 반영한다. 반복 경로는 캐시와 정적 상태만 읽는다. 계정 권한·레벨을 오디오에 캐시하지 않는다.

## Play 중 확인

**런타임** 탭에서 현재 문맥, 중단 여부, 활성 슬롯, 뱅크 준비·사용권, 요청 생략 사유를 볼 수 있다. 화면은 초당 최대 4회 갱신한다.

카탈로그의 **런타임 게인**은 실행 인스턴스만 바꾼다. 에셋에 남기려면 **임시 게인을 에셋에 저장**을 명시적으로 누른다. 클립·재생 정책은 Play 진입 시 복사하므로 교체 후에는 Play를 다시 시작한다.

| 생략 사유 | 먼저 확인할 것 |
| --- | --- |
| Missing | ID가 현재 Runtime Configuration의 뱅크에 등록되어 있는지 |
| State | 허용 문맥, 전투 상태, 앱·광고 중단, 반복음의 소유자 여부 |
| Muted | SFX·BGM 설정, 항목 Gain, 요청 강도 |
| NotReady | 뱅크 사용권과 클립 로드 상태. 재생 호출에서 파일을 로드하지 않는다 |
| Cooldown | ID와 Family의 최소 간격 |
| Limit | Family의 동시 수, Combat 초당 16회·순간 3회·프레임당 3회 예산 |
| PoolFull | 해당 그룹의 슬롯 상한과 우선순위 |
| Duplicate | 같은 연출 토큰을 재사용했는지 |

고정 풀은 Music 2, UI 4, Important 2, Combat 8이다. 서비스가 관리하는 AudioSource는 총 16개이며 자동 확장하지 않는다. 사용자 음량·문맥 감소·음악 페이드는 서비스가 소스별 게인으로 곱하고, 믹서는 그룹 출력과 편집 시 믹스 조정을 맡는다.

## 검증과 후속 적용

**Validate Catalog and Root**는 누락·중복 ID, 클립, 범위, 로딩 설정, 믹서 경로, 프리팹의 16개 소스와 리스너 중복을 검사한다. 빌드 전에도 같은 검증을 수행한다. **Create Missing Assets**는 없는 에셋을 만들며 기존 카탈로그·믹서·프리팹을 덮어쓰지 않는다.

자동 검사는 **Run Edit Mode Tests**, **Run Play Mode Tests**로 실행하고 결과는 `Logs/Audio`에 기록한다. 반복 경로의 할당, 풀 상한, 프레임 집계, 상태 차단, 핸들 재사용, 음소거, 뱅크 사용권, 음악 전환을 확인한다.

공통 UI·보상·성장은 연결했으며 기존 레벨업 합성 차임과 별도 AudioSource는 제거했다. Normal·Epic 상자는 사용자 후속 선택에 따라 원래 개봉 영상의 오디오를 사용한다. 두 영상은 기존 VideoPlayer의 Direct 출력으로 재생하며 공통 SFX 음량·음소거·앱/광고 중단·세션 유효성을 반영한다. 이 경로는 별도 AudioSource를 생성하지 않으며 공통 효과음 16개 풀과 구분한다. 두 상자에는 RewardCrateOpen을 추가로 재생하지 않고, 이후 보상 카드의 묶음 수령음은 유지한다. [복구 기록](Reports/ShopBoxOriginalAudioRestore-2026-11-09.md).

상점의 일반·고급 상자 구매 확인창에서는 로비 BGM 음량을 유지한다. `Reward_NormalBox` 또는 `Reward_Chest_Special`이 표시되면 0.3초에 걸쳐 로비 BGM만 현재 음량의 70%로 낮춘다. 개봉 영상 재생 직전에 BGM을 일시정지한다. 영상이 끝나거나 스킵되면 저장 완료를 기다리지 않고 같은 곡을 이어서 재생하며 0.3초에 걸쳐 사용자 설정 음량으로 복귀한다. 개봉 취소·영상 오류·시간 초과·상점 비활성화 때도 음량 감소와 일시정지를 해제한다. 음악과 효과음 설정 및 앱·광고 중단 상태는 그대로 적용한다.

공통 타격/파괴음 선정·연결, 실제 게임 믹스와 iOS 청음·기기 성능 측정은 후속 범위다. BackendStartup의 타이틀 BGM은 전용 Title 문맥에서 허용한다. 인증 중 UI·전투 효과음은 차단하며 로그인 입력음 재생을 완료했다고 표시하지 않는다.

## 스테이지 BGM

현재 일반 스테이지 45개와 골드·젬 던전 18개는 CombatMusic(21)의 BGMer Hard Hit 반복곡을 공유한다. 보스 입장 메뉴도 같은 ID를 사용하고, 메뉴 종료 시 현재 로비 곡으로 복귀한다. CombatMusic 뱅크에서 Clips·Gain을 수정하면 함께 적용된다. 프로필의 Background Music으로 개별 배정을 바꿀 수 있다. 입장 중 필요한 곡을 준비하고 Playing에서 시작하며 같은 곡 요청은 유지한다. 이전 지역별·던전별 뱅크 7개는 런타임 설정에서 제외했다. [최신 연결·검증 기록](Reports/HardHitIntegration-2026-11-10.md). 실제 보스 전투는 BossMusic(22)의 별도 배정을 사용한다. iOS 최종 청음은 후속 범위다. [이전 테마별 제작 기록](Reports/StageMusic-2026-11-09.md).

## 타이틀·로비 BGM

타이틀은 TitleMusic(25)에 BGMer 243 不合理スクランブル LONG(10:35), 로비는 LobbyMusic(20)에 BGMer 398 みんな旅人 LONG(10:52)을 연결했다. 각각 전용 문맥에서 재생한다. 두 뱅크 모두 명시적 사용권으로 로드하고 AudioImporter는 Streaming, Vorbis 75%, Preload OFF, Background ON이다. Gain은 각각 0.4, Loop ON이다. 두 곡의 상업적 이용은 BGMer 페이지에서 허용되며 크레딧 표기는 선택이다. [BGM 출처 및 크레딧 기록](BGMCredits.md).

시작 로딩 화면과 타이틀에서 로비로 넘어가는 로딩 화면에서는 모든 공통 오디오를 정지한다. 로딩 화면이 걷힌 로그인 선택 또는 시작 대기 타이틀에서 Title 문맥으로 타이틀 곡을 재생하고, 타이틀이 닫힌 뒤 Main의 Lobby 문맥에서 로비 곡을 재생한다. 타이틀 아래에서 Main을 미리 준비하는 동안에도 로비 곡은 시작하지 않는다. [음원 연결 기록](Reports/TitleLobbyBGMerMusic-2026-11-11.md).

## 2026-11-10 수정

2026-11-10까지 타이틀·로비 공통으로 사용한 LobbyUpbeat는 보관 음원으로 유지한다. 현재 배정은 위 타이틀·로비 전용 곡 안내를 기준으로 한다. 숲은 활기찬 곡이며, UiConfirm·UiPopupOpen은 navigation_01을 공유하고 StageClear는 생성한 경쾌한 효과음이다. TornadoWind(90)는 활성 토네이도들이 공유하는 지속 바람 루프이며 마지막 토네이도 종료 시 정리된다. [BGM·효과음과 연결 기록](Reports/AudioRevision-2026-11-10.md).
