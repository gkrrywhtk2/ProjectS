# 서버 소유 경제 전환: 실제 쓰기 경로 조사

작성일: 2026-11-19. 저장소의 Unity 실행 경로와 서버 템플릿을 읽은 정적 조사다. 이 문서는 코드 존재와 실제 연결을 구분하며, 운영 배포·실기기 통과를 뜻하지 않는다. 에셋 이벤트나 운영 환경의 모든 경우를 실행한 전수 검증은 아니다.

## 공통 저장 경계

- 연결된 현 개발 세션은 `BackendSession.EconomySnapshot`이 있으면 `IsDeferredSnapshotSaveEnabled`가 참이고, Wallet/Rune·Hero·Skill·Stage·Box의 기존 명령형 소유 플래그는 거짓이 된다. 별도 저장 요청은 일정 조건에서만 전체 snapshot으로 합쳐진다. [RemoteEconomyCoordinator](../../Assets/Scripts/PlayerData/Remote/RemoteEconomyCoordinator.cs), [PlayerDataCoordinator](../../Assets/Scripts/PlayerData/PlayerDataCoordinator.cs).
- 서버의 `SERVER_ONLY_V1` 또는 이미 snapshot을 저장한 계정은 기존 `/commands`에서 `SERVER_ONLY_FULL_SNAPSHOT_REQUIRED`로 거절된다. 반대로 live `/save-all`은 거절하고 live 빌드는 차단한다. 따라서 기존 서버 명령이나 Unity 호출 분기가 존재하는 것만으로 새 계정·live에서 사용할 수 있다는 뜻이 아니다. [서버 템플릿](../../Infrastructure/cloudformation/project-s-dev-guest-crud.yml), [출시 차단 문서](../StoreEconomyReleaseReadiness.md).
- 명령을 단순 허용하면 일부 기존 명령은 aggregate만 바꾸고 별도 snapshot을 함께 갱신하지 않는다. 읽기 모델과 값이 갈라질 수 있으므로, 신규 명령 모드의 원자적인 상태·snapshot·원장 경계와 공존·복구를 먼저 확정한다. 같은 requestId 재생, 동시 기기, 오래된 응답 및 이전 클라이언트 snapshot 쓰기의 차단이 필요하다. 일반 operation 원장의 보존기한과 유료 거래 원장 보존을 동일하게 취급하지 않는다.
- 테스트 젬 보호는 개발 계정의 영구 마커와 일부 차단에 의존하며, `PurchaseHeroTest`는 `hero_cozic` 한 종류, `PurchaseEnergyTest`는 별도의 제한된 테스트 거래다. 이것은 전체 플레이 경로의 서버 소유권이 아니다. [Google 테스트 구매 기록](../AndroidGemPurchaseResume.md).

## 도메인별 경로와 남은 작업

