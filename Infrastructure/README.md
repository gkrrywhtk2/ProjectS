# ProjectS 게임 API와 관리자 Control Plane 인프라

`cloudformation/project-s-admin-control-plane.yml`은 환경별 게임 API와 관리자 API가 공유하는
`ServiceControl`, `UserDirectory`, `AdminAudit` 테이블을 만든다. 세 테이블은 stack 삭제나
교체 시에도 보존되며 point-in-time recovery를 사용한다. 최초 `SERVICE_CONTROL/CURRENT`
행은 stack 생성 후 `scripts/seed_service_control.sh`로 한 번만 생성한다. seed script는 기존
행을 덮어쓰지 않는다.

## dev/live 환경 분리

같은 AWS account 안에 `dev`와 `live` 게임 백엔드 스택을 별도로 둔다. 게임 템플릿은
`EnvironmentName`으로 리소스 이름, API stage, 환경 검증 값을 나눈다. dev와 live는
PlayerState, Cognito Identity Pool, 게임 API, ServiceControl, UserDirectory, AdminAudit를
공유하지 않는다. PlayerState는 SSE, TTL, PITR, CloudFormation 삭제·교체 시 Retain을 사용한다.
최초 ServiceControl은 dev에서 OPEN, live에서 HARD_MAINTENANCE로 seed해 live는 운영자가
준비를 끝내고 AdminPortal에서 열기 전까지 접속을 막는다.
새 live PlayerState와 guest Identity Pool은 빈 상태로 시작하며 dev 플레이어 데이터는 자동 복사하지 않는다.
현재 dev 환경에 실제 사용자 데이터가 있다면 스토어 클라이언트를 live로 전환하기 전에 별도 계정/데이터
이관 계획이 필요하다.

Unity Editor의 접속 환경은 항상 dev다. 모바일 player build는
`ProjectSBackendSettings.asset`의 `Mobile Build Environment`에서 dev/live를 고른다.
빌드 시 선택한 프로필의 region, Identity Pool ID, HTTPS endpoint stage가 모두 일치해야 한다.
dev 앱은 base application ID 뒤에 `.dev`, 표시 이름 뒤에 ` Dev`를 붙여 live 앱과 나란히
설치할 수 있다. live 앱은 현재 base application ID와 표시 이름을 유지한다.

## 관리자 포털 MVP

관리자 기능은 Unity 프로젝트와 분리된 루트의 `AdminPortal/`에서 관리한다.

- `cloudformation/project-s-admin-control-plane.yml`: ServiceControl, UserDirectory, AdminAudit
- `cloudformation/project-s-admin-edge.yml`: CloudFront용 global WAF rate limit. 반드시 `us-east-1` 배포
- `cloudformation/project-s-admin-portal.yml`: 단일 ops 관리자 포털, 공용 Cognito User Pool/TOTP,
  환경 선택 API/Lambda, private S3, CloudFront OAC, 보안 헤더와 알람
- `admin-api/src/`: PlayerState 조회 projection, UserDirectory 목록, ServiceControl 변경,
  admin 전용 플레이어 JSON·일일 출석 상태 보정, audit/idempotency transaction
- `scripts/backfill_user_directory.py`: 기존 state 행의 directory projection. 기본은 dry-run
- `scripts/deploy_game_environment.sh`: 한 환경의 control-plane/게임 스택 배포, 최초 제어 행 초기화,
  API stage 게시. 기존 live 스택 갱신은 HARD_MAINTENANCE에서만 진행
- `scripts/deploy_admin_portal.sh`: dev/live 둘 다 연결하는 공용 관리자 포털 배포
- `scripts/deploy_dev_admin_portal.sh`: 기존 dev 전용 관리자 API·UI를 같은 dev 스택에 배포

## Komopirates 법률 문서 사이트

`LegalSite/`은 개인정보 처리방침·이용약관만 안내하는 한국어 정적 사이트다. 관리자 화면, 로그인, 문의 양식, 분석 도구를 두지 않는다. 홈은 `/`, 문서는 `/privacy/`, `/terms/`에 제공한다. 스택은 `cloudformation/project-s-legal-site.yml`, 빌드와 배포는 `LegalSite/build_site.py` 및 `scripts/deploy_legal_site.sh`에 있다. 스택은 private S3와 CloudFront OAC를 사용하고, 한국 사용자를 고려해 `PriceClass_200`을 선택한다. 배포 스크립트는 현재 AWS 계정 ID와 전용 버킷 이름을 확인하고 명시적 공개 플래그를 요구한다.

초기 공개 언어는 한국어다. 정식 스토어 출시 예정 동작으로 문안을 작성했으며, 현재 AWS 게임 백엔드는 dev만 있고 프로덕션 설정은 아직 없다. Google 테스트 광고 ID, UMP 동의 처리, live 계정 삭제와 로그 보관을 포함한 출시 전 대조 항목은 `Docs/Legal/DataFlowAudit-2026-11-15.md`에 기록했다. 게임 프로덕션 설정이 이 문안과 다르면 스토어 제출 전에 양쪽을 맞춘다.

관리자 포털은 개발/라이브 탭으로 같은 화면을 두 환경에 연결한다. 데이터 API는
`/v1/environments/{dev|live}/dashboard`, `service-control`, `users`,
`users/{playerId}`, `users/{playerId}/runes`, `audit`와
`PUT /v1/environments/{dev|live}/service-control`,
`PUT /v1/environments/{dev|live}/users/{playerId}/daily-login`,
`PUT /v1/environments/{dev|live}/users/{playerId}/data/{section}`을 제공한다. 환경은 브라우저가
보내는 테이블 이름이 아니라 서버의 고정 dev/live table mapping으로 선택한다.
플레이어 상세의 `editableData`에는 프로필·진행도·Wallet·Resource·Hero·Skill·Stage·Box별
버전과 수정 가능한 원본 값이 포함된다. `admin`은 해당 구역의 JSON 값과 수정 사유를 보내
보정할 수 있고 `viewer`와 `operator`는 조회만 한다. 임의 DynamoDB 행·키·서버 기록을 쓰는
API는 아니다. 필드·동시성·감사·snapshot 동기화 계약은 [관리자 API 문서](admin-api/README.md)를 따른다.
데이터 보정은 state/progression/snapshot revision을 함께 올린다. 게임은 다음 서버 동기화나
재로그인에서 반영하며, 이전 로컬 저장과 충돌하면 최신 서버 snapshot으로 복원한다. 프로필
보정은 기존 UserDirectory도 같은 transaction으로 갱신한다.

