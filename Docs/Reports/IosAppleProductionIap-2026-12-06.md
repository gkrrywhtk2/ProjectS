# iOS Apple 운영 결제 준비 — 2026-12-06

## 범위와 현재 상태

정식 앱 `com.komopirates.shootshoothero`와 Android는 LIVE 게임 계정을 공유한다. 정식 앱의 내부 TestFlight도 LIVE 게임 서버에 연결하지만 Apple 결제는 Sandbox다. 사용자는 이전 TestFlight 빌드의 iPhone 테스트를 마쳤고 크게 문제가 없어 보인다고 알렸다. 항목별 추가 결과는 별도로 전달받지 않았다.

Apple Production 거래의 검증·지급·환불 처리 코드는 구현해 DEV와 LIVE에 배포했으나 **운영 구매 및 운영 구매 복구 기능은 둘 다 꺼져 있다.** `AppleIapLiveRecoveryEnabled=false`, `AppleIapLiveCheckoutEnabled=false`, `AppleIapLiveSecretArn`은 현재 게임 스택에 비어 있다. 운영 API 자격 증명 자체는 별도 AWS Secrets Manager에 존재한다. 배포만으로 iOS 실결제가 가능해진 것은 아니다.

## 구현

- Apple이 서명한 거래의 앱 ID, 환경, 상품, 계정 토큰을 확인하고 Apple Server API의 현재 거래 상태를 조회한 후 서버 원장에 젬 또는 영구 광고 제거를 지급한다. 거래 ID는 계정에 한 번만 귀속된다. 응답 유실이나 재요청에도 중복 지급되지 않는다.
- 구매 복구는 인증된 기존 게임 계정과 Apple 거래의 계정 토큰을 맞추고 서버에서 확인한다. iOS 광고 제거 팝업에 사용자가 직접 실행하는 `구매 복원`을 추가했다. 다른 게임 계정으로 결제 권한을 자동 이전하는 기능은 구현하지 않았다.
- Apple Production, Apple Sandbox, Google의 광고 제거 기록을 분리한다. Apple 또는 Google이 유효한 운영 권한을 보유한 동일 게임 계정은 양쪽 플랫폼에서 광고 제거를 사용할 수 있다. 한 스토어의 환불이 다른 스토어의 권한을 제거하지 않는다. TestFlight 전용 권한은 운영 Apple 권한으로 취급하지 않는다.
- 환불과 환불 취소는 서명 검증, 거래별 기록, 조건부 트랜잭션 및 최신 알림 시각으로 처리한다. 구매 지급 전 환불이 먼저 도착하면 먼저 거래 차단 기록을 남긴다. 일부분 환불의 젬 회수는 원래 지급량에 비례하며, 이미 젬을 사용한 경우에는 기존 Google 환불 원장처럼 잔액이 음수가 될 수 있다. 모호한 상태는 자동으로 추정하지 않고 대기·알림한다. 미지급 또는 미지원 이벤트도 조용히 버리지 않는다.
- Apple 알림은 환경별 HTTPS 엔드포인트에서 검증 후 영구 대기열에 저장한다. 일정 실행 작업이 처리하고, 누락 알림은 Apple 기록에서 다시 읽는다. 장애 및 실행 중단은 CloudWatch 알람과 기존 운영 SNS로 알려 준다. 동시 작업은 DynamoDB 임대로 제한하고 계정의 Lambda 동시 실행 한도 10에 맞춰 작업 시각을 분산했다.
- 서버 배포 스크립트는 Apple 운영 결제 스위치와 비밀 ARN을 명시적 변경 사유 없이 바꾸지 않는다. 신규 구매를 중단하더라도 이미 결제된 거래의 복구를 유지할 수 있도록 스위치를 분리했다.

## 배포와 검증 결과

