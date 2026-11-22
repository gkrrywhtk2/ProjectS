# 라이브 젬 상품 4종(주머니·바구니·상자·금고) 결제 연결 — 상태와 실행 순서

작성일: 2026-11-22. 대상 앱: `com.komopirates.shootshoothero` (기존 `com.ninedragonsgames.shootshoothero` 앱과 개발 서버는 변경하지 않음). 이 문서는 로컬 작업본의 코드 변경과 배포·검증 순서를 기록한다. 라이브 AWS 배포, Play Console 상품 확인, AAB 빌드, 실제 결제는 이 문서 작성 시점에 **수행하지 않았다**.

## 상품 구성 (사용자 지정 표 기준)

| 상품 | 상품 ID | 지급 젬 | 표시 가격(KR) | 코드 상태 |
|---|---|---:|---:|---|
| 젬 한 줌 | `projects.gems.handful` | 120 | ₩1,500 | 실제 결제·120젬 지급 확인됨(2026-11-20) |
| 젬 주머니 | `projects.gems.pouch` | 330 (300+30) | ₩3,000 | 코드 연결, 미배포·미검증 |
| 젬 바구니 | `projects.gems.basket` | 720 (600+120) | ₩6,000 | 코드 연결, 미배포·미검증 |
| 젬 상자 | `projects.gems.chest` | 1,560 (1,200+360) | ₩12,000 | 코드 연결, 미배포·미검증 |
| 젬 금고 | `projects.gems.vault` | 4,200 (3,000+1,200) | ₩36,000 | 코드 연결, 미배포·미검증 |

상품 에셋(`Assets/Data/Shop/CurrencyProducts/gems_*.asset`)의 상품 ID·지급량·한국 기획가는 위 표와 이미 일치한다. 앱이 실제로 보여주는 가격과 결제 금액은 Google Play가 반환한 값이다.

## 이번에 바꾼 것 (로컬, 미배포)

서버(`Infrastructure/`)
- `project_s_google_live_test_gateway.py`: 신규 결제는 기본적으로 젬 한 줌만 허용한다. 환경 변수 `GOOGLE_PLAY_LIVE_IAP_ALL_PRODUCTS_ENABLED=true`일 때만 5개 상품을 허용한다. 이미 원장에 있는 영수증은 이 값과 무관하게 복구·소비·환불 회수가 된다. 새 엔드포인트와 추가 서버 호출은 없고 기존 `/google-play-iap/claim`·`/status`를 그대로 쓴다.
- `project-s-dev-guest-crud.yml`: 파라미터 `GooglePlayLiveIapAllProductsEnabled`(기본 `false`, 체크아웃 스위치가 켜져 있어야 `true` 가능), 환경 변수, 부트스트랩 capability `googlePlayLiveIapAllProducts`를 추가했다. 기본값 `false`이므로 템플릿을 먼저 배포해도 동작이 바뀌지 않는다.
- 서버 테스트: 상품별 지급·재전송·Google 소비 1회, 환불 시 원래 지급량 회수, 스위치 꺼짐 시 `PRODUCT_NOT_ENABLED`를 추가했다. Infrastructure 테스트 51개와 boss-season-domain 테스트 53개가 통과했다(모의 DB·가짜 Google 응답).

Unity(`Assets/`)
- `RemoteLiveGooglePlayIap.cs`: 구매 저널이 상품 ID를 가진다. 영수증은 저널의 상품 ID와 해당 상품 지급량(120/330/720/1560/4200)이 정확히 맞을 때만 반영한다. 이전 빌드가 쓴 젬 한 줌 저널도 읽는다. 한 번에 하나의 미완료 구매만 허용하는 기존 규칙은 유지한다.
- `GooglePlayTestPurchaseService.cs`: 라이브에서 5개 상품을 모두 조회하되, 새 결제 버튼은 서버 capability `googlePlayLiveIapAllProducts`가 켜졌을 때만 활성화한다. 서버가 준비되지 않았거나 구버전이면 결제창이 열리지 않아 결제 후 거절되는 일이 없다. 재시도·복구 상태도 구매한 상품에 맞게 표시한다.
- `GooglePlayAccountSwitchPolicy.cs`, `RemoteEconomyCoordinator.cs`, `RemotePlayerModels.cs`: 위 변경에 맞춘 상품 ID 전달과 capability 필드.
- Unity 에디터 테스트(`LiveGooglePlayIapRecoveryTests`, `GooglePlayAccountSwitchTests`)에 5개 상품 지급·중복·불일치·이전 저널 케이스를 추가했다. **Unity 에디터에서는 아직 컴파일·실행하지 않았다.**

## 배포 순서 (모두 라이브 전용, 순서 지킬 것)

