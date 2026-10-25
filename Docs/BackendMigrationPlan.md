# 게임 저장 데이터 CRUD 분석 및 백엔드 이식 로드맵

> 스토어 출시 관점의 현재 구현 상태와 차단 작업은 `Docs/StoreEconomyReleaseReadiness.md`에 정리한다. 이 문서의 서버 명령 원칙은 유지되지만, 현재 개발 클라이언트는 아직 전체 snapshot 저장을 사용한다.

## 조사 범위와 결론

조사 대상은 Docs 루트의 JSON 저장 파일과 이를 읽고 쓰는 Assets/Scripts 코드다.

- 런타임 플레이어 상태 JSON: box_progress, currency, hero_progress, hero_runes, rune_inventory, skill_progress, stage_progress, user_profile
- Docs/vectorsave는 JSON이 아닌 크기 메모 형식의 텍스트이며, 런타임 코드 참조가 없다.
- 에디터에서는 각 Local*DataStore가 Docs 폴더를 읽고 쓴다. 실제 빌드에서는 같은 파일명이 Application.persistentDataPath 아래에 저장된다. 즉 Docs의 데이터는 현재 에디터용 로컬 세이브 샘플이며, 배포 빌드의 데이터 위치는 별도다.
- DailyDealsStateData는 Docs JSON에 포함되지 않고 PlayerPrefsDailyDealsStateStore로 저장된다. 계정 간 동기화를 원한다면 이것도 함께 백엔드로 옮겨야 한다.

현재 구조는 데이터별 DataStore 인터페이스가 이미 존재하므로 클라우드 저장소로 교체하기 좋은 출발점이다. 반면, 경제 데이터와 보상을 클라이언트가 결정하고 여러 파일에 따로 저장하는 구조는 서비스 환경에서 치팅, 중복 지급, 기기 간 충돌을 만들기 쉽다.

백엔드 전환의 원칙은 다음과 같다.

1. JSON 파일 전체를 서버에 덮어쓰는 일반 저장 API를 만들지 않는다.
2. 재화, 인벤토리, 뽑기, 보상 수령, 구매는 서버 명령으로만 변경한다.
3. 서버가 반환한 확정 상태를 Unity 로컬 캐시에 반영한다.
4. 각 변경 요청에는 재시도 안전성을 위한 requestId를 넣는다.
5. 기존 게스트 플레이어는 내부 playerId를 유지한 채 Google/Apple 계정에 연결한다.

### 신규 서버 게스트 초기값 계약: NewPlayerBaselineV1 / V2

V1은 최초 서버 guest 초기값 계약이며 `Docs/NewPlayerBaselineV1.md`에 보존한다. 현재 신규 Cognito guest가 처음 `/bootstrap`을 호출할 때는 V2 계약을 사용한다. 서버는 로컬 JSON을 읽거나 병합하지 않고 DynamoDB transaction으로 초기 aggregate를 만들며, V2의 리소스 값은 `Docs/NewPlayerBaselineV2.md`에 기록한다. 이미 생성된 V1 플레이어는 자동 변경하지 않는다.

- `hero_shuri`는 기본 보유·선택 영웅이며 레벨 1이다. Inspector의 `selectedHeroIndex`는 신규 계정의 선택 값을 결정하지 않는다.
- 모든 스킬의 최저 레벨은 1이다. 보유 여부만 콘텐츠의 `ownedOnFirstLaunch`를 따른다.
- 재화는 0, stage/rune은 빈 상태다.
- V1 플레이어에는 `newPlayerBaselineVersion: 1`, 현재 신규 플레이어에는 `newPlayerBaselineVersion: 2`를 저장한다. Unity는 새로 만들어진 guest의 bootstrap/economy snapshot이 현재 계약과 다르면 진입을 차단한다.
- 기존 playerId는 자동 보정하지 않는다. 시작 경험을 변경할 때는 V1을 수정하지 않고 새 버전 계약과 명시적 migration 정책을 만든다.

## 현재 로컬 CRUD 흐름

### 시작과 저장의 공통 흐름

현재 시작 흐름은 아래와 같다.

    CurrencyManager.Awake / UserProfileManager.Awake
      -> 각각의 로컬 JSON을 선행 로드

    GameDataSaveManager.Start
      -> PlayerDataCoordinator.LoadAsync(All)
      -> wallet, hero, rune, skill, stage, box, profile 순서로 로드
      -> 성공 이벤트에서 화면만 갱신

PlayerDataCoordinator는 저장 요청을 직렬화하고 기본 3회(0.25초 간격) 재시도한다. GameDataSaveManager.SaveAll은 더 이상 각 Manager나 파일 저장소를 직접 호출하지 않으며, Coordinator에 All 저장을 요청한 뒤 완료 이벤트에서 UI만 갱신한다.

중요한 관찰:

- GameDataSaveManager에는 OnApplicationPause, OnApplicationFocus, OnApplicationQuit 저장 훅이 없다.
- 여러 Manager는 변경 시 dirty 상태만 표시하며, 특정 UI 경로나 SaveAll 호출이 있어야 디스크에 반영된다.
- 따라서 앱 종료, 네트워크 전환, 크래시 시점에 따라 변경 누락 가능성이 있다. 백엔드에서는 성공 응답 후 캐시를 갱신하는 방식으로 이 문제를 제거해야 한다.

### 파일별 데이터와 CRUD