- 정식 앱 `Shoot Shoot Hero`의 LIVE 서버 연결 내부 TestFlight 빌드 `1.0.9 (218712287)`를 업로드했다. Apple의 빌드 처리가 끝난 뒤 기존 사용자 승인에 따라 표준 암호화·프랑스 미배포 신고를 적용하고 `LIVE Internal`에 추가했다. App Store Connect에서 상태 `테스트 중`, 그룹 `LIVE Internal`, 초대 1명을 확인했다. 실제 iPhone 설치·이번 빌드의 구매 복원 검증은 아직 사용자의 테스트가 필요하다.
- 서버 공통 도메인 후보 SHA-256: `6db3bb50ec76407a53af089363a8dc40f61d8c712bdda040a411803c04e15530`. Apple 검증 레이어 후보: `28098b73b47a845725bd3d3e65e5a0c0189ed421572307eab4dc14df4702e1ba`. 기존 운영 레이어를 기준으로 지정된 Apple 관련 파일만 덮어썼고 기존 Google 레이어와 44개 중복 파일이 동일함을 검사했다. 후보 명세: `Builds/ServerReleaseBaselines/2026-12-06-apple-production-candidate-v2/manifest.json`.
- DEV와 LIVE에 배포된 게임 Lambda의 `index.py` SHA-256은 `d59c3ac3c814e81404dbfa7541cedba09e600277e0d01976b0e0219bb7e53ab9`다. 전체 함수 ZIP을 동일하게 승격했다는 의미는 아니다. 이 해시는 `Builds/ServerReleaseBaselines/2026-12-06-apple-production-candidate/deployed-index-sha256.txt`에도 기록했다. LIVE는 점검 상태에서 기존 요청의 최대 실행 시간과 캐시 대기를 거쳐 배포한 뒤 `OPEN`으로 복원했다. 기존 Lambda 환경 변수와 Google LIVE 결제 설정은 배포 전과 같다.
- DEV의 신규 격리 게스트로 부트스트랩, iOS/Android 접속 표시, 서버 재화 조회와 기존 이관 차단 검사를 통과했다. LIVE Lambda는 익명 요청에 401을 반환해 함수 초기화와 인증 경계가 동작하는 것을 확인했다. LIVE Android 실기기의 새 구매·환불을 이번 배포 후 다시 수행한 것은 아니다.
- Apple 관련 서버 단위 검사 125건, API·인증·Android 결제·배포 보호 관련 검사 105건, 임대·알림 인프라 검사 10건, Unity EditMode 133건이 통과했다. Unity 검사에는 복원 중 연결 끊김과 한국어·영어·일본어 전환 및 재활성화 검사가 포함됐다. 일부 검사는 같은 시나리오를 포함한다. 테스트 결과는 가짜 Apple 거래와 격리 환경을 포함하며 실제 Production 거래 검증 완료를 의미하지 않는다.
- iOS 구매 복원 버튼의 새 문구는 기존 현지화 테이블과 Action 폰트 역할을 사용한다. Unity Editor 프리뷰에서 11개 언어의 버튼 문구 영역을 검사했고 한국어·영어·일본어 화면도 별도로 관찰했다. 프리뷰는 실제 iPhone 입력·복구 성공의 대체 증거가 아니다. 기존 태국어 설명 문구의 일부 글리프는 해당 격리 프리뷰에서 누락되어 전체 화면의 태국어 회귀 통과로 표시하지 않는다.
- App Store Connect 정식 앱에 Sandbox 및 Production 알림 URL을 각각 등록하고 새로 고침 후 유지됨을 확인했다. 유효하지 않은 서명은 두 엔드포인트에서 HTTP 400으로 거부됐다. Apple이 보낸 실제 Sandbox `TEST` 알림의 전달 결과는 `SUCCESS`, 검증된 대기열 기록은 `PROCESSED`/`TEST`였다. Sandbox 기록 조회 및 Sandbox/Production 대기열 작업의 AWS 실행도 확인했다.
- LIVE에 이미 기록된 정식 앱 Sandbox 젬 구매 한 건과 광고 제거 구매 한 건을 Apple Sandbox Server API에서 다시 조회해 서명, 앱 ID, 상품, 게임 계정 토큰 및 거래 ID의 일치를 확인했다. 이는 Sandbox에서의 현재 거래 확인이며 Production 결제 검증 결과가 아니다.
- 자동 실행 상태: Sandbox 대기열과 Sandbox 알림 기록 복구, Production 대기열은 켜져 있다. **Production 알림 기록 복구는 꺼져 있다.** 출시 전 Production Server API 테스트 호출은 HTTP 401을 반환했고 실제 Production 거래·환불은 발생하지 않았다. Apple 담당자는 첫 운영 출시 전 Production API 접근이 허용되지 않는다고 안내한다: <https://developer.apple.com/forums/thread/806452>. 해당 401을 실제 자격 증명의 최종 검증 성공으로 해석하지 않는다.
- 정식 TestFlight의 모든 게임 계정에 대한 Sandbox 결제 승인 정책은 현재 만료 기한이 있는 상태다. 이 정책은 2026-12-13 16:11 KST에 만료된다. Sandbox 결제 결과가 LIVE 재화에 기록될 수 있으므로 출시 전에 전체 허용 정책과 심사 계정 접근 방식을 다시 검토해야 한다.

