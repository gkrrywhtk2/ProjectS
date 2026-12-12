# 모바일 빌드 프로필 작업 기록 — 2026-12-04

Android DEV, Android LIVE, iOS LIVE 선택을 [프로필 설정](../../ProjectSettings/ProjectSMobileBuildProfiles.json)과 [빌드 명령](../../Tools/BuildProfiles/build.sh)으로 기록했다. 실제 사용법과 제한은 [모바일 빌드 프로필](../MobileBuildProfiles.md)에 있다.

## 검증

- 프로필의 환경·패키지·광고 ID·서버 진입 게이트·테스트 심볼·OAuth 설정, Android manifest 불일치와 iOS LIVE CocoaPods 잠금 파일 변경 차단을 Python 테스트 12개로 확인했다. 기존 Android DEV `0.1.0 (216559274)`와 Android LIVE `1.0.9 (15)`의 실제 AAB도 프로필의 bundletool·manifest 검사에 통과했다. 이 검사는 해당 AAB의 실제 게임 동작이나 최신 LIVE 서버와 OAuth 설정의 일치를 보장하지 않는다.
- 최종 프로필 명령으로 Android DEV `0.1.0 (216559275)`를 격리 빌드하고 업로드 서명과 bundletool·manifest 검사를 통과했다. AAB SHA-256은 `c434ca540f2770b3cd1a8ecd2033f60985a617d66c7e9860d8a65ea0eee246f5`다. 이는 로컬 검증 산출물이며 Google Play에 업로드하거나 실기기에서 실행하지 않았다.
- 최종 프로필 명령으로 Android LIVE `1.0.9 (16)`을 격리 빌드하고 업로드 서명과 bundletool·manifest 검사를 통과했다. AAB SHA-256은 `4a3fb9a9a4832e596b8382eab63cf1fc8aa40a1883c3c76e5fee5c941bc3328d`다. 격리 씬에서는 개발 도구가 꺼져 있고 원본 씬은 그대로다. 생성된 플레이어 코드에 서버 연결·진입 게이트와 LIVE Android Google 로그인 경로가 포함됨을 확인했다. 이는 로컬 검증 산출물이며 Google Play에 업로드하거나 실기기에서 실행하지 않았다.
- 정식 iOS Bundle ID 고정 후 Unity iOS 대상 Edit Mode 테스트 39개에서 프로필, 시작 게이트, Google Android 설정과 iOS DEV 권한이 LIVE로 섞이지 않는 조건을 검사했다.
- 임시 Bundle ID `com.example.projectsprofilesmoke`를 사용해 격리 프로젝트에서 iOS LIVE 내부 테스트용 Xcode 프로젝트를 내보냈다. 내보내기 성공, LIVE 환경·릴리스 빌드·테스트 광고 App ID, 플레이어에 포함된 서버 접속 및 진입 게이트 코드, DEV Apple 로그인 권한 미포함을 확인했다. 이는 임시 식별자의 **로컬 내보내기 검사**이며 서명·업로드·iPhone 테스트가 아니다. 원본 Main 씬의 개발 도구 설정은 변경하지 않았다.
- 정식 iOS Bundle ID를 등록한 뒤 `ios-live`로 `1.0.9 (218532991)`을 격리 빌드했다. Unity 내보내기, Xcode 아카이브, Bundle ID·버전·빌드 번호·팀·테스트 광고 App ID 및 서명 검사를 통과했고 16:52 KST Apple 업로드 성공 응답을 받았다. 새 `LIVE Internal` 그룹은 자동 배포가 꺼져 있고 계정 소유자 1명이 등록됐다. App Store Connect는 이 빌드를 `수출 규정 관련 문서 누락`으로 표시하며, 해당 상태에서는 그룹에 추가할 수 없었다. iPhone 실기기 동작은 확인 전이다.
- 기존 DEV iOS `0.1.0 (216820351)`의 메타데이터는 비면제 암호화 포함 `아니요`로 표시된다. 이번 게임 코드는 AWS 요청 인증에 SHA-256과 HMAC-SHA256을 사용한다. Google Mobile Ads iOS SDK는 DEV의 `13.11.0`에서 이번 `13.13.0`으로 달라졌고, 이번 SDK 바이너리에서 Apple의 `CCCrypt`와 `SecKeyCreateEncryptedData` 참조를 확인했다. Unity는 iOS 기본 구성과 UnityWebRequest의 암호화에 관한 별도 안내를 제공하지만, 추가 패키지·플러그인까지 같은 결론이라고 보장하지 않는다. 따라서 기존 DEV 응답을 정식 앱에 자동 복사하지 않았고, 모든 제3자 바이너리의 암호화 구현과 수출 분류는 별도 검토가 필요하다. [Unity 안내](https://docs.unity3d.com/ja/current/Manual/ios-encryption-export-regulations.html) · [Apple 안내](https://developer.apple.com/help/app-store-connect/manage-app-information/overview-of-export-compliance)
- 추가 확인: 게임의 API 통신은 `ProjectSHttpTransport`의 `UnityWebRequest`를 사용하고, `AwsSigV4Signer`의 SHA-256·HMAC-SHA256은 AWS 요청 인증용이다. Unity는 iOS의 UnityWebRequest가 NSURLSession을 이용한다고 안내한다. Google Mobile Ads `13.13.0`의 `GADBlobCrypter.o`는 Apple 시스템 함수 `CCCrypt`, `CCHmac`, `SecKeyCreateEncryptedData`를 참조한다. 이는 해당 호출에 대한 근거이며 닫힌 SDK의 모든 암호화 구현이 Apple 시스템에 한정된다는 증명은 아니다. Google User Messaging Platform은 `3.1.0`이다. Apple 시스템 외 표준·독점 암호화 구현 유무에 대한 두 SDK 버전의 공식 확인이 없으므로 App Store Connect 답변은 미확정이다. [Apple의 암호화 문서 분류](https://developer.apple.com/help/app-store-connect/reference/app-information/export-compliance-documentation-for-encryption) · [Unity iOS 안내](https://docs.unity3d.com/ja/current/Manual/ios-encryption-export-regulations.html)
- 바이너리 추가 확인: 이 빌드의 IL2CPP 생성 `System.Core.cpp`에는 관리형 `AesTransform_Encrypt128`, `mscorlib__12.cpp`에는 `RijndaelManagedTransform_EncryptData` 구현이 있다. Xcode의 UnityFramework 링크맵에서 두 함수는 `Dead Stripped Symbols`가 아닌 실제 `Symbols`에 포함되고, 링크 결과와 아카이브 내 UnityFramework의 UUID도 일치한다. 따라서 Apple 시스템 외 표준 암호화 구현이 바이너리에 **포함된 것은 확인**했다. 게임 소스에서 직접 호출은 찾지 못했으며 실제 런타임 사용 여부와 해당 포함이 Apple 질문에서 어떤 신고에 해당하는지는 이 검사만으로 확정하지 못했다. 과거 DEV 빌드의 생성 코드·링크맵에도 같은 구현이 있으나 당시 `아니요` 신고는 새 빌드의 분류 근거로 삼지 않는다.
- 최초 iOS LIVE 빌드의 CocoaPods 잠금 파일을 `Tools/TestFlight/Podfile.lock`으로 보존했다. 앞으로 LIVE Unity 내보내기 전에 이를 주입하고, 실제 잠금 내용이나 저장본이 달라지면 아카이브와 업로드를 중단한다. 잠금 적용 후 격리 Unity iOS 내보내기를 다시 실행해 잠금 파일 주입, 내보내기 성공과 CocoaPods 결과의 일치를 확인했다. 이는 추가 로컬 검사로, 두 번째 스토어 업로드는 하지 않았다. 이 잠금 보호는 최초 업로드가 끝난 뒤 도입했다.
- AWS SSO 재인증 후 읽기 전용 조회로 Android LIVE의 저장된 Web OAuth client ID가 현재 운영 게임 Lambda의 audience와 일치함을 확인했다. 저장된 LIVE API endpoint와 게스트 Identity Pool도 현재 운영 CloudFormation 출력과 일치했고, 게임 Lambda는 활성 상태, 서비스 제어는 `OPEN`이었다. 운영 함수의 도메인 및 Google IAP 레이어는 기존 v12·v6이며, 이 조회만으로 iOS 실기기 동작이나 최신 DEV 후보와의 서버 기능 동등성을 입증하지 않는다.

## iOS LIVE 빌드 기능 확인

대상은 위에 업로드한 `1.0.9 (218532991)`이며 코드와 빌드 산출물, 2026-12-04 시점의 LIVE Lambda를 읽기 전용으로 확인했다. 아래는 실기기 테스트 결과가 아니다. TestFlight 설치·실행, 광고 재생, 보상 지급·저장, 계정 연결·복구와 Apple 결제는 아직 검증하지 않았다.

### 계정 연동

- iOS용 Apple 로그인 구현은 있으나 [`AppleLoginSession.IsSupported`](../../Assets/Scripts/PlayerData/Remote/AppleLoginSession.cs)는 DEV에서만 허용하므로 이번 LIVE 빌드에서는 계정 연동을 제공하지 않는다.
- [`GoogleLoginSession.IsSupported`](../../Assets/Scripts/PlayerData/Remote/GoogleLoginSession.cs)는 LIVE에서 Android 경로만 허용하므로 이번 iOS LIVE 빌드의 Google 계정 연동도 사용할 수 없다. Android LIVE와 서버를 공유하더라도 iOS에서 같은 게임 계정을 불러오는 것은 별도 구현과 검증이 필요하다.
- [`GuestAccountView`](../../Assets/Scripts/UI/SettingUI/GuestAccountView.cs)는 지원하지 않는 연동 버튼을 숨긴다. 이번 빌드로 계정 연동이나 삭제·기기 변경 후 복구를 완료했다고 간주하면 안 된다.

### 보상형 광고

- 빌드에는 Google의 iOS 보상형 테스트 광고 단위가 설정되어 있다. 다만 [`RewardedAdEntitlements`](../../Assets/Scripts/UI/RewardedAdEntitlements.cs)는 플랫폼을 구분하지 않고 Android LIVE와 같은 앱 식별자로 Google Play 광고 제거 권한 확인을 적용한다.
- 실제 LIVE Lambda의 코드와 설정상 일반 게스트 세션에 `googlePlayLiveNoAds`가 활성화될 조건이다. Google Play 권한 제공자는 Android에서만 인증되므로, 이 iOS 빌드에서는 광고 요청과 버튼이 차단될 것으로 예상된다. 기기 재현은 아직 하지 않았으며 권한 판정 수정 후 iPhone에서 광고와 보상·재접속을 검증해야 한다.
- 광고는 테스트 설정이지만 서버는 LIVE이므로, 보상 지급이 성공하면 테스트 계정의 LIVE 게임 데이터가 변경될 수 있다.

### 결제

- 광고 제거 UI는 Google Play 구매 서비스에 의존하고, 현금 젬 상품의 구매 버튼 연결도 Android 경로에 한정된다. 이번 iOS 빌드에서는 두 상품의 Apple 구매 흐름이 준비되지 않았다.
- 기존 [`ClaimAppleIapAsync`](../../Assets/Scripts/PlayerData/Remote/RemotePlayerDataStore.cs)는 DEV의 Apple Sandbox에 한정되어 있다. iOS LIVE의 StoreKit 상품 조회·결제·서버 검증·중복 지급 방지·광고 제거 복구와 TestFlight Sandbox 검증이 필요하다. 실제 App Store Connect 상품 등록 상태는 이번 점검에서 확인하지 않았다.
- 사용자는 프랑스 출시를 하지 않기로 했다. App Store Connect의 판매 지역에 해당 결정이 반영됐는지는 확인하지 않았고, 이 결정 자체가 다른 암호화 신고 요건을 자동으로 해소하지는 않는다.

## 남은 확인

- 2026-12-04 정식 iOS Bundle ID `com.komopirates.shootshoothero`를 Apple Developer에 등록하고 [App Store Connect 앱](https://appstoreconnect.apple.com/apps/6842834484/distribution)을 새로 생성해 프로필에 고정했다. App Store의 제출 준비 버전은 기본값 `1.0`이다. 이번 TestFlight 내부 버전은 Android LIVE와 같은 `1.0.9`이며, 정식 출시 전 App Store 제출 버전과 출시용 빌드는 따로 맞춰야 한다.
- iOS LIVE 프로필은 테스트 광고를 사용하는 내부 TestFlight 전용이다. LIVE 테스트 계정의 데이터 분리와 iOS 운영 로그인·Apple 결제·운영 광고는 별도로 준비해야 한다.
- 프로필 보호는 제공한 빌드 스크립트 경로에 적용한다. Unity 일반 Build 버튼이나 다른 도구의 빌드를 자동으로 같은 방식으로 강제하지 않는다.
