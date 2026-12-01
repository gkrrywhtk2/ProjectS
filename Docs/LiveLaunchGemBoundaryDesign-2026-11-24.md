# 정식 출시(LIVE) 젬 경계 설계

작성일: 2026-11-24. 코드 읽기(서버 `project-s-dev-guest-crud.yml`, `project_s_google_live_iap.py`, 클라이언트 `BackendSession`·`CurrencyManager`)와 기존 문서(`GemAuthorityScope-2026-11-19.md`, `LiveInternalGoogleBillingOperations.md`)를 근거로 한 설계다. 서버 배포나 실기기 검증을 뜻하지 않는다.

## 1. 목표와 원칙

- 첫 출시에 유료 젬 5종(`projects.gems.handful/pouch/basket/chest/vault`)을 포함한다.
- LIVE에서 젬은 **서버 지갑(`player#<id>` / `gem-wallet`)만이 진실**이다. 클라이언트가 보낸 젬 값은 어떤 경로로도 저장하지 않는다.
- 젬이 늘고 줄어드는 모든 길은 서버 명령(요청 ID로 멱등, 원장 기록)이거나, 첫 출시에서 닫는다.
- DEV 데이터는 LIVE로 옮기지 않는다. LIVE 신규 계정은 0젬으로 시작한다.
- LIVE는 `HARD_MAINTENANCE`를 유지한 채 작업·검증하고, 마지막에 포털에서 연다.

## 2. 이미 있는 것 (새로 만들지 않는다)

| 항목 | 위치 | 상태 |
| --- | --- | --- |
| 서버 젬 지갑 키 | `live_gem_wallet_key` | 있음 |
| 저장 시 클라이언트 젬 무시 | `save_all_snapshot(_live_gem_mode=True)`가 `snapshot["wallet"]["gem"]=0` | 있음, 내부 경로로만 호출 |
| 구매 검증·지급 | `claim_live_google_purchase` | 있음, 시험 경로에만 연결 |
| 환불 회수 | `revoke_live_google_purchase`, `reconcile_live_google_voids`, void worker | 있음, worker 비활성 |
| 소비(consume) | `project_s_google_live_consume(_worker).py` | 있음, worker 비활성 |
| 클라이언트 서버 젬 모드 | `BackendSession.UsesServerOwnedGem`(= `liveGemWallet != null`), 로컬 `SetGem/TrySpendGem/AddGem` 차단 | 있음 |
| 서버 보상 젬 | 출석(`claim_daily_login`), 젬 던전(`project_s_progression.py`), 우편 | 있음 |
| 젬 소비 명령 초안 | `rename_profile_authoritative_preview`, `purchase_energy_authoritative_preview`, `purchase_test_hero` | 개발·preview 전용 |

## 3. 현재 LIVE 차단 지점

1. 클라이언트: `ProjectSBuildIdentityProcessor.EnsureServerAuthoritativeEconomyReady("live")`가 LIVE 빌드를 실패시킨다.
2. 서버: `/save-all`은 `multi_test and google_account`(승인 Gmail 최대 50)일 때만 `_live_gem_mode`가 켜지고, 그 외 LIVE는 403 `CLIENT_SNAPSHOT_WRITE_DISABLED`.
3. 서버: `/google-play-iap/claim|status`는 `multi_test`가 아니면 기존 게스트만 허용(`LIVE_PURCHASE_ACCOUNT_REQUIRED`)하고, 결제 준비 게이트는 허용 플레이어 ID가 비어 있어 닫혀 있다.
4. 서버: 소비·환불 worker와 경보가 비활성이다.
5. 클라이언트 설정: `liveApiEndpoint`, `liveIdentityPoolId`가 비어 있다.

## 4. 젬 경로별 처리 방침

### 4-1. 지출 (서버 명령으로 전환)