| 영역 | 현재 Unity 경로와 서버 후보 | 전환 필요 항목 |
|---|---|---|
| 재화·에너지·열쇠 | [CurrencyManager](../../Assets/Scripts/Others/CurrencyManager.cs)는 런타임 잔액과 `TrySpendGem`·`TrySpendGold`를 관리한다. [EnergyPurchaseUI](../../Assets/Scripts/UI/EnergyPurchaseUI.cs)는 일반 거래를 로컬에서 처리하고, 조건이 맞는 개발 테스트 계정은 별도 서버 테스트 명령을 사용한다. | 일반 소비·지급과 하루 구매 한도·에너지 회복·열쇠 차감을 서버 규칙으로 묶고, 여러 도메인의 동시 변경과 음수 환불 잔액을 원자적으로 처리한다. 테스트 명령을 그대로 운영에 열지 않는다. |
| 유료 젬 | [GooglePlayTestPurchaseService](../../Assets/Scripts/Shop/GooglePlayTestPurchaseService.cs)와 [project_s_google_iap.py](../../Infrastructure/boss-season-domain/python/project_s_google_iap.py)는 개발 패키지·테스트 카드·한 상품 경로다. 테스트 기기 구매 2건과 재구매만 실측됐다. | 운영 패키지와 5개 상품, 검증된 카탈로그·거래 원장·동일 거래 재생·대기 결제·소비 재시도·취소/환불·운영 관찰을 구현한다. 결제 테스트 계정과 실결제 환경을 분리한다. |
| 일일 상점 | [ShopManager](../../Assets/Scripts/Shop/ShopManager.cs)는 현재 선택 상품의 로컬 가격 차감, 로컬 보상 지급, 일일 구매 상태 기록 후 snapshot을 저장한다. 실패 시 UI에 로컬 결과를 남기는 경로가 있다. | 서버 상품 ID·가격·구매 횟수·일자·보상 카탈로그를 기준으로 하나의 거래를 확정하고 성공 결과만 표시한다. 실패·중복 요청과 날짜 변경 및 구매 제한을 검증한다. |
| 랜덤 상자와 광고 상자 | [ShopBoxManager](../../Assets/Scripts/Shop/ShopBox/ShopBoxManager.cs)는 로컬 추첨, 차감·지급 뒤 저장한다. [RewardedAdButton](../../Assets/Scripts/UI/RewardedAdButton.cs)은 보상 후 `RewardedAd` snapshot을 사용한다. | 서버에서 사용 가능한 상자·대가·횟수·확률과 결과를 확정한다. 광고 보상은 검증 가능한 보상 증거와 중복·지연 처리 방식이 필요하다. 조사 범위에서 운영 광고 SSV 지급 경로는 확인하지 못했다. |
| 영웅 | [HeroHomeController](../../Assets/Scripts/Hero/CardUI/HeroHomeController.cs)에 기존 원격 구매·강화·선택 분기와 로컬 분기가 있다. 서버에 `PurchaseHero`, `UpgradeHero`, `SelectHero` 명령이 있지만 현재 snapshot 계정의 일반 명령 경계에서는 막힌다. `hero_cozic` 테스트 예외는 별도다. | 가격·소유·재화 차감·영웅 상태·선택과 화면 반영을 새 모드로 이관한다. 보상으로 얻는 영웅 경험치·파편과도 함께 검증한다. |
| 룬 | [RuneInfo_Inven_EquipModule](../../Assets/Scripts/Rune/RuneInfo_Inven_EquipModule.cs), [RuneInfo_SellModule](../../Assets/Scripts/Rune/RuneInfo_SellModule.cs)은 조건에 따라 기존 원격 장착·해제·판매 또는 로컬 변경을 사용한다. [RuneFusionPage](../../Assets/Scripts/Rune/RuneFusion/RuneFusionPage.cs)는 별도 융합 경로가 있다. | 기존 `SellRune`·`EquipRune`·`UnequipRune`을 현 모드와 읽기 경계에 맞춰 전환하고, 융합·획득·중복 인스턴스·인벤토리 가득 찬 경우까지 거래 및 보상을 조사·구현한다. |
| 스킬 | [SkillPage](../../Assets/Scripts/Skill/SkillPage/SkillPage.cs)는 골드 차감과 스킬 성장을 로컬 변경한다. 기존 서버 dispatch에는 skill legacy migration은 있지만 일반 스킬 강화 명령은 확인하지 못했다. | 비용·선행 조건·스킬 레벨과 보상 파편 소모를 서버에서 산출하고 재시도·동시 강화·UI 반영을 검증한다. 전투 중 선택/리롤과 계정 소유 스킬 상태는 구분한다. |
| 상자 성장·스킨 | [BoxProgressManager](../../Assets/Scripts/BOx/BoxProgressManager.cs), [BoxUI](../../Assets/Scripts/BOx/BoxUI.cs)에서 로컬 강화·골드 차감이 이뤄진다. `UpgradeBox`, `SelectBoxSkin` 서버 명령과 일부 Unity 원격 분기는 별도로 존재한다. | 현 모드에서 서버 명령 연결, 획득·해금 및 장착 조건과 snapshot 일관성을 검증한다. |
| 일반 스테이지·전투 결과 | [PlayerProgressionClient](../../Assets/Scripts/PlayerProgression/PlayerProgressionClient.cs)는 연결 세션에서 `/battle-runs` 시작·정산·영수증 복구를 사용한다. [ResultManager](../../Assets/Scripts/Stage/Result/ResultManager.cs)는 서버 진행 경로에서 서버 정산만 보상으로 제시한다. 비연결 fallback에는 로컬 보상 후 snapshot 저장이 있다. 구형 `StartStageRun`·`ClaimStageReward` 명령도 별도 존재한다. | 이미 서버 정산되는 경로를 로컬 미구현으로 취급하지 않는다. [전투 진행 서버](../../Infrastructure/boss-season-domain/python/project_s_progression.py)는 킬·시간을 기기 보고값으로 범위 검사하며 서버가 전투를 재현하거나 킬을 증명하지는 않는다. 진행·티켓·보상·스테이지 확정의 신뢰 경계와 snapshot 동시성, 입장 비용, 중단/포기/재시작, 서버가 검증하는 입력과 양쪽 경로의 관계를 기능별로 검증한다. |
| 일일 출석 | [DailyLoginBonus](../../Assets/Scripts/UI/DailyLoginBonus/DailyLoginBonus.cs) → `ClaimDailyLoginAsync` → 서버 `claim_daily_login`은 서버 카탈로그로 보상을 확정하고 transaction을 사용한다. 다만 Unity는 요청 전에 `/save-all`을 수행한다. | 기존 서버 구현을 재사용 후보로 두되, live에서 선행 dev snapshot 쓰기를 없애고 동일 요청·일자 경계·지갑·보상과 다른 동작의 충돌을 시험한다. |
| 우편 | [MailUI](../../Assets/Scripts/UI/Mail/MailUI.cs)의 단일 수령은 서버 `claim_mail`을 호출하지만 Unity가 먼저 `/save-all`한다. 전체 수령은 Unity가 snapshot과 묶고 서버 `claim_all_mail`도 dev 전용이다. | 단일·전체 수령을 명령 모드에 맞춰 연결하고 원장·snapshot·다수 메일 부분 실패·인벤토리 가득 참·중복 수령 복구를 시험한다. |
| 일일 퀘스트 | [DailyQuest_Root](../../Assets/Scripts/DailyQuest/DailyQuest_Root.cs)는 진행·완료·보상을 로컬 `ResultRewardGrantService.TryGrant`로 처리하고 서버에 수령 **횟수만** 별도 기록한다. | 서버가 퀘스트 선택·진행 증거·달성·개별/전체 보상 및 중복 수령을 확정해야 한다. 횟수 API를 보상 검증으로 오인하지 않는다. |
| 프로필·닉네임 | [UserProfileNameEditPopup](../../Assets/Scripts/UI/UserProfile/UserProfileNameEditPopup.cs)에는 로컬 300젬 차감 분기와 기존 원격 `RenameProfile` 분기가 있다. 서버의 기존 명령은 legacy migration 상태와 이전 프로필 구조에 묶여 있다. | 신규 모드는 기존 진행 필드를 보존하고 서버 가격·지갑·프로필·snapshot·요청 원장을 일관되게 갱신해야 한다. 프로필 아이콘·다른 프로필 변경도 별도 목록으로 확인한다. |
| 튜토리얼·보스 | [ServerTutorialProgressStore](../../Assets/Scripts/Tutorial/Persistence/ServerTutorialProgressStore.cs) 경로와 서버 `TutorialGame` API, [BossRankingClient](../../Assets/Scripts/Stage/Boss/BossRankingClient.cs) 및 보스 서버 API가 별도 존재한다. | 일반 경제·스냅샷과 상호작용, 시즌 보상·우편 발송 및 점검 중/취소/재시도 경합을 새 명령 모드에서 검증한다. 보스 점수 입력 검증과 정산 워커는 별도 범위로 점검한다. |

