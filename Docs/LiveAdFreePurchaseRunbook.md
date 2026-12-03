# 영구 광고 제거 상품 구현 및 배포 준비

대상: Android 운영 앱 `com.komopirates.shootshoothero`  
상품: `projects.noads.permanent` · 일회성 비소모성 상품 · 기준가 KRW 4,900 · 전 국가 판매

이 문서는 로컬 코드 변경, Google Play 상품 설정, AWS 라이브 배포와 출시 순서를 기록한다. 최신 상태는 아래 `2026-12-02 라이브 API 배포 결과`를 기준으로 한다.

## 동작

- Play 구매 토큰을 Google Play Developer API로 서버에서 검증하고, 운영 패키지·상품 ID·구매 상태·수량을 확인한 뒤 플레이어별 영구 권한과 구매 원장을 원자적으로 기록한다. 토큰 원문은 DynamoDB에 저장하지 않는다.
- 서버 권한 기록이 성공한 뒤 Unity IAP가 비소모성 구매를 확인(acknowledge)한다. 젬 소비 API와 젬 원장은 사용하지 않는다.
- 결제 전에 부트스트랩이 `googlePlayLiveNoAdsCheckout`을 허용해야 한다. 기존 원장 영수증의 재시도·복구는 신규 체크아웃 스위치와 분리한다. 체크아웃을 닫아도 이미 기록된 영수증은 복구할 수 있다.
- 게스트와 Google 연결 운영 계정은 인증된 라이브 플레이어 범위 안에서 권한을 조회한다. 게스트 재설치 후 Play가 반환한 확정 구매 토큰을 서버가 재검증하고 기존 영수증에 연결한다. 플레이어 ID가 바뀐 경우 영수증 권한은 새 게스트로 이동하며 이전 게스트의 권한은 제거된다.
- Google 무효 구매 worker는 해당 구매의 no-ads 권한을 회수한다. 같은 플레이어에 유효한 no-ads 영수증이 더 남아 있으면 권한은 유지된다. 젬 잔액 및 구 패키지 구매 원장은 변경하지 않는다.
- 모든 현재 보상형 광고는 공통 `RewardedAdPipeline`을 통한다. 라이브 소유권 확인 전에는 광고 요청을 보류하고, 권한이 있으면 광고 없이 원래 보상을 지급한다. 앞으로의 보상형 광고도 이 공통 파이프라인과 권한 확인 경로를 사용해야 한다.

## 바뀐 코드

- `Assets/Scripts/PlayerData/Remote/RemoteLiveGooglePlayIap.cs`, `RemotePlayerDataStore.cs`, `RemoteEconomyCoordinator.cs`, `RemotePlayerModels.cs`: 권한 조회 및 no-ads 구매 승인 DTO/API.
- `Assets/Scripts/Shop/GooglePlayTestPurchaseService.cs`, `AdFreeShopPopup.cs`: Google Play 비소모성 상품, 소유권 조회·복구·확인, `Shop_AD_Free` UI.
- `Assets/Scripts/UI/RewardedAdEntitlements.cs`, `RewardedAdPipeline.cs`, `RewardedAdButton.cs`, `SelectEvent/SkillChoiceRewardedReroll.cs`: 광고 요청 차단과 소유자의 보상형 광고 건너뛰기.
- `Infrastructure/boss-season-domain/python/project_s_google_no_ads.py`, `project_s_google_live_iap.py`, `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`: 영수증 원장, 권한 트랜잭션, 환불 회수 경로, 상태/구매 API.
- `Infrastructure/scripts/package_google_play_iap.py`, `verify_live_iap_layers.py`, `deploy_game_environment.sh`: Lambda layer 패키징·검증 목록 및 별도 no-ads 체크아웃 배포 파라미터.
- `Assets/Scenes/Main.unity`, Shop/ButtomUI 11개 언어 테이블과 초기 현지화 스냅샷: `Button_AD_Free`를 상품 창으로 연결하고 별도 `Button_DailyQuest` 동작을 보존한다.

## 배포 전 필요한 외부 설정

