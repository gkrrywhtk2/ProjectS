# iOS 출시 후보와 모바일 빌드 설정 — 2026-12-06

## 빌드 설정

- `android-dev`, `android-live`, `ios-dev`, `ios-live` 및 정식 앱 내부 전용 `ios-live-testflight`를 저장 프로필로 유지한다. 앱 식별자·서버·배포 용도·광고 모드가 맞지 않으면 프로필 검사가 중단된다. iOS DEV와 Android DEV는 각자의 개발 앱·DEV 서버이며 정식 iOS TestFlight와 정식 배포본은 LIVE 서버다.
- `ios-live`는 정식 앱 `com.komopirates.shootshoothero`, LIVE 서버와 iOS 운영 광고 ID를 사용하는 App Store 후보 경로다. 내부 전용으로 표시하지 않고 업로드하며 TestFlight에서 검증한 App Store Connect 빌드 번호를 심사에 재사용할 수 있도록 했다. `ios-live-testflight`는 별개의 내부 전용 테스트 광고 경로다.
- Android LIVE 광고 ID는 AdMob의 `ShootShootHero` Android 앱 및 `Rewarded_Shared`와 일치하는 `ProjectSettings/ProjectSAndroidLiveAds.json`에 고정했다. Android 운영 빌드 시 기존 Unity 에셋 및 빌드 전후 사본과 대조한다. iOS 운영 ID는 `ProjectSettings/ProjectSIosLiveAds.json`에 별도로 보관하며 격리 빌드에서 이 값을 적용한다. 두 플랫폼 모두 AdMob 앱 ID와 보상형 단위를 계정 화면과 대조했다.
- 출시 후보의 Unity 생성 설정, 아카이브 `Info.plist`의 광고 앱 ID 및 실제 `Data/resources.assets`의 iOS 운영 보상형 단위를 검사한다. 프로필·운영 광고 설정·CocoaPods 잠금 파일이 빌드 이후 바뀌면 아카이브나 업로드를 중단한다. App Store 후보의 Xcode 업로드 옵션은 `testFlightInternalTestingOnly=false`이며 내부 전용 빌드는 `true`다.
- 2026-12-06 기준 `ios-live` 아카이브는 `1.0.9 (218714145)`다. 앱 이름 `ShootShootHero`, 정식 Bundle ID, Apple 팀·Apple 로그인 entitlement와 운영 AdMob App ID·보상형 단위를 확인했다. 아카이브는 개발 서명 상태이고 Xcode가 App Store Connect 업로드 시 배포용으로 처리한다. 이 결과만으로 App Store 심사 승인이나 실제 기기 성공을 뜻하지 않는다.
- App Store Connect 업로드가 성공해 표준 암호화와 프랑스 미배포를 신고하고 `LIVE Internal` 그룹에 추가했다. 그룹의 빌드 목록에서 `테스트 중`과 내부 전용 표시가 없는 것을 확인했다. 앱 버전 초안을 `1.0`에서 `1.0.9`로 맞춘 뒤 App Store의 빌드 선택 화면에서 `218714145`가 선택 가능한 반면 내부 전용 빌드는 선택 불가인 것을 확인했다. 실기기 검증 전이므로 빌드를 심사 초안에 붙이거나 심사를 제출하지 않았다. 현재 App Store 버전 초안에는 승인 후 자동 출시가 선택돼 있어 심사 제출 전에 출시 방식을 확인해야 한다.
- 실제 아카이브의 `Data/resources.assets` SHA-256은 `9542182e5a1fc4567c5a653d72c496001bb757bc58f22c548e25d9018140f80b`다. 이는 로컬 아카이브 자원 파일의 식별값이며 Apple이 처리한 전체 빌드의 해시나 실기기 검증 증명이 아니다.

## 광고와 개인정보

- AdMob의 앱 테스트 모드를 `ShootShootHero iOS` 마케팅 버전 `1.0.9`에만 켰다. Android는 대상이 아니다. App Store 후보의 운영 광고 단위로 테스트할 때 반드시 실제 테스트 표시를 확인한다. 이 모드에서는 해당 iOS 버전 전체가 광고 수익을 얻지 못하므로 출시 전에 사용 중지하고 반영을 확인해야 한다. [Google 안내](https://support.google.com/admob/answer/17080939)
- AdMob 화면의 Android와 iOS 앱은 모두 `검토 필요`, `스토어를 추가하여 한도 해제`로 표시됐다. Android 앱도 현재 스토어 연결 여부를 별도로 확인해야 한다. iOS는 App Store 공개 후 실제 스토어 페이지를 연결하고 심사 결과를 확인한다. 출시 전에 제한으로 인한 광고 미노출이 발생할 수 있으며 테스트 모드를 켠 것만으로 송출 성공이 보장되지는 않는다.
- iOS에서도 앱 시작 시 UMP 동의 상태를 갱신하고 필요한 경우 메시지와 개인정보 선택 진입점을 사용하도록 기존 Android 경로를 확장했다. Unity Editor 콜백 검사는 통과했지만 iOS 실기기의 각 지역별 동의·거부·개인정보 선택 화면은 아직 검증하지 않았다.
- AdMob의 게시된 유럽 및 미국 주 개인정보 메시지는 Android 앱에만 연결돼 있다. iOS용 유럽·미국 주 메시지를 각각 별도 초안으로 저장했다. 유럽 초안에는 기존 개인정보 처리방침 주소와 동의 거부 선택지를 준비했다. 두 초안은 게시되지 않았다. 공개 처리방침은 Apple 로그인·결제와 iOS UMP를 설명하지 않으므로 메시지 게시 전 문서와 모든 공개 언어의 업데이트가 필요하다. 검토용 초안은 `Docs/Legal/IosPrivacyChangesDraft-2026-12-06.md`다. 기존 Android 메시지는 수정하지 않았다.

## 검증과 남은 일

- 저장 프로필·서버 설정의 다섯 조합 검사를 통과했다. Python 빌드 프로필·광고 ID·배포 옵션·잠금 파일 검사 25건, Unity EditMode 62건, 기존 UMP Editor 대체 구현의 PlayMode 1건이 통과했다. 이번 작업에서 Android 실기기나 새 Android AAB를 테스트하지 않았다.
- Apple 운영 결제는 여전히 비활성 상태다. TestFlight의 Apple 구매는 Sandbox이며 테스트 젬은 LIVE 게임 계정에 기록될 수 있다. 전체 게임 계정의 TestFlight Sandbox 구매 허용은 2026-12-13 16:11 KST에 만료되도록 설정된 상태로 기록돼 있다. 만료 후 테스트가 필요하면 현재 서버 정책을 확인해 다시 설정해야 한다. 앱 테스트 모드는 광고에만 적용된다.
- iPhone에서 새 빌드의 테스트 광고 표시, 에너지·일반/고급 상자 보상 및 재접속 후 보존을 확인한다. 광고 제거를 보유한 계정은 광고를 건너뛸 수 있으므로 광고 재생 자체를 확인할 때는 광고 제거를 보유하지 않은 계정이 필요하다. 테스트 광고가 확인되지 않으면 광고를 클릭하지 않는다.
- 별도의 Sandbox 환불 시나리오, Apple 운영 결제 활성화, App Store 메타데이터·상품 심사, 국가·지역 및 iOS 광고 동의 메시지·정책 확인을 거친 뒤 출시한다. 이 단계는 빌드 업로드와 별개다.