| 로컬 파일 | 데이터 | 읽기/초기화 | 주요 변경 경로 | 삭제 또는 소모 | 백엔드 소유권 |
| --- | --- | --- | --- | --- | --- |
| currency.json | gold, gem, 일반/에픽/던전 키, 에너지, 회복 시각 | CurrencyManager.Awake 및 GameDataSaveManager.LoadAll | 상점, 영웅 구매/강화, 스킬 강화, 룬 판매, 결과 보상, 던전 입장 | TrySpend 계열 | 서버 권위 필수 |
| hero_progress.json | 선택 영웅, 보유 여부, 레벨, 경험치 | HeroProgressManager + HeroProgressService | HeroHomeController의 경험치, 강화, 구매, 장착 | 영웅 잠금은 논리적 삭제 | 서버 권위 권장 |
| rune_inventory.json | 최대 1,000개 룬 인스턴스 슬롯 | RuneManager.LoadInventory | 보상, 테스트 지급, 합성 결과 | 장착, 판매, 합성 재료 소모 | 서버 권위 필수 |
| hero_runes.json | 영웅별 6개 룬 장착 슬롯 | RuneManager.Load | 룬 장착/해제 | 장착 위치 이동 | 서버 권위 필수 |
| skill_progress.json | 스킬 보유, 레벨, 경험치 | SkillProgressManager + SkillProgressService | 결과 보상, 스킬 강화, 테스트 전체 해금 | 강화 시 경험치 소모 | 서버 권위 권장 |
| stage_progress.json | 스테이지 클리어, 상자 해금/수령 | StageProgressManager 지연 로드 | MonsterManager의 클리어 기록, BoxFrame의 상자 수령 | 수령 상태 전환 | 서버 권위 필수 |
| box_progress.json | 상자 레벨, 선택 스킨, 잠금 해제 스킨 | BoxProgressManager + GameDataSaveManager.LoadAll | 골드로 상자 강화, 스킨 해금/선택 | 골드 소비 | 서버 권위 권장 |
| user_profile.json | 로컬 UID, 닉네임, 플레이어 레벨/경험치, 최고 전투력, 프로필 아이콘 | UserProfileManager.Awake 및 GameDataSaveManager.LoadAll | 이름 변경, 경험치, 아이콘 해금/장착 | 없음 | 프로필 일부만 서버 권위 |

### 파일별 코드 진입점

| 파일 | Local 저장소 | 도메인 Manager/Service | 대표 호출부 |
| --- | --- | --- | --- |
| currency.json | Assets/Scripts/Others/LocalCurrencyDataStore.cs | CurrencyManager | ShopManager, ShopBoxManager, ResultRewardGrantService, HeroHomeController, SkillPage |
| hero_progress.json | Assets/Scripts/Hero/UserData/LocalHeroProgressDataStore.cs | HeroProgressManager, HeroProgressService | HeroHomeController |
| rune_inventory.json | Assets/Scripts/Rune/LocalRuneInventoryDataStore.cs | RuneManager | ResultRewardGrantService, RuneInfo_SellModule, RuneFusionPage |
| hero_runes.json | Assets/Scripts/Rune/LocalRuneEquipDataStore.cs | RuneManager | RuneInfo_Inven_EquipModule |
| skill_progress.json | Assets/Scripts/Skill/UserData/LocalSkillProgressDataStore.cs | SkillProgressManager, SkillProgressService | ResultRewardGrantService, SkillPage |
| stage_progress.json | Assets/Scripts/Stage/LocalStageProgressDataStore.cs | StageProgressManager | MonsterManager, BoxFrame |
| box_progress.json | Assets/Scripts/BOx/LocalBoxProgressDataStore.cs | BoxProgressManager | BoxUI, BoxSkinUIController, BoxSkinUnlockService |
| user_profile.json | Assets/Scripts/UI/UserProfile/LocalUserProfileDataStore.cs | UserProfileManager | UserProfileNameEditPopup, ProfileIcon |

## 현재 데이터 스냅샷 점검

현재 Docs 샘플에 대해 확인된 데이터는 다음과 같다.

- 영웅 진행: 8개 영웅, 선택 영웅 1개
- 영웅 룬 장착: 8개 영웅 엔트리, 실제 장착 룬 11개
- 룬 인벤토리: 고정 1,000 슬롯 중 37개 사용
- 룬 인스턴스 ID: 인벤토리 37개와 장착 11개 사이에 중복이 없고, 각 집합 내부 중복도 없음
- 스킬 진행: 10개
- 스테이지 진행: 63개 스테이지 레벨, 보상 상자 189개
- 박스 진행: 스킨 6개
- 프로필: 로컬 생성 UID가 LOCAL- 접두사로 저장됨

룬 데이터에는 세 가지 장착 표현이 공존한다.

1. equippedRunes: ownedRuneId와 runeId를 함께 가진 현재 표현
2. equippedOwnedRuneIds: 호환성용 중복 표현
3. equippedRuneIds: 이전 형식으로 보이며 현재 샘플에서는 비어 있음

백엔드에서는 이 세 표현을 유지하지 말고, 룬 인스턴스의 위치만 한 번 저장해야 한다.

    runeInstanceId
    runeDefinitionId
    location = INVENTORY | EQUIPPED
    equippedHeroId (EQUIPPED일 때만)
    equippedSlotIndex (EQUIPPED일 때만)

## 백엔드 이식 전에 해결해야 할 위험 지점

### P0: 경제/보상 변경이 원자적이지 않음

현재 아래 작업은 하나의 플레이어 행동이 여러 JSON을 변경하지만, 파일별로 각각 저장된다.

- 영웅 구매: gem 차감 + hero.isOwned 변경
- 영웅 강화: gold 차감 + hero 레벨/경험치 변경
- 상자 강화: gold 차감 + box level 변경
- 룬 판매: 룬 삭제 + gold 증가
- 룬 합성: 룬 3개 삭제 + 새 룬 생성
- 일일 특가: 재화 차감 + 보상 지급 + 구매 처리
- 스테이지 보상 상자: claimed 전환 + 보상 지급

