# Android 개발용 젬 한 줌 테스트 결제

## 2026-11-19 후속 작업 주의

아래는 실제 개발 테스트와 그 시점의 서버 상태를 기록한 이력이다. 현재 작업 공간에는 다섯 젬 상품의 개발 테스트 구매·복구 연결과 7종 영웅 구매가 추가됐지만 아직 서버나 앱에 배포하지 않았다. 추가 네 젬 상품과 코직 외 영웅의 새 UI 노출은 기본 비활성이다. 다음 배포에서는 Google IAP 호환 레이어를 먼저 올려야 하며, 실제 배포 후 Play 상품·기기 설치·환불 및 UI 검증을 새로 해야 한다. 운영 결제 코드는 아직 연결하지 않았고 라이브 서버는 기존 데이터 이관 없이 새로 시작한다. 상세 현황은 [출시 준비 상태](StoreEconomyReleaseReadiness.md)를 따른다.

최초 기준일: 2026-11-16. 아래 2026-11-18 후속 기록이 기존 상태를 갱신한다. 이 문서는 개발 앱의 Google Play 테스트 결제와 남은 검증을 기록한다. 운영 유료 결제는 확인하지 않았다.

## 2026-11-18 개발 플레이어 전체에 테스트 결제 활성화

- 사용자가 개발 앱의 **테스트 결제만** 허용하고, 영구 서버 소유 젬 보호를 모든 개발 플레이어에게 적용하도록 선택했다. `project-s-dev-guest-crud`에 `GooglePlayIapAllDevPlayers=true`와 서버 소유 젬 보호를 반영했다. 접속·저장 등 해당 경로에서 플레이어별 마커가 생성되며 기능을 나중에 꺼도 남는다. 기존 개발 플레이어도 대상이고, 아직 서버로 이전하지 않은 일부 젬 사용·보상이 제한되며 해당 개발 계정의 Apple 샌드박스 구매도 사용할 수 없다. 운영 서버는 변경하지 않았다.
- 개발 스택은 `UPDATE_COMPLETE`, 게임 Lambda는 `Active`/`Successful`이고 Google Play 검증 레이어 5가 기존 세 레이어 뒤에 추가됐다. 나머지 환경 변수와 이전 배포의 `CONTENT_VERSION`은 유지했다. Google 환불 워커의 `GOOGLE_VOID_RECONCILIATION_ENABLED`는 `false`, EventBridge 일정은 `DISABLED`로 재확인했다.
- `ProjectS Dev Purchase License Tester`에 사용자가 확인한 두 Google 계정을 추가했고 라이선스 테스트와 개발 앱 내부 테스트에 해당 목록이 선택된 것을 확인했다. 이 라이선스 설정은 개발자 계정의 모든 앱에 적용된다. 개발 앱의 `projects.gems.handful` / `buy` 구매 옵션은 활성 상태이며, 설정된 지역은 한국 3,000원, 미국 1.99달러, 일본 300엔이다. 라이선스 테스터 등록만으로 모든 결제 수단이 무료라는 뜻은 아니므로 폰 결제창에서 테스트 결제 및 테스트 카드를 확인해야 한다.
- 새 게스트 플레이어 `bdf35d48-4836-492d-9400-92bcaf80fea7`가 폰에서 재접속한 뒤 `SERVER_OWNED_GEM_TEST_V1` 보호 마커를 확인했다. 서버에 기록된 클라이언트는 개발 환경 `0.1.0`, 빌드 `216559271`이다. 구매 전 서버 지갑과 스냅샷은 각각 0젬이었다.
- 22:41:50 KST에 이 플레이어의 실제 Google Play 테스트 구매가 서버에 기록됐다. 구매 전 0젬·구매 원장 0건에서 구매 후 Google 검증을 통과한 `projects.gems.handful` 120젬 원장 1건과 지갑·스냅샷 각각 120젬을 확인했다. 사용자는 폰의 테스트 결제 성공과 게임 화면의 120젬을 보고했다. 앱 재시작 후에도 사용자가 120젬을 확인했고 서버 지갑·스냅샷 120젬과 원장 1건이 유지됐다.
- 22:43:03 KST에 같은 상품의 두 번째 실제 테스트 구매도 성공했다. 사용자가 게임 화면에서 240젬을 확인했으며, 서버에는 각각 120젬인 별도의 구매 원장 2건과 지갑·스냅샷 각각 240젬이 기록됐다. 실제 구매의 같은 토큰을 별도로 재전송하는 검사는 하지 않았고, 중복 요청 처리는 모의 테스트로 검증했다. 실제 환불도 아직 확인하지 않았다.
- 서버의 모의 테스트는 여러 계정·중복 요청·실제 결제 응답 거절을 포함한 Google API 25개, Google 구매 코어 38개, 진행·거래 95개, 환불 워커 11개를 통과했다. 최신 Unity Editor 자동 검사도 통과하지 못했다.

