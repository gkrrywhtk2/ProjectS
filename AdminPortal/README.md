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

기존 `project-s-dev-admin-portal`은 개발 데이터 테이블에만 연결된 별도 배포다. 이 배포에는
`runtime-config.json`의 `portalMode: "dev-only"`를 사용한다. 기존 API 응답에는
`dataEnvironment`가 없으므로, 포털은 배포 시 확인한 개발 전용 스택 설정을 근거로 DEV를
표시하고 `/v1` API를 사용한다. 라이브 탭은 연결 전까지 비활성화한다. 기존 `/users/:id`
링크는 `/dev/users/:id`로 이동한다. 공용 운영 포털은 `portalMode`를 생략하거나 `shared`로
설정하고, API 응답의 환경 표시를 반드시 검증한다.

## 인증

- Cognito Hosted UI의 Authorization Code + PKCE만 사용한다.
- access/id/refresh token은 `sessionStorage`에만 보관한다.
- callback에서 issuer, client ID, token use와 JWT 서명을 JWKS로 검증한다.
- viewer/operator/admin group이 없으면 `/forbidden`으로 이동한다.
- API Gateway와 Lambda가 실제 권한을 다시 검증하므로 화면의 disabled 상태는 보안 경계가 아니다.
