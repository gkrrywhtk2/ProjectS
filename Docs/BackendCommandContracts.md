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
- Profile route의 `expectedVersion`은 PlayerState 개정 번호다. `POST /commands` 경제 route는 대신 변경 대상 aggregate의 `expectedWalletVersion`, `expectedResourceVersion`, `expectedHeroVersion`, `expectedSkillVersion`, `expectedStageVersion`, `expectedBoxVersion`, `expectedRuneVersion`을 사용한다. 해당 aggregate를 바꾸지 않는 필드는 `0`이며, 서버는 필요한 revision만 검사한다.
- `contentVersion`은 해당 명령을 해석한 도메인 콘텐츠 버전이다. Hero/Skill/Stage/Box 명령은 각각 `heroContentVersion`/`skillContentVersion`/`stageContentVersion`/`boxContentVersion`을 보낸다. 전체 export의 `contentVersion`은 진단·배포 추적용이며, 무관한 콘텐츠 변경 때문에 다른 도메인 명령을 막지 않는다.
- 클라이언트는 재화 잔액, 가격, 보상 결과, 최대 레벨을 권위 값으로 보내지 않는다.

`POST /commands` 성공 응답은 전체 `/economy` 스냅샷이 아니라 command별 authoritative patch다. 공통 식별자와 콘텐츠 버전 외에는 해당 transaction이 확정한 aggregate만 포함한다.

```json
{
  "requestId": "uuid-v4",
  "command": "SellRune",
  "replayed": false,
  "contentVersion": "sha256:...",
  "wallet": { "version": 43 },
  "runes": { "version": 17 },
  "includesRuneInstancePatch": true,
  "runeInstanceUpserts": [],
  "runeInstanceRemovals": ["owned-rune-id"]
}
```

- Unity는 이 응답 patch를 즉시 로컬 cache와 UI에 적용한다. 서버가 이번 command와 무관한 aggregate를 다시 보내지 않으므로, 다른 기기의 더 최근 변경을 이전 read 값으로 덮어쓰지 않는다.
- `StartStageRun`, `CompleteStage`, `AbandonStageRun`은 `includesActiveStageRun: true`를 반드시 포함한다. `activeStageRun: null`은 run이 서버에서 확정적으로 삭제됐다는 뜻이다.
- `UploadLegacyRunesBatchV1`, `SellRune`, `EquipRune`, `UnequipRune`은 `includesRuneInstancePatch: true`와 upsert/removal 목록을 반드시 포함한다. 목록은 전체 룬 인벤토리가 아니라 이번 transaction의 instance delta다.

## Bootstrap 접속 플랫폼 메타데이터

Unity는 인증된 `GET /bootstrap` 요청에 서명된 `X-ProjectS-Client-Platform` header를 보낸다. 허용 값은 `macOS`, `iOS`, `Android`, `Unknown`이다.

- 서버는 PlayerState에 `firstLoginPlatform`/`firstLoginAt`과 `lastLoginPlatform`/`lastLoginAt`을 기록하고 bootstrap 응답에 포함한다.
- header가 없는 이전 클라이언트의 bootstrap은 저장된 마지막 플랫폼을 `Unknown`으로 덮어쓰지 않는다.
- 이 메타데이터는 운영 조회·기기 분포 확인용이다. 클라이언트가 보고하는 값이므로 인증, 권한, 보상, 밴 판정에는 사용하지 않는다.
- 플랫폼 갱신은 PlayerState의 gameplay `version`이나 `updatedAt`을 바꾸지 않아 프로필·경제 command의 optimistic concurrency와 충돌하지 않는다.
- 새 guest의 bootstrap은 `storageMode: "SERVER_ONLY_V1"`를 포함한다. Unity는 이어서 `/economy`를 읽어 서버가 만든 Profile, Wallet, Resource, Hero, Rune, Skill, Stage, Box baseline을 검증하며, 이 경로에서는 기기 Local JSON을 비교·읽기·migration source로 사용하지 않는다.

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

`GET /economy`는 profile projection, `WALLET`, `RESOURCE_STATE`, `HERO_STATE`, `RUNE_STATE`, `SKILL_STATE`, `STAGE_STATE`, `BOX_STATE`, active stage run, 실제 `RUNE#{ownedRuneId}`를 돌려준다. `RESOURCE_STATE`는 key/energy와 서버 기준 회복 시각을 제공한다. `HERO_STATE`에는 선택 영웅과 현재 8개 영웅의 소유·레벨·경험치가 하나의 optimistic-concurrency aggregate로 들어간다. `POST /commands`의 공통 envelope는 다음과 같다.

