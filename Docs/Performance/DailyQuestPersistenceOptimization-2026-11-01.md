# 처치 퀘스트 저장 최적화 적용 기록

작성일: 2026년 11월 1일

일반·정예·보스 처치 이벤트의 개별 저장을 제거했다. 처치 진행도와 완료 알림은 즉시 메모리에 반영하고, 클리어·실패·로비 복귀 시 미저장 변경분을 저장한다. 퀘스트 화면이 비활성이어도 전투 상태 관리자가 저장을 요청한다.

기존 플레이 시간의 5초 주기 저장, 플레이 시간 목표 완료 시 저장, 스테이지 클리어 목표 반영과 보상 수령 시 저장은 유지한다. 이때 처치 진행도도 같은 상태에 함께 저장된다. 저장 후에는 변경 여부를 해제하므로 종료·팝업 닫기·앱 종료에서 동일한 내용을 다시 저장하지 않는다.

iOS 앱 백그라운드 전환, 정상 종료와 상태 관리자 파괴도 저장 경계로 연결했다. 운영체제가 종료 콜백 없이 앱을 강제 종료하면 마지막 저장 이후 진행도는 복구할 수 없다. 저장 예외가 발생하면 미저장 표시를 유지해 다음 저장에서 재시도할 수 있게 했다. 일일 초기화와 보상 수령 기록·claim-count outbox의 기존 처리도 유지한다.

변경한 런타임 파일은 [DailyQuest_Root.cs](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/DailyQuest/DailyQuest_Root.cs:100)와 [GameStateManager.cs](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/GameStateManager.cs:35)다. 다른 전투 최적화 항목, UI 표현, 폰트와 프리팹은 변경하지 않았다.

## 검증

[DailyQuestProgressPersistenceTests.cs](/Users/kimseungki/Unity/ProjectS/Assets/Tests/Editor/DailyQuestProgressPersistenceTests.cs:1)에 저장소 호출 횟수와 저장된 스냅샷을 검사하는 EditMode 테스트 16개를 추가했다. 일반·정예·보스 각각 1,000회 처치 및 목표 완료까지 개별 저장 호출이 0회이고, 명시적 저장 시 1회가 되는 것을 확인했다. 이는 메모리 저장소로 검사한 호출 횟수이며 iOS 디스크 시간이나 FPS 측정값은 아니다.

클리어·실패·로비 복귀, 게임 일시정지·재개, 앱 백그라운드 전환·종료, 비활성 퀘스트 화면, 반복 전투, 기존 5초 주기 저장과 종료 저장의 중복 방지, 날짜 변경, 저장 실패 후 재시도도 검사했다.

| 검사 | 결과 |
| --- | --- |
| 새 저장 회귀 검사 | 16개 통과 |
| 기존 보스 실행 검사 | 11개 통과 |
| 기존 핵심 규칙 검사 | 8개 통과 |
| 기존 보상 알림 검사 | 34개 통과 |
| 기존 즉시 클리어 검사 | 16개 중 15개 통과 |

전체 결과는 85개 중 84개 통과다. 남은 실패는 `ImmediateStageClearTests.ConfirmedPlayerExpUsesTheExistingRewardFrame(150)`의 폰트 동일성 비교다. 프리팹의 Cairo 폰트와 실행 중 적용된 Sen 폰트를 비교해 실패한다. 두 런타임 파일을 수정 전 HEAD로 되돌린 기준 실행에서도 기존 검사 69개 중 같은 한 건이 실패했으므로 이번 저장 변경과 분리했다. 폰트 관련 코드는 수정하지 않았다.

검증 요약과 소스 해시는 [검증 기록](/Users/kimseungki/Unity/ProjectS/Docs/Performance/DailyQuestPersistenceVerification-2026-11-01.json)에 남긴다. iOS 실기기 빌드·실제 백그라운드 전환·프레임 개선량은 미측정이다.
