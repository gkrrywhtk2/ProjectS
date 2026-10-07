# ProjectS 관리자 포털 개발 기획서

## 0. 문서 목적과 구현 규칙

이 문서는 ProjectS 운영자용 별도 웹사이트와 그 백엔드를 구현하기 위한 확정 명세다. 사람이 읽기 좋은 제안서가 아니라, 구현 AI가 추가 질문 없이 작업을 분해하고 검증할 수 있도록 작성한다.

이 문서에서 다음 단어는 강제 규칙이다.

- MUST: 구현 시 반드시 지켜야 한다.
- MUST NOT: 구현하면 안 된다.
- MVP: 첫 배포에 포함해야 하는 범위다.
- 후속 단계: MVP에 넣지 않는다.

### 2026-10-07 후속 구현 승인

이 문서의 읽기 전용 PlayerState 규칙은 최초 MVP 범위에 대한 것이다. 이후 유저 요청으로
`admin` 역할의 일일 출석 상태 보정 기능을 추가했다. `daily-login` 행의 `nextDay`와
`lastClaimDayKey`만 서버에서 검증해 조건부 트랜잭션으로 변경하고, 관리자 감사 로그와 멱등
기록을 같은 트랜잭션에 남긴다. 아래의 PlayerState 쓰기 금지 문구는 이 명령에 한해 예외다.
Wallet/Resource/Hero 보상 지급과 임의 PlayerState 편집은 여전히 범위 밖이다.

현재 게임 백엔드는 Cognito Identity Pool의 익명 guest 자격 증명과 AWS IAM 서명을 사용한다. 관리자 포털은 이 인증 체계, API Gateway, Lambda 경로를 재사용하지 않는다. 관리자 포털은 별도 웹사이트, 별도 Cognito User Pool 로그인, 별도 Admin API를 사용한다.

## 1. 목표와 비목표

### 1.1 MVP 목표

MVP는 다음 운영 작업을 안전하게 수행해야 한다.

1. 운영자가 별도 로그인으로 관리자 사이트에 접속한다.
2. 운영자 권한에 따라 유저 목록, 유저 상세 상태, 접속 플랫폼과 앱 버전을 조회한다.
3. 운영자가 ServiceControl을 변경해 게임 신규 진입, 강제 업데이트, 점검, 읽기 전용을 제어한다.
4. 모든 운영 변경은 사유, 수행자, 시각, 이전 값, 이후 값을 감사 로그에 남긴다.
5. 게임 클라이언트가 관리자 사이트를 우회하거나 직접 DynamoDB를 호출해 운영 제어를 변경할 수 없다.

### 1.2 MVP 비목표

아래 항목은 화면 버튼만 만들어 두거나 숨겨서도 안 된다. 후속 단계의 별도 작업으로 둔다.

- 아이템, 재화, 룬을 유저에게 지급
- 밴, 기간 정지, 채팅 제재
- 유저 데이터 직접 수정 또는 DynamoDB 콘솔식 편집
- 이메일, 닉네임 부분 검색, 전문 검색
- 결제, 환불, CS 티켓, 공지 발송
- 모든 게임 command의 장기 이벤트 분석
- 운영자가 Cognito guest identity나 토큰 원문을 조회하는 기능

향후 아이템 지급과 밴은 이 문서의 권한, 감사, idempotency 규칙을 재사용하되 별도 command와 별도 승인 기준으로 구현한다.

## 2. 현재 백엔드 사실과 설계 전제

현재 dev 게임 백엔드는 다음 상태다.

- 기존 PlayerState DynamoDB 테이블 이름은 project-s-<environment>-player-state다.
- 플레이어 aggregate는 pk = player#<playerId> 아래에 저장된다.
- state, wallet, resource-state, hero-state, skill-state, stage-state, stage-run, box-state, rune-state와 rune#<ownedRuneId> 행이 존재한다.
- GET /economy는 Profile, Wallet, RESOURCE_STATE, Hero, Rune, Skill, Stage, Box, active stage run을 서버 snapshot으로 반환한다.
- 신규 guest는 SERVER_ONLY_V1 baseline으로 생성된다. 신규 guest의 로컬 JSON은 서버 상태 원본이 아니다.
- bootstrap은 firstLoginPlatform, firstLoginAt, lastLoginPlatform, lastLoginAt을 기록한다. 허용 플랫폼 값은 macOS, iOS, Android, Unknown이다.
- 현재 게스트 API는 AWS_IAM 인증이며, 관리자 UI가 호출해서는 안 된다.

관리자 API는 게임 API를 다시 호출해 유저 상태를 얻어서는 안 된다. 게임 API는 해당 플레이어의 서명된 guest 자격 증명을 요구하기 때문이다. 관리자 Lambda가 PlayerState 테이블을 읽어, 관리자 전용 projection을 만들어 반환한다.

## 3. 확정 아키텍처

~~~text
운영자 브라우저
  │ HTTPS + OAuth 2.0 Authorization Code + PKCE
  ▼
CloudFront ──> private S3 static AdminPortal SPA
  │ Bearer access token
  ▼
Admin HTTP API (별도 API Gateway HTTP API, JWT authorizer)
  ▼
Admin API Lambda
  ├─ /v1/environments/dev/... → dev PlayerState, UserDirectory, ServiceControl, AdminAudit
  ├─ /v1/environments/live/... → live PlayerState, UserDirectory, ServiceControl, AdminAudit
  ├─ 쓰기: 선택 환경의 ServiceControl, AdminAudit
  └─ 금지: PlayerState 직접 변경

