# 플레이어 상태 변경 명령 계약 v0

이 문서는 현재 Unity 구현의 규칙을 백엔드 명령으로 옮기기 위한 기준선이다. JSON 파일 형식은 클라이언트 캐시 구현일 뿐이고, 이 문서의 명령·전제 조건·결과가 서비스 계약이다.

## 공통 요청과 응답

모든 변경 요청은 아래 필드를 가진다.

```json
{
  "requestId": "uuid-v4",
  "expectedVersion": 42,
  "contentVersion": "sha256:...",
  "command": "PurchaseHero",
  "payload": {}
}
```

- `requestId`는 클라이언트가 재시도해도 바꾸지 않는다. 서버는 같은 플레이어의 같은 requestId에 대해 최초 성공 또는 실패 결과를 재반환한다.
- `expectedVersion`은 마지막으로 서버에서 받은 플레이어 상태 개정 번호다. 현재 배포 대상인 Profile 명령에서는 필수이며, 이후 경제 명령도 필수로 통일한다.
- `contentVersion`은 요청을 해석한 가격·보상 테이블 버전이다. 서버가 현재 지원하지 않으면 재동기화를 요구한다.
- 클라이언트는 재화 잔액, 가격, 보상 결과, 최대 레벨을 권위 값으로 보내지 않는다.

성공 응답은 적어도 다음을 반환한다.

```json
{
  "requestId": "uuid-v4",
  "stateVersion": 43,
  "contentVersion": "sha256:...",
  "serverTime": "2026-09-26T12:00:00Z",
  "changes": [],
  "grantedRewards": []
}
```

`changes`에는 변경된 wallet, hero, rune, stage, box, daily-deal 상태만 넣는다. Unity는 이 응답으로 로컬 캐시와 UI를 확정한다.

## 현재 구현된 Profile 명령

현재 dev 백엔드는 이 문서의 공통 규칙을 Profile 한 조각에 먼저 적용한다. API는 `stateVersion` 대신 현재 PlayerState의 `version` 필드를 반환하지만, 둘은 같은 optimistic concurrency 개정 번호다.

### MigrateLegacyUserProfileV1

`POST /profile/migrations/legacy-v1`

```json
{
  "requestId": "uuid-v4",
  "expectedVersion": 1,
  "profile": {
    "displayName": "Player",
    "equippedProfileIconId": "0"
  }
}
```

- 로컬 `user_profile.json` 전체가 아니라 displayName과 장착 아이콘만 받는다.
- 서버 profile이 비어 있고 `profileMigrationVersion`이 없을 때만 원자적으로 적용한다.
- 성공하면 state version을 증가시키고 `profileMigrationVersion: "legacy-user-profile-v1"`를 기록한다.
- 같은 requestId의 재시도는 같은 state와 `replayed: true`를 반환한다.
- 응답을 잃은 뒤 새 requestId를 보낸 경우에도 migration marker가 있으면 `migrationStatus: "alreadyMigrated"`로 종료한다.
- 이미 채워진 구형 server profile은 `SERVER_PROFILE_ALREADY_INITIALIZED`로 거절한다. 로컬 cache가 서버 상태를 덮어쓰지 않는다.

### SetUserProfile

`PUT /profile`

```json
{
  "requestId": "uuid-v4",
  "expectedVersion": 2,
  "profile": {
    "displayName": "Player Renamed",
    "equippedProfileIconId": "5"
  }
}
```

- `legacy-user-profile-v1` migration marker가 있는 상태에서만 허용한다.
- `expectedVersion`이 현재 version과 다르면 `STATE_REVISION_CONFLICT`다.
- DynamoDB transaction 하나가 Profile 갱신과 operation ledger 결과 저장을 함께 처리한다.
- Wallet migration 전의 profile-only internal dev validation route다. wallet migration marker가 생긴 계정에서는 `PROFILE_RENAME_COMMAND_REQUIRED`로 거절해 gem을 우회한 닉네임 변경을 막고, `RenameProfile + gem 차감`만 허용한다.

## Wallet/Rune 공통 명령 경계 — dev 구현, 배포 전

이 경계는 `PUT /profile`을 확장하지 않는다. profile, wallet, rune aggregate를 무분별한 스냅샷 PUT으로 덮어쓰지 않기 위해 아래 두 route를 사용한다.