백엔드에서는 각각을 하나의 명령과 하나의 DynamoDB 트랜잭션으로 처리해야 한다. 예를 들어 SellRune은 룬 소유권 검증, 인벤토리 삭제, gold 증가, operation 기록을 한 요청 안에서 끝내야 한다.

### P0: 상자 보상 지급 경로를 먼저 교정해야 함

0단계 시작 전 정적 코드 추적에서는 다음 두 흐름에 `ResultRewardGrantService.Grant` 호출이 없었다.

- ShopBoxManager: 결제 후 pendingRewards를 만들고 UI에 표시함
- BoxFrame -> ShopBoxManager.ShowStageRewardBoxRewards: stage_progress의 claimed를 먼저 저장하고 UI에 표시함

`ItemFrameData`와 `ItemReward_Popup`은 표시 전용이다. 따라서 당시에는 일반 상자와 스테이지 보상 상자가 실제 currency, skill_progress, rune_inventory에 지급되는 경로를 찾지 못했다.

0단계 구현에서 두 흐름은 `ResultRewardGrantService.CanGrant` → `TryGrant`로 통합했다. ShopBox는 결제 전 지급 가능 여부를 확인하고, 예외적 지급 실패 시 결제를 환불한다. 스테이지 상자는 claim 전 지급 가능 여부를 확인한 뒤 실제 지급하고 UI를 연다. `Assets/Tests/PlayMode/RewardGrantRoutePlayModeTests.cs`는 일반 상자, 스테이지 상자, 일일 특가의 실제 wallet 반영과 중복 지급 방지를 검증한다.

로컬 파일 저장에서는 완전한 다중 파일 트랜잭션을 만들 수 없으므로, claim 뒤의 예외적 지급 실패를 롤백하는 경로는 아직 없다. `CanGrant` 사전 검증으로 알려진 실패(인벤토리 부족/잘못된 보상)는 claim 전에 막으며, 서버 이행 시에는 아래 명령을 DynamoDB 트랜잭션으로 대체한다.

백엔드 전환 시 이 두 기능은 반드시 아래 단일 서버 명령으로 대체한다.

    OpenLootBox
    ClaimStageReward

서버가 보상 테이블과 난수 또는 확정 보상을 결정하고, 재화/인벤토리/수령 상태를 같은 트랜잭션으로 갱신한 후 결과를 반환해야 한다. UI는 서버 결과를 받은 뒤에만 연출한다.

### P0: 클라이언트 값은 신뢰할 수 없음

현재 JSON은 일반 텍스트이며 persistentDataPath에 저장된다. 값과 스키마를 수정해 gold, gem, ownedRunes, stage claim 상태를 조작할 수 있다.

따라서 서버에는 다음처럼 보내면 안 된다.

    PUT /save
    { gold: 999999, gems: 999999, ... }

대신 의도만 보낸다.

    POST /commands/hero-upgrade
    { heroId: "hero_shuri", requestId: "..." }

서버는 가격, 최대 레벨, 보유 재화, 경험치 조건을 자체 콘텐츠 데이터로 검증한다.

### P1: 시간은 서버 시각으로 계산해야 함

CurrencyManager는 lastUpdatedUnixTime과 기기 시각을 이용해 오프라인 에너지를 회복한다. 기기 시각 변경으로 결과가 달라질 수 있으므로, 서버 권위 전환 후에는 wallet.energyUpdatedAt을 서버 시각으로 저장하고 서버에서 회복량을 계산한다.

### P1: account ID와 LOCAL UID를 분리해야 함

user_profile.json의 uid는 LOCAL- 접두사의 임시 UUID다. 이를 최종 계정 식별자로 사용하지 않는다.

- Cognito 게스트/소셜 인증 ID는 로그인 증명용이다.
- 내부 playerId는 게임 데이터의 영구 소유자 ID다.
- Google/Apple 연동 전후에도 같은 playerId를 유지한다.
- email 주소로 계정을 합치지 않는다.

### P1: 스키마/콘텐츠 버전이 필요함

현재 파일별 schemaVersion은 있으나, 서버 데이터의 개정 번호와 콘텐츠 버전은 없다. 모든 서버 응답에 다음을 넣는다.

    schemaVersion
    stateVersion
    contentVersion
    serverTime

stateVersion은 동시 기기 수정 감지에 사용하고, contentVersion은 가격/보상/밸런스 테이블 변경 추적에 사용한다.

## 권장 AWS 목표 구조

    Unity
      -> Cognito 인증
      -> API Gateway
      -> Lambda 명령 처리
      -> DynamoDB 플레이어 상태 및 operation ledger
      -> CloudWatch 로그/알람

### 인증과 플레이어 생성

1. 최초 실행 시 게스트 인증으로 시작한다.
2. 백엔드는 게스트 인증 주체에 연결된 내부 playerId를 생성한다.
3. Unity는 GET /bootstrap으로 현재 상태를 받는다.
4. 게스트 상태의 생성·조회·갱신·검증이 안정된 뒤에만 사용자가 Google 또는 Apple을 연동한다.
5. 연동 시 인증 주체만 같은 playerId에 연결하고, 로컬 데이터는 한 번만 마이그레이션한다.

### DynamoDB 논리 모델

처음에는 하나의 PlayerState 테이블로 시작해도 좋다. 파티션 키를 playerId로 고정하고, sort key로 데이터 유형을 나눈다. 이 방식은 한 사용자 조회와 개별 엔티티 확장을 모두 지원한다.

