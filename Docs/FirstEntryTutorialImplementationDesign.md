# 5웨이브 튜토리얼 모듈 구현 설계서

작성일: 2026-11-02

2026-11-03 변경: 강화 후보와 모든 대화 연출, 클라이언트 중심 검증 계약을 수정했다. 최신 상태는 [후속 수정 보고서](Reports/FirstEntryTutorialRevision-2026-11-03.md)를 우선 확인한다.

상태: 2026-11-02 로컬 구현·Unity Editor 검증 및 dev 서버 배포 완료. 아래 내용은 설계 기준이며, 실제 파일 구성·카드 후보·검증 결과는 [구현 보고서](Reports/FirstEntryTutorialImplementationReport.md), 실제 서버 적용과 API 검증은 [배포 보고서](Reports/FirstEntryTutorialDeployment-2026-11-02.md)를 우선 확인한다. live 환경과 iOS 실기기는 별도 확인 범위다.

## 구현 방향

Main 씬에 사용자가 배치한 **Tutorial_1과 Tutorial_2를 그대로 연결**한다. Tutorial_1은 캐릭터 설명·단계 안내·완료 대화, Tutorial_2는 손가락으로 실제 조준 영역과 스킬 카드를 가리키는 안내를 맡는다. 전용 맵은 Main의 공통 전투 오브젝트를 사용하고 맵 데이터와 진행만 분리한다.

최초 진입과 향후 메뉴 재연습은 같은 **TutorialModule**을 호출한다. 시작 화면에 종속된 튜토리얼을 따로 만들지 않는다. 모듈은 진입 모드에 따라 진행 저장과 복귀 정책만 바꾸고, 맵·5웨이브·조작 판정·표시 에셋을 공유한다.

UI 외형은 다운로드된 **GUI Pro Super Casual**과 현재 게임 UI를 사용한다. 추가 버튼도 같은 패키지의 프리팹을 Editor에서 배치한다. 코드로 Canvas·Image·TMP·Button을 조립하거나 새 그림·패널·커스텀 하이라이트 셰이더를 제작하지 않는다. 레이아웃과 번역 연결은 씬 인스턴스 override 또는 프로젝트 소유 프리팹에서 관리한다.

5웨이브의 플레이 목표는 [기획안](FirstEntryTutorialPlan.md)을 따른다. 이번 설계에서 구체화한 UI 자산 사용·입력·런타임 연결은 이 문서를 기준으로 구현한다. 실제 적 수·경험치·스폰 간격은 TutorialSequence_v1과 아래 후속 변경을 따른다.

## 외부 사례를 반영한 결정

[사례 조사와 원문 출처](TutorialReferenceResearch-2026-11-02.md)의 관찰을 바탕으로 아래 제작 기준을 적용한다. 공식 발표 당시 사례와 현재 지원 문서의 범위를 구분하며, ProjectS의 개선 효과는 별도 플레이 테스트로 측정한다.

| 기준 | 설계에 적용할 내용 |
| --- | --- |
| 빠른 실습 | 첫 조준 전장과 목표 말풍선·손 안내 공개. 사용자가 설명을 탭으로 닫으면 전투 시작 |
| 문맥별 안내 | 실제 조준·경험치·카드·Box 위치에 한 행동의 짧은 문구 표시 |
| 필요한 만큼의 도움 | 손가락·화살표는 막힘에 반응하고 성공하면 즉시 중단 |
| 자율성 확대 | 첫 강화부터 수리검 후보 3장 중 선택, 다음은 신규 스킬 선택, 마지막은 복습 |
| 재접근 | 최초 실행과 메뉴 실행을 같은 모듈로 연결하고 완료 기록과 연습 상태 분리 |
| 측정 | 힌트 사용과 완료를 별도로 기록. 안내를 따라간 횟수를 이해도라고 보고하지 않음 |

## 현재 배치 감사

Main YAML과 현재 수정된 원본 프리팹을 기준으로 확인한 내용이다. Unity 실행 화면의 배치·터치 통과 판정은 구현 후 별도로 검증한다.

| 항목 | 현재 상태 |
| --- | --- |
| 씬 경로 | 두 인스턴스 모두 `UIRoot/Canvas/Tutorial_1`, `UIRoot/Canvas/Tutorial_2` |
| Tutorial_1 프리팹 GUID | `50bde8fcc0e394d0a9e817c16e686613` |
| Tutorial_2 프리팹 GUID | `4d0af20965d294b37930b5d5e05fec63` |
| 부모 Canvas | Screen Space Camera, 기준 해상도 1170 × 2532. 기존 Canvas와 이벤트 시스템을 사용 |
| 초기 활성 상태 | 두 프리팹 루트 모두 활성. 씬에는 활성 상태를 바꾸는 override가 없음 |
| 게임 진행 컴포넌트 | 두 프리팹에 튜토리얼 진행 소유자·번역·역할 컴포넌트가 연결되어 있지 않음 |
| 버튼 이벤트 | Tutorial_1의 Button_Skip과 Tutorial_2의 Button은 persistent click 목록이 비어 있음 |
| 입력 | 딤, 손가락, 말풍선, 그림, TMP 등 Graphic의 `raycastTarget`이 현재 true |
| 예제 문구 | `SKIP`, `PLAY`, 영문 예제 설명이 남아 있으며 TMP 자동 크기 사용 |
| 안내 애니메이션 | 이 두 프리팹 안에는 Animator가 없음. 기존 손가락 스프라이트의 위치 애니메이션을 별도 동작으로 연결해야 함 |

파일 ID는 초기 연결을 검토하는 근거이며 런타임 검색 키로 사용하지 않는다. 사용자의 기존 변경을 유지하고 앞으로 추가할 참조를 Inspector에 명시한다. 현재 프리팹을 다운로드 당시 상태로 복원하거나 Main 전체를 다시 생성하지 않는다.

## UI 자산 사용과 배치

패키지 기준 경로는 `Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/Prefabs`다.

| 용도 | 실제 사용할 에셋 또는 씬 인스턴스 | 구현 방식 |
| --- | --- | --- |
| 설명·시작·완료 안내 | `Prefabs_DemoScene_Panels/Tutorial_1.prefab`의 Main 인스턴스 | 캐릭터 프레임과 말풍선 재사용. 장문의 화면 전체 안내 대신 단계별 짧은 문구 바인딩 |
| 손가락·조준·카드 안내 | `Prefabs_DemoScene_Panels/Tutorial_2.prefab`의 Main 인스턴스 | Image_Hand를 실제 입력 대상 위치로 이동. 모든 설명은 Tutorial_1 캐릭터 말풍선 사용 |
| 시작·계속·재시도·로비 버튼 | `Prefabs_Component_Buttons/Button01_l_BtnText_Green.prefab` | Tutorial_1 아래에 1개만 Editor 배치해 재사용. 이름은 `Button_Continue` |
| 다시 안내 | `Prefabs_Component_Buttons/Button01_s_BtnText_Blue.prefab` | `Button_Help`로 Editor에 1개 배치. 현재 목표의 짧은 힌트를 다시 보여주며 학습 성공은 바꾸지 않음 |
| 네트워크 실패 | `Prefabs_DemoScene_Panels/PopupDim_NetworkError.prefab` | 필요한 상태 문구와 Button_Retry만 연결한 프로젝트용 variant를 Editor에서 1개 배치 |
| 웨이브·EXP·Box HP | Main의 기존 WaveSliderUI, InGameTopSlider, Box HP UI | 화면 외형을 재제작하지 않고 진행 소스만 튜토리얼로 전환 |
| 스킬 선택 | Main의 ChoiceSkillManager와 기존 RandomSkillFrame 프리팹 | 카드 생성·효과 적용 경로 재사용. 후보 정책만 주입 |
| 일시정지 | Main의 기존 PauseController와 pauseRoot | 기존 테마 화면을 재사용하고 튜토리얼의 버튼 동작만 분기 |
| 맵 배경 | 현재 스테이지 배경 자산 `Assets/OriginSprite/Stage/1.png`의 기존 서브스프라이트 | 전용 맵 프로필에서 참조. 일반 1-1 배경 프로필이나 원본 그림을 수정하지 않음 |