1. Play Console 상품 초안을 만들었다. 운영 앱 `com.komopirates.shootshoothero`의 `projects.noads.permanent`, 구매 옵션 `standard`(구입), 태그 `no-ads-forever`, 한국어 이름·설명을 저장했다. 한국 기준 가격은 ₩4,900이고, Play Console이 174개 지역의 현지 가격을 생성했다. 상품과 구매 옵션은 아직 임시 상태다. 서버와 앱 검증을 마치기 전에는 활성화하지 않는다.
2. Google Play Developer API 서비스 계정과 운영 자격 증명, 현재 라이브 IAP layer와 비밀 설정, 구매 무효 대사 worker 및 경보 상태를 확인한다. worker를 켤 때 `EnableCurrentGooglePackageReconciliation=true`로 두어 구 패키지와 운영 패키지를 각자 대사하는지 확인한다. 새 비밀 값은 코드·로그에 저장하지 않는다.
3. CloudFormation 변경 전에 `project-s-live-*`만 대상으로 변경 세트를 검토한다. DEV 스택 및 `com.ninedragonsgames.shootshoothero.dev`는 대상이 아니다.
4. 최초 배포는 `GooglePlayLiveNoAdsCheckoutEnabled=false`로 API·layer를 반영하고, 비과금 부트스트랩 권한 조회를 확인한다. 이후 운영 패키지 AAB를 내부 테스트 트랙에 배포한다. 사용자는 지금 빌드를 요청하지 않았다.
5. 상품 활성·가격·구매자 계정·정책을 확인한 다음에만 `GooglePlayLiveNoAdsCheckoutEnabled=true`로 설정한다. 배포 스크립트 변수 `PROJECT_S_LIVE_NO_ADS_CHECKOUT`의 기본값은 안전하게 `false`다.
6. 라이선스 테스터로 무청구 구매, 앱 재시작, 다른 게스트 ID 복구, 로그인 전환, 서버 지연 후 재시도, 환불 무효화 동작을 확인한다. 실제 청구가 필요한 결제 화면에서는 계정·상품·통화·금액을 사용자가 확인하고 직접 승인해야 한다.

**중요:** 공개 API와 `AllPlayers` 범위가 활성화된 라이브 서버의 체크아웃 capability는 Play 내부 테스트 트랙의 테스터 목록만으로 서버에서 제한되지 않는다. 체크아웃 스위치를 켜면 라이브 서버가 허용하는 운영 플레이어가 권한을 받는다. 내부 테스트 트랙은 앱 바이너리 배포 대상을 제한할 뿐 서버 권한을 제한하지 않는다.

## 2026-12-02 배포 전 초기 확인 상태

- Play Console에는 위 상품 초안이 저장되어 있다. 상태는 임시이며 판매를 시작하지 않았다. 모든 174개 지역이 사용 가능으로 선택되어 생성 가격표가 표시되지만, 상품이 비활성 상태이므로 실제 구매는 열려 있지 않다.
- 라이브 `project-s-live-guest-crud` 스택은 `UPDATE_COMPLETE`이고 2026-11-27 이후 변경되지 않았다. 현재 스택 파라미터에는 `GooglePlayLiveNoAdsCheckoutEnabled`가 없고 Lambda 환경변수 `GOOGLE_PLAY_LIVE_NO_ADS_CHECKOUT_ENABLED`도 없다. 젬 복구·체크아웃 설정은 켜져 있지만 광고 제거 API와 권한 코드는 아직 라이브에 배포되지 않았다.
- 라이브 무효 구매 worker 스택은 `UPDATE_COMPLETE`이며 현재 패키지 대사, 무효 구매 대사, 경보가 켜져 있고 내부 테스트 범위는 꺼져 있다. 아직 배포된 worker에는 광고 제거 회수 코드가 포함됐다고 볼 수 없다.
- 라이브 서비스 제어 모드는 `OPEN`이다. `deploy_game_environment.sh`는 라이브 배포 전에 `HARD_MAINTENANCE`를 요구하며, 현재 스크립트는 광고 제거 코드 외에도 시즌 보스 도메인·worker와 국가 조회를 배포한다. 현재 worktree에는 해당 영역의 별도 로컬 변경도 있으므로 이 스크립트를 그대로 실행하면 광고 제거 작업 범위를 넘어서는 배포가 된다.
- 현재 AWS `project-s-live-guest-crud` Lambda의 인라인 코드도 저장소 `HEAD`와 일부 다르다. 따라서 로컬 `project-s-dev-guest-crud.yml`을 게임 스택에 직접 배포하면 no-ads 변경 외에 이미 배포된 코드 차이까지 덮을 수 있다. 라이브에서 읽은 현재 CloudFormation 템플릿을 기준으로 no-ads 변경만 병합한 뒤 변경 세트로 검토해야 한다.
- 현재 라이브 도메인 layer와 Google Play IAP layer는 중복 Python 모듈 40개 중 `project_s_google_live_session.py`가 서로 다르다. 로컬 source도 배포 도메인 layer의 `project_s_google_live_iap.py`, `project_s_google_live_test_auth.py`와 차이가 있어 기존 `deploy_live_google_play_iap_layer.sh`의 일치 검증은 현재 상태에서 그대로 통과한다고 볼 수 없다. 새 no-ads layer는 실제 배포 아카이브를 기준으로 필요한 파일만 맞춰야 한다.

