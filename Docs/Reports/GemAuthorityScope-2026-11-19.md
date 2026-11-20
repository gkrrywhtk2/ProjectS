# 젬 중심 서버 추적·검증 범위

작성일: 2026-11-19. 현재 작업 공간의 코드와 설정을 읽어 정리한 조사다. 서버 배포, 실제 운영 결제 또는 모든 UI 동선의 실기기 검증을 뜻하지 않는다. 사용자는 젬 중심의 서버 전환과 비용 고려를 요청했다. 전투는 킬마다 개별 서버 요청하지 않는 방향으로 검토한다. 젬과 직접 무관한 모든 재화를 일괄 전환하기보다, 젬 거래를 결정하는 입력과 결과를 신뢰할 수 있는 경계로 묶는다.

## 현재 코드에서 확인한 젬 경로

| 경로 | 현재 확인 내용과 제한 | 근거 |
| --- | --- | --- |
| Google Play 유료 젬 | 배포된 개발 테스트는 `projects.gems.handful` 120젬만 검증·지급한다. 같은 실제 기기에서 테스트 구매 두 건과 재시작 후 보존이 이전에 확인됐다. 로컬 코드에는 다섯 상품 구매 버튼과 ID·수량이 묶인 복구 저널 및 서버 지급·환불을 준비했다. 추가 네 상품 노출은 기본 비활성이고 변경분은 미배포·미실기기 검증 상태다. 운영 결제는 별도 구현·검증이 필요하다. | `Docs/AndroidGemPurchaseResume.md`, `Infrastructure/boss-season-domain/python/project_s_google_iap.py` |
| 환불·무효 구매 | 개발 Google 무효 구매 회수는 원 거래의 토큰·지급량을 검증하고 지갑·스냅샷과 원장을 갱신한다. 이미 사용한 젬보다 회수액이 크면 음수 잔액을 허용한다. 환불 worker는 별도이며 현재 preview fence와의 통합은 완료되지 않았다. | `project_s_google_iap.py`, `project_s_google_void_worker.py` |
| 이름 변경 | 기존 로컬 300젬 차감과 기존 서버 명령이 있고, 새로운 격리 preview도 서버 가격·지갑·프로필·요청 원장·스냅샷을 갱신한다. preview는 실제 계정 전환이나 운영 경로가 아니다. | `Assets/Scripts/UI/UserProfile/UserProfileNameEditPopup.cs`, `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`의 `rename_profile_authoritative_preview` |
| 에너지 구매 | 기존 로컬 거래가 있으며 개발 젬 보호 계정에 한정된 `PurchaseEnergyTest`와 미활성 authoritative preview는 100젬에 20에너지를 서버에서 산출한다. 일일 제한과 한국 날짜, 확정 거절 원장과 재전송을 모의 환경에서 검증 중이다. Unity의 개발 테스트 분기와 미활성 preview를 같은 배포 완료 기능으로 취급하지 않는다. | `CurrencyManager.cs`, `EnergyPurchaseUI.cs`, `project-s-dev-guest-crud.yml`의 `purchase_energy_test`, `purchase_energy_authoritative_preview` |
| 영웅 구매 | 영웅 상품의 젬 가격으로 로컬 차감하는 기존 경로가 있다. 미배포 개발 테스트 코드에서는 7개 유료 영웅의 서버 가격·젬 차감·소유권을 원자 처리하며 가격별 복구 저널과 소유권 위조 방지를 추가했다. 코직 외 UI 노출은 기본 비활성이다. 운영 거래 및 Unity 실행·기기 검증은 별도다. | `Assets/Scripts/Hero/CardUI/HeroHomeController.cs`, `project-s-dev-guest-crud.yml`의 `purchase_test_hero` |
| 일일 상품·상자 | 일일 상품과 상자 코드는 젬 차감 또는 로컬 보상 처리 실패 시 젬 반환 경로를 포함한다. 상품·가격·횟수·결과를 클라이언트에서 결정하는 기존 흐름을 운영 젬 거래로 신뢰할 수 없다. | `Assets/Scripts/Shop/ShopManager.cs`, `Assets/Scripts/Shop/ShopBox/ShopBoxManager.cs` |
| 젬 던전·전투 | 현재 서버 스테이지 카탈로그의 102-1~102-9는 젬 50~130개 보상을 가진다. 연결된 전투 경로는 서버 run, 정산과 receipt가 있으나 새 preview와의 통합·실기기 정합성은 별도 검증이 필요하다. 일반 스테이지 카탈로그의 현재 보상은 골드다. | `project-s-dev-guest-crud.yml`의 `STAGE_CATALOG`, `Infrastructure/boss-season-domain/python/project_s_progression.py`, `Assets/Scripts/PlayerProgression/PlayerProgressionClient.cs` |
| 일일 출석 | 서버 카탈로그에는 100젬과 300젬이 포함되며 기존 서버 수령 경로가 있다. Unity 경로의 선행 snapshot 저장과 새 모드 결합은 검증해야 한다. | `project-s-dev-guest-crud.yml`의 `claim_daily_login`, `Assets/Scripts/UI/DailyLoginBonus/DailyLoginBonus.cs` |
| 관리자 보정 | 관리자 API는 wallet의 `gem` 변경을 지원한다. 게임 클라이언트와 다른 작성 경로이므로 권한, 사유, 감사 원장, 동시 거래 및 새 fence를 따로 검증해야 한다. | `Infrastructure/admin-api/src/player_mutations.py` |
| 로컬 잔액과 테스트 버튼 | `CurrencyManager.SetGem`, `AddGem`, `TrySpendGem`은 기존 로컬 잔액 경로다. 개발 서버 젬 보호 모드에서는 로컬 젬 변경을 제한한다. `Assets/Scenes/Main.unity`에는 `AddGem(999)` 버튼 연결이 있으나 해당 GameObject는 씬 직렬화 상태가 비활성이다. 런타임에서 활성화되는지, 출시 빌드에서 도달 가능한지는 아직 검증하지 않았다. | `Assets/Scripts/Others/CurrencyManager.cs`, `Assets/Scenes/Main.unity` |
| 옛 지갑 이전 | 로컬 서버 코드에서는 젬 보호 마커가 있는 개발 계정과 모든 live 계정이 클라이언트 제출 지갑을 구 명령으로 이전하지 못하도록 했다. 보호되지 않은 개발 계정의 구 이전은 유지한다. 이미 과거에 이전한 젬의 진위 검증은 별개이며, 이 변경은 아직 배포하지 않았다. | `migration_wallet`, `Infrastructure/tests/test_dev_gem_legacy_wallet_boundary.py` |

