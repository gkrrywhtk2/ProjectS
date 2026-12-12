# iOS TestFlight DEV 광고·구매 준비 — 2026-12-04

## 환경과 범위

- 사용자는 iOS TestFlight와 Android DEV가 같은 DEV 서버를 사용하고, 향후 정식 iOS와 Android는 LIVE 서버를 공유하기로 했다. TestFlight 개발 앱은 `com.ninedragonsgames.shootshoothero.dev`이며 광고는 Google 테스트 App ID와 테스트 보상형 광고 단위를 사용한다.
- `ios-dev` 프로필은 DEV 서버·개발 앱 식별자·테스트 광고·내부 TestFlight를 묶는다. `ios-live`에는 LIVE 서버·정식 앱 식별자·운영 광고·App Store 배포 기준을 기록했다. 현재 iOS 운영 광고 설정은 테스트 ID이고 정식 빌드 경로도 없어 `ios-live` 사전 검사가 실패한다. 정식 iOS Apple 로그인·광고·결제 및 서버 검증은 구현 또는 검증 완료로 간주하지 않는다.
- 실제 DEV 게임 Lambda의 보스 시즌 테이블은 `project-s-dev-boss-season`, 플레이어 및 순위 테이블은 `project-s-dev-player-state`다. 순위 조회 키는 시즌 기준이며 플랫폼을 포함하지 않는다. 배포 후 하나의 격리 DEV 게스트에서 iOS와 Android 요청 헤더로 같은 시즌과 순위 목록을 조회했다. 각각의 기기에서 게임을 플레이해 기록을 제출하는 시험은 아직 하지 않았다.
- 같은 서버 사용과 서로 다른 로그인 수단의 계정 병합은 별개의 문제다. 기존 Android DEV 구매 원장 방식으로 등록된 계정은 iOS 접근이 보호 정책에 의해 차단될 수 있다. 이번 iOS 결제 검증은 별도 iOS DEV 계정으로 시작하고, 계정 병합·구매 이전은 별도로 설계해야 한다.

## 구현과 DEV 서버

- Apple Sandbox의 다섯 젬 상품과 광고 제거 비소모성 상품에 대해 Apple 서명 거래의 앱 식별자·환경·상품·계정 토큰·취소 여부를 서버에서 검증한다. 원장과 보상 또는 권한을 함께 기록하며 같은 거래를 재전송해도 중복 지급하지 않는다. 클라이언트는 서버 확정 뒤 StoreKit 거래를 확인하고, 저장 응답 유실과 앱 재시작 시 거래 기록으로 복구한다. 광고 제거 소유 여부를 확인하지 못하면 광고 제거 혜택은 지급하지 않는다.
- iOS 보상형 광고 자격 확인은 Android 구매 서비스와 구분했다. iOS DEV 광고 제거 권한은 Apple용 서버 권한에서 확인한다. 서버 반영 전 Android DEV 구매 API와의 회귀 테스트도 수행했다.
- 현재 DEV 게임 Lambda는 도메인 레이어 v28, 기존 국가 레이어 v1, Apple Sandbox 레이어 v3, 기존 Google 테스트 결제 레이어 v8을 사용한다. 기존 Google 결제 레이어와 기능 플래그는 바뀌지 않았다. 실제 변경 세트의 파라미터 차이는 Apple Sandbox 레이어 ARN과 도메인 레이어 ARN뿐이었으며, Lambda 코드 외 리소스 변경은 Lambda ARN 의존성에 따른 동적 평가였다. 배포된 게임 템플릿은 로컬 후보와 끝 줄바꿈을 제외하고 일치했다.
- 후보 도메인 SHA-256: `bfba1cc7a0afd2c8b2e13868d40adefdd721cfb215c74099114f0cc90c95266d`. 후보 Apple 레이어 SHA-256: `50e7d3aab0f6a0436f84391dcf5aa534062bdfd246f15926cee36f36a1e59a41`. AWS에 게시된 레이어 해시와 동일함을 확인했다. 기존 DEV 도메인 v27과 Apple v2 아카이브, 게임 코드·템플릿·파라미터와 변경 세트는 Git 제외 경로 `Builds/ServerReleaseBaselines/2026-12-04-ios-dev/`에 보관했다.
- 이전 코드로 복구할 때 신규 Apple 상품의 미확정 거래나 이미 지급된 젬·권한을 자동으로 되돌릴 수 없다. 거래가 생긴 뒤에는 먼저 보류 거래와 계정·영수증 호환성을 확인하고 복구 방식을 정한다. Apple 레이어를 무조건 제거하면 DEV의 Apple 권한 확인과 구매 복구도 중단된다. 이 자료는 복구 훈련이나 영구 백업을 의미하지 않는다.

