# ProjectS AdminPortal

ProjectS 운영자용 별도 React SPA다. Unity `Assets`와 독립적으로 빌드되며, 브라우저는
Admin HTTP API만 호출한다. DynamoDB, Lambda, AWS access key는 브라우저에 노출하지 않는다.

## 로컬 검증

```sh
npm ci
npm run typecheck
npm test
npm run build
npm run test:e2e
```

`public/runtime-config.json`은 로컬 실행용 예시다. 배포 스크립트는 CloudFormation output으로
`dist/runtime-config.json`을 다시 만들며, 이 파일에는 API URL, Cognito public client ID 같은
공개 설정만 들어간다.

## 데이터 서버 구분

관리자 화면 경로의 `/dev`와 `/live`가 조회할 데이터 서버를 결정한다. 유저 목록과 상세 화면은
Admin API 응답의 `dataEnvironment`를 확인해 실제 조회 서버를 표시한다. 응답이 경로의 서버와
다르면 데이터를 표시하지 않는다. 유저의 `lastClientEnvironment`는 클라이언트가 보고한 최근
접속 정보이며 데이터 저장 서버를 뜻하지 않는다.

기존 `project-s-dev-admin-portal`은 2026-11-20부터 같은 주소·로그인을 유지하면서 개발 데이터와
라이브 데이터의 **조회 전용** 연결을 제공한다. `EnableLiveAdminReadOnly=true`일 때 UI 배포는
`portalMode: "shared"`, `liveReadOnly: true`를 설정한다. 라이브는 API에서 GET 외 요청을
거부하고 IAM도 라이브 테이블에 읽기 권한만 부여한다. 구매 내역은 operator·admin에게 표시하며
젬 잔액은 라이브 지갑을 읽는다. 기존 개발 데이터의 수정 권한은 유지된다. 정식 라이브 운영의
수정 기능을 사용할 준비가 됐다는 뜻은 아니다.

연결을 사용하지 않는 기존 개발 전용 배포에는 `portalMode: "dev-only"`를 사용하고 `/v1` API의
데이터 환경을 DEV로 표시한다. 기존 `/users/:id` 링크는 `/dev/users/:id`로 이동한다. 공유 모드에서는
API 응답의 환경 표시를 검증한다.

## 인증

- Cognito Hosted UI의 Authorization Code + PKCE만 사용한다.
- access/id/refresh token은 `sessionStorage`에만 보관한다.
- callback에서 issuer, client ID, token use와 JWT 서명을 JWKS로 검증한다.
- viewer/operator/admin group이 없으면 `/forbidden`으로 이동한다.
- API Gateway와 Lambda가 실제 권한을 다시 검증하므로 화면의 disabled 상태는 보안 경계가 아니다.

## 일일 출석 보상 구제

유저 상세 화면은 선택한 dev/live 서버의 `daily-login` 행을 읽어 다음 수령 일차, 한국 날짜 기준 마지막
수령일·오늘 수령 가능 여부, 현재 7일 사이클을 표시한다. 출석 행이 아직 없는 유저는 1일차/수령 가능
상태로 표시한다.

`admin` 역할만 다음 수령 일차(1~7)와 마지막 수령일을 수정할 수 있다. 마지막 수령일을 오늘보다
이전으로 바꾸면 유저가 오늘 해당 일차를 다시 수령할 수 있다. 이 기능은 상태를 조정하며 재화를 즉시
지급하지 않는다. 유저가 게임의 출석 보상을 터치할 때 기존 게임 API가 보상을 지급한다. 수정 사유는 선택 입력이며, 출석 행 버전 검사·요청 ID 멱등 처리·감사 로그가 적용된다. 이미 다른
수령이나 관리자 수정이 반영된 경우에는 최신 상태를 다시 조회한 뒤 재검토해야 한다.

## 보스 랭킹 운영

`/dev/boss-ranking`과 `/live/boss-ranking`에서 현재 시즌(`season-01`) 최고 피해 순위를 조회한다.
Player ID를 입력하면 순위에서 제외된 기록도 조회할 수 있다. `admin` 역할은 점수를 수정하거나, 랭킹에서 제외해 해당 시즌의 재등록을 차단할 수 있다. 제외는 계정 삭제가
아니며 점수 수정으로 복구한다. API가 기록 버전을 확인하고 변경·감사 로그·요청 ledger를 한
transaction에 저장한다. viewer/operator는 조회만 가능하다.


## 관리자 입력 간소화 (2026-11-01)

계정 데이터·출석·랭킹·서비스·시즌 변경과 우편 발송/취소의 사유는 선택 입력이다. 최소 글자 수가
없으며 짧은 메모도 허용한다. 비워도 작업자·작업 종류·변경 전후 값·시각과 요청 ID는 감사 로그에 남는다.

우편 제목과 본문은 한 번만 입력하며 한국어·영어·일본어를 각각 작성할 필요가 없다. 입력한 문구는
모든 언어에 공통 표시한다. 제목/본문을 비우면 각각 기본 제목(보상 지급 / Reward / 報酬)과
기본 안내가 언어별로 자동 적용된다. API는 기존의 다국어 맵도 지원하고, 일부 언어만 있으면 입력한
문구를 빈 언어에 채운다. 발송 확인 단계와 재시도 시 요청 ID 보존은 계속 적용한다.