Tutorial_1의 Button_Skip은 최초 필수 진행에서 숨긴다. 작은 아이콘 버튼과 왼쪽으로 떨어진 SKIP 라벨을 억지로 계속하기 버튼으로 바꾸지 않는다. Tutorial_2의 예제 PLAY Button도 숨기며, 손가락은 이 모형 버튼 대신 **실제 게임 UI**를 가리킨다. 다시 보기에서의 종료는 기존 일시정지 화면을 사용한다.

추가 UI가 필요하면 위 패키지의 기존 컴포넌트 프리팹을 선정해 자산 목록에 먼저 기록한다. 빈 GameObject에 Image와 TMP를 붙여 자체 UI를 만드는 방식은 사용하지 않는다. 상태나 배치를 제어하는 컴포넌트를 기존 인스턴스에 붙이는 것은 허용한다. 기존 스킬 카드처럼 필요한 개수만 프리팹에서 복제하는 경로는 유지한다.

### Inspector 연결

`TutorialOverlayView`는 아래 참조를 직렬화한다. 같은 이름의 Text가 여러 개 있으므로 `Find("Text (TMP)")`처럼 이름을 추측해 연결하지 않는다.

| 참조 필드 | 명시적으로 연결할 대상 |
| --- | --- |
| dialogueRoot | `Tutorial_1` |
| dialogueText | `Tutorial_1/BubbleFrame02/Text (TMP)` |
| portraitRoot | `Tutorial_1/BorderFrame` |
| portraitImage | `Tutorial_1/BorderFrame/Character` |
| dialogueArrow | `Tutorial_1/BubbleFrame02/Arrow` |
| dialogueDim | `Tutorial_1/Dimed` |
| legacySkipRoot | `Tutorial_1/Button_Skip` |
| continueButton | 다운로드된 녹색 버튼을 배치할 `Tutorial_1/Button_Continue` |
| continueLabel | `Button_Continue/Text (TMP)` |
| helpButton, helpLabel | 다운로드된 소형 파란 버튼 `Button_Help`와 그 TMP |
| gestureRoot | `Tutorial_2` |
| gestureText | `Tutorial_2/BubbleFrame02/Text (TMP)` |
| hand | `Tutorial_2/Image_Hand` |
| gestureDim | `Tutorial_2/Dimed` |
| legacyPlayRoot | `Tutorial_2/Button` |
| aimTarget, expTarget, boxHpTarget | Main의 실제 AimDragPad 영역, EXP 게이지, Box HP 영역 |
| choiceTarget | 선택 UI가 실제 카드 생성 후 전달하는 RectTransform. 이름이나 순서로 추측하지 않음 |

### 표시 모드와 입력

| 모드 | 표시 | 입력과 시간 |
| --- | --- | --- |
| Hidden | 두 루트 비표시 | 숨긴 UI에 입력이 남지 않음 |
| DialogueModal | Tutorial_1 캐릭터·말풍선·기존 Dimmed·녹색 버튼 | 전투 정지. 새 탭 또는 기존 버튼으로 완료·재도전 등 해당 동작 실행 |
| AimPractice | Tutorial_1 목표 말풍선·Dimmed와 Tutorial_2 손 | 말풍선이 보이는 동안 정지. 탭으로 설명을 닫고 전투 시작. 이후 실제 AimDragPad로 조준 |
| CombatHint | Tutorial_1 말풍선·캐릭터와 Tutorial_2 손 | 전투 정지. 자동으로 사라지지 않으며 새 탭으로 닫으면 자신의 pause만 해제 |
| ChoiceHint | 기존 카드 UI 위 캐릭터 설명·손 | 말풍선과 손을 보면서 카드 한 번 터치로 바로 선택. 설명용 Dimmed는 투명하고 raycastTarget=false이며 기존 카드 딤과 중복하지 않음. 선택 완료 시 안내를 닫음 |
| Saving | FirstRun의 Tutorial_1 설명·Dimmed | 전투 정지. 저장 확인 전에는 탭으로 건너뛸 수 없음. 저장 후 다음 목표/완료 안내에서 탭 대기 |
| NetworkError | Tutorial_1 캐릭터 말풍선과 기존 재시도 버튼 | 전투 정지. 새 탭 또는 재시도 버튼으로 같은 저장 재시도 |

문자·손·그림·그림자·화살표는 `raycastTarget=false`로 둔다. 일반 말풍선은 기존 Dimmed로 뒤의 조준·스테이지 버튼 입력을 차단한다. 카드 선택 안내는 별도 닫기 탭을 받지 않고 카드를 직접 선택하도록 입력을 통과시킨다. 메시지 표시 이후 시작된 새 press/release만 탭으로 처리하여 이전 입력이 다음 설명을 넘기지 않는다. 손 애니메이션은 unscaled time으로 탭할 때까지 반복한다.

입력 제한은 `TutorialInputPolicy`가 실제 AimDragPad와 기존 버튼 그룹을 명시적으로 허용·금지하는 방식이다. 전용 투명 패널이나 구멍 뚫린 마스크를 생성하지 않는다. 로비 표시 루트도 비활성화하므로 안내 밖의 터치가 로비에 도달하지 않는다.

시작 버튼을 누르고 있던 손가락을 학습 조작으로 세지 않는다. StartupInputGuard가 해제되고 기존 pointer up이 끝난 뒤 AimDragPad를 받는다. 안내 버튼의 같은 터치가 스킬 카드로 전달되지 않도록 전환 프레임과 pointer ID를 확인한다.

### 배치와 레이어

기존 Canvas의 자식 순서를 정리해 **전투 HUD → 스킬 선택 → Tutorial 표시 → 일시정지·통신 오류 → 기존 시스템 차폐** 순으로 둔다. 새 Canvas는 생성하지 않는다. Tutorial 루트는 전체 화면을 유지하고 캐릭터·말풍선·버튼을 Safe Area 안에 둔다. Dimed는 전체 화면을 덮는다.

Tutorial_1은 항상 캐릭터 프레임과 꼬리를 표시한다. 모달은 중앙, 목표·힌트는 상단 HUD 아래에 둔다. Tutorial_2는 별도 설명을 숨기고 손만 실제 입력 대상에 배치한다.

위치는 등록한 RectTransform의 corners 또는 등록한 월드 대상의 위치를 기존 Canvas 카메라로 변환해 계산한다. 언어·Safe Area·대상 레이아웃이 바뀔 때 갱신하고 화면 안으로 제한한다. 매 프레임 전체 Canvas를 강제 갱신하거나 전체 Transform을 검색하지 않는다. 손의 반복 동작만 `unscaledDeltaTime`으로 움직이고 숨김 상태에서는 갱신하지 않는다.

## 안내를 줄이는 힌트 정책

기본은 **실제 대상·한 행동의 짧은 문구·자연스러운 결과**다. 첫 전장을 조작할 수 있는 시점까지 시작 탭 뒤 10초 이내를 초기 제작 목표로 잡고, 입력 보호 시간과 서버 준비 시간은 따로 계측한다. 10초를 기다린 뒤 열라는 뜻은 아니다. 전투 중 문구는 한 문장, 실제 번역에서 최대 2줄을 기본으로 검토한다.

