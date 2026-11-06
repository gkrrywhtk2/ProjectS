# Shoot Shoot Hero Google 계정 연동 기획

2026년 11월 4일 · 개발 환경 1차 범위

iOS 개발 빌드에서 Google 신규 로그인, 게스트 전환, 기존 Apple 계정에 Google 추가를 먼저 검증한다. Android도 같은 서버 계약을 사용한다. 같은 개발 환경에서 동일한 Google 계정으로 접속하면 플랫폼에 관계없이 같은 게임 UID와 서버 진행 데이터를 불러온다. 현재 iOS TestFlight 배포 경로를 첫 실기기 검증에 사용하고, Android 기기 간 복원까지 통과한 뒤 운영 배포를 준비한다.

## 플레이어 동선

| 시작 상태 | 조작 | 기대 결과 |
| --- | --- | --- |
| 최초 실행 또는 로그아웃 | 타이틀에서 Google 선택 | 기기에서 Google 계정을 선택한다. 기존 연동 계정이면 원래 UID로 접속한다. 미연동 계정이면 신규 가입 확인 후에만 UID를 만든다. 로그인 준비가 끝나면 기존 타이틀 터치를 기다리고, 신규 계정은 그 뒤 튜토리얼로 들어간다. |
| 게스트로 플레이 중 | 설정 → 계정 → Google 연동 | 현재 진행을 서버에 저장한 뒤 Google을 현재 UID에 연결한다. 계정창에서 `Google 연동 완료`를 표시하며 UID, 스테이지, 재화와 튜토리얼 상태를 유지한다. |
| Apple로 플레이 중 | 설정 → 계정 → Google 연동 | 새 Google 계정을 현재 Apple 연동 UID에 추가한다. 두 로그인 수단 모두 같은 데이터를 연다. iOS에서 두 수단을 각각 확인하고, Android에서는 Google로 같은 UID를 연다. |
| 동일 Google 계정이 다른 UID에 연결됨 | 현재 계정에 Google 연동 시도 | 충돌을 안내하고 현재 세션과 진행을 유지한다. 사용자가 원하면 별도로 로그아웃한 뒤 타이틀에서 이미 연결된 계정에 접속한다. |
| 앱 재실행 또는 기기 변경 | 재실행 또는 Google로 다시 로그인 | 기존 기기는 유효한 게임 세션을 복원한다. 새 기기는 Google 인증 후 같은 UID를 연다. 로그아웃 후에는 로그인 선택 화면에서 다시 선택한다. |
| Google 시트 취소 또는 인증 실패 | 취소하거나 네트워크 복구 후 재시도 | 시작 화면이나 계정창으로 돌아온다. 연동이 확정되기 전에 취소하면 원래 세션으로 계속 플레이한다. |