operator는 OPEN, UPDATE_REQUIRED, SOFT_MAINTENANCE만 변경할 수 있다. 현재 상태가
HARD_MAINTENANCE 또는 READ_ONLY라면 operator가 이를 해제할 수도 없고 admin이 처리해야 한다.
모든 변경은 expectedVersion, requestId, 선택 입력 사유를 검증하고 상태 변경, 감사 이벤트,
멱등 ledger를 하나의 DynamoDB transaction으로 확정한다. 일일 출석 보정은 `admin` 역할만
실행하며, 다음 수령 일차(1~7)와 마지막 한국 날짜의 수령일만 받는다. 수령일은 오늘 이후로 설정할
수 없다. 수정한 다음 수령 가능 보상은 유저가 게임에서 직접 수령하며, 관리자가 보상을 즉시 지급하지
않는다. 게임의 `/economy`와 `/bootstrap`은 매번 출석 행을 읽으므로 별도 snapshot 보정은 필요 없다.

로컬 전체 검증:

선택한 Python 환경에 `Infrastructure/boss-season-domain/requirements-test.txt`를 설치한다. 별도 가상환경은 `PROJECT_S_TEST_PYTHON=/path/to/venv/bin/python`으로 지정할 수 있다.

```sh
bash Infrastructure/tests/verify_admin_portal.sh
```

기존 유저 directory backfill은 먼저 dry-run 결과를 확인한 뒤에만 `--apply`한다.

```sh
python3 Infrastructure/scripts/backfill_user_directory.py \
  --environment dev \
  --profile easy-calendar-dev

python3 Infrastructure/scripts/backfill_user_directory.py \
  --environment dev \
  --profile easy-calendar-dev \
  --rate 5 \
  --apply
```

두 환경의 게임 stack을 먼저 배포한 뒤 공용 관리자 포털을 배포한다. AWS 계정 ID를 매 실행마다
확인하며, WAF는 `us-east-1`, 나머지 리소스는 기본 `ap-northeast-2`에 배포한다.

기존 포털의 화면만 갱신할 때는 게임/Lambda/CloudFormation 리소스를 변경하지 않는 스크립트를
사용한다. 개발 테이블 매핑을 확인하고 스택의 `EnableLiveAdminReadOnly` 설정을 유지한다.
2026-11-20 현재 기존 포털은 라이브 데이터를 조회 전용으로 연결한다. 라이브 수정은 API와 IAM에서
차단되며 라이브 젬 지갑·구매 내역을 표시한다. 전체 관리 기능과 정식 출시 준비 완료를 뜻하지 않는다.

개발 전용 포털의 관리자 API와 화면을 함께 갱신할 때는 다음 명령을 사용한다. 기존 스택의
dev 테이블 ARN과 AWS 계정을 확인하고, 같은 스택의 Lambda 코드·IAM·정적 화면을 갱신한다.

```sh
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
bash Infrastructure/scripts/deploy_dev_admin_portal.sh
```

화면만 갱신할 때:

```sh
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
bash Infrastructure/scripts/deploy_dev_admin_portal_ui.sh
```

```sh
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
PROJECT_S_ADMIN_ARTIFACT_BUCKET=<private-artifact-bucket> \
bash Infrastructure/scripts/deploy_admin_portal.sh
```