| 상태 | TutorialHintPolicy의 동작 |
| --- | --- |
| 새 목표 시작 | 1웨이브 조준 안내만 표시. 2~5웨이브는 예고 없이 전투 시작 |
| 조작 없이 4초 | 유효 조작 영역에 Tutorial_2의 손을 최대 2회 움직여 보여줌 |
| 조작은 있으나 진전 없이 8초 | 같은 목표의 짧은 설명 또는 방향 안내. 모형 버튼을 누르게 하지 않음 |
| 도움 버튼 요청 | 현재 step의 힌트 한 번 재표시. 다음 단계로 넘어가지 않음 |
| 실제 목표 달성 | 사용자가 읽는 말풍선은 유지. 탭 대기가 끝난 뒤 실제 완료 조건을 검사 |
| Pause·선택·설정·통신 중 | 해당 행동에 불필요한 무조작 타이머 정지. 설명을 읽는 시간을 실수로 간주하지 않음 |
| 마지막 웨이브 | 새 조작 설명 없이 시작. 도움을 요청하거나 막혔을 때 이미 배운 내용만 재안내 |

4초·8초·2회·2줄·10초는 ProjectS의 초기 조정값이며 외부 사례의 검증 수치가 아니다. 카드 선택 대기에는 별도 타이머를 두고, 문구를 읽는 중에는 안내를 반복해 덮지 않는다. 한 번 달성한 목표의 힌트는 같은 세션에서 자동 반복하지 않는다. Replay를 새로 시작하면 학습 상태를 초기화한다. 최초 진행과 재연습 모두 조준·일반 힌트 말풍선은 탭 대기 방식이며, 카드 선택 안내는 카드 선택으로 진행한다.

첫 강화부터 현재 수리검의 모든 유효 노드를 후보로 삼고 중복 없는 3장을 제공한다. 모든 선택에서 유저가 고른 효과를 존중한다. 선택 효과는 실제 적중·적 HP·공격 생성으로 확인하며 확인용 모달을 추가하지 않는다. 힌트를 닫거나 손이 움직였다는 이유로 학습을 완료 처리하지 않는다.

최초 5웨이브 전체 스킵은 이번 범위에서 제공하지 않는다. 메뉴 재연습은 언제든 종료할 수 있고, 힌트 닫기와 연습 종료를 서로 다른 동작으로 둔다. 전체 스킵의 장점은 조사 기록에 남기되 현재 첫 진입 요구를 바꾸는 기능으로 자동 채택하지 않는다.

## 모듈 경계와 메뉴 재진입

TutorialModule은 초기 진입 화면이나 특정 메뉴를 참조하지 않는다. 진입 요청, 명시적 HostBindings, 진행 저장 정책, 종료 결과만 주고받는다. Director는 모듈 내부의 실행기이며 외부 메뉴가 직접 웨이브를 조작하지 않는다.

```mermaid
flowchart TD
    Boot[시작 화면] --> First[FirstRunAdapter]
    Menu[향후 메뉴와 설정] --> Replay[MenuReplayAdapter]
    First --> Module[TutorialModule]
    Replay --> Module
    Host[MainTutorialHost의 직렬화 참조] --> Module
    Module --> Director[TutorialDirector와 공통 Sequence]
    Director --> View[Tutorial_1과 Tutorial_2]
    Director --> Combat[공통 전투와 훈련 장비]
    Module --> Store[모드별 ProgressStore]
    Module --> Result[TutorialResult]
    Result --> Navigation[진입 어댑터의 화면 복귀]
```

| 계층과 예정 컴포넌트 | 책임 |
| --- | --- |
| Core의 TutorialModule | Prepare·Run·Stop·Dispose 수명주기, 실행 중복 방지, 의존성 구성과 실패 복구 |
| Core의 TutorialDirector | 학습 상태와 목표 판정. 초기 화면·메뉴·HTTP를 직접 호출하지 않음 |
| Core의 TutorialHintPolicy | 현재 목표, 조작·성공·무조작 시간을 바탕으로 힌트 노출 결정 |
| Content의 TutorialCatalog·Sequence | tutorialId·contentVersion·안정된 stepId로 콘텐츠 선택. 첫 버전은 동일한 5웨이브 전체 과정 하나 |
| Gameplay의 TutorialCombatSession·TrainingLoadoutProvider | 전용 스폰·훈련 능력치·초기화·이벤트·복원 |
| Gameplay의 TutorialChoicePolicy·ExperienceQueue | 정상 후보 적용, EXP 즉시 처리·중복 방지·선택 순서 |
| Presentation의 TutorialOverlayView·InputPolicy | 기존 에셋 표시와 실제 입력 허용. 학습 성공은 판정하지 않음 |
| Integration의 FirstRunAdapter·MainEntryRouter | 신규 판별과 시작 화면 공개, 모듈 호출, 초회 종료 후 로비 안내 |
| Integration의 MenuReplayAdapter | 향후 메뉴 클릭을 동일 모듈 호출로 변환. 메뉴 화면 자체는 이번 설계에서 새로 제작하지 않음 |
| Integration의 MainTutorialHost | Canvas·적·조준·HUD·입력 등 실제 객체를 Inspector로 제공. 종료 후 화면 복귀 수행 |
| Persistence의 ITutorialProgressStore | FirstRun은 서버 저장 구현, Replay는 세션 메모리 구현을 제공 |

### 공통 진입과 종료 계약

TutorialLaunchRequest는 tutorialId, contentVersion, mode, returnRoute를 가진다. mode는 FirstRun 또는 Replay이며 옵션별 bool 조합으로 저장과 보상 정책을 뒤섞지 않는다. 계정 scope·generation은 Host가 검증된 현재 세션에서 제공한다.

| 항목 | FirstRun | Replay |
| --- | --- | --- |
| 진입 요청 | 최초 시작 또는 미완료 재개 | 향후 메뉴의 튜토리얼 다시 하기 |
| 콘텐츠 | 서버에 고정한 version의 같은 5웨이브 | Catalog의 지원되는 같은 5웨이브, 항상 처음부터 |
| 장비와 난이도 | 표준 TrainingLoadoutSnapshot | 같은 표준 TrainingLoadoutSnapshot |
| 진행 저장 | ServerTutorialProgressStore → TutorialProgressClient | VolatileTutorialProgressStore. 튜토리얼 서버 쓰기 없음 |
| 완료값 | 서버 완료 명령으로 확정 | 기존 완료·면제·초회 checkpoint를 변경하지 않음 |
| 중간 종료 | 타이틀 복귀. 다음 접속에 서버 checkpoint 재개 | 언제든 연습 종료 후 요청한 메뉴로 복귀 |
| 완료 후 | 로비 첫 공개와 1-1 안내 | 요청한 메뉴·설정 위치로 복귀. 첫 로비 안내 재생 안 함 |
| 재화·일반 기록 | 소비·보상·일반 진행 없음 | 소비·보상·일반 진행 없음 |

returnRoute는 Main Host가 발급하는 경로 값이다. 선택된 로비 탭, 메뉴·설정 표시 여부, 필요 시 스크롤 위치만 포함한다. 임의 씬 이름·GameObject 이름으로 복귀 대상을 찾지 않는다. 계정 데이터나 지갑 snapshot을 복귀 값에 담지 않는다.

메뉴 어댑터의 호출은 다음 형태로 준비한다. 메뉴 버튼을 실제 배치하는 후속 작업에서는 이 호출과 번역된 라벨만 연결하면 되며, 새 튜토리얼 실행기를 복사하지 않는다.

```text
로비 메뉴 또는 설정 → 튜토리얼 다시 하기
  → Host가 returnRoute 확보
  → session = Module.PrepareAsync(Replay, tutorialId, HostBindings)
  → 준비 완료 후 session.RunAsync
  → Completed 또는 ExitedByUser
  → 모듈 정리 완료
  → Host.ReturnTo(returnRoute)
```