현재 **개발 환경의** 연결 세션에서는 플레이어 동작마다 `/commands`를 호출하지 않는다. gameplay 변경은 런타임 Manager cache에서 이뤄지고, 아이템 구매·스테이지 종료처럼 설정한 경계에서 `POST /save-all`이 전체 snapshot을 저장한다. 라이브 환경의 `/save-all`은 `CLIENT_SNAPSHOT_WRITE_DISABLED`로 거절하며 라이브 빌드도 차단한다. `SERVER_ONLY_V1` 계정은 per-action route를 항상 차단하고, 다른 legacy 계정은 full snapshot 저장 이후 `/commands`, `PUT /profile`, legacy profile migration이 차단된다. 이미 배포된 legacy command-owned 클라이언트는 아래 기존 contract를 계속 사용할 수 있다. 전환 작업은 `Docs/StoreEconomyReleaseReadiness.md`에 정리한다.

```json
{
  "requestId": "uuid-v4",
  "trigger": "StageEnded",
  "expectedSnapshotVersion": 3,
  "snapshot": {
    "profileState": {}, "wallet": {}, "resources": {}, "heroes": {},
    "skills": {}, "stages": {}, "activeStageRun": null, "box": {},
    "runes": {}, "runeInstances": [], "dailyDeals": {}
  }
}
```

`/save-all`은 현재 `ItemPurchased`, `StageEnded`, `ExplicitlyConfigured` trigger를 받고, `requestId` 멱등성과 `expectedSnapshotVersion` optimistic concurrency를 적용한다. Snapshot과 표준 aggregate projection, profile 상태를 하나의 DynamoDB transaction으로 갱신한다.

```json
{
  "requestId": "uuid-v4",
  "command": "SellRune",
  "clientAttempt": 1,
  "expectedProfileVersion": 0,
  "expectedWalletVersion": 4,
  "expectedHeroVersion": 2,
  "expectedRuneVersion": 9,
  "expectedSkillVersion": 0,
  "expectedStageVersion": 0,
  "expectedBoxVersion": 0,
  "expectedResourceVersion": 0,
  "payload": {
    "ownedRuneId": "b8bb..."
  }
}
```

- 명령에 관여하지 않는 aggregate의 expected version은 `0`이다. 예를 들어 `EquipRune`은 Rune version만, `RenameProfile`은 Profile과 Wallet version을, `PurchaseHero`/`UpgradeHero`는 Wallet과 Hero version을 검사한다.
- `clientAttempt`는 `1`부터 시작해 같은 outbox `requestId`를 전송한 횟수를 나타내는 관측용 값이다. 서버 보상·검증·멱등성에는 영향을 주지 않으며 CloudWatch 재시도 지표에만 사용한다.
- 클라이언트는 명령을 PlayerPrefs outbox에 먼저 기록한다. 응답을 잃으면 같은 `requestId`로 재전송하고, 서버 operation ledger는 최초 결과를 `replayed: true`로 반환한다.
- 성공 뒤에는 응답 patch만 live Manager에 적용하며 자동 `GET /economy`은 하지 않는다. legacy migration 계정만 필요한 local JSON cache를 함께 갱신하고, `SERVER_ONLY_V1`은 player JSON을 생성·읽기·쓰기하지 않는다. 전체 read 경계는 앱 재실행/초기화, foreground 복귀, `STATE_REVISION_CONFLICT`, persisted outbox 복구 직전뿐이다. 확정적인 입력·규칙 실패는 화면 상태를 바꾸지 않고 UI 오류만 표시한다.
- 각 aggregate patch는 `includesWallet`, `includesResources`, `includesHeroes`, `includesSkills`, `includesStages`, `includesBox`, `includesRunes`, `includesProfileState`의 명시적 presence flag를 함께 보낸다. Unity `JsonUtility`가 생략된 nested object를 빈 instance로 역직렬화할 수 있으므로, flag가 없는 객체는 절대 cache에 적용하지 않는다. `includesActiveStageRun`과 `includesRuneInstancePatch`도 같은 역할을 하며, flag가 있는 stage run의 빈 `runId`는 완료/포기로 인한 명시적 clear로 정규화한다.
- `RUNE_STATE.version`은 룬 위치 변경의 낙관적 동시성 경계다. 룬 개별 레코드 조건과 함께 쓰므로 두 기기가 같은 룬을 조작하면 한 쪽만 확정된다.

### MigrateLegacyWalletV1

`POST /commands`, `command: "MigrateLegacyWalletV1"`

```json
{
  "expectedWalletVersion": 0,
  "payload": { "gold": 1200, "gem": 500 }
}
```

