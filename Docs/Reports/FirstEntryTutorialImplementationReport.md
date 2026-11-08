# 5웨이브 튜토리얼 구현 보고서

작성일: 2026-11-02 · 프로젝트: ProjectS · 검증 환경: macOS, Unity 6000.3.13f1.

2026-11-08 후속 변경: 아래 최초 구현의 중간 체크포인트 저장·이어하기는 제거했다. 현재 클라이언트는 1웨이브부터 전체를 메모리에서 플레이하고 마지막에만 서버 완료 요청을 보낸다. 중도 종료 시 처음부터 다시 시작한다. 최신 계약·검증·배포 범위는 [로컬 진행 변경 보고서](TutorialLocalCompletion-2026-11-08.md)를 우선 확인한다.

Main에 배치된 `Tutorial_1`, `Tutorial_2`와 다운로드된 GUI Pro Super Casual 에셋으로 5웨이브 튜토리얼을 구현했다. 최초 진입·체크포인트 이어하기·메뉴 재연습이 같은 모듈을 사용한다. Unity Editor의 격리된 계정으로 전투·저장 복구·복귀 경로를 검증했다. **2026-11-02 후속 요청으로 현재 Unity가 연결된 AWS dev 서버에도 배포했다. 배포 이후 생성되는 신규 계정에는 최초 진입 조건이 발급된다.** [배포 결과와 실제 API 검증](FirstEntryTutorialDeployment-2026-11-02.md).

설계 기준: [구현 설계서](../FirstEntryTutorialImplementationDesign.md), [기획안](../FirstEntryTutorialPlan.md), [외부 사례 조사](../TutorialReferenceResearch-2026-11-02.md).

## 바로 확인하는 방법

1. `Assets/Scenes/Main.unity`를 연다.
2. Unity 메뉴 `Tools > ProjectS > Tutorial > Play Tutorial Preview (Offline)`를 실행한다.
3. 조준 영역을 새로 누르고 드래그하면 전투가 시작된다. 스킬 카드 선택과 5웨이브를 직접 플레이할 수 있다.
4. 완료 버튼 또는 일시정지 창의 돌아가기 버튼으로 종료한다. 검사가 끝나면 Editor Play 모드를 종료한다.

이 미리보기는 Editor 전용이며 AWS 요청을 우회하고 `Temp/TutorialValidationAccount`에 격리된 로컬 데이터를 사용한다. 테스트용 설정은 Play 종료 시 복원한다. 실제 계정의 튜토리얼 완료 상태를 변경하는 메뉴가 아니다.

자동 검증 메뉴는 `Validate Core`, `Validate Main Play Flow`, `Validate Actual Projectile Combat`이다. 마지막 검증은 피해량을 주입하지 않고 실제 투사체를 자동 조준해 플레이한다.

## 구현 범위