완료 또는 기존 면제 계정이 재연습 대상이다. 미완료 대상이 메뉴 경로를 호출하면 Replay로 초회 관문을 우회하지 않고 ResumeRequired 결과를 돌려 FirstRun 재개로 연결한다. 정상 전투·보상 정산·계정 교체·다른 튜토리얼이 실행 중이면 Busy 결과를 돌려 기존 진행을 유지한다. 메뉴 버튼 연타는 세션 하나만 생성한다.

### 수명주기와 의존성

Prepare는 현재 입력과 복귀 위치를 확보하고 UI·장비·콘텐츠를 준비한다. Run은 첫 입력부터 학습을 실행한다. Stop은 스폰·지연 EXP·선택·힌트를 중단한다. Dispose는 구독·정지 token·세션 context를 해제하고 Host에 결과를 반환한다. 정상 종료·준비 실패·취소 모두 같은 정리 경로를 finally에서 한 번 수행한다.

결과는 Completed, ExitedByUser, Busy, ResumeRequired, Failed, CanceledByAccountChange로 구분한다. 실패한 Replay 준비는 원래 메뉴를 유지한다. FirstRun 준비 실패는 시작 오류 화면으로 복구한다. 계정이 바뀌면 이전 계정의 메뉴·장비를 새 계정에 복원하지 않고 Host의 새 계정 진입으로 넘긴다.

복귀 경로의 메뉴가 더 이상 유효하지 않으면 Host가 현재 계정의 기본 로비 경로로 복구한다. 모듈이 임의 메뉴를 검색하거나 죽은 UI 참조를 다시 활성화하지 않는다. 현재 버전에는 별도 챕터 선택 화면을 추가하지 않고, 향후 콘텐츠를 Catalog에 추가할 수 있는 ID와 의존성 경계까지만 준비한다.

Core는 BackendStartupLoadingView·SettingUI·StageManager·씬 이름을 참조하지 않는다. 저장 구현과 명시적 HostBindings만 주입한다. 새 씬에서 사용하려면 새 Host 어댑터만 제공한다. UI 루트는 Main의 현재 두 인스턴스를 그대로 참조하며 모듈을 새 UI 생성과 연결하지 않는다.

Core·Content·Gameplay·Presentation·Integration·Persistence는 예정 폴더 경계다. UI나 통신 테스트를 위해 거대한 서비스 컨테이너를 새로 만들지 않는다. Director는 가짜 Host와 메모리 저장소로 시작 화면 없이 검증 가능해야 한다.

공통 CombatSessionContext에는 Normal/Tutorial, FirstRun/Replay, scope·generation을 명시한다. Director·View 제어기·CombatSession은 항상 활성인 관리 객체에 연결하고 숨기는 UI 루트는 참조로만 가진다. 비활성 UI의 Awake·Start나 전역 검색에 실행 준비를 의존하지 않는다.

## 시작 화면과 첫 진입 연결

현재 `BackendStartupLoadingView.CompleteAfterMainAsync`는 `GameDataSaveManager.InitializationTask`와 언어 준비를 기다리고 `WaitForStartAsync`에서 시작 탭을 받는다. `TryStartGame`은 StartupInputGuard를 넣고 시작 화면을 즉시 닫는다. 탭 이후 뒤늦게 분기하면 로비가 노출될 수 있다.

구현 순서는 다음과 같다.

1. Main의 두 Tutorial 루트는 처음에 비표시로 저장한다. 두 안내가 동시에 나타나지 않게 한다.
2. MainEntryRouter가 이른 초기화에서 로비 표시 루트와 입력을 보류한다. 데이터 Manager 초기화에 필요한 오브젝트까지 끄지 않는다.
3. 플레이어 데이터와 언어가 확정된 뒤, 시작 화면이 덮고 있는 동안 `PrepareEntryAsync`를 호출한다.
4. 서버의 튜토리얼 대상 정보를 읽어 일반 계정은 로비, 미완료 대상은 FirstRunAdapter를 통해 모듈의 첫 전장과 짧은 목표를 준비한다.
5. 준비 성공 뒤에만 기존 시작 탭을 표시한다.
6. 시작 탭 후 준비된 조준 전장과 첫 목표 말풍선을 공개한다. 보호 입력 해제 후 새 탭으로 설명을 닫으면 전투를 시작한다. 말풍선은 독립 pause lease를 소유하며 종료 시 해당 pause만 해제한다.

`BottomFlushMenuControl.Start`의 기본 탭과 `GameRuntimeResetter.EnterLobbyMode`, 준비 실패 시 `ResetToLobby`도 진입 보류를 따라야 한다. 튜토리얼 준비 실패 시 시작 화면 또는 테마 오류 안내로 복구하고 로비로 통과시키지 않는다.

대상 정보는 신규 계정 생성 때 서버에 `eligibleVersion`을 기록한다. 표식이 없는 도입 이전 계정은 면제 대상으로 분류하고 기존 `tutorialComplete=false`만으로 강제 편입하지 않는다. 재접속에서는 이번 bootstrap의 created 값 대신 저장한 표식을 사용한다. V1/V2 초기 경제값은 유지하고 별도 onboarding metadata를 추가한다.

## 전용 맵과 전투 준비

맵 데이터의 예정 경로는 `Assets/Scripts/Tutorial/Content/TutorialSequence_v1.asset`이다. 일반 Stage1 프로필 배열에 넣지 않는다. 기존 배경 스프라이트를 전용 프로필이 참조하고, 기존 전장 배경 표시 대상에 일시 적용한다. 종료 시 이전 스프라이트·크기·위치를 복원한다. UI 데모용 배경을 전투 위에 그대로 올리지 않는다.

`TutorialCombatSession.BeginAsync`는 `GameStartSetupManager`에서 부수 효과 없는 공통 준비를 분리해 사용한다. 순서는 전투 정지, 적·탄환 반환, 런타임 초기화, 표준 훈련 장비 적용, 콘텐츠 버전에 고정된 초기 효과 적용, 체크포인트 선택 복원, HP·EXP·HUD 복원이다. 공통 Manager를 복제하지 않는다.

TrainingLoadoutProvider는 슈리·기본 표창·기준 능력치·Box HP·훈련용 스킬 접근 목록을 콘텐츠에 고정한다. 오래 플레이한 계정의 영웅 레벨·룬·영구 강화·치명타 보너스를 읽어 훈련에 섞지 않는다. 원래 보유·장착 데이터를 바꾸거나 소유하지 않은 스킬을 영구 해금하지 않는다.

훈련 접근 목록은 0·3·5·6을 기준으로 하고 실제 runtime 슬롯과 선행 조건은 계속 검증한다. 계정 보유 판정과 분리한 TrainingSkillAccessPolicy를 후보 열거에 주입한다. 일반 콘텐츠에는 현재 계정 보유 판정을 감싼 AccountSkillAccessPolicy 어댑터를 신설해 연결한다. 두 정책은 구현 예정이며 표준 장비는 초회와 재연습에서 같은 조준·강화 차이를 보이게 하기 위한 설계 결정이다.

복귀 시 일반 장비는 같은 계정의 최신 정본에서 다시 계산한다. 세션 진입 때 저장한 오래된 지갑·프로필을 통째로 덮어쓰지 않는다. UI 배치·배속·자동 조준 같은 런타임 설정만 정해진 복원 범위로 되돌린다.

튜토리얼 중에는 일반 MonsterManager의 자동 스폰과 시간 기반 클리어를 시작하지 않는다. Director가 스폰 종료와 웨이브 경계를 제어한다. 기존 `PrepareAndStartStage`는 에너지 확인과 일반 서버 run을 시작하므로 무료 튜토리얼 입구로 그대로 호출하지 않는다. `TryPrepareAndStartLocalStage`도 서버 접속 중의 우회 입구로 취급하지 않는다.

