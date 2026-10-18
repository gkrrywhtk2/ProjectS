# 보스 시즌 운영 구현 및 배포 안내

작성일: 2026-10-17  
상태: 로컬 구현 및 검증 완료. 이 작업에서 AWS 배포, 시즌 시드, 운영 데이터 변경은 실행하지 않았다.  
기획 기준: [보스 시즌 운영 기획서](BossSeasonOperationsPlan.md)

## 구현된 동작

- 관리자 페이지 `/:environment/boss-ranking`에서 현재·다음·지난 시즌을 선택한다. 종료 시각은 KST로 표시하고 서버 시각을 기준으로 남은 시간을 계산한다.
- `admin`은 진행 중이며 아직 종료되지 않은 시즌의 종료일을 변경할 수 있다. 새 종료일은 최소 5분 뒤여야 하며, 변경 사유·설정 버전·요청 ID를 검사한다. `viewer`와 `operator`는 조회만 가능하다.
- 월말 기본값은 다음 달 1일 00:00:00 KST다. 사용자 지정 종료일을 저장하면 다음 시즌은 그 시각부터 시작하여 이후 첫 월초에 끝난다. 다음 시즌 일정도 같은 트랜잭션으로 수정한다.
- 1분마다 서버가 마감을 확인한다. 마감 시즌의 점수 접수를 닫고 정산 작업을 저장하면서 다음 시즌을 개방한다. 이전 시즌 점수는 삭제하지 않는다.
- 전체 순위를 고정한 뒤 고정 순위 → 비율 구간 순서로 보상을 계산한다. 동점은 Player ID 오름차순이다. 상위 3명은 아이템별 우편 2개, 나머지 대상자는 우편 1개를 받는다.
- 우편은 공통 발행 시각부터 30일 동안 수령 가능하다. 실제 재화 반영은 기존 `ClaimMail` 처리에서 수행한다. 자동 시즌 보상 우편은 관리자 우편 취소 기능으로 취소할 수 없다.
- 보상 원장, 모든 아이템 우편, 관리용 우편 색인, 감사 로그, 정산 체크포인트를 유저별로 한 트랜잭션에 저장한다. 응답 유실·중복 호출·작업 재시작 시 중복 발행을 막는다. 영구 `AWARD` 원장에는 TTL이 없다.
- 현재 시즌 보상표는 고정한다. 새 콘텐츠·보상표는 별도 버전으로 등록하고 관리자 화면의 다음 시즌 준비본에서 선택한다.
- Unity는 서버 시즌 번호·종료일·보상표를 표시한다. `Button_Info`와 보상 탭은 같은 서버 보상표를 사용한다. 도전 시작은 서버 실행권 발급 후 가능하고, 마감 310초 전부터 새 도전을 차단한다(현재 전투 시간 300초 + 여유 10초).
- 클라이언트 미전송 점수는 환경·계정별로 보관하고 각 항목에 시즌·실행권·요청 ID를 기록한다. 마감 후 새 점수는 거부하지만 이미 성공한 제출의 재요청에는 기존 결과를 반환한다. 최고 점수 캐시는 서버가 확인한 값만 반영하며 서버의 하향 정정도 적용한다.

## 구현 위치

| 영역 | 파일 |
| --- | --- |
| 공통 시즌·요청·보상 규칙 | `Infrastructure/boss-season-domain/python/project_s_boss/` |
| 마감과 정산 실행 진입점 | `Infrastructure/boss-season-worker/src/handler.py` |
| 관리자 HTTP 경로 | `Infrastructure/admin-api/src/boss_seasons.py` |
| 관리자 화면 | `AdminPortal/src/components/BossSeasonPanel.tsx`, `AdminPortal/src/pages/BossRankingPage.tsx` |
| 게임 시즌·실행권 API | `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`의 `boss_game()` 어댑터 |
| 클라이언트 연동 | `Assets/Scripts/Stage/Boss/BossRankingClient.cs`, `BossRunSession.cs`, `BossContentController.cs` |
| 공유 Lambda Layer | `Infrastructure/cloudformation/project-s-boss-season-domain.yml` |
| 스케줄·정산·알람 | `Infrastructure/cloudformation/project-s-boss-season-worker.yml` |
| 시즌 테이블 | 기존 control-plane 템플릿의 `BossSeasonTable` |

