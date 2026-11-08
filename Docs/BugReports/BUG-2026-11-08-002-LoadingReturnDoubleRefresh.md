# BUG-2026-11-08-002 — 비동기 로딩 종료 경계의 로비 알림 중복 갱신

| 항목 | 내용 |
| --- | --- |
| 환경 | Unity 6000.3.13f1 Editor, 실제 PlayerLoop, 격리된 로비 알림 서비스 |
| 재현 | Ready 상태에서 1초 이상 로딩창 표시 → 비동기 CompleteAsync로 닫기 → 다음 프레임까지 알림 변경 횟수 관찰 |
| 수정 전 | 로딩 중 0회, 닫힌 직후 연속 두 프레임에서 합계 2회 |
| 수정 후 | 로딩 중 0회, 복귀 시 1회 |
| 범위 | 새 히어로 로딩 연결 검증 중 발견한 프레임 경계 문제. 전체 게임 FPS 또는 iOS 프레임 측정은 아님 |

`RewardNotificationService.Update`가 로딩 표시 상태를 보고 조기 반환한 뒤,
그 프레임의 비동기 continuation에서 로딩창이 닫힐 수 있다.
이때 `LateUpdate`는 누적 dirty 상태를 즉시 계산하지만 매초 타이머는 아직 밀린 상태다.
다음 프레임 `Update`가 같은 복귀의 타이머 갱신을 다시 요청해 집계가 한 번 더 실행됐다.

수정은 `Assets/Scripts/UI/RewardNotifications/RewardNotificationService.cs`의 표시 지연 상태와
주기 작업 처리 순서를 조정했다. `Update`·`LateUpdate`가 같은 지연 조건을 사용하며,
`LateUpdate`에서 처음 복귀를 관찰하면 밀린 주기 작업을 처리한 다음 dirty 상태를 한 번 계산한다.
계정·권한 판정이나 실제 진행·재화 정산·저장은 중단하지 않는다. 새 전체 검색이나 반복 UI 생성도 추가하지 않았다.

`Assets/Tests/PlayMode/HeroLoadingIntegrationFrameValidation.cs`의 `Timing`은 실제 프레임에서
로딩 표시 중 및 Playing/Paused/Clear/GameOver 각각 1초 이상 집계 0회를 확인하고,
Ready 복귀의 1회 갱신을 검사한다. 취소·이전 작업·소유자 파괴에 따른 로딩 상태 해제도 함께 확인한다.
기존 보상 알림·보스 준비 회귀를 포함한 Edit Mode 45개와 Play Mode 4개가 통과했다.

근거: [통합 검증 보고서](../Reports/HeroLoadingIntegration-2026-11-08/README.md),
[PlayerLoop 결과](../Reports/HeroLoadingIntegration-2026-11-08/timing.txt),
[Play Mode XML](../Reports/HeroLoadingIntegration-2026-11-08/PlayModeTests.xml).
실제 온라인 플레이 전체 동선, 전투 FPS 및 iOS 기기는 미검증이다.