```text
GET  /economy
POST /commands
```

`GET /economy`는 profile projection, `WALLET`, `RUNE_STATE`, 실제 `RUNE#{ownedRuneId}`만 돌려준다. `POST /commands`의 공통 envelope는 다음과 같다.

```json
{
  "requestId": "uuid-v4",
  "command": "SellRune",
  "expectedProfileVersion": 0,
  "expectedWalletVersion": 4,
  "expectedRuneVersion": 9,
  "payload": {
    "ownedRuneId": "b8bb..."
  }
}
```

- 명령에 관여하지 않는 aggregate의 expected version은 `0`이다. 예를 들어 `EquipRune`은 Rune version만, `RenameProfile`은 Profile과 Wallet version을 검사한다.
- 클라이언트는 명령을 PlayerPrefs outbox에 먼저 기록한다. 응답을 잃으면 같은 `requestId`로 재전송하고, 서버 operation ledger는 최초 결과를 `replayed: true`로 반환한다.
- 성공 또는 확정 실패 뒤에는 `GET /economy`으로 재조회한 서버 스냅샷만 로컬 JSON cache에 반영한다. UI는 로컬 Rune/Gold/Gem을 먼저 변경하지 않는다.
- `RUNE_STATE.version`은 룬 위치 변경의 낙관적 동시성 경계다. 룬 개별 레코드 조건과 함께 쓰므로 두 기기가 같은 룬을 조작하면 한 쪽만 확정된다.

### MigrateLegacyWalletV1

`POST /commands`, `command: "MigrateLegacyWalletV1"`

```json
{
  "expectedWalletVersion": 0,
  "payload": { "gold": 1200, "gem": 500 }
}
```

- `currency.json` 전체가 아니라 현 스프린트에서 서버 소유로 넘기는 `gold`, `gem`만 한 번 가져온다. key/energy는 아직 로컬 소유다.
- 서버는 없는 `WALLET`만 조건부 생성하고 `migrationVersion: legacy-wallet-v1`을 기록한다. dev 보호 상한은 gold/gem 각각 1,000,000이다.
- 서버에 다른 wallet migration marker가 있으면 자동 덮어쓰지 않는다.

### Begin / Upload / Finalize Legacy Runes V1

룬 migration은 DynamoDB 한 transaction 한도를 넘지 않도록 세 명령으로 나뉜다.

1. `BeginLegacyRunesMigrationV1`: 총 인스턴스 수, source fingerprint, hero eligibility snapshot을 기록한다.
2. `UploadLegacyRunesBatchV1`: 최대 25개 인스턴스를 `RUNE#{ownedRuneId}`로 넣고 inventory count·장착 슬롯을 함께 갱신한다.
3. `FinalizeLegacyRunesMigrationV1`: expected count와 uploaded count가 일치할 때만 `legacy-runes-v1 / COMPLETE`로 전환한다.

- 인벤토리의 1,000-slot JSON 배열은 서버로 옮기지 않는다. 실제 rune instance만 저장한다.
- source fingerprint가 다른 중단 migration은 자동 재개하지 않는다. 서로 다른 로컬 cache가 서버 데이터를 덮는 것을 막기 위한 fail-closed 정책이다.
- 서버는 현재 24개 RuneData ID와 판매가를 서버 catalog에서 검증한다. 현재 모든 항목의 sellPrice는 100이며, 정식 콘텐츠 export 배포 전의 dev catalog다.
- 장착 슬롯 해금은 migration 시점 hero ownership/level snapshot으로 검사한다. HeroProgress가 아직 서버 권위가 아니므로 이는 내부 테스터 검증 한정이며, 정식 출시 전에 Hero aggregate로 교체해야 한다.

### RenameProfile

`POST /commands`, `command: "RenameProfile"`

```json
{
  "expectedProfileVersion": 2,
  "expectedWalletVersion": 1,
  "payload": { "displayName": "New Name" }
}
```

- profile migration과 wallet migration이 끝난 상태에서만 실행한다.
- 서버가 300 gem 비용을 가진다. 클라이언트는 비용이나 결과 gem을 보내지 않는다.
- PlayerState profile update, `WALLET.gem -= 300`, operation ledger insert는 하나의 DynamoDB transaction이다.

### SellRune

`POST /commands`, `command: "SellRune"`