공통 도메인은 버전이 고정된 Lambda Layer로 게임 API·관리자 API·작업자가 함께 사용한다. 계정과 환경은 서버 설정으로 선택하며 요청 본문으로 테이블 이름을 지정할 수 없다. 관리자 조회 커서는 환경과 시즌 범위를 확인한다.

## API

게임 경로는 기존 게스트 인증과 서비스 접근 정책을 적용한다.

| 경로 | 동작 |
| --- | --- |
| `GET /boss-season` | 현재 시즌, 보상표, `serverNow`, 다음 시즌 |
| `POST /boss-runs` | `seasonId`, `contentId`, `requestId`로 해당 플레이어의 실행권 발급 |
| `GET /boss-ranking` | 현재 시즌 상위 50명과 본인 순위·서버 시즌 메타데이터 |
| `POST /boss-ranking` | `seasonId`, `runId`, `requestId`, `score` 제출 |

공용 관리자 API는 `/v1/environments/{dev|live}` 접두사를 사용한다. 기존 dev 전용 `/v1` 경로도 유지한다.

| 접두사 다음 경로 | 동작 |
| --- | --- |
| `GET /boss-seasons` | 시즌 목록·정산 요약, 페이지 조회 |
| `GET /boss-seasons/current` | 현재·다음 시즌, 서버 시각, 전환 상태 |
| `GET /boss-seasons/catalog` | 등록된 콘텐츠·보상표 버전 |
| `GET /boss-seasons/{id}` | 해당 시즌 설정 |
| `PATCH /boss-seasons/{id}/schedule` | 현재 종료일 변경 |
| `PATCH /boss-seasons/{id}/configuration` | 준비 중 시즌의 콘텐츠·보상표 선택 |
| `PATCH /boss-seasons/automation` | 자동 시즌 전환 활성화/중지 |
| `GET /boss-seasons/{id}/settlement` | 정산 단계·집계·실패 원인 |
| `GET /boss-seasons/{id}/awards[/{playerId}]` | 확정 순위·발행 결과·우편 수령 상태 |
| `POST /boss-seasons/{id}/settlement/retry` | 실패한 작업을 저장된 지점부터 재개 |

모든 관리자 변경은 `requestId`, `expectedVersion`, `reason`을 요구한다. 동일 ID·동일 내용 재전송은 기존 결과를 반환하고, 같은 ID에 다른 내용을 담으면 거부한다. 일정과 콘텐츠 변경은 시즌 버전, 자동화 변경은 현재 포인터 버전, 재개는 작업 버전을 사용한다.

## 정산과 장애 복구

```mermaid
flowchart LR
    A[마감: 시즌 CLOSED] --> B[다음 시즌 ACTIVE]
    A --> C[SNAPSHOTTING: 전체 순위 고정]
    C --> D[PLANNING: 보상 계산]
    D --> E[DELIVERING: 우편 발행]
    E --> F[VERIFYING: 원장 합계 검증]
    F --> G[COMPLETED]
```

한 번에 최대 25행을 읽는다. DynamoDB가 1MB 경계에서 더 짧은 페이지를 반환해도 마지막 키를 따라 계속 읽는다. 페이지 내용이 비었더라도 다음 키가 있으면 완료로 처리하지 않는다. 발행 단계는 각 유저를 원자적으로 처리한 뒤 커서를 저장한다.

Standard Step Functions는 한 실행에서 최대 400회 처리 후 임대를 반환한다. 다음 스케줄 호출이 저장된 지점에서 이어 간다. 180초 임대, 소유자, 세대, 버전 조건으로 늦게 살아난 이전 작업자의 쓰기를 차단한다. 실행이 강제 종료되더라도 임대가 만료되면 새 실행이 이어 간다.

