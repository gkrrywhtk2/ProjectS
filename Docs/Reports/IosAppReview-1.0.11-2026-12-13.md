# Shoot Shoot Hero 1.0.11 심사 준비 기록

2026-12-13 16:22 KST · [Apple 심사 접수 내역](https://appstoreconnect.apple.com/apps/6842834484/distribution/reviewsubmissions/details/825c26b1-eb13-4851-9870-cb6cfbfaea00) · 빌드 `219306318`

**2026-12-14 현재 앱 버전은 심사를 통과하지 못한 상태다.** Apple이 Guideline 2.1에 따라 추가 정보와 실기기 영상을 요청했다. 아래 12월 13일 접수 기록은 당시 상태다. 승인 후 수동 출시 설정을 유지한다.

## 2026-12-14 추가 정보 요청과 준비 상태

- [제출 내역](https://appstoreconnect.apple.com/apps/6842834484/distribution/reviewsubmissions/details/825c26b1-eb13-4851-9870-cb6cfbfaea00)에서 빌드 `219306318`의 앱 버전은 심사를 통과하지 못했고, 함께 제출한 앱 내 구입 6개는 ‘심사 준비됨’으로 표시된다. 앱 버전의 문제가 해결될 때까지 다른 항목도 승인받을 수 없다고 콘솔에 안내되어 있다.
- Apple은 최신 OS가 설치된 실기기에서 앱 실행부터 사용자 동선, 해당하는 계정 등록·로그인·삭제, 사용자 생성 콘텐츠의 신고·차단, 유료 기능 접근을 보여 주는 영상을 요청했다. 앱의 목적과 대상, 접근 방법, 외부 서비스, 지역별 차이, 타사 권리 증빙, 앱 내 구입에 대한 설명도 회신과 앱 심사 정보의 메모에 요청했다.
- 사용자가 실기기 영상을 촬영하기로 했다. 영상은 아직 제공받지 못했으며 해당 빌드의 실기기 테스트, 계정 연동·탈퇴 및 Sandbox 구매 성공을 확인하지 않았다. 촬영에 사용할 계정도 LIVE 서버를 사용하므로 테스트 구매 결과가 남을 수 있다. 계정 삭제 요청에는 7일 유예 기간이 적용된다.
- App Store Connect에 앱 심사 정보 메모를 저장하고 같은 제출 건에 영문 회신 초안을 저장했다. 초안에 실기기 영상과 권리 증빙이 준비 중이라고 명시했다. **회신을 전송하거나 재심사를 제출하지 않았다.** 영상과 라이선스 자료, 사실관계를 확인한 뒤 초안과 메모를 완성해야 한다.
- 이용자가 정한 닉네임이 보스 랭킹과 공개 프로필에 표시된다. 닉네임 입력은 영문과 숫자로 제한하고, 설정에서 고객지원 이메일을 열 수 있다. 코드 조사에서 전용 콘텐츠 신고나 사용자 차단 기능은 확인되지 않았다. Apple의 사용자 생성 콘텐츠 규정이 이 닉네임에 적용되는지는 심사팀의 판단이 필요하다. 현재 요청의 반려 사유는 2.1이며, 1.2 위반이 통보된 것은 아니다.
- Google Cloud의 `shoot-shoot-hero-live` 프로젝트에서 OAuth 동의 화면은 ‘테스트 중’이고 등록 테스트 사용자는 한 명이었다. 심사 빌드의 iOS Google 클라이언트와 서버 클라이언트는 이 프로젝트에 속한다. 일반 계정의 Google 로그인은 제한되므로 Apple 심사 메모와 회신 초안에 명시하고 게스트 접근을 안내했다. Google은 게시를 위해 브랜딩 구성이 필요하다고 표시하며, 설정은 변경하지 않았다. 실제 기기에서 Apple 및 Google 로그인 성공 여부는 미검증이다.
- 사용자가 이전에 타사 콘텐츠에 필요한 권한을 확보했다고 확인했다. 사용한 BGMer 음악의 [출처 기록](../BGMCredits.md)과 일부 에셋의 라이선스 문서는 프로젝트에 있다. 12월 14일 [BGMer 이용약관](https://bgmer.net/terms/)은 게임의 상업적 사용을 허용한다고 명시한다. 제출 빌드 로그에서 Layer Lab, CraftPix 에셋 등도 확인되며 [CraftPix 라이선스](https://craftpix.net/file-licenses/)는 무료·구매 상품별 조건을 구분한다. 전체 사용 에셋에 대한 개별 구매·라이선스 증빙은 아직 취합하지 않았다. 라이선스 문서의 존재와 해당 계정의 구매 증빙은 구분한다.

## 빌드와 배포

- `ios-live`의 정식 번들 `com.komopirates.shootshoothero`를 LIVE 서버와 운영 광고 단위로 빌드했다. Apple 처리 완료 후 같은 빌드를 1.0.11에 연결했다. 자동 출시를 해제했다.
- 심사에 제출한 `1.0.11 (219306318)`을 재빌드 없이 [TestFlight의 LIVE Internal 그룹](https://appstoreconnect.apple.com/teams/3ff96226-1527-4a56-b9b7-f980e73982f6/apps/6842834484/testflight/groups/6cff8059-ed75-4659-90b2-becc41326e10/builds)에 추가했다. 기존 테스터 1명에게 제공되는 최신 빌드로 ‘테스트 중’을 확인했다. iPhone 설치와 실행은 미확인이다.
- 아카이브의 서버 환경은 `live`이며 iOS 보상형 광고 단위와 앱 ID가 AdMob의 운영 설정과 일치한다. TestFlight 설치 시 테스트 광고로 전환하는 코드나 1.0.11에 지정된 AdMob 테스트 모드는 확인되지 않았다. [TestFlight 결제](https://developer.apple.com/in-app-purchase/)와 [Apple 심사 결제](https://developer.apple.com/help/app-review/before-submitting-for-review/configure-in-app-purchases/)는 모두 Sandbox를 사용한다.
- 아카이브의 iOS 최소 버전은 15.0, `UIDeviceFamily`는 `[1]`, 업로드 설정은 `testFlightInternalTestingOnly=false`다. 서명, 광고 설정과 실제 리소스의 iOS 보상형 광고 단위를 확인했다. 모바일 프로필·내보내기·빌드 잠금·환불 QA 분리 테스트 28건과 빌드·업로드 백업 검증을 통과했다. 이번 빌드의 iPhone 실기기 결제와 광고 시청은 미검증이다.
- [가격 및 사용 가능 여부](https://appstoreconnect.apple.com/apps/6842834484/distribution/pricing)에서 무료, 승인 후 수동 출시, Mac·Apple Vision Pro 제외를 확인했다. 앱과 [상품 6개](https://appstoreconnect.apple.com/apps/6842834484/distribution/iaps)는 프랑스·중국 본토를 제외한 173개 지역으로 설정했다. 홍콩·마카오·대만을 포함한다. 향후 신규 지역 자동 포함은 꺼져 있다.
- 선택한 지역 수와 실제 출시 범위는 다를 수 있다. Apple의 등급 설문에서 모로코·아프가니스탄 판매 제한을 안내했다. 계산된 등급은 13+이며 국가와 OS별 표시가 달라진다. 구체적인 지역별 판매 가능 여부는 출시 전에 다시 확인한다.

## 상점과 심사 정보

- Google Play의 한국어 및 영어(미국) 간단한 설명을 프로모션 텍스트에, 자세한 설명을 설명에 옮겼다. 서버에서 다시 읽은 두 언어의 문구가 원문과 일치했다. 영어(미국)를 기본으로 저장하고 한국어 현지화를 유지했다.
- iPhone 스크린샷은 두 언어에 각각 보스, 스킬, 스테이지, 시간 제한 순으로 같은 영문 이미지 4개를 직접 연결했다. 한국어에 반복되던 두 번째 세트만 페이지에서 제거했다. 자산 보관함의 원본은 유지했다.
- 지원·마케팅 URL과 개인정보 처리방침은 언어별 공식 사이트에 연결했다. 게스트로 접근할 수 있어 로그인 필수를 해제했고, 심사 연락처와 튜토리얼·젬·광고 제거 위치를 입력했다. 사용자 캡처에서 확인한 로비의 `Ad-Free` 버튼으로 안내한다. 해당 캡처에 복원 버튼은 보이지 않아 위치에 관한 문장은 제외했다.
- 젬 120·330·720·1,560·4,200개와 광고 제거는 한국어를 유지하고 게임 내 상품명으로 영어 정보를 추가했다. 가격은 변경하지 않았다.
- [심사 전용 스크린샷](https://developer.apple.com/help/app-store-connect/reference/in-app-purchases-and-subscriptions/in-app-purchase-information/)은 사용자가 제공한 1206×2622 PNG를 올린 뒤 Apple에서 크기 오류가 발생했다. 사용자 승인 후 sips로 비율을 유지하고 양옆에 여백을 더해 1242×2688 sRGB JPEG 사본 두 개를 만들었다. 젬 5종에는 상점 사진, 광고 제거에는 전용 팝업을 지정했다. Apple의 처리 완료 이미지 크기 및 각 상품의 심사 준비 상태를 확인했다.
- 16:16 KST에 빌드 `219306318`과 6개 상품의 이름을 확인했다. [Apple의 최초 상품 제출 절차](https://developer.apple.com/help/app-store-connect/manage-submissions-to-app-review/submit-an-in-app-purchase/)에 따라 16:22 KST에 동일한 심사 건으로 제출했다. 접수 항목은 iOS 앱 1.0.11, Remove Ads, Gems Handful, Gems Pouch, Gems Basket, Gems Chest, Gems Vault다.
- 중국 본토를 제외하고 다시 검사했을 때 남은 앱 버전 차단 항목은 [앱이 수집하는 개인정보](https://appstoreconnect.apple.com/apps/6842834484/distribution/privacy)였다. 답변 게시 후 앱 버전이 사전 검사를 통과해 제출 초안에 들어갔다.

## 개인정보 설문 검토 근거

[게임의 처리방침](../Legal/Revisions/2026-12-12/PrivacyPolicy-ko.md), [Apple의 수집·추적 정의](https://developer.apple.com/app-store/app-privacy-details/), [Google의 광고 데이터 안내](https://developers.google.com/admob/ios/privacy/data-disclosure)와 빌드에 포함된 네 개의 개인정보 매니페스트를 대조했다. 아래는 검토용이며 실제 사용하는 SDK 기능, 수집 범위와 목적을 최종 답변에 반영한다.

앱 소유자가 타사 추적과 데이터 중개인 제공이 없다고 확인하고 게시를 승인했다. 데이터 유형 11개의 목적과 연결 여부를 입력해 Apple의 게시 완료 표시를 확인했다. 충돌 및 실적 데이터는 사용자와 연결되지 않음, 나머지 9종은 연결됨으로 기재했다. 추적 목적으로 사용하는 항목은 없다고 답했다. 데이터 처리 방식이 바뀌면 공개 답변도 갱신한다.

| 항목 | 확인한 근거 | 검토할 사항 |
| --- | --- | --- |
| 사용자 ID, 게임 플레이 콘텐츠 | 게스트 ID, 표시 이름, 저장 데이터, 순위 및 점수 | 계정과 연결되는 앱 기능. 외부 로그인 토큰과 장기 보관 식별자를 구분한다. |
| 구입 내역 | 거래와 게임 계정 연결, 구매 확인·지급·복원 | 카드 정보는 게임이 받지 않는다. Unity 매니페스트의 분석 목적이 이 빌드에서 쓰이는지 확인한다. |
| 대략적인 위치 | IP로 계산한 국가 코드, Google 광고와 로그인 SDK | 서버의 프로필에 연결되는 국가 정보와 광고·진단 목적을 구분한다. |
| 기기 ID, 광고 데이터, 제품 상호 작용 | Google Mobile Ads 13.13.0, UMP 3.1.0, Unity | 광고 제공·분석과 앱 기능을 항목별로 구분한다. 기기 ID의 추적 여부는 아래 참고. |
| 충돌, 성능 및 기타 진단 데이터 | Google Mobile Ads와 UMP의 진단 항목, Unity 엔진 진단 | 광고 SDK 단독 데이터와 Unity의 사용자 연결 여부가 다르다. |
| 연락처, 기타 사용·데이터 항목 | Google Sign-In 매니페스트, 사용자가 직접 선택하는 지원 이메일 | 기본 로그인에서 실제로 수집·보유되는 항목, 선택적인 외부 문의의 신고 조건을 검토한다. 전화번호 등 SDK의 가능한 수집 범위 전체를 게임이 직접 저장한다고 간주하지 않는다. |

Google Mobile Ads 매니페스트는 기기 ID의 추적 플래그를 켜고 있다. 빌드의 Info.plist에는 `NSUserTrackingUsageDescription`이 없고 직접 ATT 승인을 요청하는 코드도 발견되지 않았다. [광고 동의 처리](../../Assets/Scripts/UI/RewardedAdConsentCoordinator.cs)는 UMP 확인 후 [청소년 보호 설정](https://support.google.com/admob/answer/6219315?hl=en)을 적용한다. 개인 맞춤 광고 및 리마케팅을 사용하지 않는 설정이다. SDK가 다른 회사 데이터와 결합하는지 실기기에서 확인하지는 못했다. [Apple 추적 기준](https://developer.apple.com/app-store/user-privacy-and-data-use/)에 해당하는 동작이 발견되면 해당 처리를 중지하고 권한 요청 및 공개 답변을 재검토한다.

Google의 광고 안내는 SDK 13.12.0 기준으로 성능 데이터의 사용자 연결 가능성을 설명한다. 실제 13.13.0 아카이브의 광고 및 UMP 매니페스트는 실적 데이터를 연결하지 않는 것으로 선언한다. 기타 진단 데이터에는 Unity가 연결됨, 광고 SDK가 연결 안 됨을 선언했다. Unity 엔진 진단은 활성화되어 있고 Unity Analytics와 클라우드 충돌 보고는 꺼져 있다. [Google 로그인 공개 항목](https://developers.google.com/identity/sign-in/ios/app-privacy)과 기본 요청 범위, 외부 고객 문의, 직접 마케팅 여부도 게시 전에 함께 대조한다.

## 출시 전 운영 확인

- iOS AdMob 테스트 모드가 꺼져 있고 1.0.11은 테스트 대상에 등록되지 않았다. 아카이브에서 운영 앱 ID 끝자리 `9056583465`, 보상형 광고 단위 끝자리 `2491175112`를 콘솔과 대조했다. 앱은 아직 ‘검토 필요’ 및 ‘광고 게재가 제한됨’ 상태다. 공개 후 App Store 페이지를 AdMob에 연결하고 검토 및 지역별 동의 메시지 상태를 확인한다. 실제 광고 송출은 미검증이다.
- AdMob 콘솔의 게시자 선언을 [app-ads.txt](../../LegalSite/src/app-ads.txt)에 저장했다. 임시 빌드에서 기존 39개 파일이 동일함을 확인했다. 공식 사이트에 인증 파일 한 개만 게시했고 [공개 주소](https://d2wx9yigc6yy84.cloudfront.net/app-ads.txt)에서 HTTP 200, text/plain 및 선언 내용 일치를 확인했다. Google의 크롤링과 인증 완료 여부는 별도 확인이 필요하다.
- AWS에서 기존 전체 계정의 Sandbox 승인이 16:11:51 KST에 만료된 것을 확인했다. [Apple의 심사 결제 안내](https://developer.apple.com/help/app-review/before-submitting-for-review/configure-in-app-purchases/)에 따라 사용자가 7일 연장을 승인했다. 2026-12-13 16:20:59 KST부터 **2026-12-20 16:20:59 KST**까지 정식 iOS 전체 게임 계정의 서명된 Sandbox 거래를 허용했다. DynamoDB 일관된 읽기로 범위·상태·기간 168시간을 확인했다. 테스트 접근 제어 모의 검사 5건이 통과했다. TestFlight 사용자도 포함되며 Sandbox 테스트 보상이 LIVE 계정에 남을 수 있다.
- AWS의 실제 게임 Lambda에서 Sandbox 설정이 켜져 있고 운영 신규 결제와 구매 복구는 계속 꺼져 있음을 재확인했다. **수동 출시 전** [운영 전환 검토](IosProductionIapPreflight-2026-12-10.md)에 따라 사용자의 승인을 받아 운영 결제와 복구를 준비하고 전체 Sandbox 허용 범위를 정리한다. 심사가 만료 시각 이후까지 이어지면 새 게스트의 심사 결제 가능 여부를 재점검한다.
