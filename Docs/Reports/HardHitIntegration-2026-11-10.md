# Hard Hit 공통 전투곡 연결 — 2026-11-10

사용자가 선택한 BGMer 「ハードヒット / Hard Hit」를 일반 스테이지 5개 지역 × 9단계(45개), 골드·젬 던전 각각 9단계(18개), 총 **63개 StageSpawnProfile**과 **보스 입장 메뉴**에 연결했다. 모든 위치는 `CombatMusic(21)` 하나를 공유한다. 최신 사용자 지시에 따라 보스 입장 메뉴도 이 곡을 사용한다.

## 음원과 관리 위치

- 출처: [BGMer Hard Hit](https://bgmer.net/music/427/), [이용약관](https://bgmer.net/terms/).
- 다운로드 원본: `Assets/Sounds/BGMer/427_BPM190.mp3` (103.32초, 스테레오 48kHz). 원본 파일은 변경하지 않았다.
- 반복용 파일: `Assets/Sounds/BGMer/HardHit_Loop.wav` (96초, 스테레오 48kHz, PCM16 원본).
- 런타임 뱅크: `Assets/Audio/Catalogs/CombatMusic.asset`, `CombatMusic(21)`, Gain 0.45, Pitch 1, Loop ON.
- 크레딧용 정보: `Music: BGMer / ハードヒット / https://bgmer.net` (일반 BGM 사용의 크레딧 표기는 선택 사항).

Unity 관리 창의 CombatMusic 뱅크에서 클립과 Gain을 바꾸면 63개 프로필과 보스 입장 메뉴에 함께 적용된다. 개별 스테이지 곡 배정은 각 StageSpawnProfile의 Background Music으로 변경한다. Play 중 클립 교체 후에는 Play를 다시 시작한다.

## 반복과 로딩

원곡의 시작 무음과 마지막 마무리 구간을 제외하고, 공개 파일명의 BPM190을 기준으로 96초(76마디) 주기와 8박 원형 겹침을 적용했다. 타임 스트레치는 하지 않았다. 경계 표본 점프는 일반 연속 표본 차이의 99백분위보다 작고, 비정상 표본·클리핑이 없음을 확인했다. 실제 박자 정렬과 음악적 연결은 직접 청음으로 검증하지 않았다. [파형 및 파일 해시](HardHitIntegration-2026-11-10/verification.json), [경계 청음용 16초](HardHitIntegration-2026-11-10/loop-boundary.wav).

반복용 WAV는 Unity에서 Streaming/Vorbis, Preload OFF, Load In Background ON이다. 선택한 음악 뱅크만 명시적으로 준비하고, 재생에는 기존 Music 2개 슬롯과 0.5초 페이드를 사용한다. 이전 지역별·던전별 뱅크 7개는 Runtime Configuration에서 제외했다. 이전 음원과 뱅크 에셋은 보존했다.

## 화면 전환

BossStageEntryView.Show에서 메뉴 소유자가 음악을 요청하고 Hide·OnDisable에서 해제한다. 부모 오브젝트가 비활성화되어도 정리하며, 다시 활성화될 때 표시 요청이 유지되어 있으면 재등록한다. 매 프레임 전체 씬 검색이나 별도 AudioSource를 추가하지 않는다.

메뉴 곡은 Lobby 문맥에서만 우선한다. 보스 메뉴를 닫으면 현재 LobbyMusic으로 돌아간다. 로딩 완료 전에 메뉴를 닫으면 준비 중인 뱅크 사용권도 반환한다. 동일 ID가 유지되는 경우 새 재생 요청을 만들지 않는다. 음소거 해제·스트리밍 재준비는 기존 라우터 정책을 사용한다.

실제 보스 전투용 프로필의 BossMusic(22), 타이틀·로비 뱅크, Main·BackendStartup 씬은 이번 변경 범위에서 보존했다. 보스 입장 메뉴의 선택과 실제 보스 전투 프로필의 배정은 각각 관리한다.

## 검증

Unity 6000.3.13f1 임시 복제 프로젝트에서 **Edit Mode 17/17, Play Mode 73/73 통과**했다. 63개 프로필 배정, Streaming 임포트·상주 음원 예산·카탈로그 검증과 실제 BossStageEntryView의 Show·Hide·Disable, 메뉴 취소 시 준비 사용권 반환, 반복 Show의 중복 방지, 메뉴에서 공통 전투곡 유지, 로비 복귀 및 음소거 해제 복구를 포함한다. 기존 공통 UI·전투 효과음 회귀도 함께 실행했다.

[Edit 결과](HardHitIntegration-2026-11-10/EditMode.xml), [Play 결과](HardHitIntegration-2026-11-10/PlayMode.xml), [검사한 소스와 원본 보존 해시](HardHitIntegration-2026-11-10/integration.json). 원본 편집기의 씬을 저장하거나 테스트 씬으로 전환하지 않았으며 프로덕션 계정으로 테스트하지 않았다. iOS 실기기 청음·압축 후 경계의 청음·실제 전투 프레임 측정은 미검증이다.