| 상황 | 처리 |
| --- | --- |
| 스케줄러 지연 | 게임과 관리자 API가 종료 시각을 직접 검사하므로 늦은 점수·수정은 차단된다. 다음 스케줄이 마감·전환을 수행한다. |
| 다음 시즌 설정 오류/누락 | 현재 시즌은 닫고 정산은 진행한다. `WAITING_NEXT`와 지연 알람을 표시한다. 준비본/등록본을 복구하면 다음 호출이 다음 시즌을 연다. |
| 일시적인 DB·Lambda 오류 | Step Functions가 재시도한다. 재시도 소진 시 `FAILED`에 원인과 재개 단계를 저장한다. |
| 지급 대상 계정 누락·스냅샷 불일치 | 지급을 건너뛰지 않고 실패를 표시한다. 원인을 복구한 후 관리자가 사유를 입력하고 재개한다. |
| 우편 발행 후 응답 유실 | 원장과 커서가 이미 같은 트랜잭션으로 저장되어 다음 재시도가 해당 유저를 다시 발행하지 않는다. |
| 자동화 중지 | 새 시즌 전환은 중지한다. 이미 닫힌 시즌의 정산과 임대 만료 복구는 계속 진행한다. 게임의 종료 시각 검사는 계속 적용된다. |
| 발행 작업이 30일 이상 지연 | 원래 공통 만료 시각을 늘리지 않는다. `BOSS_AWARD_WINDOW_EXPIRED`로 멈추며 자동 재발행하지 않는다. 별도 운영 보상 판단이 필요하다. |
| 완료된 정산 재개 요청 | 거부한다. 기존 우편이 수령·만료·TTL 삭제되어도 영구 원장을 유지한다. |

SNS 알람은 전환 2분 이상 지연, 정산 5분 이상 진행 정지, 정산 실패, Lambda 오류, 워크플로 실패, Scheduler DLQ를 감시한다. 배포 스택은 SNS Topic을 생성하지만 운영자의 이메일·메신저 구독은 자동 생성하지 않는다. 배포 후 `AlertsTopicArn` 출력에 운영 알림 구독을 연결하고 수신을 확인해야 한다.

`CLAIMED`는 기존 수령 영수증이 남아 있을 때만 확정한다. 만료 후 30일이 더 지나 영수증 보존 기간을 넘으면 `HISTORY_EXPIRED`로 표시한다. 장기간 지난 수령 여부를 영구 발행 원장만으로 추정하지 않는다.

## 배포 순서

2026-10-17에 dev의 control-plane, 공통 도메인 Layer, 게임 API, 정산 작업자·스케줄러, 관리자 API·웹 배포를 완료했다. 시즌 01은 `2026-11-01 00:00:00 KST` 종료, 시즌 02는 같은 시각 시작으로 초기화했으며 실제 API 검증 후 dev 자동 전환을 활성화했다. live에는 이번 변경을 배포하지 않았다. 일반적인 최초 시드는 자동 전환이 **중지**된 상태로 생성되며 명시적으로 활성화해야 한다. 기존 시즌 또는 점수 행은 시드 재실행으로 덮어쓰지 않는다.