Unity game client
  │ Cognito Identity Pool guest + SigV4
  ▼
기존 Game API / Game Lambda
  ├─ 읽기: ServiceControl
  ├─ 쓰기: PlayerState, UserDirectory
  └─ 관리자 인증 또는 Admin API 접근 불가
~~~

MUST:

- AdminPortal은 별도 정적 웹 프로젝트다. Unity 프로젝트 내부에 웹 화면을 넣지 않는다.
- Admin API는 기존 GuestCrudApi와 별도 API Gateway HTTP API다.
- 관리자 인증은 새 Cognito User Pool을 사용한다. 기존 GuestIdentityPool은 절대 사용하지 않는다.
- AdminPortal과 관리자 Cognito는 공용 ops stack으로 배포한다. UI에 dev/live 환경 탭을 제공하며,
  Admin API는 환경별 고정 DynamoDB mapping을 사용한다. 클라이언트가 테이블 이름을 지정하면 안 된다.
- 브라우저에는 AWS access key, DynamoDB 권한, Lambda invoke 권한, Cognito app client secret을 넣지 않는다.
- S3 버킷은 public access를 차단한다. CloudFront Origin Access Control만 S3 읽기를 허용한다.
- Admin API Lambda의 IAM role에는 PlayerState 테이블의 GetItem, BatchGetItem, Query만 부여한다. PutItem, UpdateItem, DeleteItem, TransactWriteItems를 PlayerState에 부여하면 안 된다.

## 4. 배포 단위와 파일 구조

다음 경로를 새로 만든다. 기존 게임 Lambda의 inline source는 이번 MVP에서 유지하되, Admin API의 전체 구현을 CloudFormation ZipFile 문자열에 넣으면 안 된다.

~~~text
AdminPortal/
  package.json
  vite.config.ts
  src/
    main.tsx
    app/
    auth/
    api/
    pages/
    components/
    types/
  tests/

Infrastructure/
  admin-api/
    src/
      handler.py
      authz.py
      player_reader.py
      service_control.py
      audit.py
      validation.py
    tests/
  cloudformation/
    project-s-admin-control-plane.yml
    project-s-admin-portal.yml
  scripts/
    package_admin_api.sh
    deploy_admin_portal.sh
    deploy_game_environment.sh
  tests/
    verify_admin_portal.sh
~~~

### 4.1 CloudFormation stack 책임

project-s-admin-control-plane.yml:

- ServiceControlTable
- UserDirectoryTable
- AdminAuditTable
- 각 테이블의 name과 ARN export
- 모든 상태 테이블에 DeletionPolicy: Retain, UpdateReplacePolicy: Retain

project-s-admin-portal.yml:

- 공용 ops Admin Cognito User Pool, app client, domain, groups
- Admin HTTP API, JWT authorizer, Admin API Lambda와 IAM role
- dev와 live의 PlayerState, UserDirectory, ServiceControl, AdminAudit table name/ARN parameter
- S3 배포 버킷, CloudFront distribution, OAC
- 최소 WAF rate-limit rule
- CloudWatch log group, Lambda error/5xx alarm, SNS topic

환경별로 재사용하는 project-s-dev-guest-crud.yml:

- ServiceControlTableName, ServiceControlTableArn, UserDirectoryTableName, UserDirectoryTableArn parameter를 추가한다.
- Game Lambda environment에 두 table name을 전달한다.
- Game Lambda role에는 ServiceControlTable GetItem만, UserDirectoryTable GetItem/PutItem/UpdateItem/TransactWriteItems만 부여한다.
- Game Lambda는 AdminAuditTable에 쓰지 않는다.
- PlayerState는 SSE, TTL, PITR를 사용하고 CloudFormation 삭제·교체 시 Retain한다.

### 4.2 배포 순서

1. `deploy_game_environment.sh`로 dev control-plane, ServiceControl seed, game backend를 배포한다.
2. 같은 스크립트로 live stack을 별도 이름으로 만든다. 새 live ServiceControl은 HARD_MAINTENANCE로
   시작해 관리자 준비가 끝날 때까지 게임 접속을 막는다.
3. dev/live stack output을 연결해 공용 ops AdminPortal을 배포한다.
4. ops User Pool에 첫 운영자 계정을 out-of-band로 생성하고 group에 배정한다.
5. AdminPortal에서 dev와 live의 데이터와 ServiceControl을 각각 확인한다.
6. 이후 live game stack 변경은 live를 HARD_MAINTENANCE로 설정한 뒤 실행한다. 배포 스크립트도
   이 mode가 아니면 기존 live stack 변경을 거부하고 API stage를 다시 게시한다.

## 5. 관리자 인증과 권한

### 5.1 Cognito User Pool

관리자 전용 User Pool을 만든다.

- 이름: project-s-ops-admin (두 게임 환경에서 공유)
- self sign-up: 비활성화
- 계정 생성: AWS CLI 또는 운영 전용 bootstrap script의 AdminCreateUser만 허용
- 로그인: 이메일 또는 사전에 정한 관리자 username
- OAuth: Authorization Code grant와 PKCE만 허용
- app client secret: 생성하지 않는다. SPA는 public client다.
- MFA: software TOTP를 ON으로 강제한다. SMS MFA는 사용하지 않는다.
- 비밀번호와 recovery 정책은 Cognito 기본값보다 엄격하게 설정한다.
- access token 만료: 60분 이하
- refresh token 만료: 8시간 이하
- Hosted UI를 초기 로그인 화면으로 사용한다. MVP에서 별도 비밀번호 입력 UI를 구현하지 않는다.