## 우선순위 및 검증 기준

1. 새 계정 명령 모드와 읽기 경계의 수직 단면을 만든다. 기존 개발 계정의 데이터 및 테스트 결제를 건드리지 않고, 프로필이나 잔액의 관련 필드를 빠뜨리지 않으며 원자적 commit과 재생을 시험한다. 신규 계정 기준으로 시작하되 개발 데이터는 운영에 이관하지 않는다는 사용자 결정을 유지한다.
2. 지갑·재화, 상품 지급·사용 및 보상 지급을 먼저 전환한 다음 영웅·룬·스킬·상자·프로필의 기능들을 차례로 연결한다. 상점, 퀘스트·광고·우편과 실제 사용 경로가 빠지지 않도록 버튼과 런타임 메서드를 재조사한다. 서버 API가 이미 있는 출석·전투·단일 우편은 중복 구현보다 통합 검증을 우선한다.
3. 각 거래에 정상·잔액 부족·변조 가격/보상·중복 requestId와 다른 본문·동시 요청·응답 유실·재시작·다른 기기·스냅샷 충돌·계정 전환·오래된 클라이언트·점검 진입을 검증한다. 랜덤 지급과 환불은 지급 원장 및 소비/취소의 순서 역전도 확인한다.
4. 서버 모의 DB/API 테스트, Unity Editor 테스트, 실제 Android/iOS 기기 및 운영 유사 환경의 결과를 따로 기록한다. 현재 테스트 파일이 존재한다는 사실을 새 모드 통과로 취급하지 않는다. 관련 후보: [서버 진행 테스트](../../Infrastructure/tests/test_player_progression.py), [일일 출석 테스트](../../Infrastructure/tests/test_daily_login.py), [우편 테스트](../../Infrastructure/tests/test_mail.py), [명령 동기화 테스트](../../Assets/Tests/Editor/RemoteEconomySyncServiceTests.cs), [snapshot 복구 테스트](../../Assets/Tests/Editor/RemoteSnapshotSaveServiceTests.cs), [전투 진행 테스트](../../Assets/Tests/Editor/PlayerProgressionClientTests.cs).