## 현재 미완료 / 미검증

- 상품 활성화 전 각국 가격표를 최종 검토하고 라이선스 테스터 준비를 확인한다. 현재 상품은 임시 상태다.
- 광고 제거 코드가 포함된 Lambda layer/API를 라이브에 아직 배포하지 않았다. 배포 시 `HARD_MAINTENANCE`가 필요하며, 무관한 시즌 보스·국가 조회 변경이 섞이지 않도록 배포 범위를 먼저 분리해야 한다.
- 현재 라이브 worker 설정은 조회했지만 광고 제거 코드 및 회수 동작은 배포·실행되지 않았다.
- Unity 편집기 컴파일, Android 빌드, 기기 결제·재설치 복구·환불 테스트를 실행하지 않았다.
- 실제 운영 환경에서 권한 기능을 사용하려면 운영 Google Play Developer API 인증을 확인하고, 라이브 layer/API를 안전한 배포 범위로 배포한 뒤 내부 테스트 AAB 배포와 라이선스 테스터 검증을 진행해야 한다. 체크아웃은 마지막에 별도 활성화한다.

## DEV 앱 테스트 경로 (2026-12-02)

- DEV 앱 `com.ninedragonsgames.shootshoothero.dev`에 같은 SKU `projects.noads.permanent`를 별도 등록하고, 한국 기준 가격을 ₩300으로 설정했다. 운영 앱의 ₩4,900 상품과 Play 앱·가격표·서버 데이터가 분리된다.
- 개발 서버는 `googlePlayDevNoAds` / `googlePlayDevNoAdsCheckout` capability로 조회와 신규 결제를 분리한다. 새 구매 API는 서버에서 DEV 패키지와 Google Play의 `TEST` 결제 표시를 확인한다. 실제 청구가 된 구매는 DEV 서버가 거부한다.
- DEV 영수증·권한은 `project-s-dev-player-state`에만 기록된다. 재설치 복구는 Play의 확정 비소모성 주문을 다시 서버에 검증하고, 개발 void worker는 환불·무효 구매를 반영한다.
- `GooglePlayDevNoAdsCheckoutEnabled`는 기본값이 `false`다. DEV 내부 테스트 때만 명시적으로 `true`로 설정한다. 기존 `GooglePlayServerOwnedGemTestEnabled=false`는 그대로 유지하므로 젬 테스트 구매 범위는 바뀌지 않는다.
- DEV 신규 구매에는 Play 라이선스 테스터가 필요하다. 구매 전에 계정이 라이선스 테스터인지 확인하고, 테스트 결제 표시가 서버 응답에 있어야 한다.

## 2026-12-02 라이브 API 배포 결과