| 경로 | 현재 | 방침 |
| --- | --- | --- |
| 이름 변경 300젬 | 로컬 차감 + 개발 명령/preview | `RenameProfileAuthoritative`를 LIVE 명령으로 승격(가격은 서버 상수) |
| 에너지 구매 100젬→20 | 로컬 + `PurchaseEnergyTest`/preview | `PurchaseEnergyAuthoritative` 승격(일일 한도·한국 날짜 서버 판정) |
| 영웅 구매(유료 7종) | 로컬 + `PurchaseHeroTest` | 서버 가격표 기준 `PurchaseHero`로 승격, 소유권 서버 기록 |
| 상점 일일 상품(젬 결제) | 클라이언트가 가격·결과 결정 | **서버 명령 신설(확정)**: 서버 카탈로그의 가격·일일 횟수로 판정 |
| 상점 상자(젬 결제) | 클라이언트가 가격·결과 결정 | **서버 명령 신설(확정)**: 서버가 추첨하고 결과를 지급, 확률표는 서버 소유 |

### 4-2. 수입 (서버 검증 또는 닫기)

| 경로 | 방침 |
| --- | --- |
| 유료 구매 5종 | 서버 검증(`claim_live_google_purchase`) → 소비 worker → 환불 회수 |
| 출석·젬 던전·우편 | 서버 경로 유지. 새 지갑과의 통합 시험만 필요 |
| 스테이지 보상 상자 | **서버 지급 명령으로 전환(확정)**: 서버가 클리어·체력 조건을 정산 기록으로 판정하고 수령 상태를 관리(`ClaimStageReward` 활용 가능) |
| 일일 퀘스트·광고 보상·무료 5젬 상품 | **서버 지급 명령으로 전환(확정)**: 일일 한도·수령 상태를 서버가 관리. 광고 보상은 광고 SDK 영수증 검증 수준을 별도로 결정 |
| 관리자 보정 | 같은 지갑 행에 사유·참조가 있는 원장 항목으로만 변경 |

### 4-3. 클라이언트 우회 차단

- `UsesServerOwnedGem`일 때 `SetGem/AddGem/TrySpendGem`이 이미 거부된다. LIVE에서는 항상 이 상태여야 한다.
- 상점 카드의 테스트 호출(`AddGem`, `UnlockAllSkillsForTest` 등)은 `TestToolsManager`로 릴리스에서 도달 불가해야 한다. `AddGem(999)` 연결이 씬에 있다(비활성). 도달 가능 여부를 반드시 확인한다.

## 5. 작업 단계

### 단계 A. 결정 (2026-11-24 확정)

1. **게스트도 구매 허용.** (권장안은 Google 연동 필수였으나 사용자가 게스트 허용을 선택.) 게스트가 앱을 지우면 구매한 젬을 영구히 잃을 수 있으므로 완화책이 필요하다: 구매 직전에 "Google 연동 안내"를 표시하고, 연동 시 게스트 계정에 그대로 연결(계정 이전이 아닌 연결)되는지 확인, 고객지원 절차에 게스트 복구 불가를 명시. 서버의 `LIVE_PURCHASE_ACCOUNT_REQUIRED`(기존 게스트만 허용)는 신규 게스트도 허용하도록 바꿔야 한다.
2. **상점 일일 상품·상점 상자의 젬 결제는 서버 명령으로 만들어 포함.** 서버가 가격·횟수·추첨 결과를 결정한다(상품 카탈로그와 확률표를 서버로 이동).
3. **일일 퀘스트·광고·스테이지 상자의 젬 보상은 서버 지급 명령으로 전환.** 각 경로에 서버 일일 한도, 수령 상태, 증거 검증이 필요하다.
4. 미결: 5종 상품의 국가별 가격(한 줌 1,500원만 확정)과 환불 대응 정책.

> 이 선택으로 서버 명령이 신설되는 경로가 늘어 단계 B의 작업량이 가장 커졌다. 출시를 앞당기려면 3번·2번을 첫 출시에서 빼고 업데이트로 추가하는 편이 빠르다.

### 단계 B. 서버

