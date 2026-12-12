# 정식 iOS LIVE TestFlight 광고·결제 수정 — 2026-12-06

> 후속 확인: 사용자가 현재 TestFlight 빌드의 iPhone 실기기 테스트를 마쳤으며 크게 문제가 없어 보인다고 2026-12-06에 알렸다. 개별 테스트 항목의 상세 결과는 별도로 전달받지 않았다.

## 범위와 원인

- 정식 앱 `com.komopirates.shootshoothero`의 `ios-live-testflight` 설정으로 Android와 공유하는 LIVE 서버에 연결한다. 이 빌드는 내부 TestFlight 전용이며 Google 테스트 광고를 사용한다.
- `1.0.9 (218620916)`에서 Apple Sandbox API 호출을 클라이언트가 DEV 환경으로만 제한하고 있었다. LIVE TestFlight에서는 광고 제거 보유 여부를 조회하지 못했고, 그 결과 광고 및 젬 구매도 보유 여부 확인을 기다리게 됐다. 이 설명은 코드와 서버 확인에 근거하며 새 빌드의 iPhone 실기기 결과는 별도로 검증해야 한다.
- 새 빌드는 서버가 해당 게임 세션에 발급한 `appleIapLiveSandbox` 권한이 있고 정식 iOS 앱일 때 LIVE에서 Sandbox 구매·보유 조회를 허용한다. 서버는 별도로 Apple 서명, Sandbox 환경, 앱 ID, 상품과 게임 계정 토큰을 검증한다.
- iOS 정식 앱의 홈 화면 표시 이름을 `ShootShootHero`로 설정하고 아카이브 검사에서 앱 ID, 이름 및 지역별 이름 덮어쓰기를 확인한다. Android와 다른 iOS 앱 ID의 표시 이름은 이 설정으로 변경하지 않는다.

## LIVE 테스트 정책

- 사용자의 요청에 따라 개별 게임 계정 승인 없이 모든 게임 계정이 정식 TestFlight 앱에서 Apple Sandbox 테스트 결제를 시도할 수 있도록 LIVE에 기간 제한 정책을 활성화했다. 개별 승인이 있는 계정도 계속 처리한다.
- 전체 계정 정책의 만료 시각은 **2026-12-13 16:11:51 KST**다. 필요하면 테스트 완료 후 `Infrastructure/scripts/manage_apple_testflight_access.py revoke-all --reason '...'`로 조기에 철회할 수 있다. 개별 승인은 별도로 관리한다.
- Sandbox 거래로 지급된 테스트 젬은 해당 LIVE 게임 계정의 구매 원장에 남는다. Sandbox 광고 제거는 별도의 테스트 권한이다. 무료 테스트 구매와 App Store 운영 거래는 다른 환경이며, 이 정책은 운영 Apple 거래를 활성화하지 않는다.
- 철회 또는 만료 직전의 구매도 지급 트랜잭션에서 승인 상태와 만료 시각을 다시 확인한다. Android 요청과 유효하지 않은 Apple 거래 증명은 승인되지 않는다.

## 배포 및 검증

- 같은 CloudFormation 후보 템플릿을 DEV와 LIVE에 순서대로 배포했다. 템플릿 SHA-256은 `566c261400deabaa5715bbd499b447c86906695e0389b1030717c27b272f0455`다. 두 환경에 배포된 Lambda에서 추출한 `index.py`의 SHA-256은 `9a16696f4297dd7a251f7fd3dc4451246b5d877681d304bbb447498a733bc9dd`로 같다. 함수 ZIP 자체를 같은 산출물로 승격한 것은 아니다.
- LIVE의 CloudFormation 파라미터와 Lambda 환경 변수·레이어가 배포 전과 같은지 확인했다. LIVE는 점검 후 원래 설정대로 `OPEN`으로 복원했다. 이전 템플릿·함수 코드·레이어·파라미터·API stage·서비스 설정은 `Builds/ServerReleaseBaselines/2026-12-06-ios-testflight-fix-566c261400de/`에 보관했다. 코드 롤백은 이후 생성된 게임 계정 및 거래 원장을 되돌리지 않는다.
- DEV 실제 API에서 같은 격리 계정의 Android·iOS 조회, iOS 보유 조회와 위조 거래 차단을 확인했다. LIVE 실제 API에서는 개별 승인하지 않은 새 게스트 계정 두 개의 Sandbox 권한과 광고 제거 보유 조회, 위조 거래 및 Android의 Apple 구매 요청 차단, Google·Apple 로그인/연동 챌린지를 확인했다. 실제 로그인과 실제 Apple 구매를 대신하는 검사는 아니다.
- Apple 및 Google 인증·결제, Android LIVE 구매와 배포 보호 서버 회귀 검사 94건과 Google·Apple 연동 계정의 전체 계정 정책 검사 1건이 통과했다. 관련 Unity iOS Edit Mode 검사 42건도 통과했다.
- `1.0.9 (218703895)`의 서명된 아카이브에 정식 앱 ID, `ShootShootHero` 표시 이름, Google 테스트 광고 앱 ID, Apple 로그인 entitlement가 포함된 것을 확인했다. 2026-12-06 16:13 KST에 App Store Connect 업로드가 성공했다. 사용자가 앞서 확인한 표준 암호화와 프랑스 미배포를 신고하고 `LIVE Internal` 그룹에 추가해 `테스트 중` 상태를 확인했다. 실제 iPhone 테스트는 별도다.
- App Store Connect의 유료 앱 계약은 활성화되어 있고 정식 iOS 상품 6개는 등록되어 있다. 상품이 심사 전 상태라는 사실은 Sandbox 테스트 성공을 뜻하지 않는다.

## 실기기 확인과 출시 전 작업

- 새 빌드에서 먼저 에너지와 일반·고급 상자의 테스트 광고 및 보상을 확인한다. 이어서 Apple의 테스트 결제 표시를 확인한 뒤 젬 구매와 광고 제거 구매, 재접속 후 상태를 확인한다. 광고 제거 보유 후에는 보상 방식이 달라질 수 있으므로 광고 재생 검사를 먼저 한다.
- Google·Apple 실제 로그인, Android의 Google 계정 이어 쓰기와 구매 복구는 기기에서 별도 확인해야 한다. 두 기기 동시 로그인 시 양쪽 로그아웃은 기존 Android LIVE 호환성 확인 전이라 LIVE에서 비활성 상태다.
- Apple 운영 결제·환불 처리와 운영 광고가 완성됐다는 의미는 아니다. 실제 App Store 출시용 `ios-live` 빌드, 운영 결제 및 알림·복구 기능, 광고 설정, 심사와 출시 지역을 별도로 준비해야 한다.