- 기존 AWS 라이브 `project-s-live-guest-crud` 템플릿을 기준으로 no-ads 전용 capability, 상태 조회·구매 승인 분기, `GooglePlayLiveNoAdsCheckoutEnabled` 파라미터를 추가해 배포했다. 같은 라이브 IAP layer를 v6으로 갱신하고 API Lambda에 연결했다. DEV 스택과 DEV 앱은 변경하지 않았다.
- layer v6에는 no-ads 구매 승인 모듈과 무효 구매 worker의 no-ads 회수 분기를 추가했다. 기존 라이브 환불 대사 worker는 v6 layer를 사용하며 `GOOGLE_VOID_RECONCILIATION_ENABLED=true`, 현재 패키지 대사도 켜져 있다. 소모성 젬 소비 worker는 변경하지 않았다.
- 새 라이브 구매는 `GooglePlayLiveNoAdsCheckoutEnabled=false`로 막아 두었다. 재설치·기존 영수증 복구 경로는 체크아웃 스위치와 별도로 유지된다. 광고 제거 상품의 구매 옵션 `standard`는 Play Console에서 아직 `임시`이고 활성 옵션 수가 0이다. 한국 기준 ₩4,900 및 174개 지역 가격표는 준비되어 있다.
- 라이브 서비스 제어 모드는 사용자가 설정한 `HARD_MAINTENANCE`로 유지했다. 따라서 지금은 앱 요청이 점검 차단을 받으며, 이 상태에서 구매 승인·기기 복구 흐름을 실제 호출로 검증할 수 없다.
- 비공개 테스트 Alpha에는 `1.0.8 (14)`가 활성 버전이며 한국만 대상으로 한다. 트랙 테스터 목록은 `규랩스 테스터 목록` 57명과 `Shoot Shoot Hero Live Real Payment Internal` 2명이다. 라이선스 테스트에서는 `ProjectS Dev Purchase License Tester` 1명만 선택되어 있다.
- `규랩스 테스터 목록`을 라이선스 테스터로 추가하려 했으나 Play Console은 이 설정이 **개발자 계정의 모든 앱에 적용된다**고 경고했다. 변경을 저장하지 않았고 선택을 원래대로 되돌렸다. `Shoot Shoot Hero Live Real Payment Internal` 목록은 실제 청구를 의도한 이름이라 라이선스 테스트에 포함하지 않았다.
- 서버는 `AllPlayers` 범위이므로 no-ads 체크아웃을 켜면 비공개 테스트 트랙 밖의 운영 플레이어도 서버 권한을 받을 수 있다. Play의 트랙 제한은 서버 구매 권한 제한이 아니다.
- 서버 Python, 수정한 라이브 inline Lambda, CloudFormation 템플릿의 구문 검사를 통과했고, 템플릿을 CloudFormation에서 검증했다. Unity 자동 테스트, 기기 결제, 재설치 복구, 환불 테스트는 실행하지 않았다. 새 AAB를 만들거나 Play 버전을 배포하지 않았다.

### 실제 구매 처리를 열기 전 남은 단계

1. 어떤 테스터 계정에 무청구 결제를 적용할지 결정한다. 현재 라이선스 테스터 선택을 유지하면 57명 테스터 대부분은 라이선스 테스트 계정이 아닐 수 있다. 57명 목록을 추가하면 개발자 계정의 모든 앱에 영향을 준다.
2. 2명 `Live Real Payment Internal` 계정은 실제 청구 승인 없이 테스트하지 않는다. 테스트 트랙에서 이들이 상품에 접근할 수 있는 동안에는 상품을 활성화하지 않는다.
3. 선택한 라이선스 테스터로 테스트 가능 범위를 확정한 뒤 Play 구매 옵션을 활성화하고, 서버 파라미터 `GooglePlayLiveNoAdsCheckoutEnabled=true`로 배포한다.
4. 사용자가 점검 모드를 해제한 뒤 라이선스 테스터 기기에서 비청구 구매, 앱 재시작, 게스트 재설치 복구, 보상형 광고 전체 우회, 취소·대기 상태와 환불 회수를 확인한다. 실제 청구 결제는 사용자가 결제 화면에서 직접 승인하기 전까지 시작하지 않는다.