`LocalOnlyResult=true`는 현재 시즌 보스로 분류되므로 사용하지 않는다. StageNumber 0, 101, 102 등으로 기존 분류를 우회하지 않는다. 튜토리얼은 독립 완료 명령을 사용하며 일반 `PlayerProgressionClient.Start/Begin/Settle`을 호출하지 않는다.

## 데이터와 호출 계약

`TutorialSequence`에는 tutorialId, 콘텐츠 version, TrainingLoadoutSnapshot, 배경 sprite, 5개 WaveDefinition을 둔다. 각 WaveDefinition의 필드는 다음과 같다.

- 안정된 waveId·stepId, Localization key, 표시 모드, 등록 대상 ID.
- 스폰 그룹, viewport 또는 전장 좌표로 지정한 위치, 발생 시각, MonsterData 참조, 전용 HP·이동 속도·공격력·EXP.
- 목표 종류·필요 횟수, 대상 spawnId·skillId, 후보 정책, 종료 조건, HintPolicy의 무조작·무성과 기준과 도움 문구.
- 보상 없는 연습 적 정의. 연습 적도 생존 추적과 종료 정리에 포함한다.

다음은 신설할 호출 지점의 의미를 보여주는 설계 시그니처이며 현재 존재하는 API가 아니다.

```csharp
Task MainEntryRouter.PrepareEntryAsync(CancellationToken token);
void MainEntryRouter.RevealPreparedEntry();

Task<ITutorialSession> TutorialModule.PrepareAsync(
    TutorialLaunchRequest request, TutorialHostBindings host, CancellationToken token);
Task<TutorialResult> ITutorialSession.RunAsync(CancellationToken token);
Task ITutorialSession.StopAsync(TutorialExitReason reason, CancellationToken token);

Task TutorialDirector.BeginAsync(TutorialRunContext context,
    ITutorialProgressStore progressStore, CancellationToken token);
void TutorialDirector.Handle(TutorialGameplayEvent gameplayEvent);
Task TutorialDirector.RetryCurrentWaveAsync(CancellationToken token);

void TutorialOverlayView.Show(TutorialPresentation presentation);
void TutorialOverlayView.HideAll();
void TutorialHintPolicy.RequestHelp(TutorialStepId currentStep);

void ChoiceSkillManager.OpenChoice(TutorialChoiceRequest request);
event Action<TraitUpgradeCandidate> ChoiceSkillManager.CandidateApplied;

Task<TutorialProgress> TutorialProgressClient.SaveCheckpointAsync(
    TutorialCheckpoint checkpoint, CancellationToken token);
Task<TutorialProgress> TutorialProgressClient.CompleteAsync(CancellationToken token);
```

`ChoiceSkillManager.OpenChoice`는 기존 카드 생성·`TryApplyUpgrade`·해결 결과 통지를 공유하는 입구로 만든다. 카드 생성 완료 후 실제 RectTransform을 View에 알린다. `CandidateApplied`는 적용 성공 뒤 닫기 전에 통지한다. 현재 `ChoiceEventResolved`는 어떤 후보를 골랐는지 담지 않으므로 이를 보완한다.

## 상태 전환과 5웨이브 판정

```text
Preparing → WaveSetup → AwaitFirstInput 또는 Playing
Playing ↔ ChoicePending
Playing → WaveResolved → FirstRun의 CheckpointSaving 또는 Replay의 메모리 갱신 → 다음 WaveSetup
마지막 WaveResolved → 모드별 Completing → Completed → ReturnToHost
Playing 또는 ChoicePending → Failed → RetrySetup → 같은 WaveSetup
통신 실패 → NetworkError → 같은 requestId로 재시도
```

일시정지·백그라운드·설정은 진행 상태 위에 겹치는 정지 사유로 둔다. 일시정지를 닫았을 때 원래 ChoicePending이면 카드 선택 대기로 돌아온다.

| 웨이브 | 표시와 실제 입력 | 기록할 사건 | 성공 조건 |
| --- | --- | --- | --- |
| 1 | Tutorial_1의 짧은 목표와 안전한 전장. 막힐 때 Tutorial_2 손. 첫 터치 후 Playing | 수동 조준 변경, 지정 좌우 표적의 실피해, 사망·스폰 해결 | 유효한 수동 조준 변경 후 양쪽 지정 표적에 skill0 적중, 전원 처치 |
| 2 | EXP가 오를 때 짧은 문구, 수리검 강화 카드 3장. 손·화살표는 막힐 때만 | 첫 후보 적용, 강화 후 적중, 사망 해결 | 현재 유효한 수리검 강화 적용 성공, 적용 후 적중, 적·EXP 해결 |
| 3 | 기존 선택 UI에 신규 스킬 3장 | 획득 성공 skillId, 해당 스킬의 발동 또는 적중 | 신규 스킬 획득·발동 확인, 적·EXP 해결 |
| 4 | 가까운 적을 전장 배치로 인지하게 하고 필요할 때 Box·조준 힌트 | 위협 표적 사망, 자유 강화 적용 | 지정 위협 적 처치, 세 번째 선택 적용, 적·EXP 해결 |
| 5 | 새 규칙 없이 일반 적 뒤 훈련 보스. 도움 없이 시작하고 요청 시 기존 조작만 안내 | 최종 스폰 종료, 보스 사망 | 생존 적0, 미처리 EXP0, 선택 UI 없음, Box 생존 |

완료 판정은 **스폰 발행 완료·추적 적0·학습 목표 달성·지연 EXP0·선택과 강화 반영 완료**를 함께 검사한다. 시간 목표는 성공 판정에 사용하지 않는다. 일반 `BattleWaveProgress.GetCompletedWaves`는 시간으로 닫힌 웨이브를 계산하므로 튜토리얼 판정에 쓰지 않는다.

### 기존 이벤트를 보완할 지점

- AimDragPad의 유효 pointer 조작과 PlayerAimController의 실제 수동 조준 각도 변경·revision을 통지한다. 세션 중 자동 조준은 끄고 원래 설정을 별도 보존한다.
- 현재 Monster_Health.DamageApplied에는 대상과 피해량만 있다. `DamageContext.SkillId`를 포함하는 DamageResolved 알림을 실제 TakeDamage 해석 후 추가한다. 0피해·무효 표적·이미 종료한 표적은 성공에 포함하지 않는다.
- 현재 Died는 GiveExpReward보다 먼저 발생한다. Died 콜백 안에서 다음 웨이브로 넘어가지 않는다. 사망 EXP 예약과 분열 등록을 마친 DeathResolved를 통지한 뒤 판정한다.
- 신규 스킬 발동은 획득 처리와 구분한다. 선택 가능한 세 런타임의 실제 공격 생성 성공 지점에서 skillId를 포함한 AttackProduced를 통지한다. SetActive 호출이나 UI 닫힘을 발동으로 세지 않는다. 신호를 지원하지 않는 후보는 실제 DamageResolved로 확인한다.
- 일반 모드에서는 기존 피해량·보상량·동작을 유지한다. 추가 알림은 현재 세션의 구독자가 처리한다.

사건에는 runGeneration·waveGeneration·spawnId를 대응시킨다. 풀 재사용 전의 사망, 오래된 공격, 이전 웨이브 지연 콜백을 새 목표에 가산하지 않는다. 적 추적 HashSet과 버퍼는 재사용한다.

## 몬스터 설정과 보상 격리

MonsterData 원본을 잠시 바꾸는 방식은 사용하지 않는다. 신설 `MonsterSpawnContext`에 세션 종류, generation, spawnId, 전용 HP·속도·공격력·EXP, 퀘스트 가산 여부를 담아 풀 개체의 SetActive 전에 주입한다. 일반 스폰은 원본값을 쓰는 기본 context를 사용한다.

