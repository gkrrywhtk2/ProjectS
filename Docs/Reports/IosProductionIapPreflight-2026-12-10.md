# iOS 운영 결제 출시 준비 — 2026-12-10

## 범위와 확인 결과

2026-12-10 22:33 KST경 AWS 서울 리전의 정식 앱 `com.komopirates.shootshoothero` / LIVE 설정을 확인했다. 이후 App Store Connect에 다시 로그인해 정식 앱과 계약을 확인했다. 변경 세트 준비 외에 운영 설정이나 게임 데이터는 변경하지 않았다.

- LIVE 게임 스택: Apple Sandbox 활성, Apple 운영 신규 구매와 복구 비활성, Apple 운영 Secret ARN 공란. 기존 Google Play 신규 구매·복구·전체 상품·광고 제거 설정은 활성이다.
- `project-s/live/apple-iap` Secret은 존재한다. 비밀값을 출력하지 않고 서버 코드로 JSON 형식, 정식 번들 ID, 키 ID 및 P-256 개인 키 형식을 검증했다. 이는 Apple Production API 인증 성공을 의미하지 않는다.
- Apple 알림 스택: Sandbox·Production 대기열 처리와 Sandbox 이력 복구는 활성, Production 이력 복구는 비활성이다. 알림에 사용하는 SNS에는 확인된 이메일 구독 1개가 있으나 이번에 수신 시험은 하지 않았다.
- TestFlight Sandbox 거래는 LIVE 게임 계정에 영향을 줄 수 있다. 전체 게임 계정 Sandbox 승인 정책은 12월 13일 16:11 KST 만료 예정이다.

## App Store Connect 확인

- **정식 앱:** `Shoot Shoot Hero`, Apple ID `6842834484`. `6830482659`는 `Shoot Shoot Hero Dev`다. 로그인 시작 시 이전 답변에서 DEV 앱 주소를 열었으나 로그인 후 정식 앱을 다시 선택했다. LIVE 게임 함수와 운영 알림 수신 함수의 배포된 Layer에서 정식 Apple ID를 확인했다.
- 유료 앱 계약, 은행 계좌, 대한민국 세금 양식, 미국 W-8BEN과 수익자 증명은 활성 상태다. 디지털 서비스법 정보는 심사 중이다.
- 젬 5종(`projects.ios.gems.handful`, `pouch`, `basket`, `chest`, `vault`)과 광고 제거(`projects.ios.noads.permanent`)가 등록되어 있고 서버 허용 목록과 일치한다. 각 상품 상태는 **제출 준비 중**이다. 심사 승인이나 출시 완료가 아니다.
- 정식 앱에 등록된 Production과 Sandbox 알림 URL은 LIVE Apple 알림 스택의 출력 주소와 각각 일치한다.
- 1.0.9 출시 초안에는 빌드가 아직 연결되지 않았지만, `218723293` 등 정식 출시용으로 선택 가능한 빌드가 있다. 현재 승인 후 자동 출시로 선택돼 있으므로 심사 전에 출시 방식을 확인해야 한다. 빌드 선택·앱 제출은 하지 않았다.
- 전체 계정 TestFlight Sandbox 승인 항목은 `ACTIVE`, 범위 `ALL`, 만료 2026-12-13 16:11 KST로 재확인했다. 테스트 재화는 LIVE 계정에 남을 수 있다.

## 검토된 변경 세트 — 실행하지 않음

1. `project-s-live-guest-crud`의 `ios-live-iap-preflight-20261210133051`: 현재 배포 템플릿과 기존 파라미터를 유지하면서 Apple 운영 Secret 연결, 구매 복구 및 신규 구매를 활성화한다. 검토 결과 게임 Lambda의 세 환경 변수와 해당 Secret 읽기에 한정한 IAM 정책이 변경된다. 리소스 교체는 없다. `CREATE_COMPLETE / AVAILABLE`이었으며 아직 실행하지 않았다.
2. `project-s-live-apple-iap-notifications`의 `ios-live-iap-history-preflight-20261210133216`: Production 이력 복구 이벤트 규칙 활성화와 오류 경보 추가. `CREATE_COMPLETE / AVAILABLE`이었으며 아직 실행하지 않았다. 기존 운영 보고에 따라 Production API 접근과 출시 후 검증 계획을 확인한 시점에 적용한다.

변경 세트는 준비 당시 스택을 기준으로 한다. 실행 전 현재 스택·설정·변경 목록을 다시 검토한다. 운영 배포는 점검 전환, 진행 중 요청과 독립 작업자 검토, 배포 후 검증과 복구 절차를 따라야 한다. 앱이나 상품을 출시하거나 심사를 제출하지 않았다.

## 검증

Python 3.12의 격리 환경과 가짜 AWS 자격에서 Apple 결제·알림 도메인 126건, 기존 Google 결제 도메인 67건, Google LIVE 구매 API 17건, Google Play IAP API 29건, Apple API 22건, 배포 플래그 보호 22건이 통과했다. 총 283건이며 중복 실행된 테스트는 합산하지 않았다. 모의 AWS·모의 거래를 사용한 테스트로 실제 Apple Production 결제·환불 또는 현재 배포본의 모든 코드가 로컬과 동일함을 뜻하지 않는다.

## 남은 출시 작업

1. 6개 상품과 앱을 실제 심사에 제출하기 전 상품 정보와 스크린샷, 앱 메타데이터, 심사 접근 방법을 완성한다. 1.0.9 초안에 최종 검증한 빌드를 연결하고 자동·수동 출시 방식을 확정한다. Apple은 각 유형의 최초 앱 내 구입을 새 앱 버전과 같은 제출에 포함하도록 안내한다. [Apple 앱 내 구입 심사 안내](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-in-app-purchase)
2. 실제 iPhone의 Sandbox에서 젬과 광고 제거 구매, 구매 복원, 재접속, 환불과 환불 취소 및 Android 기존 권한 회귀를 확인한다. 테스트 결과가 LIVE 계정에 남는 점을 고려한다.
3. 정식 출시 직전 각 변경 세트를 최신 상태로 재검토하고 운영 키·복구·신규 구매를 안전한 점검 절차로 적용한다. 결제 장애 시 신규 구매만 정지하고 복구는 유지하는 경로를 확인한다.
4. 정식 출시 후 가능한 즉시 Production API 인증, 실제 거래·알림과 복구를 확인하고 이력 복구 스케줄을 활성화한다. 거래 및 재화 원장을 대사한다.

상세 구현 및 기존 시험 근거: `Docs/Reports/IosAppleProductionIap-2026-12-06.md`.