1. **공개 LIVE 모드:** `/save-all`의 `_live_gem_mode`를 `multi_test and google_account`에서 "LIVE 공개 모드 플래그"로 확장. `HARD_MAINTENANCE` 강제는 점검 해제 후에도 서비스 제어로 통제.
2. **지갑 초기화:** LIVE 신규 계정은 `gem-wallet`을 0으로 생성. 지갑이 없을 때 클라이언트 스냅샷으로 복원하는 경로가 없는지 확인(주석상 이미 금지).
3. **구매 경로 공개:** 승인 목록·허용 플레이어 게이트를 공개 조건(Google 연동 계정)으로 대체. 서버 카탈로그에 5종 가격·수량 확정.
4. **지출 명령 승격:** 4-1의 세 명령을 LIVE 허용 목록에 추가하고 공통 젬 트랜잭션(지갑 버전 조건, 요청 원장)으로 통일.
5. **보상 정비:** 4-2에 따라 스테이지 박스 등에서 젬 제외(카탈로그/테이블), 또는 서버 지급 명령 신설.
6. **관리자:** 젬 변경을 지갑 원장 경로로만 허용.
7. **worker·경보:** 소비·환불 worker 활성화, Lambda 오류·5xx·미실행 경보, 환불 대사 일정.
8. **자동 시험:** 중복 요청 ID, 다른 본문 재사용, 동시 요청, 응답 유실 후 재전송, 환불 후 음수 잔액, 지갑 없는 계정의 저장 시도.

### 단계 C. Unity 클라이언트

1. 새 빌드 방식 `production-live`의 차단 조건을 "서버 준비 확인 시 통과"로 바꾸고(`EnsureServerAuthoritativeEconomyReady`와 관련 테스트 갱신), `build.sh`가 이를 `PROJECTS_CLOSED_TEST_BUILD`와 함께 정의.
2. `ProjectSBackendSettings`에 LIVE 엔드포인트·Identity Pool 입력, `environment: live` 확인.
3. 구매 UI(5종), 구매 복구, `gemVersion` 반영.
4. 지출 UI 3종을 서버 명령 호출로 연결하고 결과로 지갑을 갱신. 비활성으로 결정한 경로는 UI에서 숨김.
5. 릴리스 빌드에서 `TestToolsManager.releaseBuild`를 켠 상태를 빌드 전 점검 항목으로 고정.

### 단계 D. 운영·스토어

- 운영 로그인·탈퇴·복구 확인, DynamoDB 복구 시험, 비용·오류 경보, 고객지원 절차.
- Play Console: 개인정보처리방침, 데이터 보안, 콘텐츠 등급, 계정 삭제 경로, 상품 5종 등록, 라이선스 테스터, OAuth SHA-1(Play 앱 서명 인증서).

### 단계 E. 검증 후 개방

1. 서버 자동 시험 전체 통과, Unity 편집기 시험 통과.
2. 실기기: 신규 계정 → 스테이지 → 지출 3종 → 5종 구매·재구매 → 구매 직후 앱 종료와 복구 → 두 기기 → 재설치 → 환불 후 회수.
3. 포털에서 `점검중` → `활성화`.

## 6. 병행 일정

- 14일 비공개 테스트는 DEV 서버 연결 빌드(`closed-test`)로 먼저 시작한다. 인원·기간만 평가된다.
- 단계 A는 즉시, 단계 B·C는 병행 가능하다. 단계 C-1은 B가 끝나야 LIVE 빌드를 열 수 있다.

## 7. 위험

- 젬 지급과 구매 확정의 순서가 어긋나면 중복 지급이나 미지급이 생긴다. 모든 구매는 원장 + 소비 단계를 거쳐야 한다.
- 환불 대사가 꺼진 기간의 환불은 회수되지 않는다. 첫 실결제 전에 켠다.
- 개발 전용 명령(`PurchaseHeroTest` 등)이 LIVE에서 호출될 수 있는지 확인하고 명시적으로 막는다.
- 이 설계의 경로 목록은 코드 읽기 기준이다. 런타임 에셋(퀘스트·광고·이벤트 보상)의 실제 젬 설정은 별도 확인이 필요하다.