풀 개체를 일반 전투에 반환할 때 context를 초기화한다. 이동·공격 컴포넌트까지 복원해 약화된 능력이나 보상0이 일반 전투에 남지 않게 한다. 추후 분열 적을 사용하면 자식도 같은 세션과 추적을 상속한다.

현재 Monster_Health는 사망 때 DailyQuest에 가산하고 MonsterData EXP를 준다. Tutorial에서는 일반 퀘스트를 호출하지 않고 전용 EXP queue에 한 번만 예약한다. 기존 GiveExpReward와 queue 양쪽에 지급하지 않는다. 시즌 보스용 LocalOnlyResult로 퀘스트만 우회하지 않는다.

일반 ResultManager와 GameOverUIController의 자동 표시는 Tutorial 전용 종료 처리로 분기한다. Box 사망 자체는 유지하되 일반 보상 정산을 시작하지 않는다. 앱 이용 시간이나 필수 저장, 다른 실제 콘텐츠의 진행을 일괄 정지하지 않는다.

## EXP와 스킬 선택

1~4웨이브의 전용 EXP는 각각 15·20·60·80, 5웨이브 합계는 55 이하로 시작한다. 현재 요구량 30·60·80을 사용해 선택을 2·3·4웨이브에 배치한다.

TutorialExperienceQueue는 spawnId로 중복 예약을 막는다. 기존 지연 시간은 실제 전투 시간으로 계산하고 설명·선택·백그라운드 중에는 배달하지 않는다. 선택 대기 중인 EXP는 보류하고 적용 후 지급한다. 취소·재시도·완료 때 generation으로 오래된 예약을 버린다.

현재 HeroInGameLevel은 선택 대기 중 AddExp를 무시하고 초과 EXP를 제한한다. queue는 한 보상을 ‘다음 임계치까지’와 ‘아직 보내지 않은 나머지’로 나눠 보낸다. 나머지는 queue가 소유하며 선택 확정 후 처리한다. 실제 레벨과 EXP의 정본은 기존 HeroInGameLevel이고, 표시만 바꾸는 레벨업을 만들지 않는다.

후보는 `BuildAvailableUpgradeCandidates`에서 얻어 검증한다. 첫 선택은 현재 수리검의 전체 유효 후보에서 중복 없이 3장, 두 번째는 현재 신규 기본 보유 스킬인 FireBall(3)·BallLightning(5)·WaterCannon(6)을 우선한다. 세 번째도 현재 수리검의 전체 유효 후보에서 중복 없이 3장을 추첨한다. 훈련 접근 정책·선행 조건·표시 데이터를 확인하고 부족하면 데이터 오류로 안내한다. 정책은 런타임 훈련 접근만 제공하며 계정 소유값을 변경하지 않는다. 테스트용 생성 API는 사용하지 않는다.

강화 후 적중이나 신규 스킬 발동 전에 적이 모두 죽으면 EXP0의 연습 표적을 제공한다. 해당 표적 처리 전에는 웨이브를 닫지 않는다. 리롤·광고는 숨기고 일반 전투 복귀 시 원래 설정을 돌려놓는다.

## 정지와 시간 소유권

GameStateManager에 소유자별 정지 token을 추가한다. TutorialDialogue·SkillChoice·UserPause·AppBackground·CheckpointSave가 각각 얻고 반환한다. 마지막 정지 사유가 없어졌을 때만 이전 Playing으로 돌아간다. Ready의 시작 대화는 명시한 시작 조작 전까지 Playing으로 전환하지 않는다.

Tutorial 중 ChoiceSkillManager와 PauseController도 이 token을 사용한다. 직접 ResumeGame을 호출해 다른 정지 사유를 지우지 않게 한다. GameOver·Clear·세션 종료는 token보다 우선하며 오래된 token을 반환해도 전투가 살아나지 않는다. 일반 모드의 공개 API 호환성을 유지한다.

GameTimeManager도 timeScale을 적용하므로 최종 값은 GameState와 정지 사유를 함께 보는 공통 결정으로 맞춘다. 전투와 Tutorial의 기본 속도는 1.5배속이며 일반 전투 버튼은 1.5 → 2 → 2.5 → 1.5 순환이다. Editor에서 GameTimeManager의 Enable Editor 10x Speed를 켠 경우에만 2.5 다음에 10배속을 추가한다. 정지 중에는 선택한 배속과 관계없이 0이다. 손·버튼·통신 표시는 비스케일 시간으로 움직인다. 각 UI가 독립적으로 Time.timeScale을 덮어쓰지 않는다.

## 서버 상태와 재개

FirstRun에만 일반 battle run과 분리한 서버 상태를 둔다. Director는 ITutorialProgressStore를 사용하고 서버 API는 ServerTutorialProgressStore가 호출한다. Replay는 메모리 저장소로 아래 API를 호출하지 않는다. 일반 계정 접속 정책과 별개이며 전체 게임의 오프라인 진입을 허용한다는 뜻은 아니다. 아래 API는 신규 제안이며 미구현이다.

| API | 확정할 내용 |
| --- | --- |
| GET /tutorial | eligibleVersion, exempt, status, contentVersion, runId, revision, checkpoint |
| POST /tutorial/start | 대상 확인, 기존 진행 재사용 또는 최초 run 생성. 재접속으로 초기화하지 않음 |
| POST /tutorial/checkpoint | 다음 연속 웨이브만 확정. 선택·레벨·EXP 저장과 revision 증가 |
| POST /tutorial/complete | 5웨이브 완료와 profile.tutorialComplete=true를 하나의 transaction으로 확정 |

변경 요청은 requestId·expectedRevision·runId·contentVersion을 포함한다. 기존 작업 원장 방식으로 동일 requestId와 payload는 이전 결과를 반환한다. 같은 ID에 다른 payload를 넣으면 거절한다. 여러 기기의 revision 충돌은 서버 상태를 다시 읽어 처리하며 과거 체크포인트로 후퇴시키지 않는다.

체크포인트는 completedWave, 선택 순서의 candidate ID, 내부 level, EXP, contentVersion, 필요 시 후보 seed를 가진다. 미적용 선택과 지연 EXP는 포함하지 않는다. 후보·개수·선행 조건·EXP 게임 규칙은 클라이언트에서 검증한다. 서버는 계정 본인·run·revision·연속 웨이브 저장 및 문자열/정수의 형식·크기만 검사하고 결과를 보관한다. 카드 허용 목록이나 게임 EXP 표를 서버에 복제하지 않는다. 실제 조준과 물리 전투를 서버에서 재시뮬레이션하는 것은 이번 범위에 포함하지 않으며 추가 경제 보상도 지급하지 않는다.

1~4웨이브는 checkpoint, 5웨이브는 complete에 합친다. 마지막 checkpoint만 성공하고 완료값을 못 쓰는 중간 상태를 만들지 않는다. complete 응답을 잃어도 다시 읽은 Completed로 전투 없이 로비 인계 단계에 도달한다. 일반 profile 저장과 save-all이 true를 오래된 false로 되돌리지 않도록 서버 소유권을 유지한다.

TutorialProgressClient는 `environment + playerId`별로 상태와 재송신 outbox를 분리한다. outbox에는 requestId와 명령 payload만 두고 서버 전용 계정의 플레이어 JSON snapshot을 만들지 않는다. 보내기 전에 기록하고 확인 후 제거한다. 계정이 바뀐 뒤 도착한 응답은 scope·generation을 검사해 현재 화면에 반영하지 않는다.

FirstRun 저장 중에는 Saving으로 전투를 정지한다. 실패하면 테마 NetworkError를 재사용해 같은 요청을 재전송한다. 재실행 시에도 보류 명령의 결과를 대조한 뒤 첫 화면을 정한다. 로컬 성공만으로 로비를 열지 않는다. Replay는 이 서버 저장 대기와 오류 경로를 사용하지 않는다.