서버 소유 전환 전체가 끝나기 전에는 live `/save-all`과 빌드 차단을 우회하지 않는다. 최종 사용자 실행 동선과 각 환경의 배포본을 다시 비교해야 한다.

## 모드 전환과 기존 작업의 경쟁: 2026-11-19 모의 DB 조사

현재 `SERVER_AUTHORITATIVE_PREVIEW_V1`은 모의 테스트용 프로토타입이다. 실제 플레이어를 해당 모드로 바꾸는 API나 승인된 전환 절차는 없다. **실제 계정의 mode를 직접 바꾸거나 preview 플래그를 배포하지 않는다.** 아래 재현은 모두 격리된 moto DB에서 테스트 행만 변경했으며 개발·운영 데이터에는 쓰지 않았다.

### 재현한 두 위험

1. **이전 snapshot 요청과 전환의 경쟁.** 수정 전 테스트에서 함수가 이미 읽은 `SERVER_ONLY_V1` state를 보유한 상태로 DB의 실제 state를 preview로 바꾼 상황을 구성했다. 기존 `save_all_snapshot`에 젬을 600→700으로 바꾼 snapshot을 전달하자 요청이 성공하고 DB의 mode는 preview인 채 지갑이 700으로 저장됐다. 함수 진입의 mode 검사는 이전 state를 사용하며, 이후 state를 다시 읽어도 전환 여부를 다시 확인하지 않고 transaction의 state 조건은 version만 확인했기 때문이다. 이후 로컬 수정본은 mode 재조회와 transaction 조건을 추가했으며, 독립 재실행에서 해당 오래된 요청이 `AUTHORITATIVE_SNAPSHOT_WRITE_DISABLED`로 거절되고 600젬이 유지됐다. 트랜잭션 직전 mode 전환도 자동 테스트로 거절됐다. 이는 아직 전환 기능이 없으므로 현재 활성 사용자에게 발생했다는 뜻이 아니다.
2. **탈퇴 예약과 전환의 경쟁.** 정상 게스트 탈퇴를 예약한 뒤 테스트 DB에서 해당 계정의 storageMode만 preview로 강제 변경하고 유예기간 후 기존 scheduled event를 실행했다. 탈퇴 sweep이 preview 계정의 state를 삭제했다. `Withdrawal.purge_step`은 유예 상태·requestId·시각은 검사하지만 경제 mode를 검사하지 않는다. 이미 수락한 탈퇴를 자동 취소하거나 남의 탈퇴 작업을 중단해 문제를 가리면 안 된다.
3. **룬 phantom 삽입.** preview 이름 변경이 룬 목록을 읽은 직후 다른 미차단 writer가 새 `rune#` 행을 삽입하는 경합을 모의했다. 이름 변경 transaction은 커밋돼 300젬이 차감되고 operation이 생성됐지만, 응답을 만드는 후속 검증은 DB의 룬 1개와 snapshot의 0개를 발견해 409를 반환했다. 재시도도 정합성 불일치로 막힌다. 개별 행 조건 검사로는 조회 때 존재하지 않았던 행의 삽입을 차단하지 못하므로 모든 룬 writer의 공통 revision/fence가 전환 전에 필요하다.

### 수정본의 범위와 미해결 범위