| SK 예시 | 내용 |
| --- | --- |
| PROFILE | 이름, 레벨, 최고 전투력, 아이콘 |
| WALLET | gold, gem, keys, energy, energyUpdatedAt |
| HEROES | selectedHeroId와 영웅 진행 맵 |
| SKILLS | 스킬 진행 맵 |
| BOX | 상자 레벨, 선택 스킨, 스킨 해금 |
| RUNE#{runeInstanceId} | 룬 정의 ID와 현재 위치 |
| STAGE#{stageNumber}#{stageLevel} | 클리어 및 보상 상자 상태 |
| DAILY#{yyyyMMdd} | 일일 특가 구매 상태 |
| OP#{requestId} | 멱등성 결과 및 처리 시각 |

룬은 슬롯 1,000개 배열로 저장하지 않는다. 실제 보유 룬만 RUNE 항목으로 저장하고, 인벤토리 정렬 순서는 UI 전용 속성으로 둔다.

### 서버 명령 API

모든 변경 요청은 Authorization, requestId, expectedVersion을 가진다. 서버는 이미 처리한 requestId면 기존 결과를 그대로 반환한다.

| 명령 | 서버가 함께 변경할 데이터 |
| --- | --- |
| ChangeProfileName | PROFILE, WALLET |
| UpgradeHero | HEROES, WALLET |
| PurchaseHero | HEROES, WALLET |
| SelectHero | HEROES |
| UpgradeSkill | SKILLS, WALLET |
| EquipRune / UnequipRune | RUNE 항목의 위치 |
| FuseRunes | 입력 RUNE 3개, 새 RUNE 1개 |
| SellRune | RUNE 삭제, WALLET |
| CompleteStage | STAGE, 필요 시 결과 보상 operation |
| ClaimStageReward | STAGE, WALLET/SKILLS/RUNE |
| UpgradeBox | BOX, WALLET |
| OpenLootBox | WALLET, RUNE/SKILLS 등 지급 결과 |
| BuyDailyDeal | DAILY, WALLET, 지급 결과 |
| StartDungeon | WALLET의 dungeonKey, 실행 토큰 |

특히 OpenLootBox, BuyDailyDeal, ClaimStageReward, SellRune, FuseRunes는 하나의 DynamoDB 트랜잭션으로 처리한다.

## 단계별 이식 방법

### 0단계: 현재 계약을 고정하고 회귀 테스트를 만든다

목표는 JSON 형식 자체를 보존하는 것이 아니라, 현재 게임 규칙을 명확히 만드는 것이다.

- 위 8개 파일의 샘플과 기본값을 테스트 fixture로 보관한다.
- 각 Manager의 정상/실패 규칙을 단위 테스트로 작성한다.
- 아래 행동을 command 단위로 명세화한다: 영웅 구매/강화, 룬 장착/해제/판매/합성, 스테이지 클리어/상자 수령, 상자 강화/개봉, 일일 특가 구매.
- 콘텐츠 가격, 최대 레벨, 보상 테이블이 ScriptableObject에만 있지 않도록 서버에서 읽을 수 있는 버전 관리된 콘텐츠 export를 만든다.
- ShopBox와 스테이지 보상 상자의 실제 지급 누락 여부를 플레이 모드 테스트로 확정하고, 백엔드 전환 전에도 지급 경로를 하나로 통합한다.

완료 기준: 각 명령에 입력, 전제 조건, 변경되는 데이터, 실패 코드, 성공 결과가 문서화되고 테스트된다.

### 1단계: Unity의 저장 경계를 비동기 인터페이스로 정리한다 — 구현됨

기존 Local*DataStore는 유지하되, 서버 구현과 교체 가능한 형태로 정리한다.

- 8개 저장소 인터페이스는 `IAsyncPlayerDataStore<T>`의 `LoadAsync`/`SaveAsync`를 구현한다. `IStageProgressDataStore`에는 비동기 `ExistsAsync`도 포함한다.
- Local 구현은 기존 파일명과 저장 위치를 유지하면서 `Task.FromResult`/`Task.CompletedTask`로 즉시 완료한다. 파일 I/O는 Local*DataStore 내부에만 남는다.
- `PlayerDataCoordinator`가 도메인(Wallet, Heroes, Runes, Skills, Box, Profile, Stages)별 로드·저장, 직렬화, 실패 재시도를 맡는다. UI는 도메인 저장 요청만 한다.
- `GameDataSaveManager`는 Coordinator 완료 이벤트를 구독해 카드, 스킨, 스킬, 프로필 화면을 갱신한다. 데이터 저장, 보상 파생 상태 동기화, 재시도는 Coordinator 계층에 있다.
- `Assets/Tests/Editor/AsyncPlayerDataStoreContractTests.cs`는 8개 Local/Mock 저장소의 동일한 즉시 완료 비동기 round-trip 계약, stage 존재 여부 계약, transient write failure의 Coordinator 재시도를 검증한다.
- 서버 저장소 도입 뒤 JSON은 서버 확정 스냅샷의 표시용 캐시와 최초 게스트 마이그레이션 원본으로만 쓴다. 원본 파일을 일반적인 서버 덮어쓰기 요청의 진실 소스로 사용하지 않는다.

완료 기준: Local 구현과 Mock 구현으로 같은 테스트를 통과하고, UI가 File.WriteAllText를 직접 알지 못한다.

### 2단계: 게스트 로그인과 AWS CRUD 검증을 연결한다

이 단계의 목표는 소셜 로그인 기능이 아니라, 게스트 플레이어 하나가 AWS에서 안정적으로 생성되고 읽히고 변경되는지 검증하는 것이다. Google/Apple IdP 설정과 계정 연동 UI는 이 단계에 넣지 않는다.

