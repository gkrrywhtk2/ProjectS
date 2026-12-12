# iOS Sandbox 환불 QA

이 도구는 정식 앱의 LIVE 게임 서버와 Apple Sandbox 결제 알림을 이용해 환불을 시험한다. 정식 출시 빌드에 환불 요청 기능을 추가하지 않는다.

## 격리

- `ios-live-refund-qa`는 정식 앱 `com.komopirates.shootshoothero`, LIVE 서버, 테스트 광고와 내부 TestFlight 전용 배포를 사용한다. App Store 심사 후보로 사용하지 않는다.
- `PROJECTS_IOS_REFUND_QA` 플레이어 정의, Swift 브리지, `ProjectSRefundQAEnabled`, 소모품 거래 이력 설정 및 `shootshoothero-refund-qa` URL 스킴은 이 프로필에만 적용한다. 일반 앱에 해당 설정이 있으면 빌드·아카이브·업로드 검사에서 중단한다.
- `Main` 씬의 사용자가 배치한 `Settings/Button_Customer_TestRefund`는 QA 빌드에서만 환불 진입점으로 표시한다. 그 밖의 실행에서는 버튼을 숨긴다. 기존 고객센터 버튼의 메일 동작은 유지한다.
- QA 딥링크는 `shootshoothero-refund-qa://open`이다. 이는 HTTPS 웹 페이지나 배포된 웹 링크가 아닌 앱 전용 URL 스킴이다. iPhone에서 해당 링크의 실제 전달은 기기 검증이 필요하다.

## 빌드와 시험

사용자가 빌드를 요청했을 때만 `Docs/TestFlightBuildPolicy.md`의 사전 점검을 완료한다. 정식 앱의 App Store Connect에서 최고 빌드 번호와 처리 중인 업로드를 확인한 뒤:

```sh
bash Tools/BuildProfiles/build.sh ios-live-refund-qa <정식_앱의_최고_빌드번호>
bash Tools/TestFlight/build.sh upload <출력된_버전-빌드번호> refund-qa
```

TestFlight 처리 완료와 `LIVE Internal` 제공을 확인하고 iOS 16 이상에서 시험한다. 게임 로그인 후 설정의 테스트 환불 버튼 또는 QA 딥링크를 이용한다. Apple이 검증한 해당 게임 계정의 미환불 Sandbox 거래만 목록에 나타난다. 사용자가 상품·구매 시각을 확인하고 거래를 직접 선택해 Apple 화면에서 요청한다. 동일 계정의 기존 Apple·Google 권한과 거래 상태도 확인한다.

Apple의 요청 접수는 환불 승인이나 서버 반영이 아니다. 거래별 환불 전후 젬·광고 제거 상태와 Sandbox `REFUND` 알림의 서버 처리 결과를 따로 확인한다. 테스트 구매·환불은 실제 금액을 청구하지 않지만 LIVE 게임 계정의 재화·권한은 바뀔 수 있다. Sandbox 거래 목록이 없는 경우 다른 게임 계정의 거래를 임의로 사용하지 않는다.

## 현재 검증 범위

2026-12-11 기준 프로필의 정적 검사와 Swift 타입 검사만 수행했다. Unity/Xcode 빌드·업로드, 실제 iPhone의 버튼·딥링크·글꼴과 StoreKit 화면, Apple 실제 Sandbox 환불 및 서버 반영은 아직 확인하지 않았다.

2026-12-12: 정식 앱의 내부 TestFlight 전용 `1.0.10 (219218901)`을 `ios-live-refund-qa`로 빌드·업로드했고, App Store Connect에서 `LIVE Internal` 그룹의 `테스트 중` 상태를 확인했다. 정식 앱 ID, LIVE 서버, 테스트 광고 및 환불 QA 브리지 포함을 빌드 기록에서 확인했다. 해당 빌드는 App Store 심사 후보가 아니다. LIVE의 Sandbox 결제 허용은 전체 게임 계정에 대해 2026-12-13 16:11:51 KST까지 활성화된 것으로 확인했으며, Sandbox 알림 수신·처리·이력 복구 리소스도 활성화되어 있다. 실제 iPhone 설치·버튼·딥링크·StoreKit 환불 화면 및 Apple 알림의 서버 반영은 아직 검증하지 않았다.