- 서버가 인스턴스 소유 및 `INVENTORY` 위치를 확인한 뒤 rune item 삭제, inventory count 갱신, catalog sellPrice만큼 `WALLET.gold` 지급, operation ledger 기록을 같은 transaction으로 처리한다.
- 장착된 룬, 없는 룬, stale `expectedRuneVersion`은 각각 `CONFLICT`, `NOT_OWNED`, `STATE_REVISION_CONFLICT`로 실패한다.

### EquipRune / UnequipRune

- `EquipRune`은 inventory rune 하나를 대상 hero/slot으로 옮기며, 기존 슬롯 룬이 있으면 inventory로 돌려보낸다. 두 rune item과 RUNE_STATE equipment/index가 같은 transaction에서 변경된다.
- `UnequipRune`은 장착 상태와 slot을 검증한 뒤 inventory로 되돌린다.
- 서버가 inventory stack(서로 다른 runeDefinitionId 최대 100), slot 범위 0~5, slot unlock, 보유 여부를 검사한다.

## 공통 실패 코드

| 코드 | 의미 | 클라이언트 처리 |
| --- | --- | --- |
| `INVALID_ARGUMENT` | 빈 ID, 범위 밖 슬롯, 중복 재료 등 잘못된 요청 | 입력을 다시 만들고 재전송하지 않음 |
| `CONTENT_NOT_FOUND` | 콘텐츠 ID 또는 보상 정의가 없음 | 콘텐츠/상태 재동기화 및 오류 보고 |
| `CONTENT_VERSION_MISMATCH` | 요청 콘텐츠 버전이 더 이상 지원되지 않음 | bootstrap 후 최신 UI로 재시도 |
| `STATE_REVISION_CONFLICT` | 다른 기기 또는 앞선 요청이 상태를 바꿈 | bootstrap 후 사용자 의도를 다시 확인 |
| `INSUFFICIENT_CURRENCY` | gold, gem, key가 부족함 | 부족 안내 |
| `NOT_OWNED` | 소유하지 않은 영웅/룬을 사용함 | UI 갱신 |
| `ALREADY_OWNED` | 이미 구매한 영웅을 다시 구매함 | UI 갱신 |
| `ALREADY_CLAIMED` | 이미 수령한 상자/일일 특가를 다시 요청함 | 성공 결과를 재사용하거나 UI 갱신 |
| `LOCKED` | 잠긴 스테이지/보상 상자/룬 슬롯 | 잠금 조건 안내 |
| `MAX_LEVEL` | 강화 최대 레벨에 도달함 | UI 갱신 |
| `INSUFFICIENT_EXP` | 강화에 필요한 경험치가 부족함 | UI 갱신 |
| `INVENTORY_FULL` | 룬 보관 한도 또는 메일함 한도 초과 | 수령을 확정하지 않고 공간 확보 안내 |
| `CONFLICT` | 룬이 다른 장착 위치에 있거나 상태가 달라짐 | 최신 상태로 갱신 |
| `RETRY_LATER` | 일시적 저장/네트워크 실패 | 동일 requestId로 재시도 |
| `PROFILE_MIGRATION_REQUIRED` | Profile write 전에 명시적 migration이 끝나지 않음 | migration 결과를 다시 읽음 |
| `SERVER_PROFILE_ALREADY_INITIALIZED` | marker 없는 기존 server profile과 로컬 cache가 충돌함 | 자동 덮어쓰기 금지, 운영/개발자 확인 |
| `REQUEST_ID_REUSED` | 서로 다른 명령에 같은 requestId를 사용함 | 새 명령에는 새 requestId 사용 |

## 명령별 계약

### PurchaseHero

```json
{ "heroId": "hero_shuri" }
```

- 현재 규칙: 미보유 영웅만 구매할 수 있고 `HeroData.price`만큼 gem을 소비한 뒤 `hero_progress.isOwned`를 true로 바꾼다.
- 서버 검증: heroId 존재, 미보유, gem 잔액, 콘텐츠 가격 유효성.
- 원자 변경: `WALLET.gem -= price`, `HEROES[heroId].isOwned = true`.
- 성공 결과: 갱신된 gem 및 해당 hero 진행 상태.
- 실패: `CONTENT_NOT_FOUND`, `ALREADY_OWNED`, `INSUFFICIENT_CURRENCY`.

### UpgradeHero