- Cognito 게스트 인증(또는 동등한 게스트 토큰 발급)을 붙이고, 인증 주체와 내부 playerId의 매핑을 만드는 Lambda를 구현한다.
- `GET /bootstrap`을 구현하고, 존재하지 않는 플레이어에는 PlayerState와 Wallet/Resource/Hero/Rune/Skill/Stage/Box 기본 aggregate를 하나의 DynamoDB transaction으로 생성한다.
- 새 PlayerState에는 `storageMode: SERVER_ONLY_V1`를 기록한다. 이 상태의 Unity 시작 경로는 기존 기기 JSON을 읽거나 비교하거나 migration하지 않고 서버 snapshot만 사용한다.
- 기존 `storageMode` 없는 테스트 계정만 명시적 1회 migration command 대상이다. 로컬 JSON 전체를 Create/Update 요청으로 보내지 않는다.
- 각 쓰기에는 `requestId`와 `expectedVersion`을 넣고, 상태 변경과 operation ledger 기록을 같은 DynamoDB transaction으로 확정한다.
- 플레이어가 profile을 삭제하는 API는 노출하지 않는다. 계정 삭제와 개발 데이터 초기화는 별도 운영 경로로 다룬다.
- 기능 플래그는 command별 서버 소유권 rollout에만 사용한다. bootstrap은 로컬 cache 비교를 하지 않는다.
- 모든 운영 게임 진입은 Cognito 게스트 handshake와 `/bootstrap` 성공 뒤에만 허용한다. 실패 시 Local JSON cache가 있어도 Main을 열지 않고, 네트워크 확인 및 재시도 UI를 보여 준다.

#### dev 검증 구현 상태 (2026-09-27)

- `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`로 Cognito Identity Pool, DynamoDB, IAM 인증 API Gateway, Lambda를 배포했다. Google/Apple 공급자는 의도적으로 구성하지 않았다.
- Lambda가 게스트 인증 주체를 내부 `playerId`에 매핑한다. 새 playerId는 PlayerState와 6개 경제 aggregate를 조건부 transaction으로 한 번에 만든다. 기본값은 서버 콘텐츠와 서버 정책에서만 만든 값이며 로컬 payload를 import하지 않는다.
- 새 guest bootstrap은 `SERVER_ONLY_V1`과 기본 profile을, 이어지는 `/economy`는 version 1의 Wallet/Resource/Hero/Rune/Skill/Stage/Box 상태를 반환해야 한다. 어느 한 aggregate라도 없으면 Unity startup gate는 fail closed로 Main 진입을 막는다.
- Unity의 `RemotePlayerDataStore`, 환경별 설정 주입, 내부 테스터 feature flag를 추가했다. 자세한 운영 메모는 `Infrastructure/README.md`에 둔다.

#### Unity 내부 테스터 연결 상태 (2026-09-27)

- `RemotePlayerDataStore`가 Cognito Identity Pool의 게스트 ID·임시 자격 증명을 얻고, 장기 AWS 키 없이 API Gateway 요청을 SigV4로 서명한다.
- Build Settings의 첫 `BackendStartup` 씬이 Cognito 게스트 handshake 뒤 `/bootstrap`과 `/economy`를 순서대로 실행하고, 완전한 서버 baseline을 확인한 경우에만 `Main`을 연다. 네트워크·인증·서버 오류는 재시도 UI에 머물며 Local JSON cache를 게임 진입 fallback으로 사용하지 않는다.
- `SERVER_ONLY_V1` playerId는 기존 JSON 파일을 스캔하지 않으며 player JSON cache도 생성·읽기·쓰지 않는다. bootstrap `/economy` snapshot은 실행 중인 Manager에만 투영한다. 기존 iOS 설치의 JSON은 legacy migration 계정 경로에만 남고, 새 server-only guest와 교차하지 않는다.
- 기존 `storageMode` 없는 내부 테스트 계정은 자동 reconciliation 없이 명시적 legacy migration 경계에 남긴다. 새 guest의 서버 baseline을 과거 기기 데이터로 덮어쓰는 경로는 없다.

#### Legacy UserProfile 명시적 migration · command 기반 (기존 계정 호환 경로)

- CloudFormation source는 `/profile` DELETE를 제거하고 `POST /profile/migrations/legacy-v1`, `PUT /profile`, `GET /profile`로 정리했다.
- migration은 `userName`, `equippedProfileIconId`만 받아 `profileMigrationVersion: legacy-user-profile-v1`을 한 번 기록한다. level, exp, combat power, unlocked icon 목록과 나머지 7개 JSON은 올리지 않는다.
- `requestId`별 operation ledger를 PlayerState와 같은 DynamoDB 테이블에 30일 TTL로 기록한다. 상태 update와 ledger insert는 `TransactWriteItems` 하나로 처리한다.
- Unity `RemoteUserProfileSyncService`는 기존 계정의 명시적 migration, 서버 projection 반영, PlayerPrefs outbox 기반 동일 requestId 재시도를 구현했다. `SERVER_ONLY_V1` 계정에서는 이 서비스가 실행되지 않으며 startup `/economy` snapshot의 profile만 적용한다.
- 현재 닉네임 변경에는 local gem 차감이 남아 있으므로 이 write-through는 내부 테스터 전용 flag다. Wallet 서버 전환 후 `RenameProfile + gem 차감`을 한 transaction으로 만들기 전에는 운영 빌드에 켜지 않는다.
- 이 migration 경로의 과거 dev 검증 기록은 기존 계정 호환성만 뜻한다. 신규 guest onboarding의 기준은 version 1 서버 baseline이며, profile migration payload는 `alreadyMigrated` no-op으로 끝나 기존 로컬 이름을 import하지 않는다.