재개 위치는 마지막으로 서버 확정한 웨이브의 다음 시작점이다. 적 위치·탄환·HP 전체 snapshot은 저장하지 않는다. 선택 순서를 정상 적용 경로로 재생하고 내부 레벨·EXP를 복원하며 Box HP를 채운다. 복원 후 StartGame이 마일스톤을 다시 적용해 선택을 초기화하지 않도록 기존 StartPreparedGame과 같은 준비 완료 입구를 사용한다.

Replay의 메모리 진행은 같은 세션의 재시도에만 사용하고 종료 시 폐기한다. 재연습 완료 때문에 TutorialProgressClient를 호출하거나 최초 완료 version을 갱신하지 않는다. 콘텐츠 갱신 때 FirstRun의 진행 중 version은 보존하거나 변환한다. 변환할 수 없는 미완료 진행만 안내 후 초기화하며 완료 계정을 다시 강제 진입시키지 않는다.

## 실패 복구와 로비 연결

Box 파괴 시 Director가 Failed로 전환하고 일반 패배 화면 대신 Tutorial_1과 녹색 버튼으로 재시도를 제공한다. 적·탄환·미배달 EXP·현재 웨이브 선택을 폐기하고 웨이브 시작 체크포인트에서 복원한다. 두 번 실패 뒤의 속도·공격력 완화는 해당 웨이브 runtime override에만 적용한다.

최초 진행의 일시정지에서는 일반 ‘홈으로’와 ‘즉시 클리어’를 숨긴다. 계속하기·설정·타이틀로 돌아가기는 기존 테마 버튼을 재사용한다. 타이틀 복귀는 보류 명령을 보존한 채 세션을 종료하며 Application.Quit에 의존하지 않아 모바일에서도 가능하게 한다. Replay 종료는 Host가 보관한 returnRoute의 메뉴·설정 위치로 돌아간다.

`GameRuntimeResetter.ResetToLobby`는 바로 로비를 열기 때문에 재시도에 사용하지 않는다. 부수 효과 없는 `ResetCombatRuntime`을 분리하고 로비를 공개하는 동작과 나눈다.

완료 인계 순서를 고정한다.

1. 최종 적·EXP·선택 해결을 확인한다. FirstRun만 complete를 한 번 보내고 Replay는 메모리에서 완료한다.
2. FirstRun은 서버 확정 후 ‘로비로 이동’, Replay는 ‘메뉴로 돌아가기’를 같은 테마 버튼에 표시한다.
3. 버튼을 누르면 적·탄환·임시 강화·카드·정지 token·구독을 정리하고 배경·배속·자동 조준·일반 HUD 연결을 복원한다.
4. Context를 Normal로 돌리고 TutorialResult를 Host에 반환한다. Replay는 원래 메뉴·설정으로 복귀하고 여기서 끝낸다. 이후 단계는 FirstRun만 실행한다.
5. 기존 스테이지 버튼과 짧은 안내를 먼저 보여준다. 필요할 때만 Tutorial_2 손을 사용하고 안내 중 로비 자동 팝업을 보류한다.
6. 사용자가 실제 버튼을 누른 뒤 안내를 닫고 기존1-1 선택과 에너지5 소비 표시로 연결한다.

로비 버튼 안내를 튜토리얼 완료의 추가 조건으로 두지 않는다. 완료 저장 후 종료한 계정은 다음 실행에 일반 로비로 들어가며 미표시1-1 안내만 필요에 따라 보여준다.

## 로비 집계와 성능

RewardNotificationService의 현재 보류 조건은 전투 상태 또는 StageEntryLoading 표시다. Tutorial 시작 설명은 Ready이므로 Context의 `SuppressLobbyPresentation`도 Update·LateUpdate·강조·예약 집계 입구에서 확인한다. 관련 상점 표시 집계도 같은 조건을 사용한다. dirty는 유지하고 로비 공개 뒤 최신 상태로 한 번 계산한다.

손의 동작 외 진행을 매 프레임 검색으로 구현하지 않는다. 직렬화 참조와 사건 구독을 사용하고 명중마다 LINQ·배열·전체 적 정렬을 추가하지 않는다. 저장과 분석 로그는 학습·웨이브 경계에서 기록한다.

고정 UI와 통신 오류 UI, 보스 마커는 Editor에 배치해 재사용한다. 현재 WaveSliderUI.ApplyStage는 마커 생성과 Canvas 강제 갱신을 수행하므로 TutorialHudAdapter에서는 그대로 호출하지 않는다. 기존 markerIcon 템플릿을 마지막 웨이브 표시로 재사용한다. 명시적인 외부 진행 소스 연결 API를 추가해 MonsterManager의 OnEnable 구독이 Tutorial 값을 덮어쓰지 않게 한다.

## 번역과 폰트

예정 Localization table은 Tutorial이다. 시작·목표·힌트·재시도·저장·완료·로비 안내에 안정된 키를 사용한다. 카드 이름과 설명은 기존 Skill 테이블을 재사용한다. 한국어·영어·일본어 실제 번역을 연결하고 예제 PLAY·SKIP·영문 문장을 남기지 않는다.

설명은 Body, 버튼은 Action, 진행 수치는 Numeric으로 명시한다. 밝은 말풍선 면은 실제 스프라이트의 대비를 확인해 기존 Light 표현을 적용한다. 서체·크기·행간은 UiTypographyTheme를 사용하고 영어·일본어 영역 보정을 각각 관리한다.

데모 프리팹의 크기47·88과 자동 축소 설정을 최종 사양으로 고정하지 않는다. 실제 번역을 넣은 뒤 영역·여백·허용 행수를 먼저 조정한다. 기존 자원바14개 텍스트, 두 피해 숫자 연출, 전투 런타임 레벨, ItemFrameData.count의 원본 보존 예외를 유지하고 새 진행 숫자에 확대하지 않는다.

Bind·언어 변경·재표시·대상 이동 때 필요한 범위만 재배치한다. 기존 TMP GUID와 공유 머티리얼을 보존하고 새 폰트 원본이나 TMP를 제작하지 않는다.

## 변경 대상과 개발 순서

| 순서 | 신설 및 변경 대상 | 해당 단계 완료 기준 |
| --- | --- | --- |
| 0 | TutorialModule·LaunchRequest·Result·Host·저장 인터페이스, FirstRun/Replay 모드 | 시작 화면 없이 가짜 Host로 같은 5웨이브 실행. 메모리 Replay가 튜토리얼 서버 API를 호출하지 않음 |
| 1 | Tutorial 모델·서버 API·재전송, bootstrap 대상 metadata, 완료 보호 | 신규·기존 면제 구분, 중복 요청·응답 유실·revision 충돌 검증 |
| 2 | MainEntryRouter, BackendStartupLoadingView, 기본 탭과 Resetter 진입 보류 | 시작 화면 뒤에서 목적지가 결정되고 로비 노출 없음 |
| 3 | Main의 두 Tutorial에 OverlayView 연결, 테마 녹색 버튼·NetworkError 배치, 번역 | 설명·손·딤·입력 모드가 실제 화면에서 동작 |
| 4 | Sequence, CombatSession, MonsterSpawnContext, 보상 분기, HUD adapter | 전용 스폰5웨이브를 일반 진행과 분리해 실행 |
| 5 | Director, EXP queue, ChoicePolicy, HintPolicy, 선택 API와 조작·명중·사망 알림 | 시간 경과에 의한 자동 성공 없이 학습과 선택 3회 성립. 성공한 안내의 반복 없음 |
| 6 | 정지 token, 재시도, 타이틀 복귀, 재개, 완료 인계, 표시 집계 보류 | 중단·재개와 정상 콘텐츠 복귀 시 설정 누출 없음 |
| 7 | 자동 검증, 언어별 화면, 실제 기기 플레이 | 아래 조건을 검증하고 결과를 구분해 기록 |

