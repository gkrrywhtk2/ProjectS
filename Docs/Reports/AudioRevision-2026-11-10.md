# BGM 및 전투 사운드 수정 — 2026-11-10

사용자가 요청한 7개 변경을 적용했다. 기존 WAV를 덮어쓰지 않고 새 음원을 카탈로그에 배정했으므로 관리 창에서 이전 클립으로 교체할 수 있다. 이번 선택은 사용자 요청의 음악적 방향을 프롬프트에 반영한 결과이며, 직접 청음 평가는 수행하지 않았다.

| 용도 | ID / 뱅크 | 새 파일 (Assets/Sounds/Generated 기준) | 연결 |
| --- | --- | --- | --- |
| 타이틀·로비 | LobbyMusic(20) / LobbyMusic | Music/LobbyTension_120s_Loop.wav | BackendStartup 타이틀, Main 로비 |
| 보스전 | BossMusic(22) / BossMusic | Music/BossElectro_120s_Loop.wav | BossSpawnProfile_Season01 |
| 숲 테마 | ForestMusic(100) / StageMusic1 | Music/ForestLively_120s_Loop.wav | 기존 1번 지역 9개 일반 스테이지 |
| 골드 던전 | GoldDungeonMusic(23) / GoldDungeonMusic | Music/GoldDungeon_120s_Loop.wav | GoldDungeonSpawnProfile 9개 |
| 젬 던전 | GemDungeonMusic(24) / GemDungeonMusic | Music/GemDungeon_120s_Loop.wav | GemDungeonSpawnProfile 9개 |
| 토네이도 지속 바람 | TornadoWind(90) / Combat | Skills/TornadoWind_Loop.wav | 실제 토네이도 초기화부터 수명 종료·Disable까지 |
| 경쾌한 클리어음 | StageClear(11) / GameplaySignals | Signals/ClearCheerful.wav | 기존 결과 화면 최초 표시 |

UiConfirm(1)의 button_click_03과 UiPopupOpen(4)의 menu_open_fast_01은 둘 다 기존 navigation_01로 교체했다. UiTab(3)과 클립을 공유하며 ID별 피드백 우선순위·재생 제한은 유지한다.

타이틀은 새 AudioContext.Title로 음악만 허용한다. 인증 상태가 게임 진입을 막고 있어도 타이틀 BGM을 재생하며, UI·전투 효과음을 인증 화면에 허용하지 않는다. 음악 재생은 기존 Music 2개 슬롯과 라우터의 명시적 뱅크 사용권을 사용한다. 보스·던전 음악도 해당 프로필을 입장 시 준비하고 Playing에서 시작하며, 전체 곡을 상주시켜 로딩하지 않는다.

토네이도 바람음은 여러 토네이도가 활성화되어 있어도 공유 루프 한 개만 사용한다. 마지막 토네이도가 종료되면 즉시 정리한다. 일시정지 중에는 루프를 보존한 채 정지하며, SFX 음소거·앱 중단·전투 종료 정책을 따른다. 음소거 해제 시 살아 있는 토네이도가 있을 때만 재생을 복구한다. 고정 16개 AudioSource 풀을 사용하며 새 소스를 생성하지 않는다. 소유자 목록을 재사용하고 전체 씬 검색 없이 활성 토네이도만 검사한다.

BGM은 125초 생성 원본에 5초 원형 겹침을 적용해 정확히 120초로 만들었다. 토네이도는 9초 원본을 1초 겹침으로 8초 루프로 만들었다. 경계의 표본 점프는 일반 연속 표본 차이의 99백분위보다 작다. 이는 파형 경계 검사이며 박자·화성의 자연스러운 연결을 보장하지 않는다. BGM은 Streaming/Vorbis, 긴 효과음은 Decompress On Load/ADPCM, preload OFF/background ON이다. 소스 프롬프트와 파일 해시·측정치는 아래 자료에 보관한다.

- [생성 기록](AudioRevision-2026-11-10/generation.json)
- [파형 측정](AudioRevision-2026-11-10/verification.json)
- [청음용 모음](AudioRevision-2026-11-10/preview.wav): 로비·보스·숲·골드·젬 각 12초, 토네이도 8초, 클리어 3초 순서. 카탈로그 Gain을 곱한 오프라인 모음이며 게임 캡처는 아니다.

교체: Tools > ProjectS > Audio > Open Manager에서 위 뱅크와 ID를 선택하고 Clips를 변경한다. 보스·던전의 곡 배정은 StageSpawnProfile의 Background Music에서 조정한다. Play 중 변경 후에는 Play를 다시 시작한다.

타이틀 씬에는 씬 소유 AudioListener를 하나 추가했다. Main 이동 시 해당 씬과 함께 제거된다.

Unity 6000.3.13f1 임시 복제 프로젝트에서 Edit Mode **17/17**, Play Mode **72/72** 통과했다. 실제 음악 뱅크 로딩·전투 곡 전환·타이틀 문맥과 브리지·로비 복귀·음소거 복구 및 토네이도 두 소유자의 공유·일시정지·마지막 소유자 종료를 포함한다. 리스너 추가 후 Edit Mode를 재실행해 BackendStartup과 Main에 각각 리스너가 하나임을 확인했다. [Edit 결과](AudioRevision-2026-11-10/EditMode.xml), [Play 결과](AudioRevision-2026-11-10/PlayMode.xml), [소스 일치 및 검증 범위](AudioRevision-2026-11-10/integration.json).

원본 Main의 현재 디스크 내용을 복제본과 비교했으며 원본 편집기의 씬을 저장하거나 테스트 씬으로 전환하지 않았다. iOS 실기기 최종 믹스·직접 청음·압축 후 루프 경계 청음은 미검증이다.
