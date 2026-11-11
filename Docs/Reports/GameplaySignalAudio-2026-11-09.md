# 경고·결과·전투 시작음 연결

2026-11-09, Unity 6000.3.13f1 / macOS. 사용자의 후속 지시로 스킬 SFX 작업을 중지하고, 확인받은 범위인 **경고·결과·전투 시작음만** 기존 UI 음원으로 구현했다. 몬스터·박스의 타격/파괴음은 전용 에셋 확보 후로 보류한다. 기존 Normal·Epic 상자의 영상 개봉음과 보상·성장음은 보존했다.

현재 환경은 오디오 입력을 지원하지 않아 직접 청취를 통한 최종 음색 판정은 할 수 없다. 파일 용도 표기를 우선하고, 길이·파형·주파수 분포·음량 측정으로 후보를 비교했다. 따라서 주관적인 최고 음질이나 청음 승인을 받은 선정이라고 표현하지 않는다. 원본에 지정 게인만 적용한 [미리 듣기 묶음](../AudioPreviews/2026-11-09-gameplay-signals/gameplay-signals-preview.wav)과 [순서·원본 해시·개별 파일](../AudioPreviews/2026-11-09-gameplay-signals/manifest.json)을 남겼다. 정규화·피치 변경은 하지 않았다.

## 선정과 연결

모두 `Assets/Sounds/CompleteUISFX`의 기존 파일을 참조한다. 관리 위치는 `Assets/Audio/Catalogs/GameplaySignals.asset`이며 기존 카탈로그와 분리해 관리한다.

| ID | 기존 파일 | Gain | 연결 및 제한 |
| --- | --- | ---: | --- |
| StageClear | positive_feedback_and_success/mission_success_04.wav | 0.38 | 결과 화면의 최초 클리어 표시. 약 1.46초의 미션 성공 신호 |
| StageDefeat | negative_feedback_and_warnings/action_failed_01.wav | 0.48 | 최초 패배·포기 결과 표시. 약 0.52초로 짧게 종료를 구분 |
| BoxDanger | negative_feedback_and_warnings/warning_pop_up_03.wav | 0.35 | 실제 피해 후 HP 25% 이하에서 1회. 35% 이상 회복 후 재무장. 최소 8초 간격 |
| BossWarning | negative_feedback_and_warnings/warning_pop_up_01.wav | 0.40 | 기존 보스·엘리트 등장 패널 최초 표시. 표시 중 갱신은 무음. 최소 3초 간격 |
| BossAttackWarning | negative_feedback_and_warnings/warning_pop_up_02.wav | 0.40 | 살아 있는 보스의 기존 공격 타이머가 마지막 구간에 들어갈 때 1회. 최소 4초 간격 |
| BattleStart | positive_feedback_and_success/objective_reached_02.wav | 0.45 | 입장 팁 종료 후 첫 Playing 진입. 일시정지 복귀에는 반복하지 않음 |

보스 공격 예고는 기존 공격 타이머의 남은 시간이 게임 시간 기준 최대 0.45초, 해당 주기의 35% 이하인 구간에서 요청한다. 보스 역할은 캐시한 Monster_Health의 현재 FixedBoss 또는 BossKills 분류를 읽는다. 일반 몬스터·죽은 보스·끝난 공격은 대상이 아니다. 공격 시점·데미지·이동·시각 연출은 변경하지 않았다. HP 경고도 초기화·회복·수치 표시 갱신에서 재생하지 않는다.

## 구조와 비용

- 기존 GameAudioService와 UI 프레임 중재를 재사용했다. 결과음과 위험 신호가 같은 프레임의 일반 클릭·수령음보다 우선한다. 각 ID는 동시 1개이며 재생 생략을 나중에 몰아서 재생하지 않는다.
- GameplaySignals 뱅크는 6개 짧은 클립만 시작 시 준비한다. Playing/Result 문맥, SFX 음량·음소거, 앱/광고 중단, 세션 유효성은 공통 서비스를 따른다. 기존 고정 AudioSource 16개를 확장하지 않는다.
- 타격·스킬 호출 경로와 Combat 뱅크는 그대로 유지했다. 새 경고 경로에는 씬 전체 검색·파일 로드·저장·Task·코루틴·AudioSource 생성을 추가하지 않았다. 보스 소유 컴포넌트는 Awake 및 무효화 후 OnEnable 경계에서만 다시 연결하며 현재 역할 값은 캐시하지 않는다.
- 결과 표시·보스 경고 표시·실제 피해·기존 상태 전환에 요청을 붙였다. 표시 수치·번역·카드 Bind·숨겨진 로비 집계에는 요청하지 않는다. 보상 지급과 저장 순서도 유지했다.

## 검증과 보존

원본 Main을 저장하거나 테스트 씬으로 전환하지 않고 APFS 임시 복제 프로젝트에서 검사했다. **Edit Mode 12/12**, **Play Mode 47/47** 통과다. [Edit 결과](GameplaySignalAudio-2026-11-09/EditModeTests.xml), [Play 결과](GameplaySignalAudio-2026-11-09/PlayModeTests.xml), [검증 환경·최종 해시](GameplaySignalAudio-2026-11-09/verification.json).

추가 검사는 실제 Box_Health의 위험 진입·회복 재무장·초기화 무음, 일반/보스/죽은 보스 구분, 보스 등장 패널 갱신의 중복 방지, Entry+팁/Playing/Paused 왕복 시 시작음 중복 방지, 클리어/패배/포기 결과 재표시 무음, 위험 신호와 클릭·보상음의 프레임 우선순위를 확인했다. 기존 공통 UI·설정·레벨업·영상 개봉음·풀·세션·전투 집계 회귀도 함께 통과했다. 워밍업 뒤 공통 UI 요청/flush 1,000회와 전투 집계/Tick 1,000회의 해당 스레드 관리 메모리 할당은 각각 0바이트다. 새 HP/보스 전체 게임 동선의 할당이나 FPS 개선율을 측정한 값은 아니다.

스킬 C# 파일 전체, 기존 Common/Combat 카탈로그, Main, ShopBoxManager, Normal·Epic 원본 영상 등 보존 대상 144개의 SHA-256이 작업 전과 같음을 확인했다. 선택한 WAV 6개의 원본 바이트와 GUID도 유지하고 해당 파일의 짧은 SFX 임포트 설정만 적용했다. Runtime Configuration은 새 뱅크 참조 한 개만 추가했다.

검증은 Editor의 격리 실행이며 실제 온라인 구매·광고, 전체 스테이지 플레이, 스피커 청음, iOS 음질·지연·성능은 미검증이다. 최종 믹스 청음과 전용 스킬·타격/파괴음 확보는 별도 후속 작업이다.

음원 교체는 **Tools > ProjectS > Audio > Open Manager**에서 GameplaySignals 뱅크의 해당 ID 클립을 교체하고 Play를 다시 시작하면 된다. **Create Missing Gameplay Signals**는 빠진 정의만 추가하며 기존 클립 교체와 정책은 보존한다.