- 동일 version의 영웅 내용 불일치는 최신 로컬 코드에서 409로 거절됐다. transaction 직전 동일 version의 resource 값 변경도 독립 모의 경합에서 409로 거절됐고 600젬과 원장 부재가 유지됐다. 최신 preview API 테스트 16개가 모의 DB에서 통과했다. 이는 실제 AWS·실기기 테스트가 아니다.
- 위 stale `/save-all`의 두 창은 각각 mode 재조회와 transaction 조건으로 닫았지만, 그것이 계정 연결, 삭제, 관리자, 다른 명령 또는 예약 worker의 공통 전환 fence까지 완성했다는 뜻은 아니다. 특히 탈퇴 sweep 및 룬 phantom은 여전히 미해결이며 실제 mode 전환 또는 배포를 허용하지 않는다.
- 현재 preview 검증은 룬 개별 행을 조회하고 transaction 조건으로 검사하므로 **75개를 초과하면 거절한다**. 실제 계정의 `MAX_RUNE_COUNT`는 1,000이므로 이 구현은 정상적인 전체 계정 범위를 지원하지 못한다. 활성화 전 모든 룬 writer의 공통 fence와 aggregate revision 계약을 마련해 phantom과 DynamoDB transaction 항목 제한을 함께 해결하고, 75개 이하·초과 및 최대 수량 계정을 검증해야 한다.

### 반드시 확인해야 할 기존 writer·worker

| 경로 | 실제 코드와 확인할 경계 |
|---|---|
| 게임 저장과 기존 명령 | [게임 템플릿](../../Infrastructure/cloudformation/project-s-dev-guest-crud.yml)의 `save_all_snapshot`, `dispatch_economy_command`, 개별 명령, 읽기 중 `ensure_resource_state`·`progression_response` 등. **GET이라도** repair·갱신이 있는 경로는 쓰기로 취급한다. 모든 state·wallet·aggregate·snapshot·rune instance 변경이 같은 세대의 fence를 확인해야 한다. |
| 공통 트랜잭션 래퍼 | [project_s_account_reset.py](../../Infrastructure/boss-season-domain/python/project_s_account_reset.py)의 `GuardedDynamo.transact_write_items`·`GuardedTable._write`는 retired-player, 세션, 탈퇴 guard와 기본 비활성인 경제 fence 주입 경계를 갖는다. 실제 요청은 아직 경제 fence를 설정하지 않으며 요청 경계 초기화도 미연결이다. `PLAYER`가 bind되지 않는 경로와 raw DynamoDB 호출까지 따로 연결해야 한다. |
| 초기화 및 탈퇴 | 같은 파일의 `AccountReset.reset`, `purge_player_rows`, `delete_rows`, `remove_directory` 및 [project_s_account_withdrawal.py](../../Infrastructure/boss-season-domain/python/project_s_account_withdrawal.py)의 `submit`, `sweep`, `purge_step`. `PENDING_DELETION`→`DELETING` 전환과 이후 각 분할 삭제 batch가 경쟁을 안전하게 처리해야 한다. |
| 계정 연결·로그인 | [project_s_apple_auth.py](../../Infrastructure/boss-season-domain/python/project_s_apple_auth.py)의 `ProviderAuth.open_account`, `refresh`, `AppleAuth.link`와 [project_s_google_auth.py](../../Infrastructure/boss-season-domain/python/project_s_google_auth.py)의 `GoogleAuth.link`. 기존 인증 서비스는 raw DynamoDB transaction 경로도 사용하므로 게임 handler에서 mode를 한 번 읽는 것만으로 in-flight 요청을 막을 수 없다. |
| 진행·보스 작업 | [project_s_progression.py](../../Infrastructure/boss-season-domain/python/project_s_progression.py)의 `ensure`, `refresh_content_rights`, `commit`, 전투 정산과 [보스 시즌 도메인](../../Infrastructure/boss-season-domain/python/project_s_boss/settlement.py)의 worker 정산·보상 이관. player state·snapshot·권한·우편 등 실제 수정 대상과 쓰기 조건을 각각 대조한다. |
| 결제와 환불 | [project_s_google_iap.py](../../Infrastructure/boss-season-domain/python/project_s_google_iap.py)의 `commit_google_test_grant`, `commit_google_test_voided_purchase`, 취소 fence와 [project_s_google_void_worker.py](../../Infrastructure/boss-season-domain/python/project_s_google_void_worker.py)의 별도 lease wrapper. 기존 lease·젬 보호 조건은 경제 mode fence가 아니다. Apple 구매 지급 경로도 별도로 포함한다. |
| 관리자 API | [player_mutations.py](../../Infrastructure/admin-api/src/player_mutations.py)의 `PlayerMutationService.adjust` 및 [daily_login.py](../../Infrastructure/admin-api/src/daily_login.py)의 `DailyLoginService.update`는 게임 Lambda와 별개로 transaction을 실행한다. 관리자 보정의 snapshot·aggregate·감사 원장과 모드 변경이 교차할 때도 같은 경계를 지켜야 한다. |