## 출시 전후에 남은 작업

1. 이번 새 TestFlight 빌드를 설치해 같은 게임 계정의 젬 테스트 구매, 광고 제거 테스트 구매 및 `구매 복원`, 재접속을 실제 iPhone에서 확인한다. TestFlight 결제는 Sandbox다.
2. Apple Sandbox의 실제 구매·환불·환불 취소 알림이 들어왔을 때 원장과 광고 제거 권한, Android의 기존 권한 유지, 누락 알림 복구 및 경보를 확인한다. `TEST` 알림 성공만으로 환불 처리를 검증했다고 보지 않는다.
3. App Store 심사에 필요한 앱·상품 메타데이터, 유료 앱 계약·세금·은행 상태, 정식 운영 광고와 별도의 App Store 제출 가능한 `ios-live` 빌드를 완료한다. 내부 전용 TestFlight 빌드는 출시용이 아니다.
4. 출시 직전 운영 검토를 마치면 LIVE의 Apple 복구와 신규 구매 설정 및 `AppleIapLiveSecretArn`을 명시적 사유로 활성화하고, Sandbox의 전체 계정 허용 범위를 정리한다. 결제 복구는 신규 구매 정지와 별도로 유지한다. 운영 중 기능을 끄는 경우에도 이미 결제된 거래의 복구 경로를 먼저 보존한다.
5. 앱 출시 후 가능한 즉시 Production API 인증, 서명된 테스트 알림, 실제 거래 1건, 중복 지급 방지와 환불·복구 운영 절차를 검증하고 Production 알림 기록 복구 스케줄을 켠다. Production 최초 조회 시작 시각은 알림 URL 설정 이전이며 보존 기간 초과 시 조용히 건너뛰지 않고 알림을 낸다. 자동 출시 설정이라면 출시 전에 위 스위치와 감시 준비를 마쳐야 한다.

## 복구와 제한

이전 게임 스택 템플릿·파라미터·Lambda 설정·API stage·서비스 제어 상태와 점검 전후 기록은 `Builds/ServerReleaseBaselines/2026-12-06-apple-production-candidate/`에 보관한다. 이전 함수의 계층은 `Builds/ServerReleaseBaselines/2026-12-06-ios-testflight-fix-566c261400de/live/`에도 보관돼 있다. 롤백은 실제 플레이어 계정과 이후 결제 원장을 삭제하거나 과거로 되돌리는 작업이 아니다. Apple 거래 검증이나 환불 알림이 불명확하면 실결제 활성화를 중단하고 남은 거래를 조사한다.