## 스토어와 빌드

- 개발 앱의 상품 초안으로 `projects.gems.handful`, `projects.gems.pouch`, `projects.gems.basket`, `projects.gems.chest`, `projects.gems.vault`, `projects.noads.permanent`를 준비했다. 서버상 지급량은 순서대로 120, 330, 720, 1,560, 4,200젬이며 광고 제거는 비소모성 권한이다. 초안의 기준 가격은 한국 기획 가격을 따르고 테스트 국가 또는 지역은 한국으로 제한했다. 이 설정은 정식 iOS 앱의 판매 설정이 아니다.
- iOS DEV `0.1.0 (218536661)`의 Unity 내보내기와 Xcode 아카이브가 성공했고 App Store Connect 업로드가 완료됐다. 앱 식별자, 서명, Apple 팀, 프로필, 테스트 광고 App ID 및 CocoaPods 잠금 파일을 확인했다. 빌드는 App Store Connect에 존재하지만 `수출 규정 관련 문서 누락` 상태이며 내부 그룹도 아직 0개다. **따라서 설치 가능 상태가 아니고 iPhone 실기기 테스트도 미완료다.**
- 이 바이너리의 UnityFramework 링크맵에는 Apple OS 외 관리형 AES 및 Rijndael 암호화 구현이 포함된다. 게임의 AWS 요청 인증에는 SHA-256/HMAC-SHA256을 쓴다. 포함 사실만으로 실제 호출 여부나 모든 제3자 SDK의 암호화 분류를 확정할 수 없다. 기존 DEV 빌드의 과거 신고나 프랑스 비출시 결정만으로 새 빌드의 신고를 자동 결정하지 않았다. Apple의 [암호화 문서 안내](https://developer.apple.com/help/app-store-connect/reference/app-information/export-compliance-documentation-for-encryption)를 기준으로 계정 소유자의 확인이 필요하다.
- App Store Connect의 유료 앱 계약은 `사용자 정보 대기 중`이었다. Apple은 Sandbox 인앱 결제 시험에도 유료 앱 계약이 활성 상태여야 한다고 안내한다. 계정 소유자가 은행·세금 정보를 Apple 화면에서 직접 확인해야 하며, 은행 심사도 완료돼야 한다. [Apple 인앱 구매 설정 안내](https://developer.apple.com/help/app-store-connect/configure-in-app-purchase-settings/overview-for-configuring-in-app-purchases)

## 검증과 남은 작업

- 최종 iOS 타깃 Unity Edit Mode 관련 테스트 151개, Apple 서버 단위 및 API 테스트 22개, Android DEV 결제 API 테스트 29개, 모바일 빌드 정책 테스트 16개가 통과했다. 모의 서명 검증과 실제 Apple 서버 거래 검증은 구별해야 한다.
- 넓은 Unity 검사 159개 중 158개가 통과하고 기존 `AuthoredCatalogBindsAllNineExistingCardsAndBulkValueNeverFalls`가 실패했다. 기존 한국 기획 가격에서는 1,560젬/₩12,000보다 4,200젬/₩36,000의 원당 젬 수가 낮다. 해당 가격과 테스트는 이번 작업 전부터 있었으며 임의 변경하지 않았다.
- 배포 후 격리 iOS DEV 게스트에서 Apple Sandbox capability, 광고 제거 미소유 반복 조회, 위조 서명 거부를 확인했다. 격리 Android DEV 게스트의 기존 테스트 결제 capability·미구매 조회·광고 제거 미소유 조회도 통과했다. 실제 Apple 서명 구매, 테스트 광고 재생과 보상, 광고 제거 구매·재접속, 젬 지급·중복 복구, iPhone 로그인 및 보스 기록 제출은 아직 검증하지 않았다. 검증용 DEV 게스트 레코드는 남는다.
- 다음 단계는 수출 규정 정보를 처리해 내부 그룹을 붙이고, 유료 앱 계약을 활성화한 뒤 iPhone에서 테스트 광고와 세 종류의 구매·복구 동선을 검증하는 것이다. 정식 App Store 페이지와 LIVE 출시 준비는 그 이후에 한다. 사용자는 프랑스에 출시하지 않기로 했으며 정식 앱의 국가 설정에 반영했는지는 확인하지 않았다.