| 구성 | 실제 파일 및 역할 |
| --- | --- |
| 공통 진행 | [TutorialModule.cs](../../Assets/Scripts/Tutorial/Core/TutorialModule.cs): 준비·실행·중단·단일 복구, 중복 진입 차단, 모드별 저장 |
| 학습 판정 | [TutorialDirector.cs](../../Assets/Scripts/Tutorial/Core/TutorialDirector.cs): 실제 조준·피격·스킬 선택·공격과 적 생존 상태로 단계 완료 판정 |
| Main 연결 | [MainTutorialHost.cs](../../Assets/Scripts/Tutorial/Integration/MainTutorialHost.cs): 기존 전투·풀·레벨·스킬·HUD·Box 연결 및 복구 |
| 최초 진입 | [MainEntryRouter.cs](../../Assets/Scripts/Tutorial/Integration/MainEntryRouter.cs): 로딩 중 준비, 타이틀 탭 후 공개, 완료 후 로비 진입 |
| 재연습 | [MenuReplayAdapter.cs](../../Assets/Scripts/Tutorial/Integration/MenuReplayAdapter.cs): 같은 모듈 호출, 저장·보상 없이 실행, 메뉴 탭·패널·스크롤 복귀 |
| 전용 콘텐츠 | [TutorialSequence_v1.asset](../../Assets/Scripts/Tutorial/Content/TutorialSequence_v1.asset): 배경·적·등장 시점·체력·속도·공격·EXP |
| 표현 | [TutorialOverlayView.cs](../../Assets/Scripts/Tutorial/Presentation/TutorialOverlayView.cs): 기존 캐릭터 말풍선·손·버튼 재사용 |
| 서버 저장 | [ServerTutorialProgressStore.cs](../../Assets/Scripts/Tutorial/Persistence/ServerTutorialProgressStore.cs), [TutorialCommandOutbox.cs](../../Assets/Scripts/Tutorial/Persistence/TutorialCommandOutbox.cs): 계정별 미확인 명령 복구, 동일 요청 ID 재전송 |
| 설치·검증 | [ProjectSTutorialInstaller.cs](../../Assets/Editor/ProjectSTutorialInstaller.cs), [ProjectSTutorialValidation.cs](../../Assets/Editor/ProjectSTutorialValidation.cs): Editor 배치 및 실행 검증 |

향후 메뉴 버튼의 OnClick을 Main의 `TutorialModule` 오브젝트에 있는 `MenuReplayAdapter.StartReplay()`에 연결하면 된다. 복귀할 별도 패널과 스크롤이 있으면 어댑터의 `returnPanel`, `returnScroll`을 지정한다. 최종 메뉴 버튼 배치는 이번 범위에 포함하지 않았다.

별도 `.unity` 맵을 복제하지 않고, 승인된 구현 설계대로 Main의 공통 전투 영역과 전용 시퀀스 데이터를 사용했다. 일반 스테이지 진행과 튜토리얼 데이터는 분리돼 있다.

## 실제 5웨이브

훈련 캐릭터는 `hero_shuri`, 공격력 10, 공격속도 100, Box HP 100이다. 계정의 영구 강화와 룬 효과는 훈련 중 적용하지 않는다. 자동 조준·배속·기존 배경과 계정 장비 상태는 종료 시 복구한다.

| 웨이브 | 적 수 | EXP 합계 | 목표 | 종료 체크포인트 |
| --- | ---: | ---: | --- | --- |
| 1 | 3 | 15 | 드래그 후 양쪽 적을 표창으로 실제 명중 | Lv.1 / EXP 15 |
| 2 | 4 | 20 | 표창 강화 선택 후 강화한 표창 명중 | Lv.2 / EXP 5 |
| 3 | 6 | 60 | 새 스킬 선택 후 해당 스킬의 실제 공격 발생 또는 명중 | Lv.3 / EXP 5 |
| 4 | 8 | 80 | 강화 선택·가까운 적 처리·Box 보호 | Lv.4 / EXP 5 |
| 5 | 10 + 보스 1 | 55 | 전투 복습 및 보스 처치 | Lv.4 / EXP 60 |

2026-11-03 변경: 첫 번째와 세 번째 선택은 현재 수리검의 전체 유효 강화 후보에서 중복 없이 3장을 추첨한다. 최초 후보는 12개이며 관통 해금 선택 후 후속 2개가 열린다. 획득한 노드는 다시 제시하지 않는다. 두 번째 선택은 파이어볼·볼 라이트닝·워터 캐논 3장이다. 저장 복원은 추첨 없이 전체 유효 후보에서 저장된 ID를 찾아 순서대로 적용한다.

학습을 마치지 못한 채 적이 사라지면 EXP 0 연습 적을 추가한다. 시간 경과나 힌트 애니메이션 완료로 학습 성공을 대신하지 않는다. EXP는 플레이 시간 1초 뒤 전달하며 레벨업 경계에서 나누어 지급한다. 선택 대기 중 남은 EXP는 보존한다. 모든 적의 사망 처리, EXP 대기열, 선택 창 닫힘, Box 생존을 확인한 뒤 저장한다.

