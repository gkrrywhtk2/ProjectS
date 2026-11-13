# iOS 젬 구매 테스트 — 작업 재개 지침

기록일: 2026-11-12 · 상태: **구현 중, TestFlight 구매 테스트 미완료**

## 목표와 범위

사용자는 게임의 젬 한 줌 1종을 iOS 개발 앱의 TestFlight에서 Sandbox 구매하고 젬 지급을 확인하고자 한다. 가능한 작업은 자율적으로 진행하고, 사업자·세금 정보 입력, 개인 인증, 사실관계 확인과 서명 등 사용자만 할 수 있는 단계에서만 개입을 요청한다. 정식 출시용 실결제나 Google Play 구현은 이번 단계의 완료로 간주하지 않는다.

- 개발 앱: `Shoot Shoot Hero Dev`, bundle ID `com.ninedragonsgames.shootshoothero.dev`.
- 상품: `projects.gems.handful`, 소모성, 한 번에 젬 120개, 한국 기준가 1,500원. 개발 앱에 등록했으며 확인 당시 상태는 `제출 준비 중`, 판매 지역은 한국이었다. 재개 시 최신 상태를 다시 확인한다.
- 가격 정책: 한국을 기준으로 대부분 국가의 스토어 생성 가격을 검토하고 중요한 국가는 필요시 수동 조정한다. 게임은 스토어가 반환하는 현지 가격을 표시한다. 개발 앱의 상품 설정이 정식 앱과 다른 네 상품의 등록을 뜻하지 않는다.
- 정식 출시 전 서버 권위 경제 등 필수 조건은 `Docs/StoreEconomyReleaseReadiness.md`와 `Docs/InAppPurchasePlan.md`를 따른다. 현재 개발용 전체 스냅샷은 클라이언트 작성 재화를 신뢰하므로 라이브 판매 준비가 완료된 것이 아니다.

## 사용자 작업과 Apple 상태

마지막 확인 시점은 2026-11-12다. 사용자는 **사업자등록을 하고 돌아오기로 했다**. 사업자등록을 대신 신청하거나 세금 신분을 추측하지 않는다.