완료 기준: 게스트 최초 실행에서 playerId와 전체 서버 baseline이 한 번만 생성되고, 앱 재실행 시 같은 서버 상태를 읽으며, 운영 빌드는 성공적인 handshake 없이는 Main을 열지 않는다. 신규 playerId가 기존 기기 Local JSON을 읽거나 migration하지 않는 것이 검증된다. 게스트 앱 삭제/재설치는 새 게스트로 취급하며, 데이터 복구 요구는 아직 두지 않는다.

### 3단계: 게스트 계정에 Google/Apple 연동을 붙인다

2단계의 게스트 CRUD와 bootstrap이 안정된 뒤에만 진행한다.

- Google 및 Apple 인증 제공자를 설정하고, 사용자가 명시적으로 연동을 요청하는 UI를 추가한다.
- 이미 존재하는 게스트 playerId에 소셜 인증 주체를 연결한다. 연동 때문에 새 PlayerState를 만들지 않는다.
- 새 기기에서 같은 Google/Apple 계정으로 로그인했을 때 기존 playerId와 서버 snapshot을 받는지 확인한다.
- 이메일 주소만으로 계정을 병합하지 않고, 충돌·중복 연동·연동 해제 정책을 명세화한다.

완료 기준: 게스트 상태를 가진 계정이 Google/Apple 연동 후에도 같은 playerId를 유지하고, 새 기기 로그인에서 동일 서버 상태를 복구하며, 중복 PlayerState나 자동 병합이 발생하지 않는다.

### 4단계: 위험이 낮은 상태부터 클라우드 명령으로 옮긴다

먼저 아래처럼 금전적 가치가 낮고 충돌 영향이 작은 변경부터 적용한다.

- 프로필 이름과 아이콘 장착. 단, 이름 변경 비용이 있다면 wallet 차감과 하나의 서버 command로 합친다.
- 선택 영웅과 상자 스킨 선택
- 영웅/스킬/상자 진행의 읽기 및 동기화

각 서버 성공 응답은 변경된 entity 또는 최신 snapshot과 stateVersion을 반환한다. Unity는 서버 응답으로만 화면 상태를 확정한다.

완료 기준: 두 기기에서 같은 계정으로 로그인했을 때 마지막 서버 확정 상태가 일관되게 보인다.

#### Wallet/Rune/Hero 공통 Command 기반 · dev 배포 및 Unity 실제 검증 완료 (2026-09-27)

- `GET /economy`, `POST /commands`를 CloudFormation source에 추가했다. 각 변경은 aggregate별 optimistic version(`Profile`, `Wallet`, `Resource`, `Heroes`, `Runes`)과 30일 TTL operation ledger를 사용한다.
- Unity에는 `RemoteEconomySyncService`와 PlayerPrefs outbox를 추가했다. 명령을 먼저 outbox에 저장하고, 동일 `requestId` 재시도 후 서버의 authoritative patch를 live Manager에 직접 반영한다. legacy migration 계정만 필요하면 별도 local cache를 갱신하며, `SERVER_ONLY_V1`은 player JSON을 쓰지 않는다. 성공 직후 전체 snapshot을 다시 읽지 않는다.
- 최초 전환은 자동 전체 save가 아니다. `gold/gem`은 `MigrateLegacyWalletV1`, `hero_progress.json`은 `MigrateLegacyHeroProgressV1`, 실제 rune instance는 Begin → 25개 단위 Upload → Finalize의 명시적 1회 migration으로 이식한다. `normalKey`, `epicKey`, `dungeonKey`, energy는 `SERVER_ONLY_V1`에서 `RESOURCE_STATE` 서버 기본값으로 시작하며, 이전 기기 `currency.json` 값을 가져오지 않는다.
- `Docs/BackendContent/content.v1.json`에서 export한 버전·가격·최대 레벨·강화 비용을 Lambda catalog와 비교한다. `PurchaseHero`, `UpgradeHero`, `SelectHero`는 Hero aggregate와 필요한 Wallet aggregate를 하나의 DynamoDB transaction으로 갱신한다.
- `RenameProfile`은 profile 변경과 gem 300 차감을, `SellRune`은 inventory 검증·rune 삭제·gold 지급을, `EquipRune`/`UnequipRune`은 rune 위치·equipment slot 변경을 각각 하나의 DynamoDB transaction으로 처리한다.
- 룬 장착 슬롯의 영웅 보유/레벨 판정은 migration payload가 아니라 서버 `HERO_STATE`를 읽는다. 영웅 강화 성공 후 이후 룬 장착 검증은 즉시 새 서버 레벨을 사용한다.
- Unity UI의 이름 변경, 룬 판매·장착·해제, 영웅 구매·강화·선택은 feature flag가 켜진 내부 테스터에서만 command를 호출하며, 성공 전에는 로컬 값을 바꾸지 않는다. 현재 `enableWalletAndRuneRemoteOwnershipForInternalTesters`와 `enableHeroProgressRemoteOwnershipForInternalTesters`는 모두 기본 `false`다.
- Hero EXP 지급은 아직 별도 서버 명령이 없다. 원격 Hero flag가 켜진 경우 클라이언트가 EXP를 직접 확정하지 않으며, 향후 stage/reward command 또는 전용 grant command에 포함한다.
- Unity 실제 검증 메뉴는 현재 로그인한 설치의 guest identity나 Local JSON cache를 건드리지 않고, 매번 새 Cognito guest를 만든다. 실제 C# Cognito 자격 증명·SigV4·DTO·outbox 경로로 Wallet → Hero → Rune migration, 영웅 구매·강화·선택을 검증하며 첫/마지막 로그인 플랫폼(`macOS`/`iOS`/`Android`)도 bootstrap에 기록한다.