## 2026-11-18 개발 앱 내부 테스트 배포

- `com.ninedragonsgames.shootshoothero.dev`의 최신 코드로 `0.1.0 (216559271) - Dev IAP Test` AAB를 빌드하고 기존 Google Play 업로드 키로 서명했다. 새 번들의 서명 인증서가 이전에 확인한 업로드 인증서와 일치하며, bundletool 구조 검사와 개발 패키지·버전 코드·target API 36·결제 권한 검사를 통과했다. 결과: `Builds/GooglePlay/0.1.0-216559271-iap/ShootShootHeroDev.aab`.
- 기존 내부 테스트 초안에서 `216559270`을 출시 구성에서 제외하고 `216559271`만 출시했다. Play Console은 2026-11-18 22:12 KST에 내부 테스터에게 제공되는 최신 버전으로 표시했다. Play 스토어 반영 시간과 실기기 설치는 별도로 확인해야 한다. 운영 앱과 운영 트랙은 변경하지 않았다.
- 빌드는 원본 작업을 보존하기 위해 현재 저장된 프로젝트의 분리 사본과 상점 가격 엑셀을 사용했다. Unity Android 빌드는 오류 0개로 끝났고, 상점 가격 전처리에서 변경된 SO는 0개였다. Play Console에는 난독화 매핑 파일과 네이티브 디버그 기호가 없다는 경고 두 개가 남았다.
- 이번 서버 모의 테스트는 Google 구매 코어 38개, Google API 21개, 환불 워커 11개가 통과했다. 최신 Unity Editor 자동 검사 시 편집기가 완료 결과 없이 멈춰 사용자가 재시작했으며, 해당 검사는 통과로 기록하지 않는다. 실제 기기 구매와 서버 원장·잔액 검증도 실행하지 않았다.
- 배포 당시 Play Console의 라이선스 테스트 이메일 목록은 선택된 항목이 없었고 구매 옵션도 임시 상태였다. 이후 라이선스 테스터와 구매 옵션, 서버 설정을 위의 후속 기록과 같이 변경했다. 내부 테스트 대상이라는 사실만으로 무료 테스트 결제가 보장되지는 않는다.

## 2026-11-16 기준 범위와 이전 상태