### 5.2 그룹과 권한

| Group | 읽기 | ServiceControl 변경 | 감사 로그 조회 | MVP 밖의 미래 변경 |
| --- | --- | --- | --- | --- |
| viewer | 가능 | 불가 | 가능 | 불가 |
| operator | 가능 | SOFT_MAINTENANCE, UPDATE_REQUIRED, OPEN만 가능 | 가능 | 불가 |
| admin | 가능 | 모든 mode 가능 | 가능 | 후속 action 권한의 상위 역할 |

MUST:

- API Gateway JWT authorizer는 issuer, audience, expiration을 검증한다.
- Lambda도 cognito:groups claim을 다시 검사한다. 화면 버튼 숨김만으로 권한을 판단하면 안 된다.
- HARD_MAINTENANCE와 READ_ONLY는 admin group만 변경할 수 있다.
- ServiceControl 변경에는 10자 이상 사유가 필수다.
- Cognito User Pool 사용자 관리 화면은 MVP에 넣지 않는다. 초기 운영자는 AWS CLI로 생성한다.
- viewer와 operator에게 PlayerState 쓰기 권한이 생기는 API를 만들면 안 된다.

## 6. 데이터 모델

### 6.1 ServiceControlTable

테이블 이름은 project-s-<environment>-service-control로 한다. PK와 SK는 문자열이다.

현재 운영 상태는 아래 단일 행이다.

~~~json
{
  "pk": "SERVICE_CONTROL",
  "sk": "CURRENT",
  "version": 1,
  "mode": "OPEN",
  "message": {
    "ko": "",
    "en": ""
  },
  "retryAfterSeconds": 300,
  "minimumClientBuilds": {
    "iOS": {
      "minimumVersion": "1.0.0",
      "minimumBuild": 1,
      "storeUrl": ""
    },
    "Android": {
      "minimumVersion": "1.0.0",
      "minimumBuild": 1,
      "storeUrl": ""
    },
    "macOS": {
      "minimumVersion": "1.0.0",
      "minimumBuild": 1,
      "storeUrl": ""
    }
  },
  "settlementGraceEndsAt": null,
  "updatedAt": 0,
  "updatedBy": "cognito-user-sub",
  "reason": "initial state"
}
~~~

제약:

- mode는 OPEN, UPDATE_REQUIRED, SOFT_MAINTENANCE, HARD_MAINTENANCE, READ_ONLY 중 하나다.
- message.ko와 message.en은 각각 500자 이하의 plain text다. HTML을 저장하거나 렌더링하지 않는다.
- retryAfterSeconds는 30 이상 86400 이하 정수다.
- minimumVersion은 숫자 점 표기 1~3 segment만 허용한다. 예: 1, 1.2, 1.2.3.
- minimumBuild는 0 이상 정수다.
- settlementGraceEndsAt은 SOFT_MAINTENANCE일 때만 미래 Unix seconds 또는 null이다.
- version은 업데이트마다 정확히 1 증가한다.
- updatedBy와 reason은 public game bootstrap 응답에 절대 포함하지 않는다.

### 6.2 UserDirectoryTable

유저 목록과 최근 접속 목록은 PlayerState 전체 Scan으로 만들지 않는다. 별도 UserDirectoryTable을 만든다.

기본 key:

~~~text
PK: playerId
GSI RecentPlayers:
  partition key: recentPartition = PLAYER
  sort key: recentSort = zero-padded-lastLoginAt#playerId
~~~

Directory 행 예시:

~~~json
{
  "playerId": "uuid",
  "recentPartition": "PLAYER",
  "recentSort": "00000001759000000#uuid",
  "displayName": "Player",
  "displayNameNormalized": "player",
  "accountStatus": "ACTIVE",
  "storageMode": "SERVER_ONLY_V1",
  "createdAt": 1759000000,
  "firstLoginAt": 1759000000,
  "firstLoginPlatform": "iOS",
  "lastLoginAt": 1759000100,
  "lastLoginPlatform": "iOS",
  "lastClientVersion": "1.0.0",
  "lastClientBuild": 1,
  "updatedAt": 1759000100
}
~~~

MVP 검색 기능은 exact playerId와 최근 접속 목록만 제공한다. displayNameNormalized는 후속 이름 검색을 위한 저장 값일 뿐, MVP query API에서 닉네임 부분 검색을 구현하지 않는다.

게임 Lambda는 다음 시점에 directory를 upsert한다.

1. 신규 player baseline 생성 직후
2. bootstrap에서 login platform/version/build를 기록한 직후
3. RenameProfile이 성공한 직후

directory는 탐색용 projection이다. PlayerState가 유저 상태의 원본이며, directory 값이 늦어도 게임 권한이나 재화 판단에 사용하면 안 된다.

PlayerState에는 directory가 없는 기존 dev 계정이 있을 수 있다. controlled backfill script가 sk = state 행만 rate-limit하며 읽고 directory를 만든다. 이 스크립트는 운영 중 매 요청마다 Scan하면 안 된다.

### 6.3 AdminAuditTable

테이블 이름은 project-s-<environment>-admin-audit로 한다. 감사 이벤트와 관리자 mutation의 idempotency ledger를 함께 저장한다.

감사 이벤트:

~~~json
{
  "pk": "GLOBAL",
  "sk": "00000001759000000#uuid",
  "gsiActorPk": "ACTOR#cognito-user-sub",
  "gsiActorSk": "00000001759000000#uuid",
  "eventId": "uuid",
  "eventType": "SERVICE_CONTROL_UPDATED",
  "actorSub": "cognito-user-sub",
  "actorUsername": "operator@example.com",
  "requestId": "uuid",
  "target": {
    "type": "SERVICE_CONTROL",
    "id": "CURRENT"
  },
  "reason": "emergency maintenance",
  "before": {
    "version": 3,
    "mode": "OPEN"
  },
  "after": {
    "version": 4,
    "mode": "HARD_MAINTENANCE"
  },
  "createdAt": 1759000000
}
~~~

idempotency ledger:

~~~json
{
  "pk": "OPERATION#cognito-user-sub#request-id",
  "sk": "RESULT",
  "response": {
    "version": 4,
    "mode": "HARD_MAINTENANCE"
  },
  "expiresAt": 1761600000
}
~~~

MUST:

- ServiceControl 갱신, audit event 기록, idempotency ledger 기록은 하나의 DynamoDB transaction으로 처리한다.
- 같은 actor와 requestId의 재전송은 이전 성공 응답을 반환하며 version을 다시 증가시키지 않는다.
- 감사 로그에는 access token, refresh token, Cognito identity ID, AWS credential, 유저 전체 경제 snapshot을 저장하지 않는다.
- audit event는 최소 365일 보존한다. TTL을 사용할 경우 expiresAt은 생성 시점 + 365일 이상이다.

## 7. ServiceControl 기능 계약

### 7.1 mode 동작표

| mode | bootstrap | Main 진입 | GET /economy | 새 StageRun | Complete/Claim/Abandon | 기타 command |
| --- | --- | --- | --- | --- | --- | --- |
| OPEN | 200 + ALLOWED | 허용 | 허용 | 허용 | 허용 | 허용 |
| UPDATE_REQUIRED | 200 + UPDATE_REQUIRED | 차단 | 426 | 차단 | 차단 | 426 |
| SOFT_MAINTENANCE | 200 + MAINTENANCE | 차단 | 503 | 차단 | grace 종료 전만 허용 | 503 |
| HARD_MAINTENANCE | 200 + MAINTENANCE | 차단 | 503 | 차단 | 차단 | 503 |
| READ_ONLY | 200 + READ_ONLY | 차단 | 200, 표시용만 | 차단 | 차단 | 503 |

SOFT_MAINTENANCE에서는 CompleteStage, ClaimStageReward, AbandonStageRun만 settlementGraceEndsAt 전까지 허용한다. 이 유예는 이미 진행 중인 스테이지의 보상 유실을 줄이기 위한 것이다. 유예 종료 후에는 HARD_MAINTENANCE와 같은 command 차단을 적용한다.

UPDATE_REQUIRED은 mode 자체가 아니라 minimumClientBuilds 판정에 의해 발생할 수도 있다. OPEN 상태라도 해당 플랫폼의 앱 버전 또는 build가 최소값보다 낮으면 effective access는 UPDATE_REQUIRED다.

판정 우선순위:

1. HARD_MAINTENANCE
2. READ_ONLY
3. SOFT_MAINTENANCE
4. 플랫폼별 minimumClientBuilds
5. OPEN

### 7.2 Game API 적용 방식

기존 Game Lambda에 service_control.py와 다음 동작을 추가한다.

1. Lambda warm container는 ServiceControl CURRENT를 최대 5초만 메모리에 cache한다.
2. bootstrap은 항상 상태를 읽고 public ServiceControl projection을 200 응답에 포함한다.
3. bootstrap 요청은 X-ProjectS-Client-Platform, X-ProjectS-Client-Version, X-ProjectS-Client-Build header를 검증한다.
4. platform은 기존 macOS, iOS, Android, Unknown 값만 허용한다.
5. client version/build가 없거나 형식이 틀리면 Unknown으로 기록하고, minimum build가 설정된 플랫폼에서 fail closed로 UPDATE_REQUIRED 처리한다.
6. /economy와 /commands는 command 전 중앙 gate를 통과해야 한다.
7. gate 거절은 로컬 JSON fallback을 절대 허용하지 않는다.

bootstrap public 응답에 추가할 예시는 아래와 같다.

~~~json
{
  "serviceControl": {
    "mode": "OPEN",
    "access": "ALLOWED",
    "message": {
      "ko": "",
      "en": ""
    },
    "retryAfterSeconds": 300,
    "storeUrl": "",
    "serverNow": 1759000000
  }
}
~~~

거절 응답:

~~~json
{
  "error": "SERVICE_MAINTENANCE",
  "serviceControl": {
    "mode": "HARD_MAINTENANCE",
    "access": "MAINTENANCE",
    "message": {
      "ko": "점검 중입니다.",
      "en": "Service is under maintenance."
    },
    "retryAfterSeconds": 300,
    "serverNow": 1759000000
  }
}
~~~

오류 code와 HTTP status는 다음으로 고정한다.

| code | status | Unity 처리 |
| --- | --- | --- |
| CLIENT_UPDATE_REQUIRED | 426 | 업데이트 안내와 storeUrl 표시 |
| SERVICE_MAINTENANCE | 503 | 점검 안내와 retry 표시 |
| SERVICE_READ_ONLY | 503 | 읽기 전용 안내, 재시도 금지 |
| SERVICE_CONTROL_UNAVAILABLE | 503 | 서버 상태를 판정할 수 없으므로 fail closed |