- `currency.json` 전체가 아니라 legacy migration 계정에서 `gold`, `gem`만 한 번 가져온다. key/energy는 legacy 값으로 이식하지 않으며, `SERVER_ONLY_V1`은 `RESOURCE_STATE` 서버 기본값으로 시작한다.
- 서버는 없는 `WALLET`만 조건부 생성하고 `migrationVersion: legacy-wallet-v1`을 기록한다. dev 보호 상한은 gold/gem 각각 1,000,000이다.
- 서버에 다른 wallet migration marker가 있으면 자동 덮어쓰지 않는다.

### Begin / Upload / Finalize Legacy Runes V1

룬 migration은 DynamoDB 한 transaction 한도를 넘지 않도록 세 명령으로 나뉜다.

1. `BeginLegacyRunesMigrationV1`: 총 인스턴스 수와 source fingerprint를 기록한다. 영웅 eligibility는 받지 않는다.
2. `UploadLegacyRunesBatchV1`: 최대 25개 인스턴스를 `RUNE#{ownedRuneId}`로 넣고 inventory count·장착 슬롯을 함께 갱신한다.
3. `FinalizeLegacyRunesMigrationV1`: expected count와 uploaded count가 일치할 때만 `legacy-runes-v1 / COMPLETE`로 전환한다.

- 인벤토리의 1,000-slot JSON 배열은 서버로 옮기지 않는다. 실제 rune instance만 저장한다.
- source fingerprint가 다른 중단 migration은 자동 재개하지 않는다. 서로 다른 로컬 cache가 서버 데이터를 덮는 것을 막기 위한 fail-closed 정책이다.
- 서버는 현재 24개 RuneData ID와 판매가를 서버 catalog에서 검증한다. 현재 모든 항목의 sellPrice는 100이며, 정식 콘텐츠 export 배포 전의 dev catalog다.
- `MigrateLegacyHeroProgressV1`이 Wallet 뒤, Rune migration 앞에 한 번 실행된다. 서버 catalog의 모든 heroId, 소유 여부, 레벨, exp, 선택 영웅만 받으며 `contentVersion`이 현재 server catalog와 일치해야 한다.
- Rune migration 및 `EquipRune`의 소유/레벨/슬롯 해금은 더 이상 client eligibility snapshot을 신뢰하지 않고 `HERO_STATE`를 읽는다. Hero upgrade가 성공하면 이후 Rune slot 판정도 즉시 새 서버 레벨을 사용한다.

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

### MigrateLegacyHeroProgressV1

`POST /commands`, `command: "MigrateLegacyHeroProgressV1"`

```json
{
  "contentVersion": "sha256:...",
  "expectedHeroVersion": 0,
  "payload": {
    "selectedHeroId": "hero_shuri",
    "heroProgress": [
      { "heroId": "hero_shuri", "isOwned": true, "level": 1, "exp": 0 }
    ]
  }
}
```

- Profile과 Wallet migration이 완료된 신규 `HERO_STATE`에만 한 번 적용한다.
- server catalog의 모든 heroId가 정확히 한 번씩 있어야 하며, client가 가격·최대 레벨·등급·보상 값을 보낼 수 없다.
- 성공 후 `migrationVersion: legacy-hero-progress-v1`, `contentVersion`, `version: 1`을 기록한다. 다른 local cache로 재덮어쓰기는 차단한다.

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
| `SKILL_MIGRATION_REQUIRED` / `STAGE_MIGRATION_REQUIRED` | Skill 또는 Stage 명시적 1회 이관이 아직 끝나지 않음 | 해당 순서의 migration을 먼저 실행 |
| `STAGE_LOCKED` / `STAGE_NOT_CLEARABLE` | 선행 stage가 미완료이거나 서버 기록 대상이 아닌 stage | 잠금 UI를 갱신하거나 해당 stage를 시작하지 않음 |
| `STAGE_RUN_NOT_ACTIVE` / `STAGE_RUN_EXPIRED` | run ID가 현재 active run이 아니거나 만료됨 | 최신 snapshot을 읽고 새 run부터 시작 |
| `STAGE_RUN_TOO_SHORT` | 서버 최소 완료 시각 전의 완료 요청 | 플레이를 계속하고 같은 requestId를 새 명령에 재사용하지 않음 |
| `STAGE_NOT_CLEARED` / `REWARD_BOX_LOCKED` / `REWARD_BOX_ALREADY_CLAIMED` | 상자 수령 전제 조건이 맞지 않음 | 최신 stage snapshot으로 UI 갱신 |
| `REWARD_NOT_AVAILABLE` / `REWARD_TYPE_NOT_SUPPORTED` | server catalog에 보상이 없거나 아직 지원하지 않는 지급 타입 | 콘텐츠/서버 grant 경로를 업데이트하고 사용자에게 지급하지 않음 |
| `BOX_STATE_REQUIRED` | Box 서버 aggregate가 없거나 현재 계약과 맞지 않음 | `/economy` 재동기화 후 운영 확인 |
| `BOX_MAX_LEVEL` / `INSUFFICIENT_GOLD` | Box가 최대 레벨이거나 서버 gold가 부족함 | 강화 UI 갱신 또는 재화 부족 안내 |
| `BOX_SKIN_LOCKED` / `BOX_SKIN_ALREADY_SELECTED` | 선택한 스킨이 해금되지 않았거나 이미 선택됨 | 최신 Box 상태로 UI 갱신 |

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

