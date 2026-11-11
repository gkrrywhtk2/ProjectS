# 스테이지 테마 BGM 제작·매핑

2026-11-09 / Unity 6000.3.13f1. Main에 연결된 **5개 지역 × 9단계 = 45개 프로필**에 테마 BGM을 배정했다. 1번 숲은 사용자가 승인한 ‘속삭이는 숲’ WAV를 바이트 변경 없이 재사용했다. 현재 한국어 UI의 1번 지역명은 ‘시작의 숲’이며 번역·화면 이름은 변경하지 않았다.

| 지역 | 곡 / ID | 요청한 음악 방향 |
| --- | --- | --- |
| 1 숲 | WhisperingForest / ForestMusic(100) | 승인된 목관·하프 중심의 숲 곡 |
| 2 고요한 바다 | QuietSea / SeaMusic(101) | 마림바·하프·플루트와 차분한 바다 질감 |
| 3 작열하는 사막 | ScorchingDesert / DesertMusic(102) | 우드·네이·프레임 드럼의 건조한 리듬 |
| 4 그림자의 도시 | ShadowCity / ShadowCityMusic(103) | 펠트 피아노·피치카토·클라리넷의 신비로운 긴장 |
| 5 불의 요새 | FireFortress / FireFortressMusic(104) | 낮은 현악·절제된 톰·금관의 전진감 |

네 곡을 Agent Audio / Stable Audio 3 Medium / MLX로 새로 생성했다. 각 125초 원본에서 5초 원형 겹침 편집으로 **120.000초·44.1kHz·스테레오·PCM16 루프**를 만들었다. 박자·악기는 프롬프트상의 목표이며 실제 청음으로 판정한 결과는 아니다. 원본/최종 유한 표본·피크와 저장된 WAV의 반복 샘플 경계를 검사했다. 원형 겹침의 음악적 화성·박자 연결과 최종 믹스는 청음 확인이 필요하다.

[5개 테마 미리 듣기](/Users/kimseungki/Unity/ProjectS/Docs/Reports/StageMusic-2026-11-09/themes-preview.wav)는 지역 1→5 순서, 각 곡의 20~32초 구간에 카탈로그 Gain 0.45를 적용한 오프라인 조합이다. 게임 녹음이 아니다. 각 곡 사이에는 0.5초 간격이 있다. [순서·원본 경로](StageMusic-2026-11-09/preview-sequence.json), [프롬프트·원본](StageMusic-2026-11-09/generation.json).

## 재생·로딩 구조

StageSpawnProfile.BackgroundMusic에 의미별 SoundId를 저장한다. MonsterManager.ApplyStageSpawnProfile에서 선택을 전달하고, 기존 AudioStateBridge가 StageMusicRouting을 갱신한다. 매 프레임에는 현재 문맥·선택·준비 여부만 확인하며, 뱅크 탐색은 선택 변경의 경계에서 한 번 수행한다. 새 씬 전체 검색이나 몬스터 목록 순회를 추가하지 않았다.

음악은 StageMusic1~5의 개별 뱅크로 나눴다. loadOnStartup OFF, activeContexts None으로 두고 라우터가 현재/다음 곡의 사용권을 명시적으로 관리한다. 입장 중 준비하고 실제 Playing에서 시작한다. 같은 테마 요청은 재시작하지 않는다. 새 곡 준비 후 기존 2개 Music AudioSource로 교차 전환하고, 이전 핸들의 재생이 끝나면 뱅크를 해제한다. 빠른 연속 선택에서는 가장 오래된 전환 뱅크부터 정리한다. 로비·인증 차단에서는 음악을 정리하고, 세션 교체 시 오래된 핸들과 사용권을 정리한다. 일시정지와 결과는 기존 공통 음악 감쇠를 사용하며 복귀 시 처음부터 재시작하지 않는다. 앱·광고 중단과 음소거는 기존 재생기의 정책을 따른다.

기존 전체 16개 AudioSource 중 Music 2개를 재사용하며 풀을 늘리지 않았다. Gain 0.45·Pitch 1·Loop ON, 허용 문맥은 Playing/Paused/Result다. 임포트는 **Streaming / Vorbis quality 0.75 / Preload OFF / Load In Background ON**이다. 긴 BGM의 전체 float PCM 환산값을 상주 SFX 메모리로 합산하지 않도록 테스트를 구분했고, 음악 Streaming과 기존 SFX 12MiB 표본 예산을 함께 검사한다. 실제 스트리밍 버퍼·iOS 전체 메모리는 별도 측정 대상이다.

## 관리

Tools > ProjectS > Audio > Open Manager에서 StageMusic1~5 뱅크의 해당 곡을 교체·Gain 조절한다. 새 테마나 예외 곡은 StageSpawnProfile의 Background Music을 지정한다. 변경 후 Play를 다시 시작한다. 로비곡·별도 보스 아레나 곡은 이번 작업에 추가하지 않았다. 45개 일반 맵 프로필 외의 기존 프로필은 기본 None을 유지한다.

## 검증

**Edit Mode 15/15, Play Mode 71/71 통과**다. 원본 씬과 계정을 보호하는 APFS 복제본에서 검사했다. 45개 프로필이 Main에서 실제 참조되는지도 확인했다.

실제 다섯 스트리밍 곡의 준비·재생, 입장 중 무음, 같은 곡 중복 요청의 재시작 방지, 다섯 테마 연속 전환, 전환 후 이전 뱅크 해제와 Music 1개 유지, 일시정지/결과/로비 복귀, 세션 초기화 후 같은 숲 테마 재입장을 확인했다. 기존 UI·보상·경고·스킬·상자 영상 오디오 회귀도 포함한다. 검증한 코드·45개 프로필·카탈로그 59개 파일이 원본과 일치함을 확인했고, Main·기존 공통 SFX·영상 개봉음과 수리검 투사체 파일의 보존 해시도 확인했다.

[Edit 결과](StageMusic-2026-11-09/EditMode.xml), [Play 결과](StageMusic-2026-11-09/PlayMode.xml), [소스·보존 해시와 범위](StageMusic-2026-11-09/verification.json).

직접 청취에 따른 새 곡의 적합성·최종 믹스, 전체 온라인 스테이지 플레이, 실제 120초 재생 후 루프 청음, Unity/iOS 압축 후 반복 경계·지연·기기 성능은 미검증이다. 각 새 곡의 세부 WAV 검사와 반복 경계 미리 듣기는 증거 폴더의 QuietSea/ScorchingDesert/ShadowCity/FireFortress 하위 폴더에 있다.
