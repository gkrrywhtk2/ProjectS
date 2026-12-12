# iOS·Android DEV 서버 공통화 — 2026-12-05

## 범위와 환경

- `Shoot Shoot Hero Dev`의 TestFlight와 Android DEV는 DEV 서버를 사용한다. 정식 `Shoot Shoot Hero`의 TestFlight와 스토어 배포본은 LIVE 서버를 사용한다. 이번 서버 배포는 DEV에만 적용했다.
- 기존 DEV Android의 구매 원장을 사용하는 계정에서 새 iOS DEV 앱도 같은 원장을 읽고 Apple Sandbox 젬을 지급받도록 했다. 한 Google 계정으로 두 플랫폼의 동일한 게임 계정에 접근하는 실기기 검증은 아직 필요하다. 같은 DEV 보스 순위 테이블을 사용한다.
- 기존 Android DEV 결제 방식과 Apple Sandbox 거래는 앱 식별자 및 환경을 분리한다. 같은 게임 계정의 광고 제거 권한은 두 플랫폼에서 함께 확인한다. Apple 운영 결제와 환불은 이 DEV 구현으로 완료된 것이 아니다.
- Google 또는 Apple 연결 계정의 동시 접속 감지는 서버와 앱에 준비했지만 새 Android·iOS DEV 앱을 배포하기 전까지 DEV에서도 꺼 둔다. 기기가 오프라인이면 재접속 시 종료를 확인한다. 두 기기에서의 실제 검증은 필요하다.

## DEV 서버 배포와 복구 기준

- `project-s-dev-guest-crud` 업데이트가 완료됐고 도메인 v29, 국가 v1, Apple 검증 v4, Google 검증 v9 레이어를 확인했다. 배포 전 함수 코드, 레이어, 템플릿 및 스택 설정은 `Builds/ServerReleaseBaselines/2026-12-05-ios-cross-platform/`에 보관했다.
- 변경 세트에서 기존 결제 플래그를 포함한 기존 파라미터는 보존했다. 도메인·Apple·Google 레이어와 새 동시 접속 플래그만 달라졌으며, 적용 후 함수 환경 변수의 차이는 `PROJECT_S_SINGLE_SESSION=false` 한 항목이었다. 함수 외 API 및 스케줄 변경 표시는 함수 ARN에 대한 CloudFormation의 동적 의존성이었다.
- DEV 후보 SHA-256: 도메인 `7d30a4c3d1f8daa77821b90accb8686db5de654c273a2c7b80aa7deea1fadb46`, Apple `ce8de5146a517a11bde03700f050b7e06cea9e16d67ad7705dea88b977b2c7dd`, Google `cd21a1ee62175ef3d41dee52420bbb8639b29fa485295b3403808eb2c3437f5f`, 템플릿 `c2079d539f18ea42bf40fc55f5502a74a5d8f3bfec0db93a1e9bafe5e0c159ea`. 배포된 Lambda 코드 ZIP SHA-256은 `d9f44f5dcd3b0c6b8b8cdc2b6bdbbc274a0a0bc5091391b33a269ea7c06da073`이다. 후보 레이어와 AWS 레이어의 해시를 비교했고 배포된 함수에 해당 레이어가 연결된 것을 확인했다.
- 복구 시 이전 코드가 새로운 Apple 거래·공통 원장·동시 접속 기록을 어떻게 다루는지 먼저 확인해야 한다. 이미 발생한 구매나 보상을 코드 롤백으로 취소할 수 없으며, 기록을 보존하고 보류 거래를 별도로 확인한다.

## 검증과 남은 작업

- Unity Edit Mode 140개와 Apple 거래, Android DEV 및 LIVE Google 결제, 계정 탈퇴, 동시 접속 보호, 빌드 프로필 관련 자동 테스트가 통과했다. 이는 테스트 환경의 결과이며 실기기 결제나 양쪽 기기 세션 검증을 대체하지 않는다.
- DEV 배포 후 독립적으로 생성한 게스트에서 Android와 iOS 요청이 같은 플레이어를 조회했고, iOS Apple Sandbox 결제 기능, 광고 제거 미보유 조회, 위조 거래 거부를 확인했다. 서버 기본 상태 및 기존 데이터 이관 차단 검사도 통과했다. 테스트용 DEV 게스트 기록은 남는다.
- 사용자 지시에 따라 iOS DEV와 Android DEV 새 빌드 작업을 중단했다. 새 빌드는 어느 스토어에도 업로드하지 않았다. 이후 작업 대상은 정식 `Shoot Shoot Hero`의 LIVE TestFlight다.
- 정식 앱의 운영 Google OAuth, Apple 운영 계정 로그인, 운영 구매 및 환불·복구, LIVE 테스트 결제 격리와 정식 앱용 TestFlight 빌드 경로는 준비와 검증이 더 필요하다. LIVE 배포 완료로 간주하지 않는다. 기존 Google 클라우드 프로젝트의 동의 화면이 테스트 상태이므로 Android LIVE Google 로그인도 승인된 테스트 계정으로 제한되는 문제가 있어 별도 확인과 이전 계획이 필요하다.
