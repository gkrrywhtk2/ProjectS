# iOS 출시를 위한 개인정보 처리방침 변경 초안

이 문서는 검토용 초안이며 공개된 처리방침을 변경하지 않는다. 현재 공개본은 Android UMP와 Google Play 결제만 구체적으로 설명한다. iOS의 Apple 로그인, Apple 인앱 결제와 iOS UMP 실행을 추가하고 각 언어의 내용 및 실제 운영 설정을 대조한 뒤 공개 절차를 진행해야 한다.

## 한국어 문구 후보

### Apple 로그인

Apple 로그인을 선택하면 앱은 Apple이 발급한 신원 토큰과 인증 코드를 게임 서버에 전송하여 계정 인증 및 연결을 요청합니다. 서버는 Apple을 통해 해당 인증 정보를 검증하고 Apple 계정 식별자의 해시값을 게임 계정과 연결하는 데 사용합니다. Apple 인증 연결의 철회가 필요한 경우를 위해 Apple이 발급한 갱신 토큰은 서버에서 암호화해 보관할 수 있습니다. 로그인 유지에 필요한 세션 정보는 기기의 Apple Keychain에 보관됩니다. Apple의 개인정보 처리에 관한 자세한 내용은 Apple 개인정보 처리방침을 확인해 주세요: https://www.apple.com/legal/privacy/.

### Apple 인앱 결제

App Store 인앱 결제의 확인, 복구 및 환불 처리를 위해 Apple이 서명한 거래 정보, 거래 ID, 상품 ID, 앱 식별자, 구매 시각과 상태, 게임 계정과 거래를 연결하는 토큰 및 지급 또는 권한 상태를 처리할 수 있습니다. 게임 서버는 Apple의 서명과 거래 상태를 검증하고, 중복 지급 방지와 복구·환불 처리를 위해 필요한 거래 기록을 보관합니다. 결제 수단 정보는 Apple이 처리하며 게임 서버는 카드번호나 은행 계좌번호를 받지 않습니다.

### 광고 동의

Android와 iOS 앱은 실행 시 Google User Messaging Platform(UMP)으로 동의 정보를 갱신하고, 필요한 개인정보 메시지를 광고 요청 전에 표시합니다. Google이 요구하는 지역에서는 설정 화면에서 개인정보 선택 화면을 다시 열 수 있습니다. UMP는 선택 상태를 기기에 저장하고 필요한 동의 신호를 Google에 전달할 수 있습니다. Google Mobile Ads SDK는 IP 주소와 대략적인 위치, 앱·광고 상호작용, 진단 정보, 광고 ID 및 기기 식별자 등을 처리할 수 있습니다. 동의 절차가 광고 요청을 허용하기 전에는 광고를 요청하지 않습니다.

## English draft

### Sign in with Apple

If you choose Sign in with Apple, the app sends the identity token and authorization code issued by Apple to the game server to authenticate and link the account. The server verifies the credentials with Apple and uses a hash of the Apple account identifier to link the game account. An Apple-issued refresh token may be stored encrypted on the server so that the authorization can be revoked when needed. Session information needed to remain signed in is stored in the device's Apple Keychain. For Apple's handling of personal information, see https://www.apple.com/legal/privacy/.

### Apple In-App Purchase

To verify, restore, and process refunds for App Store In-App Purchases, we may process Apple-signed transaction information, transaction and product identifiers, app identifier, purchase time and status, a token linking the transaction to a game account, and grant or entitlement status. The game server verifies Apple's signature and transaction status and retains the transaction records needed to prevent duplicate grants and support recovery and refunds. Apple handles payment-method information; the game server does not receive card or bank account numbers.

### Advertising consent

On Android and iOS, the app updates consent information through Google User Messaging Platform (UMP) at launch and shows any required privacy message before requesting ads. Where Google requires it, Settings provides an entry point to reopen privacy options. UMP may store the choice on the device and send required consent signals to Google. Google Mobile Ads SDK may process IP address and approximate location, app and ad interactions, diagnostics, advertising ID, and device identifiers. The app does not request ads until the consent flow permits them.

## 검토·반영 사항

- Apple 로그인은 `project_s_apple_auth.py`와 iOS Keychain 구현, Apple 결제는 서버 원장 및 클라이언트 복구 기록과 대조했다. 실제 운영 Apple 결제 스위치는 아직 꺼져 있다.
- iOS UMP 코드는 출시 후보에 추가했으며 실제 기기와 필요한 지역의 동의·거부·설정 재진입 검증은 아직 끝나지 않았다.
- Apple 거래 관련 기록과 알림 로그의 실제 보유 기간·파기 조건, 탈퇴 시 연결 철회 및 관계 법령상 보존 사항은 공개 전 재확인한다. 확정되지 않은 기간을 임의로 기재하지 않는다.
- `LegalSite/privacy_live_overrides.py`, `Docs/Legal/PrivacyPolicy-*.md` 및 전체 공개 언어에 일관되게 반영하고 번역을 검토한다. 이 초안만으로 다국어 공개 페이지가 변경되지는 않는다.
- AdMob의 기존 유럽 및 미국 주 메시지는 Android 앱만 연결돼 있다. iOS의 유럽 및 미국 주 메시지는 각각 별도 초안으로 저장했다. 유럽 초안에는 현재 공개 주소를 연결했으나 해당 주소의 본문은 아직 iOS에 맞게 개정되지 않았다. 본문 개정·번역·검토 후 메시지들을 검증하고 게시한다. Android에 이미 게시된 메시지는 이 초안으로 변경하지 않았다.
- 공개 배포 스크립트 `Infrastructure/scripts/deploy_legal_site.sh`는 문서 원문·번역에 대한 소유자 승인을 요구한다. 승인 전 이 초안을 공개 처리방침으로 배포하지 않는다.