dev 관리자 화면: [보스 시즌·랭킹 관리](https://d36wp6oa3fomki.cloudfront.net/dev/boss-ranking).

1. Python 3.12, AWS CLI, Node/npm 환경을 준비하고 아래 로컬 검증을 실행한다.
2. `deploy_game_environment.sh`를 dev에 실행한다. 이 스크립트가 control-plane → 공유 도메인 Layer → 게임 API → 정산 작업자·스케줄러 순으로 배포한다. live 갱신에는 기존 `HARD_MAINTENANCE` 절차가 그대로 적용된다.
3. 실행권 API를 사용하는 새 Unity 빌드의 `ClientBuild`를 확인한다. 최초 시즌 시드의 `minimumClientBuild`에는 이 빌드를 지정한다. 서비스 재개 전에 기존 ServiceControl의 플랫폼별 최소 빌드도 새 클라이언트 기준으로 설정한다. 이전 앱의 실행권 없는 점수 제출은 거부되므로 업데이트 정책과 함께 적용한다.
4. 아래 조건부 시드를 실행한다. 기존 `season-01` 랭킹을 계속 사용하고 시즌 메타데이터만 최초 생성한다. `--starts-at`을 생략하면 서버 현재 시각, `--ends-at`을 생략하면 다음 달 1일 00:00 KST가 적용된다.
5. 관리자 API·웹을 배포하고 시즌 01의 종료일, 현재 보상표, 다음 시즌 일정을 확인한다. 공용 ops 포털 배포는 dev/live 두 도메인 Layer의 코드 해시가 현재 체크아웃과 일치할 때만 진행한다.
6. dev에서 종료일 변경 → 마감 → 순위 고정 → 우편 수령 → 시즌 02 시작을 실제 게스트 계정으로 검증한다. SNS 알람 구독도 확인한다.
7. 같은 검증된 버전을 live에 배포·시드하고 관리자가 자동화를 활성화한다. 이후 기존 서비스 점검 절차에 따라 서비스를 연다.

```sh
PROJECT_S_ENVIRONMENT=dev \
PROJECT_S_AWS_PROFILE=<aws-profile> \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
PROJECT_S_CLOUDFORMATION_BUCKET=<private-artifact-bucket> \
bash Infrastructure/scripts/deploy_game_environment.sh

python3 Infrastructure/scripts/seed_boss_season.py \
  --environment dev --profile <aws-profile> \
  --expected-account <12-digit-account-id> \
  --minimum-client-build <new-client-build>
```

시드·카탈로그 CLI는 `boto3`가 설치된 Python 환경에서 실행한다. 앱에서 보는 종료일은 실제 시드/관리자 변경값이며 소스 코드에 특정 날짜를 하드코딩하지 않았다.

새 Unity 코드에서 `GET /boss-season`이 404를 반환하면서 랭킹 응답에 시즌 메타데이터가 없으면 기존 백엔드가 연결된 상태다. 클라이언트 설정의 환경·API 주소와 실제 스택을 확인한 뒤 해당 환경의 게임 API를 배포하고 API Gateway stage를 갱신해야 한다. `BOSS_SEASON_NOT_CONFIGURED`는 새 API는 있으나 최초 시드가 빠진 상태다. 클라이언트는 이 경우 `시즌 준비 중`을 표시하고 60초마다 다시 확인하며, 로컬 종료일로 대체하거나 도전을 허용하지 않는다.

`BackendStartup` 로딩 씬은 로그인 성공 후 기존 인증 저장소로 보스 랭킹을 한 번 미리 조회한다. 이 응답에는 시즌 일정·보상표·본인 최고 점수도 포함된다. 메모리 캐시는 계정·환경별로 구분하고 실제 응답 수신 시각을 유지하여 Main 진입 후에도 카운트다운이 늦춰지지 않게 한다. 60초가 지나거나 시즌 마감 시각을 넘으면 다시 조회하며, 앱 재시작·재연결·실제 백그라운드 복귀·점수 제출 때는 캐시를 무효화한다. Boss 화면은 유효한 캐시로 즉시 표시하고 시즌·랭킹 조회와 대기 점수 전송은 전체 화면 로딩창 없이 수행한다. 초기 보스 조회는 최대 5초로 제한하며 보스 조회 자체의 실패는 화면 내 재시도로 이어진다. 점검·업데이트 등 서비스 차단 응답에는 기존 게임 진입 차단 정책을 유지한다. 실제 도전 실행권은 도전 버튼을 누를 때 서버에서 새로 확인한다.

dev 배포 후 다음 명령은 새 테스트 게스트로 시즌/랭킹 메타데이터, 실행권 발급, 0점 제출과 중복 방지, 구형 요청 거부를 실제 API에서 확인한다. 테스트 게스트·실행권은 감사 기록으로 남으며 랭킹에는 등록되지 않는다.

```sh
python3 Infrastructure/tests/verify_boss_season_api.py \
  --profile <aws-profile> --expected-account <12-digit-account-id> \
  --client-build <new-client-build>
```

도메인 Layer를 변경할 때는 게임 API·작업자·관리자 API를 같은 버전으로 갱신한다. 개별 스택 갱신이 필요한 경우 `deploy_boss_season.sh domain`, 게임 API, `deploy_boss_season.sh worker`, 관리자 순서를 유지한다. Layer ZIP은 내용 해시를 S3 키로 사용하며 기존 버전을 보존한다.

장애 대응 중에는 관리자 자동 전환을 중지하고 원인을 조사할 수 있다. 실행 중인 정산까지 멈춰야 하면 Scheduler와 해당 Step Functions 실행을 함께 중지한 뒤 임대 만료를 확인해야 한다. `CLOSED`를 `ACTIVE`로 되돌리거나 원장·확정 순위를 삭제하는 롤백은 하지 않는다. 정정 지급은 기존 관리자 우편 기능으로 별도 기록한다.

## 다음 시즌 보상·콘텐츠 등록

기존 Excel 보상표와 같은 표를 서버 JSON으로 내보낸다. 수식, 잘못된 구간, 중복 아이템, 지원하지 않는 아이템, 수량 초과를 거부한다. 현재 공유 카탈로그에서 지원하는 아이템은 `epic_key`, `gem`이다.

```sh
python3 Infrastructure/scripts/export_boss_rewards.py \
  Assets/Scripts/Stage/Boss/Rewards/BossRankRewards_Season01.xlsx \
  /tmp/boss-rank-v2.json --version boss-rank-v2

python3 Infrastructure/scripts/register_boss_catalog.py \
  --environment dev --profile <aws-profile> \
  --expected-account <12-digit-account-id> \
  --rewards /tmp/boss-rank-v2.json \
  --reason "다음 시즌 보상 구간 조정 검토 완료"
```

동일 버전·동일 내용 재실행은 안전하며 다른 내용으로 덮어쓰면 거부한다. 등록한 뒤 관리자 화면에서 예정 시즌을 선택하고 보상표 버전을 저장한다. 현재 시즌에는 소급 적용하지 않는다.

새 콘텐츠는 다음 JSON 형식을 `--content <file>`로 등록한다. 해당 콘텐츠를 포함한 앱을 먼저 배포해야 한다. 현재 Unity는 설정된 로컬 보스 콘텐츠와 서버 `contentId`·전투 시간이 일치하고 최소 빌드를 충족할 때만 도전을 허용한다.

```json
{"contentId":"boss-content-v2","bossId":"Boss05","durationSeconds":300,"minimumClientBuild":213400000}
```

## 검증과 남은 실환경 확인

```sh
python3.12 -m venv /tmp/project-s-boss-tests
/tmp/project-s-boss-tests/bin/pip install -r Infrastructure/boss-season-domain/requirements-test.txt
/tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/boss-season-domain/tests -q
PYTHONPATH=Infrastructure/boss-season-domain/python /tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/admin-api/tests -q
PYTHONPATH=Infrastructure/boss-season-domain/python /tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/tests -q
npm test --prefix AdminPortal
npm run build --prefix AdminPortal
npm run test:e2e --prefix AdminPortal
```

자동 검증에는 KST 달력 경계·동점·비율 경계, 전체 페이지와 1MB 경계, 빈 페이지의 다음 키, 종료 트랜잭션과 점수/관리자 수정의 경합, 우편 응답 유실, 임대 소유권 교체, 계정 누락 복구, 장기 중복 발행 방지, 환경·권한 분리, 관리자 브라우저 동작을 포함한다. CloudFormation 6개 템플릿은 `cfn-lint`를 통과했다. IAM 트랜잭션 권한은 개별 작업 권한을 사용한다([AWS 문서](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/transaction-apis-iam.html)).

로컬 결과: 시즌 도메인·작업자 27개, 관리자 API 44개, 기존 게임·인프라 43개, 웹 단위 테스트 11개, 브라우저 테스트 7개 통과. 관리자 웹의 타입 검사·프로덕션 빌드, 보상 Excel 내보내기 일치, 배포 ZIP 구조·재현성, 배포 스크립트 구문도 확인했다.

2026-10-17 dev 실환경 검증: 새 Cognito 게스트로 시즌·랭킹 API의 전체 시즌 메타데이터, 실행권 발급·재요청, 0점 제출·재요청, 완료된 실행권 재사용 및 구형 요청 거부를 확인했다. 0점 검증 계정은 랭킹에 등록되지 않는다. IAM으로 호출한 관리자 Lambda의 조회 경로와 실제 작업자의 시즌·정산 큐 접근을 확인했고, 세 Lambda가 같은 도메인 Layer를 사용하는 것도 확인했다. 매분 Scheduler는 ENABLED, Standard Step Functions는 ACTIVE이며 작업자 오류 로그가 없었다. 자동 전환 활성화는 실제 AWS 운영자 ARN으로 감사 기록을 남겼다. 관리자 웹의 배포 HTML과 로컬 빌드 파일이 일치하고, 관리자 HTTP 경로의 미인증 요청은 401을 반환한다. 관리자 브라우저 로그인 흐름을 이 실환경 검증에서 다시 수행하지는 않았다.

Unity 변경 코드와 Editor 테스트 소스는 별도 C# 컴파일로 확인했다. Unity Test Runner 실행·실제 디바이스 플레이, 실제 시즌 마감을 앞당기는 전환 및 우편 수령 시험은 수행하지 않았다. 기존 프로젝트의 별도 컴파일 확인 설정을 사용했으므로 이를 Unity 전체 빌드 성공으로 해석하지 않는다. 실제 월말 전환·보상 수령의 전체 흐름과 SNS 알람 구독 수신은 추가 실환경 확인 범위다.

클라이언트가 제출한 피해량의 전투 적합성을 서버에서 재현하는 부정행위 검증은 기존 시스템에도 없으며 이번 시즌 자동화 범위에 포함하지 않았다. 실행권은 계정·시즌·중복 제출과 마감 조건을 검증한다.