Unity는 BackendStartupGate에서 serviceControl.access가 ALLOWED가 아니면 Main을 열지 않는다. 이미 Main에 있는 클라이언트가 command에서 426 또는 503을 받으면 local mutation이나 outbox 재시도를 하지 말고 해당 안내 modal로 전환한다.

### 7.3 ServiceControl Admin API

GET /v1/environments/{environment}/service-control:

- viewer 이상
- dev 또는 live 최신 control 행과 current actor 권한을 반환

PUT /v1/environments/{environment}/service-control:

~~~json
{
  "requestId": "uuid",
  "expectedVersion": 3,
  "mode": "SOFT_MAINTENANCE",
  "message": {
    "ko": "서버 점검 중입니다.",
    "en": "Server maintenance is in progress."
  },
  "retryAfterSeconds": 300,
  "minimumClientBuilds": {
    "iOS": { "minimumVersion": "1.0.0", "minimumBuild": 1, "storeUrl": "" },
    "Android": { "minimumVersion": "1.0.0", "minimumBuild": 1, "storeUrl": "" },
    "macOS": { "minimumVersion": "1.0.0", "minimumBuild": 1, "storeUrl": "" }
  },
  "settlementGraceEndsAt": 1759000300,
  "reason": "Release 1.0.1 deployment"
}
~~~

응답:

~~~json
{
  "serviceControl": {
    "version": 4,
    "mode": "SOFT_MAINTENANCE",
    "message": {
      "ko": "서버 점검 중입니다.",
      "en": "Server maintenance is in progress."
    },
    "retryAfterSeconds": 300,
    "minimumClientBuilds": {},
    "settlementGraceEndsAt": 1759000300,
    "updatedAt": 1759000000
  },
  "replayed": false
}
~~~

PUT 요청은 version mismatch일 때 409 CONTROL_VERSION_CONFLICT를 반환한다. 프런트엔드는 최신 control을 다시 읽고 운영자에게 변경 충돌을 보여준다. 자동 overwrite를 해서는 안 된다.

## 8. Admin API 계약

모든 경로의 실제 base URL은 Admin HTTP API stage URL이다. `/v1/environments/dev` 또는
`/v1/environments/live` prefix를 포함해야 하며, 선택값은 서버의 고정 환경 mapping만 고른다.
프런트엔드는 runtime config의 Admin API URL에서만 base URL을 읽는다.
대시보드·유저 목록·유저 상세·룬 목록 응답의 `dataEnvironment`는 관리 API가 실제 선택한
테이블 환경이다. 화면은 `/dev` 또는 `/live` 경로와 이 값이 일치할 때만 유저 데이터를 표시한다.

### 8.1 공통

- 모든 API는 JSON만 받는다.
- Authorization: Bearer <Cognito access token>이 필수다.
- request body mutation에는 UUID requestId가 필수다.
- pagination cursor는 API가 발급한 opaque base64url 값만 허용한다.
- limit 기본값은 25, 최대값은 50이다.
- API 응답에서 DynamoDB pk, sk, identity mapping, Cognito token, 원시 AWS error를 노출하지 않는다.

### 8.2 MVP endpoint 목록

| Method | Path | 최소 권한 | 목적 |
| --- | --- | --- | --- |
| GET | /v1/environments/{environment}/me | viewer | 선택 환경 기준 권한 조회 |
| GET | /v1/environments/{environment}/dashboard | viewer | ServiceControl 요약, indexed player 수, 최근 유저 10명 |
| GET | /v1/environments/{environment}/service-control | viewer | 선택 환경의 운영 상태 조회 |
| PUT | /v1/environments/{environment}/service-control | operator 또는 admin | 선택 환경의 운영 상태 변경 |
| GET | /v1/environments/{environment}/users | viewer | 선택 환경의 recent UserDirectory 목록 |
| GET | /v1/environments/{environment}/users/{playerId} | viewer | 선택 환경의 유저 서버 상태 상세 |
| GET | /v1/environments/{environment}/users/{playerId}/runes | viewer | 선택 환경 룬 instance page 조회 |
| GET | /v1/environments/{environment}/audit | viewer | 선택 환경 운영 감사 로그 목록 |

### 8.3 유저 목록

GET /v1/environments/{environment}/users?limit=25&cursor=<opaque>

응답:

~~~json
{
  "dataEnvironment": "dev",
  "items": [
    {
      "playerId": "uuid",
      "displayName": "Player",
      "accountStatus": "ACTIVE",
      "storageMode": "SERVER_ONLY_V1",
      "createdAt": 1759000000,
      "lastLoginAt": 1759000100,
      "lastLoginPlatform": "iOS",
      "lastClientVersion": "1.0.0",
      "lastClientBuild": 1
    }
  ],
  "nextCursor": null,
  "indexedPlayerCount": 123
}
~~~

recent list는 RecentPlayers GSI를 reverse order로 query한다. PlayerState Scan, Cognito Identity Pool ListIdentities, CloudWatch log 검색으로 목록을 만들면 안 된다.

### 8.4 유저 상세

GET /v1/environments/{environment}/users/{playerId}

Admin Lambda는 PlayerState에서 state, wallet, resource-state, hero-state, skill-state, stage-state, stage-run, box-state, rune-state를 consistent read로 조회한다. rune instance 전체는 이 endpoint에 포함하지 않는다.

응답:

~~~json
{
  "dataEnvironment": "dev",
  "player": {
    "playerId": "uuid",
    "displayName": "Player",
    "accountStatus": "ACTIVE",
    "storageMode": "SERVER_ONLY_V1",
    "newPlayerBaselineVersion": 1,
    "createdAt": 1759000000,
    "firstLogin": {
      "platform": "iOS",
      "at": 1759000000
    },
    "lastLogin": {
      "platform": "iOS",
      "clientVersion": "1.0.0",
      "clientBuild": 1,
      "at": 1759000100
    }
  },
  "economy": {
    "wallet": {
      "version": 2,
      "gold": 100,
      "gem": 5
    },
    "resources": {
      "version": 3,
      "normalKey": 1,
      "epicKey": 0,
      "dungeonKey": 0,
      "energy": 20,
      "maxEnergy": 30,
      "nextEnergyRecoveryAt": 1759000400
    },
    "heroes": {},
    "skills": {},
    "stages": {},
    "activeStageRun": null,
    "box": {},
    "runeSummary": {
      "version": 1,
      "totalCount": 10,
      "inventoryStackCount": 9,
      "equippedCount": 1
    }
  }
}
~~~

MUST:

- detail 응답은 game GET /economy와 동등한 public projection 규칙을 재사용하되, admin용 필요한 접속 메타데이터만 추가한다.
- state row 또는 필수 aggregate가 없으면 404 PLAYER_NOT_FOUND 또는 409 PLAYER_STATE_INCOMPLETE를 명확히 구분한다.
- Admin API는 유저 조회만으로 PlayerState, Resource recovery timestamp, version을 갱신하면 안 된다.
- 유저 identity mapping 행은 조회하거나 응답하지 않는다.

### 8.5 룬 목록

GET /v1/environments/{environment}/users/{playerId}/runes?limit=50&cursor=<opaque>

응답은 ownedRuneId, runeDefinitionId, location, equippedHeroId, equippedSlotIndex만 반환한다. limit은 최대 100이다. 1,000개 룬을 한 번에 반환하지 않는다.

### 8.6 감사 로그

GET /v1/environments/{environment}/audit?limit=25&cursor=<opaque>&actorSub=<optional>

MVP는 관리자 mutation 감사 로그만 보인다. 현재 PlayerState operation ledger는 TTL이 있는 게임 command idempotency 용도이므로, 이를 장기 운영 분석 화면으로 사용하지 않는다.

### 8.7 공통 오류

| status | error | 의미 |
| --- | --- | --- |
| 401 | ADMIN_AUTH_REQUIRED | 로그인 또는 token이 없음 |
| 403 | ADMIN_ROLE_REQUIRED | group 권한 부족 |
| 404 | PLAYER_NOT_FOUND | 해당 playerId가 없음 |
| 409 | CONTROL_VERSION_CONFLICT | ServiceControl 최신 version과 다름 |
| 409 | REQUEST_ID_REUSE_MISMATCH | 같은 requestId에 다른 body를 보냄 |
| 422 | INVALID_REQUEST | schema, version, 사유, mode 제약 오류 |
| 429 | RATE_LIMITED | WAF 또는 API rate limit |
| 500 | ADMIN_INTERNAL_ERROR | 서버 내부 오류, 세부 AWS 오류 미노출 |

## 9. AdminPortal UI 명세

### 9.1 기술 선택

- React 18 + TypeScript + Vite
- React Router
- TanStack Query
- Zod로 API 응답과 form validation
- CSS는 기존 게임 UI와 독립적인 간단한 admin design system을 사용한다.
- 테스트는 Vitest와 Playwright를 사용한다.

프런트엔드는 AWS SDK로 DynamoDB나 Lambda를 직접 호출하지 않는다. HTTP fetch wrapper만 Admin API를 호출한다.

### 9.2 route

| Route | 기능 | 권한 |
| --- | --- | --- |
| /login | Cognito Hosted UI redirect 시작 | 비로그인 |
| /auth/callback | PKCE callback 처리 | 비로그인 |
| / | dashboard | viewer |
| /service-control | 운영 상태 조회/변경 | viewer, 변경은 role별 |
| /users | 최근 접속 유저 목록 | viewer |
| /users/:playerId | 유저 상세 | viewer |
| /audit | 감사 로그 | viewer |
| /forbidden | 권한 거부 | 로그인 |

### 9.3 화면 요구 사항

Login:

- 로그인 버튼만 제공한다.
- 자체 회원가입, 비밀번호 재설정, 관리자 초대 UI를 만들지 않는다.
- login callback에서 token validation 실패 시 token을 보관하지 않고 /login으로 되돌린다.

Dashboard:

- 현재 ServiceControl mode와 version을 최상단에 표시한다.
- mode가 OPEN이 아니면 위험 색상 banner를 고정 표시한다.
- indexedPlayerCount와 최근 접속 10명을 표시한다.
- ServiceControl 페이지와 유저 목록으로 이동할 수 있다.

ServiceControl:

- 현재 값과 수정 draft를 명확히 구분한다.
- draft에는 expectedVersion을 포함한다.
- operator는 HARD_MAINTENANCE와 READ_ONLY를 선택할 수 없다.
- HARD_MAINTENANCE와 READ_ONLY는 admin이 mode 문자열을 다시 입력해 확인해야 한다.
- 제출 전 mode, 플랫폼별 최소 version/build, 한국어/영어 메시지, retry, grace 종료 시각, 사유를 client와 server 양쪽에서 검증한다.
- 성공 시 최신 version을 화면 cache에 반영하고 audit 페이지 링크를 표시한다.
- 409 시 form을 자동 재제출하지 않는다.