신설 코드는 `Assets/Scripts/Tutorial/`의 Core·Content·Gameplay·Presentation·Integration·Persistence 경계로 관리하고, 프로젝트 소유 UI variant는 `Assets/Prefabs/UI/Tutorial/`를 예정한다. 향후 메뉴 버튼은 MenuReplayAdapter에만 연결한다. 다운로드 원본에 전용 동작을 일괄 적용하지 않고 현재 사용자의 두 프리팹 변경을 기준으로 보존한다. 참조·후보·번역 누락은 검증 실패로 보여주며 검사 도구가 추측해서 채워 통과시키지 않는다.

## 검증 계획

| 분류 | 검증과 통과 기준 |
| --- | --- |
| 모듈 독립성 | 초기 진입·메뉴 진입이 같은 Sequence·Director를 실행. Core에 시작 화면·설정 메뉴·씬 이름 의존 없음 |
| 재연습 복귀 | 서로 다른 로비 탭과 설정에서 시작·완료·중단·준비 실패 후 올바른 위치 복귀. 연타 실행 하나만 허용 |
| 표준 장비 | 신규 계정과 성장한 계정이 같은 훈련 능력치와 후보를 사용. 재연습 후 실제 보유·장착·성장값 불변 |
| 저장 정책 | Replay의 튜토리얼 서버 쓰기 0회, 초회 checkpoint·완료값 불변. 전체 게임의 다른 통신과 구분 |
| 도움 정책 | 무조작·무성과·요청 힌트와 실제 학습 성공을 구분. 이미 달성한 목표에 자동 손 반복 없음 |
| Edit Mode | 5웨이브 정의, 신규 획득3후보, 선행 조건, 자산 참조, 남은 예제 문구, UI 참조 누락 탐지 |
| 상태 전환 | 이중 클릭·동시 사망·사망 직후 EXP·지연 콜백·후보 취소·연습 표적에서 중복 진행과 막힘 없음 |
| 학습 판정 | 손 애니메이션·시간 경과·자동 조준으로 수동 학습이 통과되지 않음. 미적용 카드는 성공 아님 |
| 통신 | 각 저장의 전송 전·서버 확정 후·수신 전 종료, 같은 요구 재전송, 여러 기기의 충돌 검증 |
| 정지 | 설명·선택·설정·백그라운드가 겹쳐도 모든 사유 해제 전 진행 없음. 종료 token으로 전투 재시작 없음 |
| 풀·재입장 | Tutorial→일반→Tutorial에서 능력·EXP·퀘스트·조준·배속·카드·추적 누출 없음 |
| UI | 시작 직후 로비 노출0, 딤 중복0, 장식 터치 방해0, 실제 카드 추적, 구 SKIP/PLAY 비표시 |
| 언어 | ko/en/ja 각각1170×2532·1170×2080을 초기 기준으로 검사하고 실제 기기 Safe Area 확인. 언어 왕복·재표시·카드 생성 순서 포함 |
| 기존 콘텐츠 | 일반1-1의20웨이브·입장 소비·Box HP 보상, 일일 던전, 시즌 보스 접근·정산 회귀 |
| 성능 | Ready 설명·Playing·Paused·저장·완료 중 숨은 로비 집계0회, 복귀 시 최신 집계1회를 실제 PlayerLoop에서 확인 |

결과는 예정 문서 `Docs/Reports/FirstEntryTutorialImplementationReport.md`에 언어·환경별로 기록한다. 이 설계 작성에서는 코드·씬·프리팹을 변경하지 않았고 Unity 실행·기기·온라인 통신 검증을 수행하지 않았다.

분석 이벤트에는 tutorialId·contentVersion·mode·stepId·hintReason을 붙인다. 첫 입력 가능까지의 시간, 첫 수동 입력·명중, 안내별 노출과 종료, 막힘 시간, 연습 종료 이유, 5웨이브 도움 사용을 기록한다. FirstRun과 Replay의 완료율을 섞지 않고, 종료 가능한 Replay의 자발적 종료를 초회 이탈로 계산하지 않는다. 외부 연구 결과를 ProjectS 유지율 개선 수치로 변환하지 않는다.

## 참조

- [외부 사례 조사와 근거](TutorialReferenceResearch-2026-11-02.md)
- [플레이 경험 기획](FirstEntryTutorialPlan.md)
- [현재 시작 화면 제어](../Assets/Scripts/UI/BackendStartupLoadingView.cs), [저장 초기화](../Assets/Scripts/Others/GameDataSaveManager.cs)
- [전투 초기화와 로비 표시](../Assets/Scripts/GameRuntimeResetter.cs), [일반 스테이지 입장](../Assets/Scripts/GameStartSetupManager.cs)
- [선택 UI](../Assets/Scripts/UI/SelectEvent/ChoiceSkillManager.cs), [정상 후보 열거](../Assets/Scripts/Skill/SkillTraitUpgradeManager.cs)
- [사망과 보상](../Assets/Scripts/Monster/Monster_Health.cs), [일반 웨이브 추적](../Assets/Scripts/PlayerProgression/BattleWaveProgress.cs)
- [다국어 공통 규칙](TypographyReferences/MultilingualTypographyPolicy.md), [폰트 구현 API](../Assets/_Locale/FontManagerGuide.md)
- [로비 집계 성능 사례](BugReports/BUG-2026-11-01-001-PeriodicLobbyRewardStutter.md)


## 2026-11-03 후속: 예고 제거와 기능 체험 앞당기기

2~5웨이브 시작 예고를 제거했다. 1웨이브의 실제 드래그 조준 안내, 카드가 열린 시점의 선택 설명, 새 스킬 획득 후 자동 공격 설명, 빠른 적이 등장한 시점의 박스 방어 설명을 사용한다. 표창 강화 선택 후의 중복 안내는 자동 표시하지 않으며 필요 시 도움말로 볼 수 있다. 실제 말풍선의 일시정지·탭 진행·손 안내는 유지한다. 2~5웨이브 이어하기와 재도전도 예고 없이 전투를 시작한다.

경험치는 처치 후 별도 1초 대기 없이 다음 전투 Update에서 처리한다. 2/3/4웨이브 첫 적에 각각 15/55/75 EXP를 배분해 첫 처치로 레벨업과 카드 선택이 발생한다. 나머지 적의 EXP를 줄여 웨이브 총합과 완료 체크포인트는 유지한다. 스폰 간격은 2웨이브 1.5초, 3웨이브 1.2초, 4웨이브 1초다. 4웨이브 첫 빠른 적(6초)의 `explainBoxDefense` 설정으로 실제 등장 직후 박스 설명을 표시한다. 서버 저장 형식과 버전은 동일하다.


## 2026-11-03 후속: 보스 직전 기본 조작 완료 안내

5웨이브 시작에는 예고를 표시하지 않는다. 일반 적 10마리를 처치하고 보스 스폰 시간이 되면 보스를 생성하기 전에 기존 캐릭터 말풍선으로 다음 안내를 한 번 표시한다.

> 기본 조작은 모두 배웠어요!
> 보스 몬스터를 처치해 보세요.

Dimmed와 손 안내를 유지하고 전투를 정지한다. 사용자 탭으로 설명을 닫은 다음 보스를 생성한다. 보스 스폰의 `explainBossBeforeSpawn` 설정과 `wave.5` 번역 키를 사용한다. 동일 웨이브에서는 한 번만 표시하고 재도전 시 다시 표시한다. 영어·일본어도 같은 시점에 실제 번역을 사용한다.