### SelectHero

```json
{ "heroId": "hero_shuri" }
```

- 소유한 영웅만 선택할 수 있다. 빈 `heroId`는 선택 해제다.
- `HERO_STATE.selectedHeroId`와 Hero version, operation ledger를 하나의 DynamoDB transaction으로 갱신한다.
- Wallet과 Rune version은 관여하지 않는다.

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

### MigrateLegacySkillsV1 / MigrateLegacyStageProgressV1

```json
{
  "command": "MigrateLegacySkillsV1",
  "contentVersion": "skillContentVersion",
  "expectedSkillVersion": 0,
  "payload": {
    "skillProgress": [
      { "skillId": 0, "isOwned": true, "level": 0, "exp": 0 }
    ]
  }
}
```

- Skill migration은 server catalog의 모든 skill ID를 정확히 한 번씩 받아 `legacy-skills-v1 / version: 1`을 만든다. 클라이언트는 level cap, 가격, reward table을 보내지 않는다.
- Stage migration은 Skill migration이 완료된 뒤에만 실행하며, `stageProgress`의 clear/상자 상태만 한 번 import한다. 마이그레이션은 과거 결과 보상이나 이미 claimed인 상자의 보상을 재지급하지 않는다.
- 둘 다 같은 `requestId` 재전송은 저장된 응답을 `replayed: true`로 되돌리고, 다른 local cache로의 자동 덮어쓰기는 차단한다.

### StartStageRun

```json
{
  "command": "StartStageRun",
  "contentVersion": "stageContentVersion",
  "expectedStageVersion": 1,
  "payload": { "stageNumber": 1, "stageLevel": 1 }
}
```

- 서버가 stage 존재 여부, `recordStageClearProgress`, 선행 clear 상태를 검사한다.
- 성공하면 Stage revision을 증가시키고 `includesActiveStageRun: true`와 opaque `activeStageRun.runId`, `startedAt`, `minCompleteAt`, `expiresAt`을 반환한다. 새 run은 같은 플레이어의 이전 active run을 대체한다.
- 클라이언트는 run 시간, 결과 보상, 해금 상태를 지정하지 않는다.
- 실패: `STAGE_LOCKED`, `STAGE_NOT_CLEARABLE`, `CONTENT_NOT_FOUND`, `STATE_REVISION_CONFLICT`.

### CompleteStage

```json
{
  "command": "CompleteStage",
  "contentVersion": "stageContentVersion",
  "expectedWalletVersion": 5,
  "expectedResourceVersion": 1,
  "expectedSkillVersion": 1,
  "expectedStageVersion": 2,
  "expectedBoxVersion": 1,
  "payload": { "runId": "server-issued-run-id", "healthPermille": 1000 }
}
```

- stage ID는 request에 넣지 않는다. 서버가 active run record에서 결정한다.
- 서버 시각이 `minCompleteAt`보다 이르고, run이 만료됐거나 다른 run으로 대체되었으면 지급 없이 실패한다.
- `healthPermille`는 0~1000이며 box 1은 항상, box 2는 500 이상, box 3은 1000에서 해금된다. 이전에 해금된 상자는 낮은 HP 재클리어로 다시 잠기지 않는다.
- 원자 변경: 공통 내부 `RewardGrant`가 보상 catalog를 해석해 `WALLET`/`RESOURCE_STATE`/`SKILLS`를 갱신하고, `STAGES` clear/상자 해금, `BOX_STATE`의 StageClear 스킨 해금, active run 삭제, operation ledger 저장을 함께 확정한다.
- 성공 응답: 갱신된 wallet/resources/skills/stages/box, `includesActiveStageRun: true`, `activeStageRun: null`, `grantedRewards`. 실패: `STAGE_RUN_NOT_ACTIVE`, `STAGE_RUN_TOO_SHORT`, `STAGE_RUN_EXPIRED`, `STATE_REVISION_CONFLICT`.