- 개발 앱 패키지: `com.ninedragonsgames.shootshoothero.dev`.
- 한 상품만 사용: `projects.gems.handful`, 소비성, 서버 지급량 젬 120개. 다른 상품과 라이브 결제는 범위 밖이다.
- Unity IAP 5.5.0을 고정했다. Android 의존성은 Play Billing 9.0.0이다. Google이 반환한 가격만 실제 상점 가격으로 표시한다.
- Play Console에는 `216559269` 내부 테스트 번들이 있고, 기존 `216559270 - Dev Connection Fix` 내부 테스트 초안에 새 결제 테스트 AAB를 업로드해 임시 저장했다. Play Console에서 버전 `216559270`이 표시되고 저장 완료를 확인했다. 기존 초안 이름과 출시 노트는 유지했으며 새 버전은 아직 배포하지 않았다.
- 원본 Unity Editor에서 개발 앱의 `0.1.0 (216559270)` AAB를 생성하고 기존 업로드 키로 서명했다. 서명 인증서는 Play Console에서 내려받은 현재 업로드 인증서와 일치했다. 경로는 `Builds/GooglePlay/0.1.0-216559270-iap/ShootShootHeroDev.aab`이며, 빌드 후 Editor의 기존 iOS 타깃과 프로젝트 설정을 복원했다.
- Play Console에 `projects.gems.handful` / `젬 한 줌`을 등록하고 `buy` 구매 옵션을 임시 저장했다. 옵션은 아직 비활성이며 한국 3,000원, 미국 1.99달러, 일본 300엔으로 확인했다. 다른 국가와 새 국가는 사용 불가로 설정했다. 기존 게임 상점의 한국어·영어·일본어 상품명을 Play 상품 정보에도 저장했으며 실제 결제창은 검증하지 않았다. 테스트 계정 준비와 Play API 접근 확인 전에는 옵션을 활성화하지 않는다.
- Google Cloud `shoot-shoot-hero-dev`에서 Google Play Android Developer API를 활성화하고 `projects-dev-play-iap@shoot-shoot-hero-dev.iam.gserviceaccount.com` 서비스 계정을 만들었다. Play Console에서는 개발 앱 한 개에만 재무 데이터 보기, 주문·구독 관리와 필수 앱 읽기 권한을 부여했다. 운영 앱이나 개발자 계정 전체의 권한은 부여하지 않았다.
- 워크로드 아이덴티티 풀 `projects-dev-iap-aws`, 공급업체 `aws-dev-guest-crud`를 만들고 AWS 계정 `820697997074`의 `project-s-dev-guest-crud-function` 역할만 허용하는 조건과 서비스 계정 가장 권한을 지정했다. Google이 생성한 키 없는 설정은 Secrets Manager `project-s/dev/google-play-iap-workload-identity`에 저장했다. 서비스 계정의 개인 키는 만들지 않았다.
- 개발 서버에 `POST /google-play-iap/status`와 `POST /google-play-iap/claim`을 배포하고 dev API stage에 게시했다. 둘 다 AWS IAM 인증이 필요하다. 현재 서버의 `GOOGLE_PLAY_IAP_TEST_ENABLED`는 `false`이며 구매 버튼이 열리지 않는다.
- `project-s-dev-google-play-iap-layer` 버전 5를 배포하고 개발 환불 워커에 연결했다. 게임 Lambda에는 아직 연결하지 않았다. ARM64/Python 3.12 임시 Lambda에서 기존 세 레이어와 새 레이어를 실제 순서로 함께 로드하고 Google 인증·AWS SDK·Apple 공식 검증기 import를 확인한 뒤 임시 함수를 삭제했다. 실제 스토어 서명 검증을 뜻하지는 않는다.
- 서버는 Google Play Developer API 응답의 테스트 카드, 구매 완료 상태, 상품·수량과 난독화된 게임 계정 ID를 확인한다. 거래 토큰 해시를 전역 원장에 기록하고 젬과 스냅샷을 한 트랜잭션으로 지급해 중복 지급을 막는다. 앱은 서버 지급을 확인한 뒤에만 Google에 소비 완료를 요청한다.
- Unity는 구매 전 저장, 계정별 로컬 복구 기록, 저장과 지급의 직렬화, 재시작 복구, 계정 전환 제한을 구현했다. 원장을 먼저 조회해 다른 기기에서 이미 지급된 구매가 오래된 런타임 지갑으로 덮어써지는 것을 막는다.
- 2026-11-16 환불 정책: 확정된 환불의 지급 젬을 회수하고 부족하면 음수로 표시한다. 개발 서버에 즉시 회수 경로를 준비했고 별도의 환불 워커도 배포했다. 워커 직접 호출은 비활성 응답을 반환하며 EventBridge 일정도 `DISABLED`이다. 실제 구매 테스트 계정 지정·전체 검증 전에는 둘을 활성화하지 않는다.
- 개발 게스트 서버 템플릿 배포 시 로컬과 달랐던 `CONTENT_VERSION`은 배포된 값을 유지했다. 기존 개발 Lambda 레이어와 기존 스택 파라미터는 유지했다.

## 2026-11-16 당시 검증과 미확인 항목

