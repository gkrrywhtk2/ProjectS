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

## 인증

- Cognito Hosted UI의 Authorization Code + PKCE만 사용한다.
- access/id/refresh token은 `sessionStorage`에만 보관한다.
- callback에서 issuer, client ID, token use와 JWT 서명을 JWKS로 검증한다.
- viewer/operator/admin group이 없으면 `/forbidden`으로 이동한다.
- API Gateway와 Lambda가 실제 권한을 다시 검증하므로 화면의 disabled 상태는 보안 경계가 아니다.