## 카탈로그 또는 설정에 따라 젬이 연결될 수 있는 경로

아래는 젬 보상 타입을 처리할 수 있는 코드 경로다. 각 경로의 현재 배포 카탈로그에 실제 젬 보상이 설정돼 있거나 실기기에서 지급된 것으로 단정하지 않는다.

- `ResultRewardGrantService`의 공통 Gem 분기를 호출하는 일일 퀘스트 개별·전체 보상, 스테이지 보상 상자(`BoxFrame`), 로컬 전투 결과 fallback, 상점 상자, 일일 상품, 출석 fallback, 광고 보상. 젬과 다른 보상이 섞여 있을 때 젬만 로컬에서 막으면 나머지 지급·수령 기록과 엇갈리지 않는지도 확인해야 한다.
- 서버의 단일·전체 우편 수령과 보스 시즌 결과·우편은 보상 카탈로그에 젬이 포함될 수 있다. 발송 권한, 보상 ID·수량, 수령 원장과 재전송을 검증해야 한다.
- `Assets/Data/Shop/CurrencyProducts/gems_free_daily.asset`에는 하루 1회 무료 5젬 상품 데이터가 있다. 다섯 유료 상품을 위한 미배포 테스트 버튼 연결은 무료 상품을 포함하지 않으므로 무료 상품의 실행 가능한 지급 경로는 별도 확인이 필요하다.
- 임의의 퀘스트, 광고, 우편, 랜덤 상자, 이벤트 및 관리자 상품의 젬 설정은 데이터 자산과 실제 연결 여부를 추가 조사해야 한다. 단순히 보상 타입이 지원된다는 이유로 현재 지급 중이라고 간주하지 않는다.

## 유료 상품과 환불의 출시 범위

사용자가 정한 첫 출시 범위는 유료 젬 상품 전체이며, `젬 한 줌`의 기획 가격은 한국 1,500원이다. 저장소의 상품 자산에는 다음 다섯 ID와 기본+보너스 수량이 있다. 이는 기획 데이터이며 Play Console의 현재 등록 상태, 국가별 실제 가격, 운영 서버 카탈로그 확정을 뜻하지 않는다. 과거 개발 테스트에 저장된 3,000원은 이 승인된 기획 가격과 별개다.

| 상품 ID | 자산의 기본 + 보너스 |
| --- | --- |
| `projects.gems.handful` | 120 + 0 |
| `projects.gems.pouch` | 300 + 30 |
| `projects.gems.basket` | 600 + 120 |
| `projects.gems.chest` | 1,200 + 360 |
| `projects.gems.vault` | 3,000 + 1,200 |