Users:

- playerId exact input을 제공한다. 입력이 UUID 형식이면 상세 페이지로 이동한다.
- recent list는 cursor pagination을 사용한다.
- 목록에는 유저 상태, 마지막 플랫폼, 마지막 버전/build, 마지막 접속 시각을 표시한다.
- 닉네임 부분 검색 UI를 추가하지 않는다.

User detail:

- Profile, Wallet, RESOURCE_STATE, Hero summary, Skill summary, Stage summary, Box state, rune summary, active run을 section으로 표시한다.
- 모든 값은 읽기 전용이다.
- rune instance는 별도 pagination section에서 불러온다.
- PlayerState raw key, identity ID, token, raw DynamoDB 문서는 표시하지 않는다.

Audit:

- newest first cursor pagination
- actor, action, target, reason, createdAt, before/after 요약을 표시
- before/after에 전체 유저 경제 데이터를 렌더링하지 않는다.

## 10. 보안과 운영 요구 사항

### 10.1 브라우저 및 네트워크

- CloudFront는 HTTPS redirect, HSTS, CSP, X-Content-Type-Options, frame-ancestors none 보안 header를 설정한다.
- S3 Block Public Access는 ON이다.
- Admin API CORS allow origin은 해당 CloudFront admin domain 하나만 허용한다. wildcard를 사용하지 않는다.
- API Gateway JWT authorizer가 있어도 Lambda에서 authorization과 input validation을 한다.
- WAF rate limit은 IP 단위로 적용하되, 정상 운영자가 차단될 때 조정할 수 있도록 alarm과 runbook을 남긴다.
- access token은 memory 또는 sessionStorage에만 보관한다. localStorage에 장기 token을 저장하지 않는다.

### 10.2 IAM

AdminApiFunction role:

- PlayerState: GetItem, BatchGetItem, Query만
- UserDirectory: GetItem, Query만
- ServiceControl: GetItem, PutItem, UpdateItem, TransactWriteItems
- AdminAudit: GetItem, PutItem, Query, TransactWriteItems
- CloudWatch logs 쓰기

Game Lambda role:

- ServiceControl: GetItem만
- UserDirectory: GetItem, PutItem, UpdateItem, TransactWriteItems만
- AdminAudit: 권한 없음

MUST NOT:

- Admin API Lambda에 AdministratorAccess를 부여하지 않는다.
- frontend deployment bucket write 권한을 브라우저에 주지 않는다.
- game guest role에 Admin API execute-api:Invoke 권한을 주지 않는다.
- Admin API의 player detail 읽기 경로에서 PlayerState를 수정하지 않는다.

### 10.3 장애 처리

- ServiceControl read 실패는 게임 API에서 SERVICE_CONTROL_UNAVAILABLE 503으로 fail closed 처리한다.
- Admin API read 실패는 500 ADMIN_INTERNAL_ERROR로 처리하고 CloudWatch structured log에 correlationId를 남긴다.
- Lambda 5xx, API 5xx, throttling, WAF blocked request 급증 알람은 SNS로 전달한다.
- 오류 alarm 하나로 HARD_MAINTENANCE를 자동 전환하지 않는다. 자동화가 필요하면 후속 단계에서 SOFT_MAINTENANCE만 후보로 하며 운영자 승인 조건을 둔다.

## 11. 구현 단계

### Phase A: Control plane과 game gate

1. control-plane CloudFormation과 table을 만든다.
2. ServiceControl CURRENT의 OPEN 초기 행을 seed한다.
3. 기존 game stack에 table parameter, IAM, environment을 추가한다.
4. Game Lambda에 control read, 5초 cache, mode/version gate를 구현한다.
5. Unity bootstrap DTO에 serviceControl, client version/build header를 추가한다.
6. Unity BackendStartupGate에 update/maintenance/read-only UI state를 추가한다.
7. OPEN, UPDATE_REQUIRED, SOFT_MAINTENANCE, HARD_MAINTENANCE, READ_ONLY gate matrix를 integration test로 검증한다.

### Phase B: UserDirectory와 Admin API

1. 신규 baseline, bootstrap, RenameProfile 뒤 directory upsert를 구현한다.
2. controlled backfill script와 dry-run mode를 구현한다.
3. Admin User Pool, groups, JWT authorizer, AdminApiFunction을 배포한다.
4. read endpoint와 ServiceControl mutation endpoint를 구현한다.
5. control update와 audit/idempotency transaction을 구현한다.
6. player read role이 PlayerState에 write할 수 없는 IAM test를 추가한다.

### Phase C: AdminPortal MVP

1. Vite React app과 runtime config loading을 만든다.
2. Hosted UI PKCE login/callback/logout을 구현한다.
3. dashboard, service control, users, user detail, audit route를 구현한다.
4. 역할에 맞는 navigation 및 disabled state를 구현한다. 단, 권한 enforcement는 API가 최종 책임진다.
5. API error, timeout, 401, 403, 409 화면 상태를 구현한다.

### Phase D: 검증과 배포

1. unit, integration, e2e, IAM policy 검증을 실행한다.
2. 새 격리 Cognito guest로 Unity와 Admin API를 함께 검증한다.
3. 공용 ops CloudFront URL에서 MFA 로그인과 dev/live tab scope를 확인한다.
4. live 최초 배포는 HARD_MAINTENANCE에서 시작한다. 실제 클라이언트 오픈 전 live ServiceControl과
   운영자 MFA, endpoint/Identity Pool 설정을 확인한다. 기존 live 갱신은 점검 모드 확인 뒤 배포한다.

