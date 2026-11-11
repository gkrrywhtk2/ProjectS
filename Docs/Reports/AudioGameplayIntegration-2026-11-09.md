# 공통 UI·보상·성장 사운드 연결

2026-11-09, Unity 6000.3.13f1 / macOS. 사용자가 미리 듣고 승인한 12개 음원을 실제 Main UI와 보상·성장 연출에 연결했다. Common에는 13개 ID가 있으며 뒤로 가기와 팝업 닫기는 같은 클립을 공유한다. Gain 0.4, Pitch 1을 유지한다. [승인 목록](../AudioPreviews/2026-11-09/manifest.json), [관리 가이드](../AudioGuide.md).

후속 변경: 사용자가 Normal·Epic의 기존 개봉음을 선호해 두 상자는 원래 영상 오디오로 복구했다. 아래 표와 검증 해시는 최초 공통 연결 시점의 기록이며, 현재 상자 동작과 추가 검증은 [개봉음 복구 기록](ShopBoxOriginalAudioRestore-2026-11-09.md)을 따른다.

## 연결 범위

| 동작 | 연결 위치와 재생 조건 |
| --- | --- |
| 일반 클릭·탭·열기·닫기 | Main과 프로젝트 소유 UI 프리팹의 Button에 UiSoundEmitter를 미리 배치. 등록된 실제 onClick 메서드와 대상 패널로 역할을 지정. 런타임 생성 버튼은 생성 시 한 번 Bind |
| 설정 변경 | 기존 Settings의 Music·SFX 슬라이더에 AudioSettingsBinder와 UiSliderSoundEmitter 연결. 사용자 조작 종료 때 설정 피드백. 외부 값 반영은 무음 |
| 거절 | DisabledButtonFeedback, 재화 부족·콘텐츠 잠김 오류 토스트. 비활성 조작의 여러 피드백 요청도 같은 프레임에서 하나로 합침 |
| 보상 묶음·아이템 획득 | MailRewardOpenView의 실제 Show, ShopBoxManager의 카드 표시, ResultManager의 첫 보상 카드 공개, 일일 퀘스트 실제 수령 성공. Rune·SkillPiece·HeroExp가 있으면 ItemAcquired를 묶음당 한 번 선택 |
| 우편·출석·광고 보상 | 기존 지급 성공 이후 보상 표시 소유자를 사용. 우편 비동기 표시·출석·광고 재시도는 연출 ticket을 유지 |
| 상자 개봉 | 첫 영상 프레임이 실제 표시될 때 RewardCrateOpen. 카드 공개는 별도 보상 묶음음. 영상 자체 오디오는 끄고 공통 SFX 경로로 재생 |
| 구매 | 일일 상품, 에너지 구매, 영웅 구매의 실제 성공. 비동기 응답에는 요청 시작의 ticket을 사용 |
| 강화·합성 | BoxUI 레벨업, SkillPage 강화, 영웅 강화, 룬 합성의 실제 성공 이후 UpgradeSuccess |
| 계정 레벨업 | PlayerProgressionPresentation의 기존 레벨업 연출 순간에 PlayerLevelUp. 영수증당 한 번. 기존 합성 AudioClip·개별 AudioSource 생성 코드를 제거 |

26개 씬·프리팹에 새 오디오 컴포넌트 280개를 미리 배치했다. 구성은 Button emitter 276개, 설정 Slider emitter 2개, 설정 binder 1개, 공통 루트 flush 1개다. 프리팹에서 상속되는 연결은 복제 때 이어받으며 런타임에서 씬의 모든 버튼을 찾거나 매 프레임 다시 연결하지 않는다. [배치 목록](AudioGameplayIntegration-2026-11-09/gameplay-bindings.tsv).

BackendStartup의 로그인 버튼에도 입력 emitter를 배치했지만, 해당 씬에는 기존 AudioListener가 없고 인증 중 오디오는 차단된다. 로그인 화면의 실제 재생을 완료했다고 표시하지 않는다. 전투·BGM·클리어/패배 전용 음원 선정과 연결은 이번 범위에 포함하지 않는다.

## 중복 방지와 비용