운영에서는 스토어·패키지·상품 ID·구매 상태·서버 카탈로그·계정 연결을 검증하고, 스토어 거래와 젬 지급을 원자적인 영구 지급 원장으로 중복 방지해야 한다. 대기 결제, 응답 유실, 재설치·다른 기기, 소비/확인 재시도, 환불·취소와 이미 사용한 잔액, 운영·테스트 분리, 감사와 복구를 따로 시험한다. Apple sandbox 경로가 있다는 사실도 운영 Apple 결제가 완성됐다는 뜻은 아니다.

## 젬 중심 경계와 전투 요청 단위

서버는 최소한 인증된 플레이어와 요청 ID, 서버 상품/보상 ID, 서버 가격·보상량, 지갑 version·이전/이후 젬, 요청 결과와 사유, 중복 여부를 결정해야 한다. 조건이 있는 보상은 해당 수령권·수령 여부·일자·서버 발급 근거도 함께 검증한다. 무료 지급은 실제 지급 경로를 먼저 확인한 뒤 일일 한도와 원장을 둔다. 환불과 관리자 보정은 별도 사유·참조 거래를 기록한다. 서버가 젬 차감만 하고 구매 결과를 클라이언트가 따로 정하면 차감만 되거나 무료 결과가 생길 수 있으므로, 젬과 구매 결과는 같은 거래 또는 복구 가능한 절차여야 한다.

현재 연결된 `PlayerProgressionClient`의 정상 전투는 `start` → `begin` → `settle` → `acknowledge`로 최소 4회 요청한다. 준비 취소는 `cancel`, 중단·포기는 `settle`을 사용하며 실패 복구·영수증 동기화 등은 추가될 수 있다. 킬마다 별도 요청하는 구조가 아니다. 서버는 run·입장 조건과 보상을 관리하지만 클라이언트가 보고한 경과 시간·웨이브·체력·피격 정보에 범위 검사를 적용할 뿐 전투 전체를 재현하거나 승리를 증명하지는 않는다.

골드·장비·전투를 클라이언트에 남기면 호출과 저장량을 줄일 여지는 있지만, 변조한 장비나 결과로 젬 던전을 이기거나, 로컬 열쇠·에너지·해금·퀘스트 진행·광고 보상 근거를 변조해 젬을 반복 획득할 위험이 생긴다. 이를 막으려면 젬 획득의 입장권·횟수·수령 상태와 필요한 진행 증거를 서버가 검증하고, 클라이언트 전투 결과를 어느 수준까지 신뢰할지 명시해야 한다. 그 이상으로 전투 조작을 증명하려면 추가 검증과 비용이 필요하다. 기존 API의 서버 존재만으로 조작 방지가 완성됐다고 볼 수 없다.

## 우선순위와 미확인 사항

1. 위 경로의 실제 활성 상품·보상 자산과 버튼을 확인하고 젬 수입·지출·회수 목록을 완성한다. 기존 개발 테스트 마커가 정상 보상을 막는 범위를 명시한다.
2. 결제 5종과 환불, 관리자 변경, 이름 변경·에너지·영웅·상점·상자, 젬 지급 출석·던전·우편·퀘스트·광고를 젬 원장과 최소 필수 입력 기준으로 설계한다. 이미 서버에 있는 출석·전투·우편은 중복 구현보다 새 지갑 경계와 통합 검증을 우선한다.
3. 각 경로의 변조·중복 ID·다른 본문·동시 처리·응답 유실·재시작·다른 기기·환불과 소비 순서·일자 변경을 시험한다. 광고 증거와 전투 결과의 신뢰 한계는 제품 정책으로 결정한다.
4. 거래당 읽기·쓰기와 기존 전투 요청을 계측하고, 동작별로 묶을 수 있는 경계를 찾는다. 전체 스냅샷과 룬 개별 검사 비용 및 안전한 revision 선행조건은 `Docs/Reports/ServerOwnedEconomyCostNotes-2026-11-19.md`를 참고한다. 금액이나 절감률은 실측 전 추정하지 않는다.

미확인: 모든 런타임 상품/이벤트 자산과 광고 보상 증명, 실제 기기에서의 각 젬 경로, Play·Apple 운영 상품 등록 및 환불, 관리자 운영 권한·감사, 전투 조작 난도, 기존 live 데이터는 검증되지 않았다. 미연결 preview·fence는 운영 활성화 준비가 아니다.