- 원본 Unity 6000.3.13f1 Editor의 EditMode 테스트 89개 통과: 구매 복구 6개, 기존 snapshot 저장 24개, bootstrap 51개, 상점 상품 8개. 이는 모의 서버와 Editor 테스트다.
- 후속 개발 서버 작업에서 Google 지급·회수 코어 38개, 환불 워커 11개, 서버 진행·거래 95개, Google Lambda API 21개가 모의 DB/응답 테스트를 통과했다. 원본 Unity Editor에서는 이전 변경 기준의 에너지 테스트 구매 복구 13개·영웅 구매 복구 7개·부팅 복구 55개·기존 에너지 17개·Google 구매 복구 8개·스냅샷 저장 36개·보상 알림 37개가 통과했다. 이후 구매 충돌·취소 복구가 추가됐으므로 이 결과를 최신 소스의 Editor 통과로 취급하지 않는다. 최신 Google 부팅 복구 4개와 저장 중 계정 전환·취소 3개는 실제 서비스 소스와 대역을 이용한 별도 .NET 실행에서 통과했다. 에너지/영웅 서비스와 대기열을 사용하는 별도 .NET 대역 실행 테스트 및 최신 Android 분기 코드의 별도 컴파일도 통과했지만 Unity 기기 빌드와는 다르다. 최신 클라이언트의 전체 기기 동선 및 Android 구매·환불은 미검증이다.
- 진행·재시도 표시는 기존 Shop 테이블의 문자열을 재사용한다. 11개 출시 언어 테이블에 두 문자열 값이 존재하는 것은 데이터로 확인했지만 화면별 표시 통과로 간주하지 않는다.
- Google 검증·원장·실제 API 핸들러의 모의 테스트 15개 통과. 기존 Apple 테스트는 13개 중 11개 통과, 로컬 Python에 Apple 공식 라이브러리가 없어 공식 서명 검증 2개는 건너뛰었다.
- 실제 개발 Lambda는 정상 상태이고 미인증 테스트 요청에 401을 반환했다. Play 새 경로는 stage에서 IAM 인증과 Lambda 프록시 통합을 확인했다. 이는 인증된 실제 Google 구매 검증이 아니다.
- 생성한 AAB는 bundletool 구조 검증을 통과했고, base manifest에서 개발 앱 ID, version code 216559270, target API 36, `com.android.vending.BILLING` 권한을 확인했다. Unity는 기본 모듈 다운로드 크기를 약 222 MB로 추정하며 200 MB 경고를 표시했지만, [현재 Play Console 도움말](https://support.google.com/googleplay/android-developer/answer/9859372)의 기본 모듈 한도는 500 MB다. Play Console이 AAB를 받아 초안에 저장한 것은 확인했으며, 기기 다운로드 크기는 별도로 확인하지 않았다.
- 실제 개발 Lambda와 같은 AWS 실행 역할을 사용하는 일회성 ARM64 Lambda에서 워크로드 제휴와 서비스 계정 단기 토큰 발급은 성공했다. 그러나 허구의 구매 토큰을 사용한 Google 구매 조회는 수 분 뒤 재시도에서도 HTTP 401 `permissionDenied`를 반환했다. Play Console에서 해당 개발 앱의 권한이 저장된 것은 확인했지만 반영 지연인지 추가 원인이 있는지는 확정하지 못했다. 허구 토큰 응답만으로 실제 구매 검증이 성공한다고 판단하지 않는다. 임시 함수와 임시 로그 그룹은 삭제했다.
- 2026-11-16 16:56~16:58 KST 재진단: Google tokeninfo에서 발급 토큰의 `aud`와 `azp`가 생성한 서비스 계정의 OAuth 클라이언트 ID와 일치하고 `androidpublisher` 범위가 있는 것을 확인했다. 동일한 개발 Lambda 역할과 서비스 계정으로 구매 토큰 없이 개발 앱의 취소 구매 목록을 읽는 요청도 HTTP 401 `permissionDenied`였다. 본문에 담길 수 있는 주문번호와 구매 토큰은 기록하지 않았다. Play Console에는 해당 서비스 계정이 활성 상태이며 개발 앱의 재무 데이터 보기와 주문·구독 관리 권한이 저장되어 있었다. 이 결과만으로 권한 반영 지연을 확정할 수 없다. [Google은 계정 수준 권한의 변경 전파에 최대 48시간이 걸릴 수 있다고 안내](https://developers.google.com/android-publisher/api-ref/rest/v3/users)하지만, 이 안내가 앱 단위 권한에도 동일하게 적용되는지는 확인하지 못했다. 운영 앱에 영향을 주는 계정 전체 권한은 추가하지 않았다. 임시 함수와 로그 그룹은 삭제했다.
- 이후 같은 개발 Lambda 역할로 다시 진단해 Google 무효 구매 목록 조회 HTTP 200과 가짜 구매 토큰의 제품 조회 v2 HTTP 400 `invalid`를 확인했다. 정상적인 실제 구매 토큰 검증은 아니다. 개발 Lambda에 연결된 기존 게임·Apple 레이어와 결제 레이어 5의 임시 동시 로드가 성공했고, 일회성 진단 함수와 로그 그룹은 삭제했다.
- 별도로 AWS 개발 계정에 일회성 DynamoDB 테이블을 만들고 가짜 테스트 카드 응답으로 젬 지급·음수 잔액·환불·중복 요청·지급 전 환불을 검증했다. 테스트 테이블은 삭제 완료했다. 이는 실제 Google 결제 또는 실제 게임 계정 테스트가 아니다.
- 실제 Play 구매 토큰 조회, 구매 옵션 활성화, 라이선스 테스터, Android 기기의 Play 설치·결제·재시작·소비 확인은 아직 검증되지 않았다. 실기기에서 상점의 가격·진행·재시도 문구와 ko/en/ja 및 기존 출시 언어의 잘림·글리프도 검증하지 않았다. iOS 빌드 회귀도 아직 실행하지 않았다.
- 환불 자동화는 아직 켜지지 않았다. 개발 테스트 계정에만 영구 서버 소유 젬 마커를 사용하며, 플래그를 끄거나 선택 계정을 바꾸어도 해당 계정의 보호가 해제되지 않는다. 저장과 환불이 겹칠 때 안전한 경우만 재기준하고, 증명할 수 없는 다른 변경은 대기 요청을 유지한다. 계정 마커 해제·이관과 모든 젬 사용·보상의 서버 이전은 미완료다. 서버는 `hero_cozic` 1,000젬 구매와 100젬으로 에너지 20개를 구매하는 개발 테스트 경로를 원자적으로 처리한다. 후자는 한국 시간 기준 하루 5회로 제한하며, 클라이언트 저장이 구매 횟수와 지급된 영웅 소유 여부를 되돌리지 못하게 한다. 나머지 젬 사용·젬 포함 보상은 테스트 계정에서 차단된다.
- 실험한 앱 시작 시 환불 API는 게임·서버 경로에서 제거했다. 개발 워커는 인증된 환불을 지급 기록에 근거해 즉시 회수하는 한 경로를 사용한다. 계정 보호 마커가 없거나 서버 데이터가 일치하지 않으면 처리를 보류한다. 중복 작업은 DynamoDB 임대 잠금으로 막는다. 워커와 API의 테스트는 모의 응답·DB 기준이며 실제 Android 결제·환불은 검증하지 않았다. Google 개발 앱의 수동 환불, Apple 환불 알림·환불 번복, 알림 수신처와 저장 대기열에 캡처되기 전의 강제 종료 복구도 별도 과제다.
- Play Console 결제 프로필은 수익을 지급받으려면 결제 수단을 추가하라고 표시했다. 실제 판매 정산 전에 계좌 등록과 필요한 인증을 완료해야 한다.

## 2026-11-16 당시 활성화와 실제 테스트 계획

1. Play Console의 **개발 앱**에 결제 권한 `com.android.vending.BILLING`이 들어간 `.dev` Android App Bundle `216559270`을 업로드해 기존 내부 테스트 초안에 저장했다. 상품 등록 가능 여부와 실제 배포는 별도로 확인한다.
2. `projects.gems.handful` / `buy` 상품 초안과 저장된 지역별 가격을 확인하고, 기기와 라이선스 테스터가 준비된 다음 구매 옵션을 활성화한다. 여러 수량 구매는 이 단계에서 사용하지 않는다.
3. 서비스 계정의 **개발 앱 범위**에 금융 데이터 보기와 주문 및 구독 관리 권한이 저장됐고, 개발 Lambda 역할에서 무효 구매 조회가 HTTP 200으로 응답했다. 실제 구매 토큰의 조회는 기기 테스트 시 확인한다. [Google의 API 설정](https://developers.google.com/android-publisher/getting_started)
4. AWS Lambda 실행 역할 `project-s-dev-guest-crud-function`에 한정한 Google Workload Identity Federation과 서비스 계정 impersonation을 구성했다. 서비스 계정 키 파일은 만들지 않았다. 생성한 `external_account` 설정 JSON은 AWS Secrets Manager에 저장했다. 단기 토큰 발급은 성공했으나 실제 Play 구매 조회 권한은 확인이 남았다. [Google의 AWS federation 설명](https://docs.cloud.google.com/iam/docs/workload-identity-federation-with-other-clouds)
5. 기기에서 사용할 **한 개발 플레이어 UUID**와 Google Play 라이선스 테스터 계정을 확인한다. 현재 휴대전화가 없어 UUID와 테스터를 확정하지 않았다. 게임 stack의 `GooglePlayIapTestLayerArn`, `GooglePlayIapConfigSecretArn`, `GooglePlayIapTestPlayerId`와 `GooglePlayServerOwnedGemTestEnabled`를 해당 계정에 맞게 설정해야 한다. 서버 소유 마커는 플래그를 끄더라도 남으며 일반 게임의 젬 사용·보상이 제한되므로 격리된 테스트 계정을 사용한다. 적용 전 현재 배포된 템플릿과 파라미터를 다시 비교하고 change set을 검토한다. `deploy_game_environment.sh`를 그대로 실행해 다른 stack이나 기존 버전을 덮어쓰지 않는다.
6. 최신 Unity 코드로 개발 앱 AAB를 새 버전으로 빌드·서명하고 Play 내부 테스트에 준비한다. 기존에 업로드된 `216559270` AAB는 이번 서버 소유 젬 및 에너지 거래 변경을 포함하지 않는다.
7. 테스터가 Play에서 설치한 개발 앱에서 테스트 카드로 성공, 취소, 승인 지연, 네트워크 단절, 앱 종료 후 복구, 중복 콜백 및 재구매를 확인한다. 서버 원장·지갑과 앱 화면에서 각각 120개가 한 번만 지급되고, Google 소비 완료 뒤 재구매 가능한지 확인한다. 테스트 카드 화면인지 결제 전에 직접 확인한다. 에너지 구매를 통해 120→20젬으로 만든 뒤 120젬 환불을 확인하면 -100젬이 되어야 한다.

**내부 테스트 트랙만으로 무료 결제가 보장되지는 않는다.** 라이선스 테스터가 아닌 계정은 실제로 청구될 수 있고, 서버의 테스트 카드 검증은 결제가 시작된 뒤에 이뤄진다. 라이선스 테스터의 미완료 구매는 짧은 시간 뒤 자동 환불될 수 있으므로 서버 인증과 복구가 준비되기 전에는 결제창을 열지 않는다. [Google Play 테스트 안내](https://developer.android.com/google/play/billing/test)

## 주요 파일

- Unity 스토어 연결: `Assets/Scripts/Shop/GooglePlayTestPurchaseService.cs`, `ShopCurrencyCatalogView.cs`.
- 저장과 복구: `Assets/Scripts/PlayerData/Remote/RemoteSnapshotSaveService.cs`, `RemoteGooglePlayIapOutbox.cs`, `RemoteGuestBootstrapService.cs`.
- 서버 검증과 원장: `Infrastructure/boss-season-domain/python/project_s_google_iap.py`.
- dev API 및 레이어: `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`, `project-s-google-play-iap-layer.yml`.
- 패키징·배포: `Infrastructure/scripts/package_google_play_iap.py`, `deploy_google_play_iap_layer.sh`.

이 경로는 개발 테스트 전용이다. 운영 결제에는 별도의 라이브 상품·계정·권한, 서버 주도 경제, 취소·환불·무효 구매 처리, 운영 모니터링과 실제 기기 회귀 검증이 필요하다.