첫 입장·체크포인트 이어하기·실패 후 재시도는 새 조준 입력을 기다린다. 타이틀을 닫은 터치를 조준 학습으로 세지 않는다. 실패 시 해당 웨이브 시작 상태로 돌아가고 두 번 실패하면 적 이동·공격 수치를 70%로 완화한다.

## 에셋과 UI

- 사용자 배치 `Tutorial_1`: 모든 목표·선택·힌트·저장·연결 오류·실패·완료·로비 안내를 캐릭터 초상과 꼬리 달린 말풍선으로 표시한다.
- 사용자 배치 `Tutorial_2`: 실제 조준 영역·스킬 카드·Box·로비 스테이지 버튼을 가리키는 손.
- 다운로드 패키지의 녹색 버튼: 계속/완료/재시도. 파란 버튼: 다시 안내/돌아가기.
- 연결 복구도 `Tutorial_1` 캐릭터 말풍선과 기존 녹색 버튼을 사용한다. 기존 네트워크 패널과 `Tutorial_2` 설명 말풍선은 비표시하며, `Tutorial_2`에서는 손만 사용한다.
- 기존 스킬 선택 Canvas와 카드, 전투 HUD, 배경·몬스터·보스 에셋을 재사용한다.

입장마다 Canvas·TMP·설명 계층을 생성·삭제하지 않는다. 필요한 고정 UI와 보스 마커는 Main에 미리 배치했다. 손과 설명은 실제 조작 입력을 가로채지 않는다. 선택 중에는 기존 선택 Canvas 위로 안내를 옮기고 종료 시 부모를 복구한다.

2026-11-03 후속 변경: 목표·선택 안내·힌트는 전투 시간을 멈추고 새 탭을 기다린다. 자동으로 사라지지 않으며 손은 unscaled time으로 반복한다. 설명을 닫는 탭은 조준·카드 선택·스테이지 버튼에 전달되지 않는다. 무입력 4초·진행 없음 8초의 자동 힌트는 설명을 읽는 동안 누적되지 않고, `다시 안내`로 수동 재표시할 수 있다. 카드 안내를 닫아도 카드 선택 자체의 정지는 유지된다. 저장 중에는 저장 완료를 기다린다.

한국어·영어·일본어 26개 문구를 `Assets/_Locale/Tutorial`의 String Table과 Addressables에 연결했다. 새 텍스트는 의미별 `UiTextStyle`을 사용하며 기존 한국어·영어 Sen·일본어 Noto Sans JP 역할 에셋을 재사용한다. 언어별 크기 프로필을 분리하고 자동 축소로 넘침을 숨기지 않았다. 재화 바·피해 숫자·전투 레벨·보상 수량의 기존 폰트 예외를 유지한다. 기존 폰트/TMP 에셋과 GUID는 변경하지 않는다.

## 최초 진입 및 서버 계약

새 계정에만 영속 필드 `tutorialEligibleVersion=1`을 발급한다. 이 값이 없던 기존 계정은 `tutorialComplete=false`여도 면제된다. 일시적인 `bootstrap.created`는 분기 기준으로 사용하지 않는다.

| API | 동작 |
| --- | --- |
| `GET /tutorial` | 계정의 면제·진행·완료·체크포인트 조회 |
| `POST /tutorial/start` | 새 run 생성 또는 기존 run 확인 |
| `POST /tutorial/checkpoint` | 1~4웨이브의 연속 체크포인트 저장 |
| `POST /tutorial/complete` | 5웨이브 및 프로필 완료 플래그의 원자적 저장 |