현재 구현의 테스트 범위는 Unity EditMode, Lambda inline source 문법 검사, 분리 Cognito guest를 이용한 실제 dev API 재전송·409 충돌 검증이다.

### 5단계: 경제와 보상을 서버 권위로 전환한다

이 단계부터는 클라이언트가 gold, gem, key, 룬 인스턴스, 수령 여부를 직접 확정하지 않는다.

#### Skill/Stage 서버 소유권 · dev 검증 완료 (2026-09-27)

- 콘텐츠 export는 실험용 `StageSpawnProfile*`를 제외하고 실제 Stage1~5 및 DailyDungeon 디렉터리만 포함한다. export 시 stage ID와 reward-box ID의 중복을 실패로 처리하며, 각 stage의 일반/퍼펙트/포기 결과 보상도 함께 기록한다.
- 전체 `contentVersion`과 별도로 `heroContentVersion`, `skillContentVersion`, `stageContentVersion`을 발급한다. 한 도메인의 콘텐츠 변경이 다른 도메인 command를 불필요하게 막지 않는다.
- `SkillProgress`는 `MigrateLegacySkillsV1`으로 한 번만 import한다. `StageProgress`는 그 성공 뒤 `MigrateLegacyStageProgressV1`으로 state만 import하며, 과거 보상은 재지급하지 않는다.
- `StartStageRun`은 서버 content의 stage ID·선행 stage·기록 가능 여부를 검증하고, opaque `runId`, 서버 시작/최소 완료/만료 시각을 발급한다. `CompleteStage`는 그 `runId`만 받으며 server time과 wallet/resource/skill/stage/box revision을 확인한 뒤 clear, 상자 해금, 결과 보상과 StageClear 스킨 해금을 하나의 transaction으로 확정한다.
- `ClaimStageReward`는 `WALLET`, `RESOURCE_STATE`, `SKILLS`, `STAGES`의 revision을 함께 확인한다. 내부 `RewardGrant`가 Gold/Gem, key/Energe, SkillPiece를 해당 aggregate에 같은 transaction으로 지급하고 claimed 상태를 기록한다. 1-1 세 번째 상자의 `skill_0_piece`도 로컬 지급 경로를 거치지 않는다.
- Unity는 내부 테스터 stage flag가 켜진 경우에만 `GameStartSetupManager → StartStageRun`, `MonsterManager → CompleteStage`, `BoxFrame → ClaimStageReward` 순서로 호출한다. 포기/홈 복귀는 `AbandonStageRun`으로 active run을 명시적으로 종료한다. 서버 성공 전에는 로컬 clear/claimed/재화 지급을 수행하지 않고, 서버 authoritative patch만 기존 JSON cache에 반영한다. 기본 flag는 계속 `false`다.
- 실제 dev 검증은 새 Cognito guest에서 Skill/Stage migration 및 replay, run 발급, 최소 시간 전 `STAGE_RUN_TOO_SHORT`, 강제 시간이 지난 isolated run의 완료/replay, Gold+SkillPiece 상자 수령/replay, 동시 상자 수령의 한쪽만 성공하는 `409 STATE_REVISION_CONFLICT`까지 통과했다. Unity Editor의 별도 guest validation도 실제 Cognito·SigV4·DTO·outbox 경로로 Skill/Stage migration, run 발급, 최소 시간 거절을 통과했다.

#### Command response patch · 동기화 비용 경계

- `POST /commands` 성공 응답은 전체 `/economy`가 아니라 transaction이 확정한 aggregate patch다. `includesWallet` 등 aggregate presence flag, 룬 instance upsert/removal delta, stage run의 `includesActiveStageRun` flag로 전달해 생략·`null` 삭제를 Unity `JsonUtility`에서 안전하게 구분한다. `JsonUtility`가 `null` stage run을 빈 object로 만들더라도, flag가 있는 빈 `runId`를 명시적 clear로 정규화한다.
- Unity는 성공 직후 자동 `GET /economy`을 하지 않는다. full sync는 앱 재실행/초기화, foreground 복귀, `STATE_REVISION_CONFLICT`, persisted outbox 복구 직전에만 실행한다. 일반적인 입력·규칙 실패는 cache를 유지한다.
- `AbandonStageRun`은 stage revision과 run ID를 조건으로 active run을 삭제하고 operation ledger에 결과를 기록한다. 현재 포기 보상은 비어 있으며, 이후 보상을 열기 전에는 지급을 이 command의 server transaction에 포함해야 한다.
- Lambda는 CloudWatch Embedded Metric Format으로 `ProjectS/GuestEconomy`의 API call, full sync, command, replay, retry, failure를 기록한다. 요청과 무관한 0값 metric은 발행하지 않고 API 계열은 route/method/status, command 계열은 command/status dimension을 사용해 CloudWatch metric series 비용을 억제한다. `clientAttempt`는 observability 전용이며 보상·검증 입력이 아니다.
- 현재 전투 결과(특히 `healthPermille`)는 아직 클라이언트가 보고한다. run ID·서버 시간·중복 방지는 직접 호출과 반복 지급을 막는 내부 테스터 경계일 뿐이다. 정식 anti-cheat는 서버 전투 판정 또는 플랫폼/게임플레이 attestation이 추가로 필요하다.

#### Box 강화·스킨 선택 서버 소유권