1차의 교차 연동은 `Apple → Google`이다. 이미 Google로 시작한 계정에 Apple을 추가하는 방향은 후속 범위로 둔다. 계정창과 타이틀은 기존 Unity 화면과 테마를 사용한다. Google 버튼은 공식 자산과 문구·여백 규격을 적용한다. iOS에서는 Apple 로그인도 같은 타이틀 화면에서 쉽게 선택할 수 있게 유지한다. 실제 문구는 기존 한국어·영어·일본어 UI 번역 경로에 연결한다. [Google 버튼 가이드](https://developers.google.com/identity/branding-guidelines) · [App Store 심사 지침 4.8](https://developer.apple.com/app-store/review/guidelines/#login-services)

## 개발 환경과 Google 설정

Google Auth Platform은 회사가 소유하는 프로젝트에서 관리한다. 개발과 운영의 OAuth Client ID를 분리하고, 일반 Google 계정으로 검증할 수 있도록 개발 프로젝트의 Audience와 Branding을 확인한다. 운영 전에는 지원 이메일, 공개 범위 및 Google 콘솔에 표시되는 브랜드 검토 요건을 확인한다. 로그인에 필요한 기본 정보 범위로 제한하며 이메일, 이름, 사진을 게임 계정 데이터로 수집하지 않는다. [Google OAuth 앱 대상 설정](https://support.google.com/cloud/answer/15549945) · [Google OAuth 브랜드 설정](https://support.google.com/cloud/answer/15549049)

| 항목 | 1차 준비 | 운영 전 준비 |
| --- | --- | --- |
| 서버용 Web OAuth Client ID | 개발 iOS와 Android가 사용할 서버용 Client ID를 정하고 개발 API가 해당 `aud`를 검증하게 한다. | 운영 전용 Client ID와 허용 목록을 구성한다. |
| iOS OAuth Client ID | `com.ninedragonsgames.shootshoothero.dev`에 등록한다. Unity의 Xcode 내보내기 단계에서 Google Sign-In SDK, `GIDClientID`, `GIDServerClientID`, 역순 Client ID URL scheme 및 콜백을 연결한다. | 출시 Bundle ID용 iOS 클라이언트를 별도로 등록한다. SDK가 프로젝트의 최소 iOS 15.0 및 배포 빌드와 호환되는지 아카이브로 확인한다. |
| Android OAuth Client ID | 빌드 결과의 실제 패키지명과 테스트 APK를 서명한 인증서 SHA-1을 확인해 등록한다. Unity Android 플러그인은 Credential Manager로 ID 토큰을 받는다. | Play 배포 빌드는 Play Console의 앱 서명 인증서 SHA-1을 등록한다. Play 내부 테스트에서 실제 설치본으로 확인한다. |

OAuth Client ID는 빌드 설정에 들어가는 식별자다. 이번 흐름은 Google ID 토큰을 서버에서 검증하므로 Google API용 액세스·갱신 토큰이나 Apple의 `clientSecret` JWT에 해당하는 주기 발급 시크릿을 요구하지 않는다. Web OAuth Client ID에 부여되는 시크릿을 Unity에 포함하지 않는다. [Google iOS SDK 설정](https://developers.google.com/identity/sign-in/ios/start-integrating) · [Google iOS SDK 변경 기록](https://developers.google.com/identity/sign-in/ios/release) · [Android Credential Manager](https://developer.android.com/identity/sign-in/credential-manager-siwg-implementation) · [Android 서명 인증서 등록](https://developers.google.com/android/guides/client-auth)

## 서버 인증과 UID 연결

1. 서버가 로그인·연동 목적과 만료 시간이 있는 일회용 챌린지와 `nonce`를 발급한다. 연동 챌린지는 로그인 중인 게임 UID 및 세션에 묶는다. iOS와 Android 모두 명시적 로그인 버튼으로 얻은 ID 토큰을 HTTPS로 전송한다. iOS는 커스텀 `nonce`가 지원되는 Google Sign-In SDK 버전을 고정한다.
2. Lambda가 Google 공개 키와 검증 라이브러리로 서명, 발급자 `iss`, 환경별 대상 `aud`, 만료 `exp`, `nonce`를 검사한다. 유효한 챌린지는 한 번만 사용한다. `sub`를 검증된 Google 계정의 식별자로 사용하고, `aud`는 해당 환경의 토큰 검증에 사용한다. 같은 환경의 iOS·Android 로그인은 플랫폼별 Client ID에 관계없이 동일 Google `sub` 매핑을 조회한다. [Google 서버 검증](https://developers.google.com/identity/sign-in/ios/backend-auth)
3. 서버가 확인한 UID를 기준으로 DynamoDB에 Google 계정 → UID, UID → Google 계정 매핑을 트랜잭션으로 저장한다. 관리자 포털이 이미 조회하는 `google-player#<UID>` / `auth` 행을 사용한다. 같은 Google 계정의 중복 연결과 같은 UID에 대한 다른 Google 계정 덮어쓰기를 조건식으로 막는다. 성공 이후에는 포털 목록과 상세에서 `Google 연동` 또는 `Apple 연동 · Google 연동`을 표시한다. [관리자 조회 구현](../Infrastructure/admin-api/src/player_reader.py)
4. 게스트 전환에서는 기존 저장을 끝내고 스냅샷 버전을 검사한다. 전환된 게스트 인증의 차단을 매핑 저장과 함께 확정하고, 게임 API의 읽기·쓰기와 게스트 리셋에서 옛 자격 증명을 차단한다. Apple 계정에 Google을 추가할 때는 현재 Apple 세션을 확인한 뒤 Google 매핑만 추가한다. 기존 Apple UID와 인증 경로로 다시 접속할 수 있어야 한다. [기존 Apple 연결 구현](../Infrastructure/boss-season-domain/python/project_s_apple_auth.py)
5. 서버가 Google용 인증을 확인한 뒤 기존 Cognito 개발자 인증 패턴으로 게임 API에만 쓸 수 있는 임시 자격 증명과 게임 세션을 발급한다. Google용 개발 인증 풀을 별도로 구성해 기존 Apple 풀 교체를 피한다. 게임 API는 요청 환경·인증 풀·활성 게임 세션을 검증하고, 두 인증 수단을 사용해도 같은 플레이어 데이터를 읽는다. 기기 세션은 iOS Keychain과 Android Keystore 기반 암호화 저장소에 보관한다. 로그아웃은 해당 기기의 게임 세션을 폐기하고, 다음 로그인 버튼에서 Google 계정을 다시 선택할 수 있게 한다. [AWS Cognito 개발자 인증](https://docs.aws.amazon.com/cognito/latest/developerguide/developer-authenticated-identities.html)

개발 API는 `/auth/google` 아래에서 챌린지, 기존 로그인, 신규 가입 확인, 계정 연동, 세션 갱신·로그아웃을 제공한다. 가입 확인 전에는 UID를 만들지 않는다. 서버 커밋 직후 응답이 유실되면 새 챌린지로 같은 Google 계정을 인증해 이미 연결된 UID를 복원한다. 다른 UID가 열리거나 새 게스트가 자동으로 만들어지면 실패다. 계정 전환 전후에 클라이언트의 저장 큐와 계정별 캐시를 정리해 이전 계정의 지연 요청이 다음 계정에 반영되지 않게 한다.

개발 배포에서는 가입과 연동을 따로 켜고 끌 수 있게 한다. 신규 가입·연동을 중단하는 경우에도 이미 Google에 연결한 플레이어의 재로그인과 복원을 유지한다. 운영 출시 전에는 계정 삭제 시 연결된 모든 로그인 수단과 게임 세션을 처리하는 흐름을 완성하고, iOS에서 Apple 연동 계정의 토큰 폐기를 함께 검증한다. [Apple 계정 삭제 지침](https://developer.apple.com/help/app-review/guideline-reference/5-1-1-account-deletion/)

## 실기기 합격 기준

| 순서 | 검증 | 합격 기준 |
| --- | --- | --- |
| 1 | iOS TestFlight에서 미연동 Google A로 최초 가입 | 확인 후 신규 UID가 한 번 생성되고, 타이틀 터치 후 튜토리얼에 진입한다. 가입 확인 취소는 새 UID를 생성하지 않는다. |
| 2 | 게스트 진행 저장 후 미연동 Google B 연동 | UID와 기록한 진행 값이 그대로 유지되고 관리자 페이지에 Google 연동으로 표시된다. 기존 게스트 자격 증명으로 그 UID의 데이터를 읽거나 쓸 수 없다. |
| 3 | 미연동 Google C를 기존 Apple 계정에 추가 | 관리자 페이지에 두 수단이 표시된다. 각각 로그아웃 후 Apple·Google로 접속했을 때 동일한 UID와 데이터가 열린다. |
| 4 | 기기 간 복원과 세션 | 두 번째 iPhone 및 Android에서 B로 접속해 동일 UID를 확인한다. Android에서 진행을 저장한 뒤 iOS에서 최신 서버 진행을 읽는다. 앱 재실행과 명시적 로그아웃도 확인한다. |
| 5 | 실패 및 경합 | 시트 취소, 계정 충돌, 잘못된 `aud`, 만료 토큰, `nonce` 재사용, 중복 버튼 입력, 커밋 직후 네트워크 단절을 점검한다. 저장이나 계정 소유권이 바뀌지 않거나, 이미 확정된 경우 같은 UID로 복구된다. |
| 6 | 기존 유저 회귀 | 미연동 게스트의 기존 로그인, Apple로 연동한 유저의 로그인과 복원, 이전 TestFlight 버전에서의 인증 차단 동작을 각각 확인한다. |

UID와 서버 저장 값을 기준으로 비교하고, 접속 시간과 자연 회복 에너지는 분리한다. 테스트 결과에 빌드 번호, 기기·OS, 마스킹한 UID와 스냅샷 버전을 남긴다. 개발·운영 인증 토큰 교차 사용 거부도 서버 테스트에 포함한다.

## 구현 순서

1. 회사 Google Cloud 프로젝트와 개발 OAuth Client ID를 준비한다. 실제 iOS Bundle ID와 Android 패키지·서명 인증서를 확인한다. Android ID는 Android 실기기 단계 전에 확정한다.
2. 개발 서버에 토큰 검증, UID 연결 트랜잭션과 계정별 접근 제어를 구현한다. 가입·연동·복원과 Apple 및 게스트 회귀를 테스트한다.
3. iOS 타이틀과 설정에 Google 버튼을 연결하고 개발 TestFlight로 배포한다. 계정 A·B·C로 첫 가입, 게스트 전환, Apple 계정에 Google 추가 및 두 번째 iPhone 복원을 확인한다.
4. Android Credential Manager를 연결하고 개발 기기에서 iOS ↔ Android 저장 복원을 검증한다. 두 플랫폼에서 확인한 뒤 운영 OAuth 설정과 배포 준비를 마친다.