서버 구현은 [project_s_tutorial.py](../../Infrastructure/boss-season-domain/python/project_s_tutorial.py), 라우트·권한·신규 계정 분기는 [CloudFormation 템플릿](../../Infrastructure/cloudformation/project-s-dev-guest-crud.yml)에 있다. 요청에는 `requestId`, `runId`, `expectedRevision`, `tutorialId`, `contentVersion`을 사용한다. 2026-11-03 변경 코드에서는 단계 건너뛰기·잘못된 데이터 형식·요청 ID 재사용 변경을 거부한다. 카드 ID는 유한 목록 대신 제한된 문자열 형식으로 보관하며, EXP는 정수 범위만 검사한다. 게임플레이 유효성은 클라이언트에서 검사한다. 이 서버 변경은 2026-11-03 dev 도메인 레이어 v16에 반영했으며, 실제 신규 테스트 계정으로 확장된 선택 저장·이어 하기·완료를 확인했다. 일반 프로필 저장으로 완료를 위조하거나 되돌릴 수 없도록 보호했다.

완료 기록과 명령 영수증을 DynamoDB 트랜잭션으로 저장한다. 클라이언트는 환경·계정별 파일에 미확인 명령 하나만 원자적으로 기록하며, 응답 유실 시 같은 ID로 재전송한 뒤 서버 정본을 읽고 파일을 지운다. 계정 교체·삭제 중에는 이전 계정의 작업을 이어 쓰지 않는다. 재연습은 메모리 저장소만 사용한다.

훈련은 에너지·재화·계정 EXP·일반 스테이지 보상·처치 퀘스트를 지급하거나 소비하지 않는다. 서버는 계정·run·revision·연속 저장·명령 영수증과 저장 스키마를 관리한다. 후보·선행 조건·게임 EXP 규칙은 클라이언트가 소유한다.

## 2026-11-02 검증 결과

2026-11-03 후속 변경의 검증은 [수정 보고서](FirstEntryTutorialRevision-2026-11-03.md)를 참고한다.

| 검사 | 결과와 범위 |
| --- | --- |
| Python 서버 테스트 | `Infrastructure/tests` 143개 통과. 신규 튜토리얼 테스트 7개 포함. boto3/moto 로컬 DynamoDB 모의 환경 |
| 기존 Unity EditMode | 131개 통과, 실패 0, 건너뜀 0. 보스·레벨업·입장·서버 프로필·재화·로비 알림 회귀 |
| 튜토리얼 Core | 실제 피격 순서·과거 세대 이벤트 무시·대기 EXP/선택/사망 차단·중복 진입·단일 복구·outbox 직렬화·응답 유실·3웨이브 이어하기·계정 교체 취소 통과 |
| Main Play | 실제 전투 컴포넌트·풀·스킬 ApplyCandidate·5웨이브·EXP 체크포인트·중첩 일시정지·완료·재진입·실제 Box 사망·재시도·3웨이브 복원·메뉴 어댑터 종료 통과 |
| 실제 투사체 | 원래 등장 시각과 실제 표창·파이어볼 투사체로 5웨이브·보스 처치 완료. 약 137초. 자동 조준 검사이며 사람의 터치 사용성 검사와 구분 |
| 로비 집계 PlayerLoop | Ready/Playing/Paused 각각 1.1초 이상 관찰, 재계산 0회. dirty 보존 후 로비 복귀 시 1회 |
| 계정 데이터 | 전후 영웅·스킬 JSON 동일. Gold/Gem 동일, 에너지 소비·보상 없음. 시간에 따른 기존 에너지 회복 허용 |
| 풀 재사용 | 튜토리얼 종료 후 일반 몬스터에 TrainingContext가 남지 않음 |
| 패키징·후속 배포 | 로컬 도메인 ZIP에 최신 `project_s_tutorial.py` 포함 확인. 후속 요청에서 dev 도메인 v15와 게임 API에 배포, 실제 소스·해시·4개 인증 라우트 확인 |

Main Play 검사는 등장 시간을 앞당기고 실제 피해 처리 함수를 호출하는 빠른 통합 검사다. 실제 투사체 검사는 별도로 수행했다. 카드 활성 상태 검사와 최종 UI 배치 수정은 빠른 통합 검사에서 재검증했다.