### AbandonStageRun

```json
{
  "command": "AbandonStageRun",
  "contentVersion": "stageContentVersion",
  "expectedStageVersion": 6,
  "payload": { "runId": "server-issued-run-id" }
}
```

- 포기/홈 복귀 시 active run을 명시적으로 종료하는 멱등 command다. stage revision과 run ID를 검증하고 active run 삭제와 operation ledger 기록을 한 DynamoDB transaction으로 확정한다.
- 현재 콘텐츠 계약의 포기 보상은 비어 있으므로 Wallet/Stage progress는 바꾸지 않는다. 포기 보상을 콘텐츠에 추가하기 전에는 이 command가 보상 계산·지급도 같은 transaction으로 처리하도록 서버를 먼저 확장해야 한다.
- 성공 응답은 `includesActiveStageRun: true`, `activeStageRun: null`만으로 cache의 run을 제거한다. 실패: `STAGE_RUN_NOT_ACTIVE`, `STAGE_RUN_EXPIRED`, `STATE_REVISION_CONFLICT`.

### ClaimStageReward

```json
{
  "command": "ClaimStageReward",
  "contentVersion": "stageContentVersion",
  "expectedWalletVersion": 6,
  "expectedResourceVersion": 1,
  "expectedSkillVersion": 1,
  "expectedStageVersion": 3,
  "payload": { "stageNumber": 1, "stageLevel": 1, "boxIndex": 3 }
}
```

- 서버가 stage clear, box unlock/미수령, server reward catalog를 확인한다.
- 공통 내부 `RewardGrant`는 Gold/Gem을 `WALLET`, Normal/Epic/Dungeon key와 Energe를 `RESOURCE_STATE`, SkillPiece를 `SKILLS`에 반영한다. `STAGES.claimed`와 operation ledger를 같은 DynamoDB transaction으로 확정한다. Rune reward처럼 instance 생성이 필요한 타입은 별도 mailer/instance command 전까지 `REWARD_TYPE_NOT_SUPPORTED`로 거절한다.
- 성공 응답: 갱신된 wallet/resources/skills/stages aggregates와 정확히 지급한 `grantedRewards`. 실패: `STAGE_NOT_CLEARED`, `REWARD_BOX_LOCKED`, `REWARD_BOX_ALREADY_CLAIMED`, `REWARD_NOT_AVAILABLE`, `STATE_REVISION_CONFLICT`.

### UpgradeBox

```json
{
  "command": "UpgradeBox",
  "contentVersion": "boxContentVersion",
  "expectedWalletVersion": 5,
  "expectedBoxVersion": 1,
  "payload": {}
}
```

- 현재 규칙: box level 1~30. 현재 레벨 L의 비용은 서버 `boxProgression.levels[L].upgradeGoldCost`이며 max level에서는 강화할 수 없다.
- 서버 검증: `expectedWalletVersion`, `expectedBoxVersion`, 현재 레벨, gold 잔액, server `boxContentVersion`.
- 원자 변경: `WALLET.gold -= cost`, `BOX_STATE.level += 1`, 새 level로 해금되는 BoxLevel 스킨과 이미 clear한 StageClear 스킨 반영, operation ledger 저장.
- 성공 patch: `includesWallet`, `includesBox`. 클라이언트는 가격, 레벨, 해금 결과를 요청에 보내지 않는다.
- 실패: `BOX_MAX_LEVEL`, `INSUFFICIENT_GOLD`, `STATE_REVISION_CONFLICT`, `CONTENT_VERSION_MISMATCH`.

### SelectBoxSkin

```json
{
  "command": "SelectBoxSkin",
  "contentVersion": "boxContentVersion",
  "expectedBoxVersion": 2,
  "payload": { "boxSkinId": "4003" }
}
```

- 서버가 스킨 ID 존재 여부와 `BOX_STATE.skins[skinId].isUnlocked`를 검증한다. 클라이언트는 unlock condition이나 선택 가능 여부를 권위 값으로 보내지 않는다.
- 원자 변경: `BOX_STATE.selectedSkinId`, 필요 시 서버가 이미 만족한 StageClear/BoxLevel 조건을 다시 반영한 `skins`, version, operation ledger.
- 성공 patch: `includesBox`만 반환한다. Wallet·Stage를 다시 읽지 않는다.
- 실패: `CONTENT_NOT_FOUND`, `BOX_SKIN_LOCKED`, `BOX_SKIN_ALREADY_SELECTED`, `STATE_REVISION_CONFLICT`.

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