- `BOX_STATE`는 Box level, 선택 스킨, 모든 스킨의 서버 확정 unlock flag를 가진 별도 optimistic-concurrency aggregate다. 신규 `SERVER_ONLY_V1` baseline은 level 1과 기본 스킨 `4000`만 해금한다.
- `UpgradeBox`는 `expectedWalletVersion`과 `expectedBoxVersion`을 함께 검증하고 server `boxContentVersion`의 비용표만 사용해 gold 차감·level 증가·BoxLevel 스킨 해금을 하나의 DynamoDB transaction으로 확정한다.
- `SelectBoxSkin`은 `expectedBoxVersion`만 검증하고 서버가 해금된 스킨인지 판정한다. 성공 응답은 `includesBox` authoritative patch뿐이므로 Wallet/Stage full sync를 추가로 만들지 않는다.
- `CompleteStage`는 `BOX_STATE`도 같은 transaction에서 갱신해 StageClear 스킨 unlock을 확정한다. 기존 서버 계정에 Box row가 없으면 첫 server read에서 서버 default를 조건부 생성하고, 이미 clear한 스테이지 조건은 server Stage state로 다시 계산한다. 이 과정에서 `box_progress.json`은 읽지 않는다.
- Unity `BoxUI`와 `BoxSkinUIController`는 server ownership가 켜진 계정에서 로컬 gold 차감·level/skin mutation·JSON save를 하지 않고 command 성공 patch를 `BoxProgressManager`에 투영한다.

#### Resource state · 공통 RewardGrant

- `RESOURCE_STATE`는 normal/epic/dungeon key와 energy의 별도 optimistic-concurrency aggregate다. 서버는 현재 시각에 따라 energy를 materialize하고 `serverNow`, `nextEnergyRecoveryAt`, `maxEnergy`, `energyRecoverySeconds`를 snapshot/patch로 반환한다.
- `SERVER_ONLY_V1`은 local key/energy를 읽거나 저장하지 않는다. UI의 countdown은 표시 전용이며 실제 energy 증가는 다음 서버 snapshot 또는 command patch에서만 확정된다.
- `RewardGrant`는 public API가 아닌 Lambda 내부 helper다. 검증된 `CompleteStage`와 `ClaimStageReward`만 현재 호출하며, 향후 Shop/Daily command도 같은 helper를 재사용한다. 클라이언트는 임의 보상 ID나 수량을 직접 요청할 수 없다.
- Rune처럼 instance 생성 또는 mailbox가 필요한 보상 타입은 helper가 transaction 전에 `REWARD_TYPE_NOT_SUPPORTED`로 거절하므로, claimed/clear만 남고 보상이 누락되는 partial commit을 만들지 않는다.

- 재화 소비/지급을 명령 API로 전환한다.
- 룬 인벤토리와 장착 상태를 서버에서 검증한다.
- 뽑기 난수와 결과를 서버가 생성한다.
- 스테이지 보상 상자는 서버가 claimed 여부를 검증하고 같은 트랜잭션으로 지급한다.
- 일일 특가 상태를 PlayerPrefs에서 DAILY 항목으로 이전한다.
- 에너지 회복과 일일 리셋은 서버 시각을 사용한다.

완료 기준: 요청 재전송, 앱 강제 종료, 두 기기 동시 조작에서도 재화 중복/손실이 발생하지 않는다.

### 6단계: 기존 로컬 세이브 마이그레이션과 점진 롤아웃을 진행한다

아직 출시 전이라면 로컬 Docs 샘플은 개발 데이터로만 취급하고 서버 기본 상태로 새로 시작하는 편이 가장 안전하다.

이미 외부 사용자에게 배포했다면 다음과 같이 한 번만 마이그레이션한다.

1. 로컬 파일을 읽는다.
2. 클라이언트에서 기본 형식 검증을 한다.
3. 서버가 소유권, 범위, 콘텐츠 ID를 재검증한다.
4. migrationId가 처음일 때만 서버 상태를 만든다.
5. 성공 시 원본 JSON을 보존하고, 이후 서버 snapshot만 사용한다.

로컬 값은 조작 가능하므로, 라이브 서비스라면 currency, gem, 룬과 같은 고가치 자산의 최초 업로드 상한 또는 운영 검토 규칙을 둔다.

완료 기준: 기능 플래그로 계정 단위 rollout, 오류율/중복 처리/복구 실패 모니터링, 즉시 로컬 모드로 되돌릴 kill switch가 준비된다.

## 검증 시나리오

- 게스트 최초 실행 후 데이터 생성
- 게스트 상태의 bootstrap 조회, 저위험 상태 CRUD, requestId 재전송
- 게스트 앱 재실행 후 같은 playerId와 마지막 서버 snapshot 조회
- 게스트 데이터가 있는 상태에서 Google/Apple 연동
- 다른 기기에서 같은 Google/Apple 계정으로 로그인
- 두 기기에서 같은 룬을 동시에 판매/장착
- 상자 보상을 두 번 누르거나 앱을 강제 종료한 뒤 재접속
- 뽑기 결제 직후 앱 강제 종료
- 기기 시각을 앞으로/뒤로 변경한 에너지 회복
- 이전 schemaVersion의 로컬 JSON 마이그레이션
- 콘텐츠 ID가 사라진 룬/영웅/스킬을 포함한 오래된 세이브 복구

## 다음 구현 우선순위

1. Skill 강화와 Hero EXP grant를 서버 command로 옮기고, 결과 보상 content가 추가 타입(Rune 등)을 포함할 때 mailer/instance grant transaction을 설계한다.
2. 상점 뽑기·일일 특가를 서버 권위 command로 옮긴다.
3. Skill/Stage flag는 별도 격리 내부 테스터에서 실제 플레이 UI로 검증한 뒤 계정 단위 rollout으로만 연다.
4. 게스트 CRUD와 command ledger가 안정된 뒤 게스트 -> Google/Apple 계정 연동을 구현한다.