- UiAudioFeedbackFlush가 LateUpdate 마지막에 프레임당 대표 UI 피드백 하나를 재생한다. 레벨업, 아이템 획득, 상자 개봉, 구매·강화, 수령, 거절, 열기·닫기, 탭·설정, 클릭 순으로 선택해 같은 입력의 클릭음과 결과음을 겹치지 않게 한다.
- 연출 ticket은 서비스 인스턴스·세션과 토큰을 함께 보유한다. 계정·씬·전투 세션 교체 후 늦게 도착한 이전 요청은 무효다. 같은 영수증과 같은 SoundId의 요청은 고정 32개 이력에서 걸러낸다. 음소거·미준비·프레임 중재로 생략한 요청도 뒤늦게 재생하지 않는다. 개별 동작의 기존 수령 완료 상태와 중복 실행 가드는 그대로 사용하며 오디오 토큰으로 재화 지급을 판정하지 않는다.
- 버튼의 프로그램 호출, 카드 Bind, 숫자·언어 갱신, OnEnable, 숨겨진 보상 알림 집계는 사운드를 요청하지 않는다. 성공·표시 소유자에만 요청을 추가했다. 재화 지급·저장 순서는 유지했다.
- 기존 Music 2 / UI 4 / Important 2 / Combat 8의 고정 AudioSource 16개를 재사용한다. 이번 호출 경로는 씬 검색, 소스 생성, 파일 로드, 디스크 저장, 요청별 Task·코루틴을 추가하지 않는다. 음량 저장은 설정 조작 종료 등 기존 경계에서만 한다.
- 런타임 Common은 승인한 고유 클립 12개만 참조한다. 새로 등록한 5개에는 기존 선택 SFX 임포트 프리셋을 적용했다. 전체 라이브러리 555개를 로드하지 않으며 원본 WAV 12개의 SHA-256과 GUID를 보존했다. 계정 레벨업은 Important 그룹과 공통 SFX 음량을 따른다.

## 검증

원본 편집기를 저장하거나 테스트 씬으로 바꾸지 않고 APFS 임시 복제 프로젝트에서 Unity의 기본 직렬화·테스트 실행기를 사용했다. 씬·프리팹 저장 과정의 자동 직렬화 변경은 원본으로 복사하지 않았다. 새 오디오 컴포넌트와 그 연결 목록만 병합했고, 기존 컨테이너 이외 컴포넌트 13,595개 블록을 바이트 단위로 보존했다. 기존 폰트·텍스트·레이아웃과 작업 전 Main 변경을 유지했다. 최종 원본 파일과 검증 프로젝트의 소스·배치 파일 일치도 검사했다. [병합 기록](AudioGameplayIntegration-2026-11-09/authoring-merge.json), [최종 해시·검증 요약](AudioGameplayIntegration-2026-11-09/verification.json).

| 검사 | 결과와 근거 |
| --- | --- |
| Edit Mode | **11/11 통과**. 13개 ID·12개 클립·승인 게인/피치, 모든 씬/프로젝트 소유 프리팹 Button의 단일 emitter, 두 설정 슬라이더 참조, 카탈로그·루트·설치 보존 검사. [XML](AudioGameplayIntegration-2026-11-09/EditModeTests.xml) |
| Play Mode | **37/37 통과**. 실제 PlayerLoop의 프레임 중재, 같은 영수증 중복, 음소거·생략 후 과거 요청 재표시, 버튼 즉시 비활성화, 설정 갱신 무음, 계정/씬 소유자 수명, 고정 풀·상태·쿨다운·뱅크 회귀. [XML](AudioGameplayIntegration-2026-11-09/PlayModeTests.xml) |
| 실제 보상 뷰 | 카드 30개 표시 후 같은 ticket으로 Show 재호출·텍스트 갱신·카드 Bind·Disable/Enable을 해도 묶음 수령음 총 1회. 빈 목록은 무음. 위 Play Mode에 포함 |
| 반복 UI 요청 | 워밍업 뒤 QueueUiFeedback/flush 1,000회, 해당 스레드 관리 메모리 할당 **0바이트**. [측정](AudioGameplayIntegration-2026-11-09/ui-path-allocation.txt) |
| 전투 반복 경로 회귀 | 워밍업 뒤 ReportImpact/Tick 1,000회 **0바이트**. 130프레임 이상의 실제 PlayerLoop에서 Entry/Paused/Result/Lobby의 전투음 차단과 소스 16개 유지. [할당](AudioGameplayIntegration-2026-11-09/repeated-path-allocation.txt), [프레임](AudioGameplayIntegration-2026-11-09/playerloop-states.txt) |
| 원본 Unity | 최종 코드·에셋 임포트 후 카탈로그와 저장된 16개 소스 루트 검증 통과. 열려 있던 Main을 저장하지 않음 |

검증은 Editor의 격리 실행과 무음 테스트 클립을 사용한 기능·할당 검사다. 사용자 원본 계정과 실제 서버 구매·광고를 실행하지 않았다. 실제 게임 믹스의 청음, iOS 실기기 음질·지연·메모리·프레임 측정은 미검증이며, 이 할당 결과를 게임 전체 무할당이나 실제 전투 FPS 개선율로 해석하지 않는다.

## 관리

음원 교체는 **Tools > ProjectS > Audio > Open Manager**의 Common에서 해당 ID의 Clips만 바꾸면 된다. 연결된 게임 코드는 수정하지 않는다. 파일을 Assets/Sounds에 추가하면 라이브러리에 자동 반영된다. 새 UI에는 **Add Missing Feedback to Selected UI**를 사용하고, 의미가 다른 새 거래·연출에는 실제 성공/표시 소유자에 ticket 요청을 추가한다.