```json
{ "heroId": "hero_shuri" }
```

- 현재 규칙: 영웅의 현재 레벨 `L`에서 필요 exp는 `L * expPerLevel`, gold 비용은 등급별 `base + increase * (L - 1)`이다. 기본 UI 값은 max level 10, expPerLevel 100이다.
- 서버 검증: heroId 존재, 보유 여부, 현재 레벨 < 최대 레벨, exp 충족, gold 충족.
- 원자 변경: `WALLET.gold -= cost`, `HEROES[heroId].level += 1`, `HEROES[heroId].exp -= requiredExp`.
- 성공 결과: 갱신된 gold 및 hero 진행 상태.
- 실패: `NOT_OWNED`, `MAX_LEVEL`, `INSUFFICIENT_EXP`, `INSUFFICIENT_CURRENCY`.

### EquipRune

```json
{ "runeInstanceId": "uuid", "heroId": "hero_shuri", "slotIndex": 0 }
```

- 현재 규칙: 슬롯은 0~5이며 0~2는 항상 열려 있고, 3/4/5는 각각 영웅 레벨 5/10/15에서 열린다. 대상 룬은 인벤토리에 있어야 한다. 대상 슬롯에 룬이 있으면 기존 룬은 인벤토리로 되돌린다.
- 서버 검증: 룬 소유 및 위치, 영웅 소유, 슬롯 범위/해금, 되돌릴 룬을 수용할 인벤토리 공간.
- 원자 변경: 대상 룬 `location=EQUIPPED`, 기존 슬롯 룬이 있으면 `location=INVENTORY`.
- 성공 결과: 영향을 받은 룬 인스턴스와 hero 장착 슬롯.
- 실패: `NOT_OWNED`, `LOCKED`, `INVENTORY_FULL`, `CONFLICT`.

### UnequipRune

```json
{ "heroId": "hero_shuri", "slotIndex": 0 }
```

- 현재 규칙: 해당 슬롯에 장착 룬이 있어야 하며 인벤토리로 복귀시킨다.
- 서버 검증: 영웅/슬롯/장착 상태, 인벤토리 공간.
- 원자 변경: 대상 룬 `location=INVENTORY`.
- 실패: `INVALID_ARGUMENT`, `NOT_OWNED`, `INVENTORY_FULL`, `CONFLICT`.

### SellRune

```json
{ "runeInstanceId": "uuid" }
```

- 현재 규칙: 인벤토리에 있는 룬만 판매할 수 있고 `RuneData.sellPrice`만큼 gold를 준다.
- 서버 검증: 룬 소유, 위치가 INVENTORY, 룬 정의와 판매가 유효.
- 원자 변경: rune 인스턴스 삭제, `WALLET.gold += sellPrice`.
- 성공 결과: 판매한 인스턴스 ID, 증가한 gold.
- 실패: `NOT_OWNED`, `CONFLICT`, `CONTENT_NOT_FOUND`.

### FuseRunes

```json
{
  "targetRuneInstanceId": "uuid-a",
  "ingredientRuneInstanceIds": ["uuid-b", "uuid-c"]
}
```

- 현재 규칙: 서로 다른 인벤토리 룬 3개가 필요하다. target의 다음 등급 중 target과 같은 첫 번째 효과를 가진 RuneData가 결과다. Grade6는 합성할 수 없다. 두 재료는 target과 같은 합성 원본 룬이어야 한다.
- 서버 검증: 세 ID의 고유성, 모두 소유·인벤토리 위치, 등급/효과 호환성, 결과 정의 존재.
- 원자 변경: 입력 3개 삭제, 새 rune 인스턴스 1개 생성.
- 성공 결과: 새 룬 인스턴스와 삭제된 3개 ID.
- 실패: `INVALID_ARGUMENT`, `NOT_OWNED`, `CONFLICT`, `CONTENT_NOT_FOUND`.

### CompleteStage

```json
{
  "stageNumber": 1,
  "stageLevel": 1,
  "resultToken": "server-issued-run-token"
}
```

