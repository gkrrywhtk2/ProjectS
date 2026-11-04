# ProjectS iOS Apple 계정 연동 기획

2026-11-04 · 설계 및 검증 계획 · 1차 대상은 개발 서버와 iOS 실기기 2대

## 1. 플레이어 경험

| 시작 상태 | 조작 | 결과 |
| --- | --- | --- |
| 게스트로 플레이 중 | 설정 → 계정 → Apple로 로그인 | iOS 인증 시트가 열린다. 연동 성공 시 계정창에 Apple 연동 완료와 기존 UID를 표시하고 현재 로비에 머문다. |
| 연동한 기기에서 앱을 다시 실행 | 앱 실행 | 저장된 앱 세션을 서버에서 갱신한다. 준비 완료 후 타이틀이 터치를 기다리며, 한 번 터치하면 기존 진행으로 들어간다. |
| 로그아웃 또는 새 기기 | 로그인 선택 화면에서 Apple로 로그인 | 같은 Apple 계정으로 인증하면 기존 UID와 서버 진행 상태를 읽는다. 준비 완료 후 타이틀에서 한 번 터치해 입장한다. |
| 로그인 선택 화면에서 아직 연결되지 않은 Apple 계정으로 인증 | 신규 계정 안내에서 명시적으로 확인 | 기존 신규 계정 초기화·튜토리얼 자격을 그대로 사용한다. 다른 Apple 계정을 골랐다면 취소하고 다시 인증할 수 있다. 이 경로는 기존 게스트 연동·복구 동선이 통과한 뒤 활성화한다. |
| 현재 게스트와 다른 계정에 이미 연결된 Apple 계정 | 설정에서 연동 시도 | 현재 게스트에 머문다. 다른 Apple 계정으로 연동하거나, 별도로 로그아웃한 뒤 이미 연결된 계정에 로그인할 수 있다고 안내한다. |
| Apple 인증 취소·검증 실패 | 시트 닫기 또는 재시도 | 시작 화면이나 계정창으로 돌아간다. 연동 커밋 전이라면 기존 게스트 세션과 저장이 유지된다. |