1. Apple 유료 앱 계약은 서명되었으나 마지막 확인 시 `사용자 정보 대기 중`이었다. Apple 안내상 Sandbox 인앱 구매 테스트에도 유료 앱 계약이 활성화되어야 한다. 재개 시 [비즈니스 화면](https://appstoreconnect.apple.com/business)에서 실제 상태를 확인한다.
2. 은행 계좌는 사용자가 제출했고 마지막 확인 시 `처리 중`, 변경 사항은 24시간 후 표시된다는 안내가 있었다. 계좌 예금주 주소에는 사용자가 확인한 새 우편번호가 입력되어 있었다. 은행 정보를 중복 추가하지 말고 상태부터 확인한다.
3. 계약에 연결된 개발자 멤버십 주소는 이전 우편번호가 표시되고 있었다. 사용자가 정정을 위해 Apple Developer의 정보 변경 요청을 진행했지만 **요청 제출·승인 여부는 확인하지 못했다**. Apple의 응답과 현재 주소를 확인한다. W-8BEN의 자동 입력된 거주지에도 이전 우편번호가 표시됐으므로 제출 전 수정 반영 여부를 확인한다.
4. 한국 세금 양식은 미제출이었다. 사용자는 사업자등록번호가 없다고 했고 등록을 진행할 예정이다. Apple은 적합한 사업자등록번호와 최근 90일 이내의 영문 사업자등록증명, 또는 해당하는 국세청 고유번호와 증명서를 안내한다. 본인에게 맞는 종류를 확인하고 사용자가 직접 번호·서류를 입력하거나 업로드하도록 돕는다. 다른 종류의 번호를 대체 입력하지 않는다. [Apple 세금 정보 안내](https://developer.apple.com/kr/help/app-store-connect/manage-tax-information/provide-tax-information)
5. 미국 설문에서 사용자는 **미국 시민권자/미국 세법상 거주자가 아니고 미국 내 사업 활동도 없다**고 답했다. 해당 설문 답변을 저장한 후 `U.S. Certificate of Foreign Status of Beneficial Owner`와 `U.S. Form W-8BEN`이 나타났다. 마지막 확인 시 두 양식 모두 `세금 정보 없음`, **인증·서명·제출하지 않았다**. 본인이 세금상 사실관계와 인증 문구를 검토하고 직접 인증하도록 안내한다. W-8BEN의 조세조약·식별번호·원천징수율은 사용자 상황과 공식 안내를 확인해야 하며 임의로 정하지 않는다. Apple 화면에는 제출 후 양식을 직접 변경할 수 없다고 표시됐다.
6. 사용자가 개인 세금번호, 신분증, 계좌번호 등을 채팅에 올리도록 요청하지 않는다. 스크린샷을 받을 때 민감한 값은 가리도록 안내한다.

## 완료한 서버 작업과 확인 범위

- 개발 API에 `POST /apple-iap/claim`을 배포했다. 개발 환경에서 설정된 Sandbox 기능만 열리며, 서버가 Apple 서명 거래, 개발 앱 bundle ID, Sandbox 환경, 상품 ID, 소비성, 수량, 취소 여부와 게임 계정에 대응하는 `appAccountToken`을 확인한다. 지급량은 서버 소유 카탈로그의 120개다.
- 거래별 전역 원장, 지갑 및 스냅샷을 DynamoDB 트랜잭션으로 갱신하고 동일 거래 재전송을 중복 지급 없이 처리한다. 계정 교체·탈퇴 가드 및 스냅샷 버전 충돌을 사용한다. 구현: `Infrastructure/boss-season-domain/python/project_s_apple_iap.py`, API: `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`.
- Apple 공식 Python 서버 라이브러리와 고정된 Apple Root CA G3를 별도 Lambda 계층으로 패키징했다: `Infrastructure/apple-iap/`, `Infrastructure/scripts/package_apple_iap.py`, `Infrastructure/scripts/deploy_apple_iap_layer.sh`, `Infrastructure/cloudformation/project-s-apple-iap-layer.yml`. Python 3.12로 빌드해야 한다. 배포 스크립트의 `PROJECT_S_PYTHON`으로 실행 파일을 지정할 수 있다.
- 개발 스택에 별도 검증 계층과 API를 배포·게시했고 Lambda 상태 `Active` / `Successful`을 확인했다. 별도의 개발 게스트로 bootstrap, `appleIapSandbox` capability, 서명 없는 거래의 HTTP 400 거절을 실제 API에서 확인했다. 이는 **실제 Apple 서명 거래·실기기 결제의 성공 검증이 아니다**. 테스트를 위해 격리된 개발 게스트 레코드가 생성됐다.
- 로컬 서버 구매 테스트 13개가 통과했다: 위조/잘못된 거래 거절, 계정 불일치, 취소·수량 검증, 중복 거래, 응답 유실 후 재시도, 스냅샷 충돌 및 탈퇴 가드. 기존 메일 관련 회귀 24개도 통과했다. 이는 각각 로컬 단위·모의 통합 검증이며 실제 Apple 결제나 iOS 빌드 테스트로 표시하지 않는다.
- `Assets/Scripts/PlayerData/Remote/RemoteEconomyModels.cs`, `RemotePlayerDataStore.cs`, `RemotePlayerModels.cs`에 개발 서버 capability와 요청/응답 모델 및 호출 경계를 추가했다. **호출 경계만 있으며 구매 UI나 StoreKit 연결은 없다.**
- 배포 당시 로컬 CloudFormation과 기존 배포본의 `CONTENT_VERSION`에 구매와 무관한 차이가 있어, 임시 배포 템플릿은 기존 배포 값을 유지했다. 로컬 파일과 배포된 템플릿의 완전한 일치를 가정하지 말고 다음 배포 전 다시 비교한다. 패키징 스크립트도 배포 뒤 불필요한 `bin` 제외로 수정되어 있으므로 현 소스와 배포 계층의 바이트가 동일하다고 가정하지 않는다.

## 재개할 구현과 안전 조건

1. `git status --short`와 관련 지침을 먼저 읽고 기존 미커밋 변경을 모두 보존한다. `Docs/GemPurchasePlan.md`, `Docs/InAppPurchasePlan.md`, `Docs/StoreEconomyReleaseReadiness.md`를 참고한다. UI·가격 텍스트를 수정할 경우 `AGENTS.md`가 요구하는 다국어 정책과 `Assets/_Locale/FontManagerGuide.md`를 먼저 읽고 ko/en/ja를 각각 검증한다.
2. 현재 `Packages/manifest.json`에는 Unity IAP가 없다. 최신 호환성과 공식 문서를 재확인하여 적절한 버전을 고정하고, iOS 개발 앱·개발 백엔드·Sandbox에 한정해 상품 조회와 `ShopStorePriceFeed`를 연결한다. 스토어 조회 실패 시 구매하지 못하게 한다. Google Play 및 운영 상품은 별도 범위다.
3. 구매 연결 전 `RemoteEconomyCoordinator`, `RemoteSnapshotSaveService`, `RemoteSnapshotSaveOutbox` 및 서버 저장 경로를 읽고 동시 저장·계정 전환·앱 종료를 포함하는 복구 흐름을 구현한다. 현재 별도 구매 API의 응답 스냅샷을 무조건 로컬에 덮어쓰거나, 응답 유실 뒤 이전 잔액의 전체 스냅샷을 새 버전에 저장하면 지급 또는 다른 진행이 유실될 수 있다. 미확정 구매와 기존 전체 스냅샷 저장을 내구성 있게 직렬화·복구하고, 동일 계정·동일 거래에 대해 서버 지급 확인 후에만 StoreKit 거래 완료 처리를 한다. 이 문제는 아직 해결·검증되지 않았다.
4. 실제 구매를 연결하기 전 유의미한 테스트로 서버 지급 전후 종료, 응답 유실, 재시작, 여러 콜백·동시 저장, 계정 변경, 취소 및 위조 거래, 중복 지급 0회, 잔액과 다른 진행 보존을 검증한다. 미완료 상태와 오류를 사용자에게 알리고 재시도할 수 있도록 한다.
5. TestFlight 빌드 요청과 배포는 `Docs/TestFlightBuildPolicy.md`를 따른다. 격리 작업본에서 현재 저장된 사용자 변경을 보존하고, 개발 API·개발 bundle ID·내부 그룹을 확인한다. 사전 검사, Unity 내보내기, Xcode 서명·아카이브, 업로드, Apple 처리, 내부 그룹 설치 가능 상태, iPhone 실제 구매 결과를 각각 구분해 기록한다. 인증이나 본인 확인이 필요할 때만 사용자에게 요청한다.

## 재개 시 확인할 근거와 주의사항

- 기존 상점 데이터와 표시: `Assets/Scripts/Shop/ShopCurrencyProduct.cs`, `ShopCurrencyCatalogView.cs`, `ShopCurrencyProductView.cs`, `ShopStorePriceFeed.cs`, `Assets/Data/Shop/CurrencyProducts/gems_handful.asset`. 상품 에셋의 기획 미리보기 가격은 아직 이전 값이므로 실가격으로 사용하지 않는다.
- 로컬 테스트: `Infrastructure/boss-season-domain/tests/test_apple_iap.py`, `test_apple_iap_commit.py`. Python 테스트 의존성 및 AWS 자격 증명은 그때 설치·확인한다. 임시 폴더와 브라우저 세션이 남아 있다고 가정하지 않는다.
- 개발 AWS 프로필은 기존 `easy-calendar-dev`; 만료됐다면 사용자가 로그인할 수 있게 `aws sso login --profile easy-calendar-dev`를 시작한다. 배포 전 대상 계정·스택·기존 파라미터·CloudFormation 변경 세트를 확인하고, 다른 작업의 변경이나 라이브 환경을 건드리지 않는다.
- 서버 라이브러리와 Unity IAP 버전, Apple 약관·Sandbox 조건은 재개 시 공식 문서로 재확인한다. 정식 판매는 환불·대사·운영 도구·서버 권위 경제 등 별도 준비가 필요하다.