실행 결과: [Core](FirstEntryTutorial/core-result.txt), [일반 회귀 요약](FirstEntryTutorial/regressions-result.txt), [회귀 XML](FirstEntryTutorial/regressions.xml), [750×1334 Main Play](FirstEntryTutorial/play-750x1334.txt), [1284×2778 Main Play](FirstEntryTutorial/play-1284x2778.txt), [실제 투사체](FirstEntryTutorial/natural-play-result.txt).

### 언어별 화면 확인

| 언어 | 확인 결과 |
| --- | --- |
| 한국어 | 기존 역할 폰트 유지. 목표·선택 3종·선택 손·조준 손·완료·연결 오류·실패의 실제 번역 확인 |
| 영어 | Sen 역할 폰트 연결. 같은 동선의 문구·줄바꿈·버튼 확인 |
| 일본어 | Noto Sans JP 역할 폰트 연결. 같은 동선의 문구·줄바꿈·버튼 확인 |

Device Simulator의 iOS Classic **750×1334**와 iOS Notch Device Large **1284×2778**에서 언어를 순환하며 실제 표시 텍스트의 overflow/truncation과 역할 폰트를 검사했다. 대표 캡처를 시각적으로 확인했다. 검사 후 원래 대형 노치 시뮬레이터 선택을 복원했다. 정책의 정확한 1170×2080/1170×2532 해상도와 iOS 실기기는 이번 검증에 포함하지 않는다.

대표 화면: [한국어 조준 안내](FirstEntryTutorial/hint-ko-750x1334.png), [일본어 카드 안내](FirstEntryTutorial/choice-hint-ja-750x1334.png), [영어 연결 복구](FirstEntryTutorial/network-en-1284x2778.png), [한국어 시작](FirstEntryTutorial/ready-ko-1284x2778.png).

## 원본 보존과 남은 확인

작업 전 사용자가 수정한 Main과 두 Tutorial 프리팹을 별도 스냅샷과 비교했다. 두 프리팹은 작업 전 사용자 상태와 바이트 단위로 동일하다. 기존 Main 오브젝트를 제거하지 않았고 기존 RuneManager 장비 데이터·Spine 활성값·무관한 RectTransform 직렬화 변동은 작업 전 값으로 복구했다. 테스트에서 생성된 동적 폰트 캐시는 변경 목록에서 제거했다.

원본 비교 수치·프리팹 해시·패키지 해시는 [검증 메타데이터](FirstEntryTutorial/verification.json)에 남겼다.

아직 확인하지 않은 범위는 다음과 같다.

- 실제 신규 계정의 Unity BackendStartup → 준비 → 타이틀 탭 → 화면 자동 진입 전체 동선. AWS API의 신규 계정 표시·완료 후 재인증은 후속 배포 검증에서 통과했다.
- 실제 네트워크 단절·앱 강제 종료·두 기기 동시 접속과 탈퇴의 종합 실행. 현재는 요청 영수증/충돌/계정 경계의 단위·모의 검증이다.
- iOS 빌드·실기기 터치·앱 백그라운드 왕복·노치·프레임 시간. Editor의 집계 호출 제거를 iOS FPS 개선으로 보고하지 않는다.
- 메뉴 재연습 버튼의 최종 배치. 공통 어댑터는 준비돼 있다.
- 외부 분석 수집기 연결. `TutorialTelemetry.Published`에 학습·힌트·단계·종료 이벤트를 노출했으나 외부 전송·대시보드는 구현하지 않았다.

dev 서버 도메인 패키지와 CloudFormation의 관련 변경은 함께 배포했다. live 서버 배포와 실제 기기에서의 새 계정 화면 동선은 별도 확인 대상이다. 코드·씬·프리팹·폰트 작업을 기획 문서의 존재만으로 완료 처리하지 않았으며 위 검증 범위와 미검증 범위를 구분한다.