## 12. 필수 테스트와 완료 기준

### 12.1 backend unit test

- semantic version/build 비교
- mode 우선순위
- SOFT_MAINTENANCE grace command allowlist
- ServiceControl schema validation
- optimistic version conflict
- 같은 requestId replay
- 같은 requestId 다른 payload 거절
- public projection에서 reason/updatedBy 제거
- PlayerState detail projection이 raw DynamoDB key를 노출하지 않음

### 12.2 backend integration test

- viewer가 GET API를 호출할 수 있고 PUT은 403
- operator가 OPEN, UPDATE_REQUIRED, SOFT_MAINTENANCE를 변경할 수 있음
- operator가 HARD_MAINTENANCE와 READ_ONLY를 변경하면 403
- admin이 HARD_MAINTENANCE를 변경하고 audit 행이 생성됨
- GuestIdentityPool credential로 Admin API를 호출하면 401 또는 403
- unauthenticated request는 401
- 유저 detail query가 PlayerState write를 발생시키지 않음
- 1,000개 룬이 있어도 rune API pagination이 100개 이하를 반환

### 12.3 Unity 통합 test

- OPEN 신규 guest가 bootstrap/economy 후 Main에 진입
- minimum version 미만 iOS, Android, macOS client가 Main 진입 전 UPDATE_REQUIRED UI를 봄
- SOFT_MAINTENANCE에서 새 StartStageRun은 거절되고, grace 내 기존 run CompleteStage는 허용
- HARD_MAINTENANCE에서 economy와 command가 거절되고 Local JSON fallback으로 Main에 진입하지 않음
- READ_ONLY에서 economy display만 가능하며 모든 변경 command는 거절
- gate 오류가 발생해도 outbox가 허용되지 않는 command를 무한 재시도하지 않음

### 12.4 AdminPortal e2e test

- viewer, operator, admin test account 각각 로그인
- role별 화면과 API 권한 검증
- ServiceControl 409 충돌 화면
- control 변경 후 audit 목록에 actor/reason/before/after가 보임
- playerId direct lookup, recent player pagination, rune pagination
- logout 후 protected route가 /login으로 이동

### 12.5 Definition of Done

다음이 모두 충족되어야 MVP 완료다.

1. 별도 CloudFront admin 사이트에서 MFA 로그인한다.
2. guest identity로 admin endpoint에 접근할 수 없다.
3. viewer, operator, admin 권한 차이가 API 수준에서 강제된다.
4. 관리자 화면에서 유저 목록과 playerId 상세 snapshot을 조회한다.
5. ServiceControl 변경이 game Lambda에 최대 5초 안에 반영된다.
6. update/maintenance 상태에서 Unity가 Main 진입을 차단하고 local source fallback을 사용하지 않는다.
7. 모든 control 변경이 replay-safe transaction과 365일 감사 로그를 남긴다.
8. AdminApiFunction이 PlayerState에 쓰지 못한다는 IAM integration test가 통과한다.
9. dev 배포와 격리 guest 실API 검증이 통과한다.

## 13. 후속 기능 설계 경계

### 13.1 밴과 기간 정지

후속 단계에서 UserDirectory의 accountStatus를 ACTIVE, SUSPENDED, BANNED로 확장한다. 실제 권한 판단 원본은 PlayerState의 별도 ACCOUNT_STATUS aggregate로 둔다. directory는 탐색용 projection일 뿐 밴 enforcement 원본이 아니다.

밴 command는 다음을 모두 갖춘 별도 Admin API로 구현한다.

- admin role
- target playerId
- 사유
- 만료 시각 또는 영구 여부
- expected status version
- requestId
- audit event
- game bootstrap과 command 중앙 gate의 server-side enforcement

### 13.2 아이템과 재화 지급

브라우저가 RewardGrant를 직접 호출하거나 arbitrary reward type/count를 보내면 안 된다. 미래 지급은 서버 catalog에 등록된 grant template ID만 받는 AdminGrant command로 구현한다.

AdminGrant는 다음 조건이 충족된 뒤에만 시작한다.

- admin role보다 좁은 grant role
- 두 번째 승인 또는 적어도 강한 confirmation
- target playerId, template ID, 사유, requestId
- RewardGrant 내부 helper 재사용
- player aggregate optimistic version 검사
- 전/후 잔액을 요약한 audit
- idempotent operation ledger

### 13.3 이름 검색과 분석

닉네임 부분 검색, DAU, funnel, 결제 분석은 UserDirectory GSI에 filter를 붙여 해결하지 않는다. 별도 search index 또는 분석 pipeline을 설계한 후 구현한다.

## 14. 구현 금지 목록

- 기존 GuestCrudApi에 /admin route를 추가하지 않는다.
- GuestIdentityPool unauthenticated role에 admin invoke permission을 추가하지 않는다.
- AdminPortal에서 DynamoDB Scan을 호출하지 않는다.
- Admin API에서 PlayerState raw document를 그대로 반환하지 않는다.
- 관리자 변경을 DynamoDB 콘솔이나 임의 UpdateItem으로 처리하지 않는다.
- 운영 상태 변경을 audit 없이 처리하지 않는다.
- 실제 App Store/Google Play 배포 준비 전 minimum build를 올리지 않는다.
- maintenance 중 완료되지 않은 게임 상태를 로컬 JSON으로 확정하거나 보상하지 않는다.