1. 환경 확인: AWS 계정 `820697997074`, 서울 리전, `project-s-live-*` 스택만. 개발 스택과 `.dev` 앱은 건드리지 않는다.
2. `project-s-live-boss-season-domain` 레이어에 게이트웨이 변경을 반영(`scripts/package_boss_season.py` → `scripts/deploy_boss_season.sh`, `PROJECT_S_ENVIRONMENT=live`). 변경 세트에서 레이어 외 리소스 변경이 없는지 검토한다.
3. `project-s-live-guest-crud` 스택을 새 템플릿과 새 레이어 버전으로 갱신하되 `GooglePlayLiveIapAllProductsEnabled=false`를 유지한다. 기존 파라미터·`CONTENT_VERSION`·`HARD_MAINTENANCE`·IP 제한은 그대로 보존한다. 변경 세트를 검토한 뒤 적용한다.
4. 이 상태에서 젬 한 줌의 부트스트랩·구매 상태 조회가 이전과 같은지 확인한다(비과금).
5. 새 버전 코드로 운영 내부 테스트용 AAB를 빌드·서명해 Play Console **내부 테스트 트랙에만** 올린다. 운영(production) 트랙에는 배포하지 않는다.
6. 폰에 새 빌드가 설치된 것을 확인한 뒤에만 `GooglePlayLiveIapAllProductsEnabled=true`로 갱신한다. 상품별 결제는 이 이후에 한다.

## 폰 결제 검증 (사용자가 결제창에서 직접 진행)

결제 전 결제창에서 계정, 상품명, 통화·금액, 결제 수단을 직접 확인한다. 각 상품은 실제 청구가 발생할 수 있다. 라이선스 테스터 계정은 무료 테스트 결제가 될 수 있으니 결제창에 테스트 카드 표시가 있는지 본다.

상품별 순서(상품 하나씩, 각각 완료 후 다음으로):
1. 결제 전 서버 지갑 잔액과 원장 건수를 기록한다.
2. 결제 완료 후 게임 화면 젬이 정확히 해당 지급량만큼 늘었는지 본다.
3. 서버 원장에 해당 상품 1건(`GRANTED`, `testPurchase=false`, Google 소비 `CONSUMED`)과 지갑 잔액이 일치하는지 확인한다.
4. 앱을 완전히 종료 후 재실행해 잔액과 원장 건수가 유지되는지 확인한다.
5. 같은 상품 재구매는 필요할 때만 한다(추가 청구 발생).

참고: 이전 시험에서 구매 직후 상품 버튼에 `Retry`가 잠시 보인 적이 있고 재시작 후 정상화됐다. 원인은 확정되지 않았다. 이번 변경은 이 동작을 바꾸지 않았다.

## 환불 회수

- 환불 worker는 Google 무효 구매 목록에서 확인된 거래만 원장의 **원래 지급량**으로 회수한다(상품별 테스트로 검증). 현재 첫 시험 플레이어에 한정해 두 패키지를 시간당 조회한다.
- 실제 환불이 승인되고 회수되는 것은 아직 실결제로 확인하지 않았다. 두 번째 승인 계정은 복구·환불 범위에 포함되지 않았다.
- `GooglePlayLiveIapAllProductsEnabled`를 `true`에서 `false`로 되돌릴 때는 먼저 진행 중인 구매가 없는지 확인한다. 결제는 됐지만 아직 서버에 접수되지 않은 비한줌 상품은 스위치를 끄면 접수가 거절된다. 이미 원장에 있는 구매는 영향이 없다.

## 아직 확인하지 못한 것

- 라이브 AWS 스택의 현재 파라미터·배포 상태, Play Console의 상품 등록·가격·활성 상태와 현재 최고 버전 코드(내장 브라우저가 두 곳 모두 로그아웃 상태).
- Unity 컴파일·에디터 테스트, AAB 빌드, 기기 UI(5개 상품 표시, ko/en/ja 문구).
- 실제 결제·환불 전반.

## 진행 기록 (2026-11-22)

- Play Console(`com.komopirates.shootshoothero`): `projects.gems.pouch/basket/chest/vault`를 일회성 제품으로 등록·활성화했다. 구매 옵션 `buy`, 판매 지역 대한민국만, 가격 KRW 3,000 / 6,000 / 12,000 / 36,000. 기존 `projects.gems.handful`(KRW 1,500)은 변경하지 않았다.
- 한국 기획 가격을 3,000/6,000/12,000/36,000으로 에셋·설치 스크립트·`ShopPrices.xlsx`·`InAppPurchasePlan.md`에 맞췄다. US/JP 기획 가격은 확정되지 않아 이전 값 그대로 남아 있다.
- 라이브 AWS 점검·배포와 AAB 빌드는 Mac 터미널에서 실행해야 한다. 점검은 `bash Tools/GooglePlay/live_gempack_preflight.sh`(읽기 전용, 결과는 `Builds/GooglePlay/live_gempack_preflight.txt`).
