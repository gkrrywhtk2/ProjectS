# 튜토리얼 로컬 진행·최종 완료 통보 변경

작성일: 2026-11-08 · 환경: macOS, Unity 6000.3.13f1, AWS dev / ap-northeast-2.

사용자 지시에 따라 튜토리얼의 중간 서버 저장과 이어하기를 제거했다. 로그인 bootstrap으로 대상·완료 여부를 판단하고, 1~5웨이브는 세션 메모리에서 실행한다. 미완료 상태로 나가면 다음 접속에서 1웨이브부터 다시 시작한다. 끝까지 완료했을 때만 서버에 완료를 통보한다.

## 변경한 동작

| 구간 | 현재 동작 |
| --- | --- |
| 최초 준비 | bootstrap의 대상·완료 메타데이터 사용. 튜토리얼 GET/start 호출 없음 |
| 1~4웨이브 경계 | 선택·레벨·EXP를 메모리에만 유지. 서버 요청·디스크 진행 저장·저장 말풍선 없음 |
| Box 파괴 후 재도전 | 같은 세션의 현재 웨이브 시작 상태로 복원 |
| 중도 종료·재접속 | 메모리 진행 폐기. 이전 서버 체크포인트가 있어도 1웨이브부터 시작 |
| 5웨이브 완료 | 완료 요청 한 번. 서버 응답을 검증한 뒤 완료 연출·로비 인계 |
| 최종 통신 실패 | 완료 요청 ID를 재사용해 재시도. 앞선 웨이브를 다시 플레이하지 않음 |
| 메뉴 재연습 | 기존처럼 메모리만 사용. 서버 완료값을 변경하지 않음 |

이전 구현은 `ServerTutorialProgressStore.LoadAsync`, `StartAsync`, 각 웨이브 `CommitAsync`에서 튜토리얼 조회·명령을 실행하고 `TutorialModule`이 매 웨이브 저장 UI를 표시했다. 현재 구현은 Load/Start와 중간 Commit을 로컬에서 처리하고 마지막 Commit만 통신한다. 일반 로그인, 필수 계정 집계, 재화 정산 정책은 변경하지 않았다.

완료 요청은 다음 세 필드뿐이다. 서버 run·revision·선택·레벨·EXP는 필요하지 않다.

```json
{
  "requestId": "UUID",
  "tutorialId": "first-battle",
  "contentVersion": 1
}
```

서버는 대상 계정·콘텐츠 버전·요청 ID를 검사하고 완료 플래그·완료 메타데이터·요청 영수증을 원자적으로 저장한다. 같은 요청 ID는 기존 영수증을 반환하고 다른 요청 ID의 재완료도 성공으로 처리한다. 일반 snapshot 저장으로 완료를 위조하거나 철회하지 못하는 기존 보호는 유지한다.

## 재시도와 구버전 호환

- 새 outbox v2에는 환경·계정 범위와 최종 완료 메타데이터만 기록한다. Unity JSON 직렬화가 null 체크포인트를 빈 객체로 생성하는 문제를 피하도록 완료 전용 envelope를 사용한다. 웨이브·선택·레벨·EXP 필드는 파일에 넣지 않는다.
- 구버전 start/checkpoint 보류 명령은 서버에 보내지 않고 폐기한다. 구버전 최종 complete는 끝까지 플레이한 요청이므로 새 완료 계약으로 복구한다.
- 구버전 최종 영수증과 새 payload의 요청 ID가 충돌하면 서버 완료 상태를 조회한 뒤 파일을 지운다. 일반적인 새 완료 성공·재시도에는 확인 GET이 없다.
- 완료 응답의 계정·콘텐츠 버전·완료 상태를 확인하며 계정 변경 후 도착한 응답을 새 계정에 적용하지 않는다.
- 설치된 구버전 클라이언트를 위해 기존 시작·체크포인트·이전 완료 payload도 서버에서 계속 지원한다.

## dev 배포

dev 도메인 레이어 **v20 → v21**, 게임 스택 `UPDATE_COMPLETE`. 배포 중인 v20 ZIP을 기준으로 `python/project_s_tutorial.py` 한 파일만 교체했고 나머지 **62개 파일**을 보존했다. 로컬에서 진행 중이던 다른 백엔드 변경은 배포하지 않았다.