### 실제 전환 전 제안하는 최소 계약

- 플레이어별 **전용 경제 fence 행**에 mode와 단조 증가 epoch를 둔다. 모든 관련 writer가 읽은 epoch와 허용 mode를 같은 DynamoDB transaction의 조건으로 확인한다. 여러 테이블을 한 transaction에 사용하는 경로도 누락하지 않는다. 기존 상태 행을 조건 검사와 갱신 대상으로 동시에 중복 지정하면 DynamoDB가 거절하므로, 전용 fence 행의 조건을 중복하지 않게 설계한다.
- 전환 transaction은 fence를 이전 epoch에서 새 epoch로 변경하면서 state·snapshot·aggregate revision, 계정 매핑, retirement marker 부재 및 탈퇴 상태 `ACTIVE`/미존재를 원자 검증한다. `PENDING_DELETION`·`DELETING`은 기존 탈퇴 절차가 정상 완료되거나 사용자가 기존 방식으로 철회할 때까지 전환을 거절한다. 탈퇴 submit 및 sweep도 같은 fence와 경쟁해야 전환 직후 새 탈퇴가 들어오는 경합을 보호할 수 있다. 이 요구는 향후 지원할 정상 탈퇴 자체를 영구 차단하라는 뜻이 아니다.
- fence를 무시하는 구버전 요청이 남아 있으면 전환 transaction만 새 조건을 추가해도 안전하지 않다. 먼저 게임 API, 관리자 API, 결제·환불 및 예약 worker 등 **모든 writer가 fence를 검사하는 버전**으로 준비하고, 구버전 in-flight 호출·대기 작업·재시도와 Lambda 별칭/동시 실행이 남지 않았음을 확인한 뒤 제한된 계정을 전환한다. 전환 여부가 불확실하면 사용자 데이터와 대기열을 보존하고 처리를 중지한다.
- 개별 `rune#` 행의 query에는 새 행 삽입 phantom이 생길 수 있다. 모든 룬 인스턴스 writer가 공통 rune aggregate revision 또는 전용 fence를 **같은 transaction에서** 갱신·검사하는 계약을 마련하고, 전환 시 해당 revision을 조건 검사한다. 단순 query 결과의 행별 검사만으로 없는 행의 삽입을 막을 수 없다.

### 전환 승인 전 필수 검증

- 기존 쓰기가 전환 직전 fence를 읽고 전환 직후 commit을 시도하는 경합: save-all·룬 insert·보상·결제·환불·관리자 변경 각각이 적용되지 않는지 실제 DynamoDB transaction semantics에 맞춰 확인한다. 반대 순서에서는 기존 쓰기 완료 후 최신 상태로만 전환되어야 한다.
- 탈퇴 challenge/submit과 전환의 양방향 경합, 예정된 sweep 및 이미 `DELETING`인 작업, 중단된 purge 재시도, 계정 연결/세션 갱신의 in-flight 완료를 검증한다. 이미 수락한 삭제 요청이 사라지거나 다른 계정이 지워지면 안 된다.
- 전환의 부분 실패·응답 유실·동일 requestId 재시도·동시 기기, 서버 및 관리자 버전 혼재, 오래된 snapshot과 클라이언트 요청, rune phantom 생성, 사용자별 독립성, 정책/콘텐츠 버전 변경을 검사한다. 개발 IAP의 영구 마커·원장과 다른 계정 데이터를 보존한다.
- 예비 설계·단위 모의 DB 테스트는 실제 AWS 트랜잭션 경합과 운영 복구의 통과가 아니다. fence 구현과 재현 테스트를 완료하기 전까지 preview는 mock-only로 유지한다.