로그인 선택은 기존 `Title_Login` 프리팹을 사용한다. 설정의 계정창은 현재 계정 UI를 활용한다. iOS의 Apple 버튼 영역에는 공식 `ASAuthorizationAppleIDButton`을 사용하고 게스트 버튼과 팝업은 프로젝트의 기존 다운로드 에셋을 사용한다. 공식 버튼은 화면 크기·Safe Area·팝업 닫기·씬 전환에 맞춰 숨김과 터치 영역을 함께 갱신한다. 계정 상태·오류는 기존 Localization 테이블에서 ko/en/ja로 제공한다. Google은 이번 범위 밖이다. [Apple 버튼 디자인](https://developer.apple.com/design/human-interface-guidelines/sign-in-with-apple)

## 2. 저장 데이터와 인증 소유권

현재 게스트 Lambda는 API Gateway의 `requestContext.identity.cognitoIdentityId`로 `identity#<id>/mapping`을 찾아 `playerId`를 구한다. 실제 프로필과 스냅샷, 재화 및 진행 데이터는 `player#<playerId>` 아래에 있다. 설정에 표시할 UID는 이 서버 `playerId`다. [현재 서버 매핑](../Infrastructure/cloudformation/project-s-dev-guest-crud.yml#L1410)

**권장안은 Apple에 별도 인증 ID를 발급하고 같은 게임 UID에 연결하는 방식이다.** 서버가 검증한 Apple `sub`를 환경별 계정 연결 레코드에 저장한다. 조회 키는 Apple issuer와 해당 앱의 설정 범위 및 `sub`로 구성하고, 이메일·이름은 수집하거나 계정 식별에 사용하지 않는다. 개발과 운영의 App ID, Apple 키 접근 권한, Cognito 풀, 저장소와 세션을 분리한다.

- Apple 연동 성공 시 Apple 소유권 레코드, Apple용 Cognito ID → 기존 `playerId` 매핑, 게스트 매핑의 Apple 전환 상태를 DynamoDB 트랜잭션으로 확정한다. Apple 계정 하나와 게임 UID 하나의 연결은 양방향 조건으로 보호한다. 기존 게임 UID와 저장 행은 그대로 사용한다.
- 서버에서만 Cognito developer-authenticated identity를 발급한다. 안정된 내부 사용자 키를 사용해 재시도 시 동일한 인증 ID를 찾는다. Apple 토큰을 검증한 서버가 짧은 수명의 Cognito 토큰을 발급하고 클라이언트는 enhanced flow로 임시 AWS 자격 증명을 받아 기존 SigV4 게임 API를 호출한다. Apple 인증용 IAM 역할은 해당 게임 API로 범위를 제한한다. dev 풀의 현재 설정을 다시 확인한 뒤 추가한다. [AWS Developer-authenticated identities](https://docs.aws.amazon.com/cognito/latest/developerguide/developer-authenticated-identities.html)
- 연결이 확정된 게스트 ID는 `APPLE_SIGN_IN_REQUIRED` 상태로 남긴다. 연결 전 게스트 자격 증명이나 기존 앱이 그 UID에 다시 접근하거나 새 게스트를 자동 생성하는 경로를 서버에서 막는다. 기기에서 게스트 버튼을 누른 경우에도 그 게스트가 Apple로 전환됐다면 Apple 로그인으로 안내한다. Apple 연결이 없는 게스트의 기존 재접속은 유지한다.
- 인증된 Apple API 요청에는 활성 앱 세션을 함께 확인한다. 로그아웃·탈퇴·권한 철회 이후에는 이미 발급된 AWS 임시 자격 증명으로 재호출해도 거부한다. 계정 구분은 서버가 확인한 역할·풀·인증 ID와 저장된 매핑으로 하고, 클라이언트가 보낸 UID로 권한을 결정하지 않는다. [API Gateway Lambda 프록시 인증 컨텍스트](https://docs.aws.amazon.com/apigateway/latest/developerguide/set-up-lambda-proxy-integrations.html)
- 기존 `/account-reset`은 게스트 ID를 폐기하는 흐름이다. Apple로 연결한 계정에는 기존 리셋 버튼을 숨기고 서버에서도 게스트 리셋 경로를 거부한다. 연동된 UID 삭제는 Apple 연동과 기기별 세션을 함께 폐기하는 회원탈퇴 흐름에서 처리한다.

## 3. 구현 설계

### iOS와 Unity

1. 현재 프로젝트의 iOS 식별자는 `com.ninedragonsgames.shootshoothero.dev`이고 최소 OS 설정은 iOS 15.0이다. 이 Bundle ID를 개발에 사용할지 서명 팀에서 확인하고, 해당 App ID에 Sign in with Apple을 활성화한다. Unity iOS 빌드에서 Xcode 타깃 entitlement와 프로비저닝 프로필이 일치하는지 검사한다. 웹 로그인은 이 범위에 포함하지 않는다. [프로젝트 설정](../ProjectSettings/ProjectSettings.asset#L173) · [Apple Xcode 설정](https://developer.apple.com/documentation/xcode/configuring-sign-in-with-apple)
2. iOS 브리지가 `ASAuthorizationAppleIDProvider`와 `ASAuthorizationController`를 호출한다. 서버가 발급한 일회성 nonce와 요청 state를 사용하고, 성공 시 `identityToken`과 `authorizationCode`를 서버에 보낸다. 요청을 시작한 화면과 현재 세션이 같은지 확인해 늦게 도착한 콜백을 폐기한다. Editor에서는 가짜 인증 결과로 UI와 오류 동선만 확인한다. [Apple 네이티브 인증 예제](https://developer.apple.com/documentation/authenticationservices/implementing-user-authentication-with-sign-in-with-apple)
3. 게스트 연동은 로비에서 진행한다. Apple 인증을 마친 뒤 서버 커밋 전에 현재 저장을 확정하고, 기존 `GuestLoginSession`의 저장 및 요청 정리 경로를 재사용해 새 쓰기를 잠근다. 서버는 연동 직전에 저장된 스냅샷 버전을 확인하고, 연동과 경합하는 게스트 쓰기가 커밋 뒤 들어가지 않도록 쓰기 경계에 계정 상태 조건을 적용한다.
4. 연동 결과로 받은 Apple 세션의 UID가 기존 UID와 일치할 때 세션을 교체하고 서버 스냅샷을 다시 읽는다. 앱 갱신 토큰은 iOS Keychain에 저장한다. 명시적 로그아웃은 해당 기기 세션을 서버에서도 종료하고, Apple 자동 복원을 끈 뒤 로그인 선택 화면으로 돌아간다. 다음 실행 시 유효한 세션이면 Apple 인증 시트 없이 서버 세션을 복원하고 타이틀에서 대기한다. Apple 권한 철회나 재인증 필요 시 로그인 선택 화면으로 복귀하며, 일시적인 네트워크 오류에는 재시도를 제공한다. [Apple 사용자 검증 및 세션 관리](https://developer.apple.com/documentation/signinwithapple/verifying-a-user)

### 개발 서버 계약 초안

| API | 인증 및 결과 |
| --- | --- |
| `POST /auth/apple/challenge` | `link`는 현재 게스트 SigV4 인증을 요구한다. `sign-in`은 로그아웃 상태에서 호출할 수 있다. 목적·환경·만료·게스트 ID를 챌린지에 묶고 호출량을 제한한다. |
| `POST /auth/apple/link` | 같은 게스트의 서명, 챌린지, Apple 증명, 요청 ID, 직전 저장 버전을 검증한다. 연결이 확정되면 같은 UID의 Apple 세션을 발급한다. |
| `POST /auth/apple/sign-in` | 검증된 Apple `sub`로 기존 UID를 조회한다. 매핑이 없으면 신규 계정 확인 상태를 반환한다. 계정 생성은 별도의 확인 요청으로만 실행한다. |
| `POST /auth/session/refresh` 및 `POST /auth/session/logout` | 기기 단위 세션 갱신·폐기. 갱신 토큰은 회전시키고 서버에서 만료·철회·재사용을 확인한다. |

Apple 공개키로 ID 토큰 서명과 issuer, Bundle ID에 대응하는 audience, 만료, nonce를 검증한다. authorization code는 Apple `/auth/token`에서 교환하고 반환된 ID 토큰도 검증해 두 증명의 `sub`가 일치하는지 확인한다. 코드는 한 번만 사용할 수 있으므로 교환 응답 유실과 서버 커밋 실패를 구분한다. Apple 서명용 키와 서버에 필요한 Apple 토큰은 서버 비밀 저장소와 암호화된 저장소로 관리한다. 원본 토큰·코드·nonce·Apple 식별자를 로그에 남기지 않는다. [Apple 토큰 검증 API](https://developer.apple.com/documentation/signinwithapplerestapi/generate-and-validate-tokens) · [Apple 토큰과 계정 삭제](https://developer.apple.com/documentation/technotes/tn3194-handling-account-deletions-and-revoking-tokens-for-sign-in-with-apple)

연동 요청의 처리 상태를 요청 ID로 기록한다. **커밋 전 실패**는 기존 게스트를 복구하고 필요하면 새 Apple 인증을 요청한다. **커밋 뒤 응답 유실**은 같은 요청의 완료 여부를 복구하거나 Apple로 다시 로그인해 원래 UID를 열게 한다. 폐기된 게스트 자격으로 Apple 세션을 재발급하지 않는다. 동시 연동은 한 건만 승리하며, 타 계정 충돌로 저장을 합치거나 덮어쓰는 동작은 제공하지 않는다. 배포 단계의 기능 플래그는 신규 연동·신규 가입을 별도로 막을 수 있게 하고, 이미 연동된 계정의 복구 경로는 유지한다.

## 4. 개발 서버·실기기 합격 기준

기기 A와 B는 같은 Apple 계정과 동일한 개발 iOS 빌드, 동일한 dev API를 사용한다. B는 기존 ProjectS 세션이 없는 상태로 준비한다. 검증 전용 게스트로 튜토리얼을 완료하고, 스테이지를 클리어하고, 재화나 장비에 기본값과 구별되는 상태를 만든다. 게임 저장 완료를 확인한 뒤 기준값을 기록한다.

| 검증 | 절차 | 합격 조건 |
| --- | --- | --- |
| T1 · 연동 전후 보존 | A에서 게스트로 로그인 → 기준값 기록 → 설정에서 Apple 연동 → 계정창·서버 재조회 | 동일 `playerId`, 튜토리얼 완료·스테이지 기록·장비·재화가 일치한다. 새 플레이어 저장 행이나 튜토리얼 지급이 생기지 않는다. |
| T2 · 앱 재실행 | A 앱을 종료하고 다시 실행 | Apple 시트 없이 유효한 세션 복원. 타이틀에서 입력 없이 대기하고 한 번 터치 후 기존 로비로 진입한다. |
| T3 · 다른 기기 | B에서 Apple로 로그인 → 타이틀 터치 → UID·진행 확인 → B에서 진행 저장 → A에서 다시 접속 | A와 B의 UID가 같고, B에서 저장한 진행이 A에서 읽힌다. A의 이전 스냅샷으로 B의 저장을 덮어쓰는 요청은 기존 버전 충돌 정책에 따라 거절된다. |
| T4 · 로그아웃·권한 | A에서 로그아웃 → 재실행 → 같은 Apple로 다시 로그인 | 로그인 선택 화면이 유지되고, 폐기 세션과 구 게스트 자격으로 API 호출 시 거부된다. 정상 Apple 로그인 후 같은 UID로 복귀한다. |
| T5 · 실패 복구 | 인증 취소, 연동 전·후 응답 유실, 중복 탭, 두 게스트의 같은 Apple 연동 시도, 만료·다른 audience 토큰 제출 | 커밋 전에는 게스트로 계속 플레이한다. 커밋 후에는 Apple로 같은 UID를 복구한다. 연결은 한 번만 확정되며 타 계정에는 접근할 수 없다. |
| T6 · 기존 흐름 회귀 | 연동하지 않은 기존 게스트 재접속, 신규 게스트, 로그아웃, 서버 장애 확인 | 기존 게스트 UID로 복귀한다. 신규 게스트는 타이틀 터치 후 5웨이브 튜토리얼로 진입한다. 네트워크 장애 시 계정이 바뀌지 않는다. |

비교 대상은 UID와 실제 게임 진행 값이다. 로그인 시간과 에너지 자연 회복은 변동 필드로 구분한다. 증적에는 마스킹한 UID, 스냅샷 버전, 항목별 비교 결과, 기기·iOS·빌드 버전, 서버 요청 상관 ID를 남긴다. 기기 간 교차 접속과 쓰기 검증에는 Unity Editor 결과를 대신 사용하지 않는다.

## 5. 진행 순서와 현재 확인 범위

1. 개발 AWS 구성과 서명 팀·App ID·실기기 두 대를 확인한다. 백엔드 계정 연결·세션·쓰기 경계와 실패 복구 테스트를 먼저 만든다.
2. dev에서만 Apple 연동을 열고 T1~T6을 실행한다. 이어 미연동 Apple 계정의 명시적 신규 가입을 켜고 계정 생성 한 건과 첫 입장 튜토리얼을 검증한다.
3. 운영 출시 전에 계정창의 회원탈퇴를 구현한다. 게스트 포함 앱 안에서 탈퇴를 시작하고, Apple 연동 계정은 세션과 Apple 토큰을 폐기하며 서버 계정과 데이터를 정리한다. [Apple 계정 삭제 지침](https://developer.apple.com/help/app-review/guideline-reference/5-1-1-account-deletion/)

기획에서 확인한 게스트 ID → 게임 UID 매핑과 기존 저장·로그아웃 경로를 개발 구현에서 재사용한다.

## 6. 개발 빌드 준비

- Apple Developer의 iOS App ID가 Unity 빌드의 Bundle ID와 일치해야 한다. 프로젝트 기본 dev Bundle ID는 `com.ninedragonsgames.shootshoothero.dev`다. Xcode에서 프로젝트의 Apple Developer 팀과 Sign in with Apple이 포함된 프로비저닝 프로필로 서명한다. Unity 내보내기는 dev 앱 타깃에 capability를 추가한다.
- dev의 AWS Secrets Manager에 `clientId`(dev Bundle ID), `clientSecret`(Apple 키로 서명한 만료 전 JWT), `allowLink`, `allowSignup`을 넣는다. 두 합격 조건을 검증하는 빌드에는 두 플래그를 켠다. Apple 서명 키 및 client secret은 앱과 저장소 밖에서 관리하고 만료 전에 갱신한다. Lambda가 사용할 수 있는 Secrets Manager 기본 암호화 키 또는 해당 실행 역할에 허용된 KMS 키를 사용한다.
- AWS SSO를 갱신하고 기존 dev 배포 환경 변수로 `Infrastructure/scripts/deploy_boss_season.sh domain`을 먼저 실행한다. 이어서 시크릿의 **ARN만** `PROJECT_S_DEV_APPLE_SECRET_ARN`에 설정하고 `Infrastructure/scripts/deploy_game_environment.sh`를 실행한다. 변경 세트에서 기존 게스트 Identity Pool과 플레이어 DynamoDB의 교체가 없는지 확인한다. 신규 연동과 가입을 중단할 때는 시크릿의 두 플래그를 내린다. 이미 연결한 계정에 필요한 Apple 인증 풀은 유지한다.
- 최초 타이틀 가입과 게스트 연동은 서로 다른 미연동 Apple 계정으로 확인한다. 한 Apple 계정으로 최초 타이틀 가입을 완료하면 그 Apple 계정은 이미 신규 UID에 연결되어 두 번째 게스트의 연동 시도는 정상적으로 충돌한다. 기기 간 복원에는 게스트 연동을 완료한 Apple 계정을 기기 B에서 사용한다.

개발 구현은 공식 네이티브 시트, iOS Keychain, 서버의 Apple 증명 검증과 게임 UID 연결을 포함한다. Apple 권한 상태는 기기에서 세션을 복원하거나 자격 증명을 갱신할 때 조회한다. Apple 서버 알림을 통한 권한 철회와 회원탈퇴 연동은 운영 출시 전에 연결할 범위다.

## 7. 개발 구현 검증

- 로컬에서 게임 Lambda와 격리 DynamoDB를 사용한 백엔드 테스트 53개 통과. Apple·Cognito 외부 호출은 모의 처리했다. 첫 Apple 가입 확인, 게스트 UID와 저장 진행 보존, 두 번째 세션에서 복원, 연결 충돌, 이전 게스트·로그아웃한 세션 차단, 세션 갱신 재시도와 토큰 서명을 검증했다.
- Unity iOS 내보내기와 Xcode의 서명 없는 arm64 기기 대상 빌드 통과. 개발 빌드는 `Builds/AppleLink-iOS/Unity-iPhone.xcodeproj`에서 열 수 있다. 앱 타깃의 Sign in with Apple entitlement와 네이티브 브리지가 포함됐다.
- AWS SSO를 복구하고 dev 스택을 조회했다. ProjectS용 Apple 시크릿과 해당 Bundle ID에 맞는 로컬 서명 프로필을 확인하지 못해 Apple 기능을 개발 서버에 활성화하거나 기기에 설치하지 않았다. T1~T6의 실제 서버·실기기 결과는 미검증이다.