CloudFormation은 기존 배포 템플릿을 그대로 사용했다. 실제 정적 변경은 게임 함수의 `Layers` 파라미터 한 곳뿐이며 Lambda 코드 SHA256와 country 레이어는 동일하다. live 환경과 모바일 앱 빌드는 변경하지 않았다. [배포 근거](TutorialLocalCompletion-2026-11-08/Deployment.json).

## 검증 결과

| 검사 | 결과·범위 |
| --- | --- |
| Unity Edit Mode | **52/52 통과**. 튜토리얼 신규 20개, 시작 gate·프로필 projection·로비 성능 회귀 32개 |
| 서버 단위·회귀 | **80/80 통과**. 튜토리얼, 계정 초기화·탈퇴, snapshot 보호, 플레이어 진행 |
| 공통 모듈 Core | 통과. 실제 행동 판정, 5웨이브, 중복 진입, 한 번 복구, 완료 응답 유실, 계정 변경 |
| 실제 dev API | 신규 격리 계정 1개로 5개 검사 통과. bootstrap 직후 직접 완료, 같은 ID 재시도, 다른 ID 재완료, 재인증 완료 유지, 재화·성장 불변 |
| 격리 Main 로컬 완료·수명주기 | **통과**. 5웨이브 동안 서버 호출·중간 디스크 저장 0, 최종 완료 명령 1, 확인 GET 0. 로비 복귀·재도전·중도 종료 후 1웨이브 재시작·메뉴 복귀·반복 완료 연출 취소 검사 |

[Edit Mode XML](TutorialLocalCompletion-2026-11-08/EditModeTests.xml) · [서버 검사](TutorialLocalCompletion-2026-11-08/ServerTests.txt) · [Core](TutorialLocalCompletion-2026-11-08/CoreResult.txt) · [Main 실행](TutorialLocalCompletion-2026-11-08/MainLocalCompletionPlay.txt) · [실제 API 검사](TutorialLocalCompletion-2026-11-08/ApiVerification.json) · [검증 범위 요약](TutorialLocalCompletion-2026-11-08/Verification.json) · [변경 소스 해시](TutorialLocalCompletion-2026-11-08/SourceHashes.json).

Main 검사는 실제 서버 대신 계정 범위가 분리된 fake remote로 요청 수를 측정한다. 실제 PlayerLoop의 Ready 67프레임·Playing 66프레임·Paused 65프레임에서 숨겨진 로비 집계는 0회였으며 각 상태를 1.1초 이상 유지했다. 로비 안내를 닫은 뒤 dirty는 해소됐고 관찰 구간의 갱신 이벤트는 2회였다. 이를 1회로 보고하지 않는다. 단일 dirty 병합은 별도 로비 회귀 검사에서 검증한다.

전체 실제 투사체 Play 검사는 5웨이브 진행 후 **영어 완료 타이틀의 번역 일치·리본 영역 적합 검사에서 실패**했다. 해당 검사는 통과로 표시하지 않았다. 이번 변경에서 씬·폰트·TMP·번역 에셋을 수정하지 않았으며 타이틀 문제의 원인은 별도로 확인해야 한다. [실패 근거](TutorialLocalCompletion-2026-11-08/FullPlayTypographyFailure.txt).

로컬 완료 동작 전용 Play 검사는 스폰·피해를 가속하되 실제 전투 콜백·카드 버튼·세션 복구를 사용한다. 글리프·문자 잘림·폰트와 화면 적합성 검사는 이 검사의 범위에서 제외하며 기존 전체 Play 검사는 그대로 유지했다. iOS 실기기·온라인 Unity 전체 진입 동선은 미검증이다. dev API 검증과 Editor 격리 검증을 해당 환경의 통과로 확대하지 않는다.

## 다시 실행

Unity 메뉴:

1. `Tools > ProjectS > Tutorial > Run Local Progress Tests`
2. `Tools > ProjectS > Tutorial > Validate Core`
3. `Tools > ProjectS > Tutorial > Validate Local Completion Play Flow`
4. 화면·실제 투사체 종합 검사는 `Validate Actual Projectile Combat`으로 별도 실행

서버 단위 검사는 `Infrastructure/tests/test_tutorial.py`, 실제 dev 완료 API 검사는 `Infrastructure/tests/verify_tutorial_api.py verify-local`을 사용한다. 실제 API 도구는 dev 스택·AWS 계정을 확인하고 지정 fixture의 테스트 계정만 사용하며 자격 증명을 저장하지 않는다.