- 현재 규칙: 스테이지를 클리어하면 box 1은 항상, box 2는 남은 HP 비율이 50% 이상일 때, box 3은 HP가 정확히 최대일 때 해금한다.
- 서버 규칙: 클라이언트 HP나 clear 여부만으로 확정하지 않는다. 시작 시 발급한 resultToken/서버 시뮬레이션/신뢰 경계 정책으로 클리어를 검증한 뒤 해금 조건을 계산한다.
- 원자 변경: `STAGE.cleared=true`, 각 reward box의 `unlocked` 갱신, 결과 보상이 있으면 지급 operation도 함께 기록.
- 성공 결과: stage 진행 및 새로 열린 상자 목록.
- 실패: `LOCKED`, `INVALID_ARGUMENT`, `CONFLICT`.

### ClaimStageReward

```json
{ "stageNumber": 1, "stageLevel": 1, "boxIndex": 1 }
```

- 현재 규칙: 잠기지 않고 아직 claimed가 아닌 상자만 받을 수 있다. 보상은 `StageRewardBoxTable`에서 찾는다.
- 서버 검증: stage 존재, boxIndex 1~3, unlocked=true, claimed=false, 보상 테이블 존재, 모든 보상 수용 가능.
- 원자 변경: `STAGE.rewardBoxes[boxIndex].claimed=true`와 wallet/skill/rune 지급을 같은 트랜잭션에서 처리.
- 성공 결과: claimed 상태 및 `grantedRewards`.
- 실패: `LOCKED`, `ALREADY_CLAIMED`, `CONTENT_NOT_FOUND`, `INVENTORY_FULL`.

### UpgradeBox

```json
{}
```

- 현재 규칙: box level 1~30. 현재 레벨 L의 비용은 `1000 + (L - 1) * 100`이고 max level에서는 강화할 수 없다.
- 서버 검증: 현재 레벨, gold 잔액.
- 원자 변경: `WALLET.gold -= cost`, `BOX.level += 1`.
- 성공 결과: 갱신된 gold, box level, 다음 비용.
- 실패: `MAX_LEVEL`, `INSUFFICIENT_CURRENCY`.

### OpenLootBox

```json
{ "boxId": "normal_shop_box" }
```

- 현재 규칙: 일반/에픽 key가 있으면 최대 10개 key를 우선 사용하고 그 수만큼 연다. key가 없으면 gem으로 한 번 연다. 보상은 `ShopBoxDropPool`의 drawCount/weight/minCount/maxCount로 추첨한다.
- 서버 검증: boxId, key/gem 잔액, 드롭 풀 유효성, 지급 대상 수용 가능 여부.
- 원자 변경: 결제, 서버 난수 추첨 결과, reward 지급, operation ledger 기록.
- 성공 결과: 실제 결제 수단/수량 및 `grantedRewards`.
- 실패: `CONTENT_NOT_FOUND`, `INSUFFICIENT_CURRENCY`, `INVENTORY_FULL`.

### BuyDailyDeal

```json
{ "dayKey": "20260926", "dailyDealItemId": "daily_gold_01" }
```

- 현재 규칙: 일자별 DailyDealsStateData의 purchasedItemIds에 없는 유효 아이템만 살 수 있다. 가격은 Gold/Gem/Free이고 보상은 하나의 `RewardItemStack`이다.
- 서버 검증: 서버 UTC 일자, 해당 일자에 배정된 특가 목록, 미구매 여부, 가격/재화, 지급 수용 가능 여부.
- 원자 변경: `DAILY#dayKey`의 구매 상태, wallet 차감, 보상 지급.
- 성공 결과: 일일 특가 구매 상태, 갱신된 wallet, `grantedRewards`.
- 실패: `ALREADY_CLAIMED`, `CONTENT_NOT_FOUND`, `INSUFFICIENT_CURRENCY`, `INVENTORY_FULL`.

## 로컬 구현에서 서버 구현으로 바꿀 때의 기준

1. UI는 위 명령을 호출하고 성공 응답을 받은 뒤에만 보상 연출을 표시한다.
2. 로컬 모드에서도 `ResultRewardGrantService` 하나를 상자, 스테이지 결과, 일일 특가가 공유한다.
3. 보상 지급 가능 여부를 먼저 확인한다. 현재 로컬 인벤토리가 가득 찬 경우, 보상을 잃고 claimed만 남는 상태를 만들면 안 된다.
4. 서버 이행 전의 로컬 SaveAll은 호환성용일 뿐이다. 서버 전환 후 명령의 원자성은 DynamoDB 트랜잭션과 operation ledger가 보장한다.
