# 신규 계정 튜토리얼 dev 서버 배포

2026-11-02 22:26 KST 배포 완료. 사용자 요청에 따라 현재 Unity의 접속 대상인 **dev / ap-northeast-2**에 적용했다. live 환경은 변경하지 않았다.

| 항목 | 확인 결과 |
| --- | --- |
| 게임 스택 | `project-s-dev-guest-crud`, `UPDATE_COMPLETE` |
| 도메인 레이어 | `project-s-dev-boss-season-domain:14` → `:15` |
| 게임 Lambda | `project-s-dev-guest-crud`, 배포 아티팩트의 인라인 Python 소스와 일치 |
| API Gateway dev 배포 | `d477qu`, 현재 stage 연결 확인 |
| 신규 경로 | `GET /tutorial`, `POST /tutorial/start`, `/tutorial/checkpoint`, `/tutorial/complete` |
| 인증 | 4개 경로 모두 `AWS_IAM`, 실제 Cognito 게스트 자격 증명으로 호출 검증 |
| 서비스 상태 | `OPEN` 유지 |
| 관찰 구간 Lambda Errors | 배포 후 확보된 1분 집계 2개에서 합계 0. 장시간 모니터링 결과는 아님 |

배포 후 생성되는 신규 계정은 bootstrap에서 `tutorialEligibleVersion=1`, `capabilities.tutorialVersion=1`, `tutorialComplete=false`를 받는다. 재접속으로 `created=false`가 돼도 대상 표시가 유지된다. 기존 계정은 대상 버전 0으로 면제된다. 5웨이브 완료가 저장되면 이후 bootstrap의 완료 플래그는 true다.

## 적용 내용과 보존 범위

도메인 ZIP에서 기존 v14와 다른 파일은 `project_s_tutorial.py` 추가 및 `project_s_progression.py`의 완료 상태 보호뿐이었다. 게임 CloudFormation에는 신규 계정 표시·bootstrap capability·튜토리얼 라우트·완료 필드 보호를 반영했다.

변경 세트를 검토한 후 실행했다. 튜토리얼 Resource/Method 8개 추가, 게임 Lambda 및 API Deployment 갱신이 실제 변경이다. 목록에 포함된 기존 API Method 21개는 Lambda ARN 의존성의 동적 재평가이며 템플릿 정의는 이전 배포와 동일했다. 테이블·Identity Pool·IAM 역할의 삭제·교체는 없었다. 게임의 레이어 참조만 갱신했으며 관리자·보스 작업자 등 다른 소비자의 기존 레이어 참조는 유지했다.

기존 서버의 `CONTENT_VERSION`은 로컬 템플릿과 달랐다. 튜토리얼과 무관한 카탈로그 버전을 되돌리지 않도록 배포 아티팩트에는 기존 서버 값 `sha256:110f8eb06882f519892a07f0e16b2a3528f346220146587ca8bc13cf54beca54`를 유지했다. 로컬 카탈로그 원본과 그 버전은 이번 작업에서 변경하지 않았다. AWS에 저장된 현재 스택 템플릿과 아래 해시가 이번 배포의 기준이다.

| 아티팩트 | SHA-256 |
| --- | --- |
| 도메인 ZIP | `cb70503e5723d5a9bd5f89591f425d858c2a72379b5a10e4e594094a8f24c749` |
| 적용 템플릿 | `53512168bc6c9002721e197285a8d273937882ae8cc9b246c832dcba7fb45ccb` |

## 실제 서버 검증

배포 전에 만든 테스트 게스트 1개와 배포 후 만든 테스트 게스트 1개만 사용했다. 기존 사용자 데이터를 수정하지 않았고, 임시 AWS 자격 증명을 파일이나 보고서에 저장하지 않았다. 두 테스트 계정은 추적을 위해 dev에 유지했다.

1. 기존 테스트 계정의 튜토리얼 면제 및 강제 시작 거부.
2. 신규 계정의 대상 버전·capability·미완료 상태·접속 허용.
3. 반복 bootstrap에서 `created=false`여도 대상 표시 유지.
4. 일반 snapshot 저장으로 완료 상태 위조 불가.
5. 시작 요청 재전송 시 같은 run과 명령 영수증 반환.
6. 2웨이브 저장 후 새 자격 증명으로 재접속했을 때 3웨이브부터 이어갈 선택·EXP 보존.
7. 5개 연속 체크포인트·최종 revision 6·프로필 완료 상태 저장 및 재접속 확인. 1·5웨이브 재전송의 멱등성과 같은 요청 ID의 변조 거부도 확인.
8. 오래된 snapshot 저장으로 완료 상태 철회 불가.
9. 재화·에너지·키·영웅·스킬·스테이지·Box 데이터 값 유지.

배포 전 Python 서버 테스트도 **143개 모두 통과**했다. 실제 서버 일반 저장 검사는 게임의 기존 초기화 계약대로 `/player-progression`을 먼저 조회하고 최신 bootstrap snapshot을 사용했다.

증거: [배포 메타데이터](FirstEntryTutorial/deployment.json), [실제 API 결과](FirstEntryTutorial/api-verification.txt), [API 검증 JSON](FirstEntryTutorial/api-verification.json), [배포 전 서버 테스트](FirstEntryTutorial/backend-deployment-tests.txt).

재실행 도구는 [verify_tutorial_api.py](../../Infrastructure/tests/verify_tutorial_api.py)다. `prepare`를 업데이트 전에 실행해 이전 계정을 남기고, 업데이트 후 같은 fixture로 `verify`를 실행한다. 신규 계정을 실제로 생성하는 도구이며 dev 스택과 지정 AWS 계정을 검증한다. 최초 부트스트랩 단계에서 검증을 재개해야 할 때만 `--resume-existing-fixture`를 사용하며, 이미 튜토리얼을 시작한 fixture에는 적용하지 않는다.

## 적용 후 확인 방법

현재 클라이언트로 dev 서버에 **새 계정**을 생성해 접속하면 튜토리얼 자동 진입 조건을 받는다. 기존 계정은 면제되므로 단순 재로그인으로 첫 튜토리얼이 시작되지는 않는다. 기존 계정에서 전투 흐름을 확인할 때는 [오프라인 미리보기](FirstEntryTutorialImplementationReport.md#바로-확인하는-방법)를 사용할 수 있다.

이번 후속 작업은 실제 서버 API 검증까지 완료했다. 새 계정으로 Unity 타이틀부터 화면 전환까지 직접 플레이하는 온라인 동선, iOS 실기기, 앱 강제 종료·실제 단절·두 기기 동시 조작은 별도 검증 범위다.
