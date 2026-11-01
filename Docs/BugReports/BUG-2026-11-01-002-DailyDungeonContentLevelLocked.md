# BUG-2026-11-01-002 — Lv2 일일 던전 입장이 CONTENT_LEVEL_LOCKED로 거절됨

| 항목 | 내용 |
| --- | --- |
| 기록일 | 2026-11-01 |
| 환경 | Unity Editor → dev 게임 API |
| 상태 | dev 정책 레이어 배포 및 기존 계정 해금 갱신 확인. 실제 게임 입장 재시도·iOS 실기기는 미검증 |
| 증상 | 골드·젬 일일 던전 입장 시 `GameStartSetupManager.PrepareAndStartStage`에서 `CONTENT_LEVEL_LOCKED` 경고 |

## 원인과 근거

클라이언트 `PlayerContentAccess`와 현재 서버 소스는 일반 스테이지 Lv1, 두 일일 던전 Lv2,
시즌 보스 Lv5 기준이었다. 그러나 실제 `project-s-dev-guest-crud`는 domain layer v7의
`player-level-v1`을 사용했으며, 배포 ZIP의 `CONTENT_LEVELS`는 골드 Lv3·젬 Lv5·시즌 보스 Lv10이었다.

사용자의 해당 dev 계정은 서버 기준 Lv2 / EXP 50이었고, `player-progression`의 정책은 v1,
해금 목록은 `main_stage`뿐이었다. `POST /battle-runs` → `ProgressionGame.start()`가
서버 해금 목록을 검사하면서 요청을 거절했다. 화면에서 보인 Lv2 허용과 배포된 서버 정책의 불일치가 원인이다.
스테이지 클리어 순서나 재화 부족 오류로 분류하지 않는다.

## 수정과 배포

- 기존 배포 ZIP을 기준으로 `python/project_s_progression.py` 한 파일만 현재 v2 소스로 교체했다.
  다른 레이어 파일과 게임 Lambda 본문은 보존했다.
- v2 기준은 일반 Lv1, 골드·젬 Lv2, 시즌 보스 Lv5다. 기존 계정은 다음 진행도 조회/요청에서
  `refresh_content_rights()`로 새 기준에 맞는 권한을 추가하며, 이전 권한·레벨·EXP·스킬·진행 중 전투·수령 기록을 보존한다.
- `project-s-dev-boss-season-domain` CloudFormation 변경으로 domain layer v8을 만들고,
  `project-s-dev-guest-crud`의 `BossSeasonDomainLayerArn`만 v7 → v8로 갱신했다.
  두 스택 모두 `UPDATE_COMPLETE`, Lambda `LastUpdateStatus=Successful`을 확인했다.
- 게임 스택 변경 목록의 직접 변경은 Lambda `Layers`뿐이다. API 메서드는 교체되지 않는 같은 Lambda ARN의 의존 참조로만 표시됐다.
- 배포 ZIP SHA256: `a0290fa54863713e93a777a743b07f9d10d25f9dac5bed04f449def70a0b2b76`.
  이전 v7은 Retain 정책으로 보존된다. live에는 적용하지 않았다.

## 검증과 범위

- 실제 배포할 ZIP에서 모듈을 로드하여 `Infrastructure/tests/test_player_progression.py` **31/31 통과**.
  레벨 경계, 기존 v1 계정 권한 갱신, 동시성 재시도, 전투 생명주기, 재화·경험치 멱등성을 검사했다.
- 기존 프로젝트 guest identity와 보고된 player 매핑을 확인한 뒤, 배포된 Lambda의
  **GET `/player-progression` 처리 경로**를 관리자 Invoke로 검사했다. 이는 Unity HTTP 동선 검증과 구분한다.
- HTTP 처리 결과 200, 정책 v2, Lv2 / EXP 50 유지, `main_stage`·`daily_gold`·`daily_gem` 해금을 확인했다.
  시즌 보스는 해금하지 않았다. 기존 전투/클리어/스킬 기록, 골드·젬·던전 열쇠가 유지됨을 비교했다.
- 전투 `start`나 실제 던전 입장을 테스트로 실행하지 않아 열쇠를 소모하지 않았다.
  사용자의 Unity 입장 재시도 및 iOS 실기기 확인은 남아 있다.
- 상세 배포본 차이·변경 목록·검증 결과는 `Logs/StageEntryLevelLock/`에 남겼다.

재발 방지: 입장 조건을 바꿀 때는 Unity/서버 소스의 일치뿐 아니라 게임 Lambda가 참조하는
실제 layer ARN과 배포본 정책 버전, 기존 계정의 권한 갱신 경로까지 함께 검증한다.