2026-10-25 개발 서버의 플레이어 진행도 API와 관리자 JSON 편집 API·웹 배포를 완료했다.
[개발 관리자 유저 목록](https://d36wp6oa3fomki.cloudfront.net/dev/users)에서 사용한다.
게임 API·관리자 API·보스 작업자는 공통 도메인 Layer v4를 사용하며, 관리자 웹은 `dev-only`
설정이다. 새 게임 API의 저장 요청에는 `profile.progressionVersion`이 필요하므로 Unity Editor는
현재 클라이언트 코드로 다시 실행하고, 기존 설치 앱은 새 클라이언트 빌드로 갱신해야 한다.
배포 코드 해시, 실제 편집 원본 조회·권한 검사·무변경 요청 검증과 IAM 시뮬레이션을 확인했다.
CloudFront 캐시 무효화와 실제 로그인 화면 렌더링 검증도 완료했다.

다음 배포 확인은 HTTP GET/OPTIONS만 사용해 포털 설정·정적 자산 해시·인증·CORS를 검사한다.
관리자 Lambda의 실제 JSON 경로와 데이터 검증은 별도 읽기·무변경 호출로 확인한다.

```sh
python3 Infrastructure/tests/verify_admin_deployment.py \
  --portal-url https://d36wp6oa3fomki.cloudfront.net \
  --api-url https://xtmidfpaw4.execute-api.ap-northeast-2.amazonaws.com \
  --build-dir AdminPortal/dist \
  --expected-portal-mode dev-only
```

배포 후 첫 계정은 UI가 아니라 AWS CLI로 만들고 정확히 하나 이상의 group에 넣는다.

```sh
aws cognito-idp admin-create-user \
  --user-pool-id <AdminUserPoolId> \
  --username operator@example.com \
  --user-attributes Name=email,Value=operator@example.com Name=email_verified,Value=true \
  --region ap-northeast-2 \
  --profile easy-calendar-dev

aws cognito-idp admin-add-user-to-group \
  --user-pool-id <AdminUserPoolId> \
  --username operator@example.com \
  --group-name operator \
  --region ap-northeast-2 \
  --profile easy-calendar-dev
```

Hosted UI의 최초 로그인에서 임시 비밀번호 변경과 software TOTP 등록을 완료한다. 브라우저에
관리자 계정 생성, group 변경, 비밀번호 입력 UI는 구현하지 않는다.

`cloudformation/project-s-dev-guest-crud.yml`은 기존 이름을 유지하지만 `EnvironmentName`으로
dev/live에 재사용하는 게임 백엔드 템플릿이다. 명시적 migration은 `SERVER_ONLY_V1` 도입 전의
기존 테스트 계정 호환 경로로만 남아 있다.

## 현재 범위

- Cognito Identity Pool의 비인증 게스트 ID와 내부 `playerId`의 1:1 매핑
- DynamoDB on-demand PlayerState, 서버 측 암호화, operation ledger TTL(30일)
- IAM 서명이 필요한 API Gateway REST API
- `GET /bootstrap`, `GET /profile`
- `POST /tutorial/complete` — 로컬 5웨이브 완료 통보와 멱등 재시도. 기존 클라이언트의 `GET /tutorial`, `POST /tutorial/start`, `/tutorial/checkpoint`도 호환 유지
- `GET /boss-ranking`, `POST /boss-ranking` (현재 `season-01` 최고 보스 피해)
- `POST /profile/migrations/legacy-v1`
- `PUT /profile`
- `GET /economy`, `POST /commands` (legacy command-owned clients), `POST /save-all` (connected-player full snapshot), `POST /daily-login/claim`, `POST /daily-quest/claim-count`
- `requestId` + aggregate별 expected revision 기반의 DynamoDB 트랜잭션 및 재시도 응답 재사용
- 인증된 bootstrap의 first/last login platform과 마지막 client version/build 기록
- 최대 5초 cache를 사용하는 `ServiceControl` 중앙 gate

게스트 역할은 이 API 호출 권한만 갖고 DynamoDB를 직접 읽거나 쓸 수 없다. Unity에는 장기 AWS 키를 넣지 않고 Cognito의 단기 자격 증명으로만 요청을 서명한다.

신규 프로필의 기본 이름은 환경별로 `Player#A000`부터 생성 완료 순서로 배정한다.
`A999` 다음은 `B000`, `Z999` 다음은 `A000`이며, 26,000개마다 이름이 반복되므로
계정 식별은 계속 고유 `playerId`를 사용한다. 기존 계정과 직접 변경한 이름은 보존한다.
PlayerState의 `system#profile-name` / `sequence` 행에 다음 순번을 영속 저장하고,
번호 증가와 프로필·초기 aggregate 생성을 같은 조건부 transaction으로 확정한다.
동시 가입 충돌은 재시도하며 재접속·응답 유실·생성 실패는 번호를 추가 소비하지 않는다.
계정 초기화·탈퇴는 이 환경 공용 순번을 되돌리지 않는다. V2 콘텐츠 baseline의 `Player`는
기존 서버용 기본값으로 유지하며 실제 신규 이름은 서버의 순번 배정이 소유한다.
클라이언트는 새 이름 형식과 bootstrap/snapshot 간 이름 일치를 검사하고,
서버를 순차 배포하는 동안 이전 서버의 `Player`도 허용한다. 새 형식을 허용하는 클라이언트를
먼저 배포한 뒤 서버를 갱신한다. 이전 클라이언트는 신규 이름을 거부하므로 서비스 중인 환경은
최소 빌드 정책으로 해당 클라이언트를 차단한 뒤 서버에서 번호 배정을 시작한다.
로컬 DynamoDB 회귀는 `tests/test_profile_names.py`에서 실행한다.

2026-11-08 dev 서버에 순차 이름 배정을 반영했다. 배포 중인 템플릿에서 게임 Lambda의
이름 생성 코드만 변경했고 기존 domain v21·country v1 레이어와 서비스 설정을 보존했다.
배포본과 실제 레이어를 사용한 28개 검사 및 실제 API의 `Player#A000`, `Player#A001`
배정·재접속·기존 이름 보존 검증이 통과했다. 검증용 신규 계정 두 개가 번호를 사용했으며
순번을 수동으로 되돌리지 않았다. [배포·검증 기록](../Docs/Reports/ProfileNames-2026-11-08/Deployment.json).
실제 API 재검증은 `tests/verify_profile_names_api.py`의 `prepare`·`verify` 단계를 사용한다.
이번 작업은 dev 서버 배포이며 앱 빌드는 수행하지 않았다. 기존 설치 앱이 초기 이름을
`Player`로만 검사하는 경우 신규 계정으로 진입하려면 변경된 클라이언트 빌드가 필요하다.

2026-11-02 dev 서버에 튜토리얼 v1을 배포했다. 새 계정에만 `tutorialEligibleVersion=1`을 영속 발급하며 이전 계정은 면제한다. `tutorialComplete`는 전용 완료 API가 소유하고 일반 snapshot 저장으로 위조·철회할 수 없다. [배포 및 실제 API 검증 기록](../Docs/Reports/FirstEntryTutorialDeployment-2026-11-02.md).

2026-11-08 저장 정책 변경: 현재 클라이언트는 bootstrap의 대상·완료 여부로 진입하고, 중간 진행은 메모리에만 유지한다. 중도 종료하면 다음 접속에서 1웨이브부터 다시 시작한다. 끝까지 플레이한 뒤 `POST /tutorial/complete`에 `{ "requestId": "UUID", "tutorialId": "first-battle", "contentVersion": 1 }`만 전송한다. 시작·체크포인트 요청이나 사전 run/revision이 필요하지 않으며 선택·레벨·EXP를 보내지 않는다. 서버는 완료 플래그·완료 메타데이터·요청 영수증을 원자적으로 저장하고 기존 미완료 run도 완료 처리한다. 같은 요청의 응답 유실과 다른 기기의 완료 재전송은 성공으로 처리한다. 기존 payload 형식도 지원하므로 서버 변경을 새 클라이언트보다 먼저 배포한다. [변경·검증 기록](../Docs/Reports/TutorialLocalCompletion-2026-11-08.md).

### 보스 시즌 랭킹

게임의 `GET /boss-ranking`은 현재 시즌 상위 50명과 본인 기록·순위를 반환한다. 표시되는
닉네임, 언어, 프로필 아이콘은 최신 PlayerState 프로필을 읽고, 점수는 해당 시즌 최고 기록을 쓴다.
`POST /boss-ranking`은 서명된 게스트 ID로 플레이어를 확인하고 `seasonId`, `score`, `requestId`를
받는다. 동일 요청은 멱등 처리하며, 이전 최고 점수보다 높은 점수만 순위를 바꾼다. 플레이어별 기록과
정렬된 시즌 행을 한 DynamoDB transaction에서 갱신한다. Unity는 응답을 받기 전의 제출을 로컬
outbox에 보존하고 다음 보스 화면에서 재시도한다. 시즌 식별자는 서버에서 `season-01`만 허용한다.

관리자 API의 `GET /v1/environments/{dev|live}/boss-ranking?seasonId=season-01`과
`GET/PUT/DELETE /v1/environments/{dev|live}/boss-ranking/season-01/players/{playerId}`는
동일한 PlayerState를 읽고 관리한다. `admin`만 선택 입력 사유와 expectedVersion·requestId로
점수를 수정하거나 해당 시즌 랭킹에서 유저를 제외할 수 있다. 제외 시 유저 계정은 유지되고 게임의
재제출은 거부된다. 점수 PUT은 제외 기록을 복구한다. 모든 변경은 감사 로그와 멱등 ledger를 함께
확정한다.

현재 보스 전투 피해는 클라이언트가 계산해 서버에 보고한다. 서버는 시즌, 게스트 인증, 양의 정수,
점수 상한, 중복 요청, 제외 상태를 검사하지만 전투 피해 자체를 재현하지 않는다. 실제 랭킹 보상
지급 전에 서버 검증 또는 부정 점수 검토 절차가 필요하다.

Unity는 모든 요청에 `X-ProjectS-Client-Platform`, `X-ProjectS-Client-Version`,
`X-ProjectS-Client-Build`, `X-ProjectS-Environment`를 서명해 보낸다. `/bootstrap`은 이 값을 접속 metadata로 기록하고
public `serviceControl` projection을 반환한다. header가 없거나 형식이 잘못된 클라이언트는
minimum build 정책이 활성화된 동안 `UPDATE_REQUIRED`로 fail closed 된다. 이 값은 클라이언트
자기 보고 값이므로 인증이나 결제 권한의 근거로 사용하지 않는다.

앱 버전은 `Major.Minor.Patch` 릴리스 버전을 사용하며 개발 시작 버전은 `0.1.0`이다.
Major는 호환성이 달라지는 대규모 개편, Minor는 새 콘텐츠·기능, Patch는 오류 수정에 올린다.
Major를 올리면 Minor·Patch를, Minor를 올리면 Patch를 0으로 초기화한다.
Player build 직전 `ProjectSBuildIdentityProcessor`는 `PlayerSettings.bundleVersion`을
유지하고, build number만 2020-01-01 이후 UTC 초로 자동 생성한다. 같은 릴리스 버전으로
여러 번 빌드할 수 있으며 iOS/Android build 설정과 서명 header에는 같은 build number를 반영한다.
CI에서는 `PROJECTS_APP_VERSION`, `PROJECTS_BUILD_NUMBER`, `PROJECTS_ENVIRONMENT`로 값을
고정할 수 있다. 앱 버전 override가 없으면 저장된 릴리스 버전을 사용하고, 숫자 세 요소 형식이
아닌 버전은 빌드 전에 거부한다. 환경 header가 접속한 stack의 `EnvironmentName`과 다르면
서버는 fail closed 한다.

기존 날짜 버전(`2026.10.25` 등)에서 `0.1.0`으로 전환할 때는 배포 전에 운영 도구의
플랫폼별 `minimumClientBuilds.minimumVersion`과 `minimumBuild`를 새 릴리스 기준으로
함께 조정해야 한다. 서버는 버전 숫자 세 요소를 먼저 비교하고 같은 버전일 때만 build를
비교하므로, 날짜 최소 버전이 남아 있으면 새 앱의 build가 높아도 `UPDATE_REQUIRED`가 된다.
버전이 낮아지는 전환에서는 같은 정책으로 기존 날짜 버전 앱을 차단할 수 없으므로,
기존 배포 앱이 있다면 별도의 이전 앱 지원 종료 정책도 검토한다. 보스 시즌의
`minimumClientBuild`는 기존과 같은 증가 build 번호를 계속 사용한다.
새 환경의 `seed_service_control.sh`는 dev 최소 버전을 `0.1.0`, live는 첫 정식 버전인
`1.0.0`으로 생성한다. 이미 존재하는 정책은 이 스크립트가 덮어쓰지 않으므로 운영 도구에서
별도로 확인·이전해야 한다.

Unity transport는 연결 실패, timeout, HTTP 408/425/429/5xx만 최대 2회 exponential
backoff로 재시도한다. 426을 포함한 영구적인 4xx는 재시도하지 않는다. Cognito의 일반
400 응답은 저장된 guest identity를 삭제하지 않으며, 명시적인
`ResourceNotFoundException`일 때만 identity를 다시 발급한다.

`HARD_MAINTENANCE`, `READ_ONLY`, `SOFT_MAINTENANCE`, minimum build, `OPEN` 순서로
접근 상태를 판정한다. SOFT grace 동안에는 `CompleteStage`, `ClaimStageReward`,
`AbandonStageRun`과 `StageEnded` 전체 snapshot 저장을 허용한다. Unity startup은
`ALLOWED`가 아니면 `/economy`를 읽지 않고 Main 진입을 차단하며, 실행 중 거절을 받으면
command outbox를 무한 재시도하지 않는다.

`DELETE /profile`은 제거했다. 전체 계정 초기화는 아래 전용 API로만 수행한다.

## 인게임 전체 계정 초기화

`POST /account-reset`은 AWS IAM으로 인증된 현재 Cognito guest와 연결된 player만 초기화한다.
요청은 `{ "requestId": "UUID", "playerId": "UUID" }`이며, 응답의 같은 두 ID와
`completed: true`를 확인할 때까지 같은 요청을 반복한다. 각 호출은 제한된 페이지를
삭제하므로 Lambda 종료나 연결 중단 뒤에도 이어서 처리할 수 있다.

처음 요청에서 identity 매핑을 끊고 이전 identity/player의 영구 폐기 표식을 원자적으로
기록한다. 게임 API의 진행 중인 저장과 보스 정산 작업자도 이 표식을 검사한다.
플레이어 데이터, 재화·진행도·인벤토리, 명령 및 저장 이력, 우편, 보스 개인 기록과
랭킹 인덱스, 사용자 디렉터리를 삭제한다. 재시도 영수증과 폐기 표식, 공유 시즌 정산의
과거 감사 기록은 이전 계정의 복원 방지와 정산 일관성을 위해 유지한다. Cognito 서비스의
identity 레코드 자체를 삭제하는 API는 호출하지 않으며, 해당 identity의 게임 API 접근을
영구 차단한다. 재접속에서는 새 guest identity와 새 playerId를 발급한다.

Unity는 `Main`에 있던 `ConfirmUI`를 복제한 두 팝업을 로비·전투 설정의 초기화 버튼과
연결한다. 확인 → 기존 공통 로딩 → 완료/재접속 안내 → 확인 → `BackendStartup` 순서다.
서버 완료를 디스크 journal에 기록한 뒤 현재 player 캐시·대기 저장과 로컬 PlayerPrefs를
삭제한다. 실패하면 게임 저장을 중지한 채 같은 요청으로 재시도하고, 앱 재실행에서도
이 journal을 일반 bootstrap/outbox 복구보다 먼저 처리한다.

배포는 `scripts/deploy_game_environment.sh`로 **공통 도메인 Layer, 게임 API, 보스 정산
작업자를 함께 갱신**한다. 기존 환경은 정산 작업자 갱신 및 구버전 실행 종료 대기 후
게임 API를 갱신해 삭제한 우편·개인 결과가 다시 생성되지 않도록 한다.
bootstrap의 `capabilities.accountReset: true`가 없는 구버전
서버에서는 Unity 초기화 버튼이 비활성화된다. 배포 후에는 폐기 가능한 dev 계정으로
초기화 전후 identity/playerId 변경과 서버 기본값 복원을 확인한다. 이 기능의 단위 테스트는
실제 AWS 계정을 삭제하지 않고 moto 및 임시 로컬 저장소를 사용한다.

## 신규 guest 서버 baseline

새 Cognito identity의 첫 `/bootstrap`은 `storageMode: "SERVER_ONLY_V1"` PlayerState와 Profile, Wallet, Resource, Hero, Skill, Stage, Box, Rune aggregate를 하나의 DynamoDB transaction으로 만든다. `/bootstrap.economySnapshot`과 다음 `/economy` 응답은 그 aggregate를 모두 version 1로 돌려준다. 기존 `SERVER_ONLY_V1` 계정에서 aggregate row가 누락된 경우에는 기존 row를 덮어쓰지 않는 conditional write로 서버 기본값을 자동 복구한다.

- 기본값은 서버 콘텐츠와 서버 정책에서만 계산한다. 기존 iOS/Android 기기 JSON을 읽거나 비교하거나 import하지 않는다.
- `NewPlayerBaselineV2`는 V1의 시작 진행 상태를 유지하면서 신규 계정에 에너지 30/30과 일일 던전 키 1개를 지급한다. PlayerState의 `newPlayerBaselineVersion: 2`로 기록하며, 기존 계정의 누락 aggregate 복구는 중립 기본값을 유지한다.
- Unity는 `/bootstrap` 뒤 `/economy`를 읽고, Profile과 여섯 경제 aggregate가 모두 있는지 검증한다. 새로 생성된 player는 V2의 Suri/skill/stage/box/rune/wallet/resource 값까지 검증하며, 불완전하거나 다른 baseline은 startup gate가 Main 진입 전에 실패 처리한다.
- 서버 연결 세션의 gameplay 변경은 런타임 Manager cache에서 처리한다. 앱 진입 때 도메인 데이터는 한 번만 읽고, 이후 UI 재로드는 현재 메모리 cache를 유지한다. `SERVER_ONLY_V1`은 시작 snapshot을 Manager에 적용하고 player JSON을 읽거나 쓰지 않는다.
- 아이템 구매와 스테이지 종료에서 Unity가 `POST /save-all`을 호출한다. 이 API는 전체 snapshot과 profile/aggregate projection을 DynamoDB transaction 하나로 저장하며, 지정하지 않은 이벤트의 변경은 런타임 cache에 남는다. `SERVER_ONLY_V1`의 `/commands`와 profile PUT/migration route는 차단되고, 다른 legacy 계정은 full snapshot 저장을 시작한 뒤 해당 쓰기 경로가 차단된다.
- 기존 profile/economy migration 경로는 서버 기본값을 덮어쓰지 않는다. `SERVER_ONLY_V1`은 이 쓰기를 거부하고, 다른 legacy 계정도 전체 snapshot 저장을 시작한 뒤에는 기존 쓰기 경로를 차단한다.

## Legacy UserProfile 이관

`POST /profile/migrations/legacy-v1`은 임의 JSON snapshot 업로드가 아니다. 아래 projection만 한 번 받는다.

```json
{
  "requestId": "stable-command-id",
  "expectedVersion": 1,
  "profile": {
    "displayName": "Player",
    "equippedProfileIconId": "0"
  }
}
```

- `SERVER_ONLY_V1` 이전의 legacy server profile이 비어 있고 `profileMigrationVersion`이 없을 때만 적용한다.
- 적용 시 상태 version을 1 증가시키고 `profileMigrationVersion: "legacy-user-profile-v1"`를 남긴다.
- 같은 `requestId`는 저장된 최초 응답을 `replayed: true`로 재반환한다.
- 응답을 받기 전에 앱이 종료되어도 Unity outbox가 같은 requestId로 재시도한다.
- 이미 migration marker가 있으면 새 requestId에도 `migrationStatus: "alreadyMigrated"`로 안전하게 끝난다.
- 기존 서버 profile이 이미 채워져 있지만 marker가 없으면 `SERVER_PROFILE_ALREADY_INITIALIZED`로 거절한다. 로컬 cache가 서버 데이터를 덮어쓰지 않는다.

`PUT /profile`은 migration이 끝난 상태에서만 허용한다. 모든 쓰기는 `expectedVersion`을 검사하며, 오래된 상태는 `409 STATE_REVISION_CONFLICT`를 돌려준다. 상태 변경과 operation ledger 기록은 한 DynamoDB transaction으로 확정된다. 다만 `legacy-wallet-v1` marker가 생긴 계정은 이 route로 닉네임을 바꾸지 못하고 `RenameProfile` command를 사용해야 한다.

## Wallet/Resource/Hero/Rune/Skill/Stage/Box 명시적 이관과 공통 Command

`GET /economy`는 `PROFILE`, `WALLET`, `RESOURCE_STATE`, `HERO_STATE`, `RUNE_STATE`, `SKILL_STATE`, `STAGE_STATE`, active `STAGE_RUN`, 실제 `RUNE#{ownedRuneId}`를 반환한다. 저장된 전체 snapshot이 있는 player는 `/economy`와 다음 `/bootstrap`에서 그 snapshot을 반환한다. `RESOURCE_STATE`는 key/energy와 서버 기준 회복 시각을 갖는다. 룬의 1,000-slot local JSON 배열은 서버 저장 형식이 아니다.

### 연결 세션의 전체 snapshot 저장

이 route는 현재 **개발 환경 전용 호환 경계**다. 라이브 서버는 클라이언트가 작성한 재화·보상 값을 신뢰할 수 없어 `CLIENT_SNAPSHOT_WRITE_DISABLED`(403)으로 거절한다. Unity 라이브 빌드도 명령 전환 완료 전까지 빌드 단계에서 차단한다. 전환 작업과 출시 기준은 `Docs/StoreEconomyReleaseReadiness.md`를 참고한다.

`POST /save-all`은 일반 gameplay 변경의 전체 런타임 상태를 저장하는 write 경계다. 출석 수령은 아래의 별도 서버 트랜잭션을 사용한다. 클라이언트는 저장 이벤트에서 현재 cache 전체와 `expectedSnapshotVersion`을 보낸다.

```json
{
  "requestId": "uuid-v4",
  "trigger": "ItemPurchased",
  "expectedSnapshotVersion": 0,
  "snapshot": {
    "profileState": { "profile": { "displayName": "Player" } },
    "wallet": {}, "resources": {}, "heroes": {}, "skills": {},
    "stages": {}, "box": {}, "runes": {}, "runeInstances": [],
    "dailyDeals": null
  }
}
```

`trigger`는 현재 `ItemPurchased`, `StageEnded`, `ExplicitlyConfigured`를 받는다. 서버는 request ID 멱등 처리, 예상 snapshot version 검사, 상태/aggregate revision 검사와 전체 snapshot 및 aggregate 갱신을 한 transaction에서 수행한다. 성공 응답의 `snapshot`은 서버가 정리한 저장 결과다. `/economy`는 이후 저장된 snapshot을 bootstrap과 재접속 시 복원한다.

### 일일 출석 보상

`GET /bootstrap`과 `GET /economy`의 `dailyLogin`은 다음 미수령 일차, 마지막 수령일, 한국 날짜, 수령 가능 여부를 반환한다. 서버는 UTC에 9시간을 더한 한국 날짜를 기준으로 하루 한 번만 지급한다. 접속하지 않은 날은 일차가 진행되지 않으며, 7일차 수령 다음 한국 날짜에 1일차를 다시 받을 수 있다.

현재 출석 기록은 내부 `playerId` 아래에 저장되고 Cognito 게스트 Identity ID 매핑으로 조회한다. 따라서 같은 게스트 ID를 유지하는 설치에서만 기록이 이어진다. Apple/Google 계정 연동과 기기 간 동기화는 아직 제공하지 않는다. 향후 계정 연동에서는 인증된 ID를 기존 `playerId`에 연결하고, Unity의 `IAwsCredentialProvider` 구현을 교체하면 출석 지급 API와 보상 기록을 그대로 사용할 수 있다. 이미 다른 `playerId`에 묶인 계정으로 로그인할 때의 병합 규칙은 그때 정의해야 한다.

Unity는 수령 직전 런타임 변경을 `/save-all`로 저장한 뒤 `POST /daily-login/claim`에 `requestId`와 `expectedSnapshotVersion`만 보낸다. 서버가 보상 종류와 수량을 결정한다. 출석 row, 해당 Wallet/Resource/Hero aggregate, 전체 snapshot revision, operation ledger를 한 DynamoDB transaction으로 갱신한다. 동일 requestId 재시도는 이전 수령 결과를 재사용하고 다른 requestId의 같은 날짜 수령은 `DAILY_LOGIN_ALREADY_CLAIMED`로 거절한다.

### 일일 퀘스트 수령 횟수

퀘스트별 진행도와 수령 여부는 Unity `PlayerPrefs`에 보관한다. 개별 보상 또는 5개 완료 보상을 실제로 받은 뒤에만 `POST /daily-quest/claim-count`를 호출하며, 요청에는 재시도에 재사용할 `requestId`만 포함한다. 서버는 player별 `daily-quest-claim-count` 행의 `claimCount`를 1 증가시키고 operation ledger와 같은 DynamoDB transaction에서 기록한다. 네트워크 실패 시 Unity는 같은 요청 ID를 로컬 outbox에 유지해 재전송하므로 중복 전송으로 횟수가 늘지 않는다.

이 카운터는 클라이언트가 퀘스트 완료를 보고한 횟수이므로 분석용 통계다. 서버가 실제 사냥/스테이지 진행을 검증하거나 보상을 지급하는 권위 데이터로 사용하면 안 된다. 이 route는 dev guest CRUD CloudFormation 템플릿에 추가되어 있다.

| 일차 | 서버 지급 |
| --- | --- |
| 1 | Gold 1,000 |
| 2 | Gem 100 |
| 3 | NormalKey 1 |
| 4 | EpicKey 1 |
| 5 | Gold 3,000 |
| 6 | Gem 300 |
| 7 | Funky (`hero_enerzen`) EXP 50 |

legacy command-owned 계정은 `POST /commands`를 사용한다. `SERVER_ONLY_V1` gameplay 동작은 이 route를 호출하지 않는다.

```json
{
  "requestId": "stable-command-id",
  "command": "SellRune",
  "clientAttempt": 1,
  "expectedProfileVersion": 0,
  "expectedWalletVersion": 4,
  "expectedHeroVersion": 2,
  "expectedRuneVersion": 9,
  "expectedSkillVersion": 0,
  "expectedStageVersion": 0,
  "expectedBoxVersion": 0,
  "expectedResourceVersion": 0,
  "payload": { "ownedRuneId": "rune-instance-id" }
}
```

- `MigrateLegacyWalletV1`은 legacy 계정의 gold/gem만 한 번 가져온다. `SERVER_ONLY_V1`의 key·energy는 `RESOURCE_STATE` 서버 기본값을 사용하며 로컬 값을 이식하지 않는다.
- `MigrateLegacyHeroProgressV1`은 Wallet 뒤, Rune 앞에 실행한다. 선택 영웅·heroId·소유·level·exp만 한 번 import하며, 현재 `Docs/BackendContent/content.v1.json`에서 export한 `contentVersion`과 server catalog가 일치해야 한다.
- `BeginLegacyRunesMigrationV1` → `UploadLegacyRunesBatchV1`(최대 25개) → `FinalizeLegacyRunesMigrationV1`이 실제 룬 인스턴스를 이관한다. source fingerprint가 다른 중단 이관은 자동 덮어쓰지 않는다.
- `PurchaseHero`는 gem 차감+소유권 부여, `UpgradeHero`는 gold 차감+exp 소비+level 증가, `SelectHero`는 선택 상태 변경을 각각 server transaction으로 확정한다. 가격·최대 레벨·필요 exp·등급별 gold 비용은 client가 보내지 않는다.
- `RenameProfile`은 profile update와 gem 300 차감, `SellRune`은 inventory rune 삭제와 gold 지급, `EquipRune`/`UnequipRune`은 rune item 위치와 장착 슬롯을 하나의 DynamoDB transaction으로 갱신한다.
- `MigrateLegacySkillsV1`은 현재 Skill catalog 전체의 소유·level·exp만 한 번 가져온다. 그 성공 뒤 `MigrateLegacyStageProgressV1`은 clear와 상자 상태만 import하며, 과거 결과 보상이나 이미 claimed인 상자의 보상을 재지급하지 않는다.
- `RESOURCE_STATE`는 normal/epic/dungeon key와 energy의 독립 revision이며 `/economy`와 authoritative patch에 서버 시각·다음 회복 시각·최대값을 포함한다. `SERVER_ONLY_V1`은 이 값을 local `currency.json`에서 읽거나 쓰지 않는다.
- `StartStageRun`은 서버 Stage catalog·선행 clear·기록 가능 여부를 확인한 뒤 opaque run ID와 서버 시작/최소 완료/만료 시각을 발급한다. `CompleteStage`는 run ID와 health permille, wallet/resource/skill/stage/box revisions를 받아 서버 시각·revision을 검증하고 clear, 상자 해금, `RewardGrant` 결과와 StageClear Box 스킨 해금을 하나의 transaction으로 확정한다. 두 응답 모두 `includesActiveStageRun: true`를 보내며 Complete는 `activeStageRun: null`로 cache의 run을 확정적으로 제거한다.
- `UpgradeBox`는 server `boxContentVersion`의 비용표만 사용해 `WALLET.gold`와 `BOX_STATE.level`을 함께 갱신하고, 만족한 BoxLevel/StageClear 스킨을 해금한다. `SelectBoxSkin`은 해금된 skin만 선택하며 둘 다 `expectedBoxVersion`과 operation ledger를 사용한다.
- `AbandonStageRun`은 포기/홈 복귀 시 stage revision·run ID를 검증하고 active `STAGE_RUN` 삭제와 operation ledger 기록을 한 transaction으로 확정한다. 현재 포기 보상은 없으므로 stage/wallet은 바꾸지 않으며 `includesActiveStageRun: true`, `activeStageRun: null` patch만 반환한다.
- `ClaimStageReward`는 `WALLET`, `RESOURCE_STATE`, `SKILLS`, `STAGES` revision을 함께 확인하고 공통 내부 `RewardGrant`로 Gold/Gem, key/Energe, SkillPiece 보상과 claimed 상태를 한 transaction으로 확정한다. Rune instance 생성이 필요한 보상은 별도 grant 경로 전까지 거절한다.
- 모든 command는 operation ledger에 결과를 남긴다. Unity outbox는 응답을 잃어도 동일 requestId를 재전송한다. 성공 응답은 command가 실제로 확정한 aggregate만 담는 authoritative patch이며, 각 object에는 `includesWallet`/`includesResources` 등 명시적 presence flag가 붙는다. Unity는 JsonUtility가 생략된 object를 빈 instance로 만드는 경우에도 flag가 없는 값을 cache에 적용하지 않으며, 자동 `GET /economy`을 하지 않는다. full read는 앱 초기화, foreground 복귀, `409 STATE_REVISION_CONFLICT`, outbox 복구 직전에만 수행한다.
- 룬 migration upload/sell/equip/unequip은 `includesRuneInstancePatch`와 `runeInstanceUpserts`/`runeInstanceRemovals` delta를 반환한다. 이 방식은 완전한 1,000-slot local inventory를 매 command 뒤 다시 전송하지 않는다.
- 현재 Rune catalog는 24개 content ID와 sellPrice 100을 서버에서 검증하는 dev 고정값이다. 정식 콘텐츠 export가 배포되기 전에는 이 범위를 벗어난 RuneData를 허용하지 않는다.
- Rune migration 및 EquipRune의 영웅 소유·레벨·슬롯 해금은 client snapshot이 아니라 `HERO_STATE`를 읽는다.

## Stage run 보안 경계

- 서버가 시작·최소 완료·만료 시각과 active run을 소유하므로, 클라이언트는 임의 stage ID, 보상, 플레이 시간을 완료 요청에 넣을 수 없다.
- 동일 `requestId`의 완료·상자 수령 재전송은 최초 결과를 재반환하며, stale revision 또는 동시에 같은 상자를 수령한 요청은 한 쪽만 성공한다.
- 현재 `healthPermille`은 클라이언트 보고 값이다. run 시간과 멱등성은 반복 지급을 막는 경계일 뿐, 정식 anti-cheat를 위해서는 서버 전투 판정 또는 attestation이 추가로 필요하다.

## CloudWatch 호출·재시도 관측

Lambda는 모든 API 응답 시 CloudWatch Embedded Metric Format 로그를 한 줄 기록한다. 별도 쓰기 권한이나 별도 telemetry API 호출은 없다.

- namespace: `ProjectS/GuestEconomy`
- `ApiCall`, `EconomyFullSync`, `ApiFailure` dimensions: `Route`, `Method`, `StatusClass`
- `EconomyCommand`, `EconomyCommandReplay`, `EconomyCommandRetry` dimensions: `Command`, `StatusClass`
- metrics: `ApiCall`, `EconomyFullSync`, `EconomyCommand`, `EconomyCommandReplay`, `EconomyCommandRetry`, `ApiFailure`
- 해당 요청과 무관한 0값 지표는 발행하지 않는다. 따라서 command/route/status 조합마다 불필요한 CloudWatch metric series가 생기지 않는다.
- `clientAttempt > 1`인 command request는 `EconomyCommandRetry: 1`로 집계한다. 이 값은 관측 전용이며 transaction 검증이나 보상에는 사용하지 않는다.

CloudWatch Metrics에서 `EconomyFullSync`와 `EconomyCommand`를 같은 기간/command dimension으로 비교하면 command 성공 뒤 불필요한 전체 read가 다시 생기는지 확인할 수 있다. Logs Insights에서는 Lambda log group에서 다음처럼 retry request를 확인한다.

```text
fields @timestamp, Route, Method, Command, StatusClass, clientAttempt, replayed
| filter EconomyCommand = 1 and clientAttempt > 1
| sort @timestamp desc
| limit 100
```

## Unity 연결 범위

`UserProfileManager`는 `user_profile.json`을 전체 cache로 계속 유지하되, 현재 서버가 소유하는 projection만 write-through 한다.

- 서버 소유 후보: `uid`(서버 playerId), `userName`, `equippedProfileIconId`
- 아직 로컬 전용: level, exp, highestCombatPower, unlockedProfileIconIds
- `RemotePlayerCommandOutbox`에는 서버 확인 전인 Profile 명령 하나와 원래 requestId가 PlayerPrefs에 보관된다.

기존 Profile write-through는 `Enable User Profile Remote Ownership For Internal Testers`가 켜진 Editor/Development Build에서만 동작한다. Wallet/Rune 검증은 별도 `Enable Wallet And Rune Remote Ownership For Internal Testers` flag가 켜진 경우에만 시작되며, 이 flag가 켜지면 standalone profile PUT 대신 `RenameProfile`을 사용한다. Hero UI command는 `Enable Hero Progress Remote Ownership For Internal Testers`를 추가로 켰을 때만 수행된다. Skill, Stage, Box도 각각의 내부 테스터 flag가 켜지고 선행 migration이 끝났을 때만 서버 소유로 전환된다. Box flag에서는 강화·스킨 선택 모두 서버 성공 전의 로컬 gold/level/skin mutation과 JSON save를 막는다. 기본값은 모두 `false`다.

## 배포 및 검증

보스 시즌의 종료일 관리·자동 전환·랭킹 보상 정산은 [보스 시즌 구현·배포 안내](../Docs/BossSeasonImplementation.md)를 따른다. 게임 배포 스크립트는 공통 도메인 Layer와 정산 작업자도 함께 배포하며, 최초 시즌 시드와 관리자 자동화 활성화는 별도로 수행한다.

각 환경은 같은 스크립트로 control-plane, 최초 ServiceControl 행, 게임 백엔드 순서로 배포한다.
현재 dev는 기존 데이터를 그대로 유지하며, live 최초 생성은 기존 stack이나 보존된 live PlayerState
table이 없을 때만 진행한다. 모든 배포와 seed는 현재 AWS 계정 ID가 지정한 값과 일치하는지 확인한다.

기존 스택의 결제·공개 기능 플래그는 일반 배포 시 값을 전달하지 않아 기존 값을 유지한다.
플래그 값을 의도적으로 바꾸려면 해당 `PROJECT_S_*` 값을 명시하고
`PROJECT_S_ALLOW_CAPABILITY_CHANGES=true`, `PROJECT_S_CAPABILITY_CHANGE_REASON=<사유>`를 함께
설정한다. 기존 값, 변경값과 사유는 표준 오류에 출력되므로 배포 기록에 보관한다. 기존 파라미터를
읽을 수 없거나 값이 유효하지 않으면 변경 전에 종료한다. DEV 관리자 API 배포의 LIVE 운영 기능
플래그에도 같은 규칙이 적용된다. 최초 게임 스택의 이 플래그들은 템플릿의 `false` 기본값을 사용한다.
이 보호는 해당 스크립트를 통하지 않는 콘솔·다른 배포 도구의 변경을 막지는 않는다.

```sh
PROJECT_S_ENVIRONMENT=dev \
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
PROJECT_S_CLOUDFORMATION_BUCKET=<approved-private-artifact-bucket> \
bash Infrastructure/scripts/deploy_game_environment.sh

PROJECT_S_ENVIRONMENT=live \
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
PROJECT_S_CLOUDFORMATION_BUCKET=<approved-private-artifact-bucket> \
bash Infrastructure/scripts/deploy_game_environment.sh
```

기존 live 스택을 갱신할 때에는 먼저 공용 Admin Portal의 라이브 탭에서
`SOFT_MAINTENANCE` grace를 운영하고, 정산을 마친 뒤 `HARD_MAINTENANCE`로 바꾼다.
배포 스크립트는 현재 mode를 일관 읽기로 확인하고 배포된 게임 Lambda의 timeout에 10초를 더해
기다린 후 다시 확인한다. 10초는 현재 코드의 5초 service cache와 여유 5초를 반영한다.
이 대기는 별도의 예약 워커 종료를 보장하지 않으며, 점검 모드 변경과 예약 작업의 경합은 별도로
확인해야 한다. 확인 중 HARD가 아니거나 timeout을 읽지 못하면 종료한다.
게임 stack 업데이트 후 API stage를 명시적으로 다시 게시한다. 배포 뒤 앱과 API를 확인한 다음
관리자 포털에서 서비스를 `OPEN`으로 되돌린다.

CloudFormation 출력의 API endpoint와 Identity Pool ID를 Unity 설정의 해당 환경 profile에
입력한다. 이 값들은 비밀이 아니며, AWS access key나 Lambda 권한을 클라이언트에 넣지 않는다.

배포된 API의 실제 게스트 경로는 다음 재현 가능한 검증 스크립트로 확인한다.

```sh
PROJECT_S_AWS_PROFILE=easy-calendar-dev \
bash Infrastructure/tests/verify_server_default_bootstrap.sh

PROJECT_S_AWS_PROFILE=easy-calendar-dev \
bash Infrastructure/tests/verify_box_state_commands.sh

PROJECT_S_AWS_PROFILE=easy-calendar-dev \
bash Infrastructure/tests/verify_daily_login_claim.sh
```

이 스크립트는 매 실행마다 새 Cognito 익명 ID를 발급한다. 기존 플레이어 데이터는 읽거나 변경하지 않으며, 생성된 dev 테스트 레코드는 감사와 DynamoDB 확인을 위해 남긴다. 서버 baseline의 원자 생성, macOS → iOS → Android platform 기록, `/economy`의 완전한 기본 aggregate, 그리고 legacy profile/wallet payload가 신규 계정을 덮어쓰지 못하는지를 검증한다.
출석 검증 스크립트는 별도의 새 dev 게스트에서 `/save-all` 후 1일차 골드 1,000 지급, 동일 요청 재시도, 같은 날 중복 수령 거절, 재접속 시 잔액 보존을 확인한다.

배포 전 로컬 ServiceControl 정책 검증은 다음 명령으로 실행한다.

```sh
python3 Infrastructure/tests/test_service_control_policy.py
```

배포 후 기존 게스트와 격리된 새 dev 게스트로 아래를 확인한다.

1. 첫 `/bootstrap`이 `storageMode: "SERVER_ONLY_V1"`, version 1 기본 profile, 첫 로그인 플랫폼을 반환한다.
2. 첫 `/economy`가 Wallet/Resource/Hero/Rune/Skill/Stage/Box aggregate를 모두 version 1로 반환한다.
3. 같은 guest의 iOS/Android bootstrap이 같은 playerId를 유지하고 first/last login platform을 올바르게 갱신한다.
4. 임의의 legacy profile/wallet migration payload가 `alreadyMigrated` no-op으로 끝나며 기본 이름과 zero currency를 바꾸지 못한다.
5. `UpgradeBox` 재전송은 gold를 한 번만 차감하고 같은 Box patch를 반환하며, stale `expectedBoxVersion`은 `409 STATE_REVISION_CONFLICT`로 거절된다.
6. 마지막 `/economy`가 최초 baseline 또는 검증 command가 확정한 Box state를 계속 반환한다.

Google/Apple 연동, 상점 뽑기, 일일 특가, 관리자 권한은 이 템플릿 범위에 포함하지 않는다. key/energy 상태와 stage 보상 지급은 포함하지만, key 소비·상점 지급 같은 후속 source command는 다음 범위다. Skill 강화와 Hero EXP grant도 다음 서버 command 범위다.
