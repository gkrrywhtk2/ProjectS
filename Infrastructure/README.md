# ProjectS 게스트 Profile · Wallet · Rune Command 인프라

`cloudformation/project-s-dev-guest-crud.yml`은 소셜 로그인 이전에 게스트 플레이어의 서버 상태, 명시적 Profile/Wallet/Rune 이관, 첫 경제 명령을 검증하는 **dev 전용** 템플릿이다.

## 현재 범위

- Cognito Identity Pool의 비인증 게스트 ID와 내부 `playerId`의 1:1 매핑
- DynamoDB on-demand PlayerState, 서버 측 암호화, operation ledger TTL(30일)
- IAM 서명이 필요한 API Gateway REST API
- `GET /bootstrap`, `GET /profile`
- `POST /profile/migrations/legacy-v1`
- `PUT /profile`
- `GET /economy`, `POST /commands`
- `requestId` + `expectedVersion` 기반의 DynamoDB 트랜잭션 및 재시도 응답 재사용

게스트 역할은 이 API 호출 권한만 갖고 DynamoDB를 직접 읽거나 쓸 수 없다. Unity에는 장기 AWS 키를 넣지 않고 Cognito의 단기 자격 증명으로만 요청을 서명한다.

`DELETE /profile`은 제거했다. 플레이어가 자신의 프로필 상태를 지우는 API는 현재 제품 요구가 아니며, 테스트 편의를 위해 공개할 이유가 없다.

## Legacy UserProfile 이관

`POST /profile/migrations/legacy-v1`은 임의 JSON snapshot 업로드가 아니다. 아래 projection만 한 번 받는다.

```json
{
  "requestId": "stable-command-id",
  "expectedVersion": 1,
  "profile": {
    "displayName": "Player",
    "equippedProfileIconId": "0"
  }
}
```

- 서버 profile이 비어 있고 `profileMigrationVersion`이 없을 때만 적용한다.
- 적용 시 상태 version을 1 증가시키고 `profileMigrationVersion: "legacy-user-profile-v1"`를 남긴다.
- 같은 `requestId`는 저장된 최초 응답을 `replayed: true`로 재반환한다.
- 응답을 받기 전에 앱이 종료되어도 Unity outbox가 같은 requestId로 재시도한다.
- 이미 migration marker가 있으면 새 requestId에도 `migrationStatus: "alreadyMigrated"`로 안전하게 끝난다.
- 기존 서버 profile이 이미 채워져 있지만 marker가 없으면 `SERVER_PROFILE_ALREADY_INITIALIZED`로 거절한다. 로컬 cache가 서버 데이터를 덮어쓰지 않는다.

`PUT /profile`은 migration이 끝난 상태에서만 허용한다. 모든 쓰기는 `expectedVersion`을 검사하며, 오래된 상태는 `409 STATE_REVISION_CONFLICT`를 돌려준다. 상태 변경과 operation ledger 기록은 한 DynamoDB transaction으로 확정된다. 다만 `legacy-wallet-v1` marker가 생긴 계정은 이 route로 닉네임을 바꾸지 못하고 `RenameProfile` command를 사용해야 한다.

## Wallet/Rune 명시적 이관과 공통 Command

`GET /economy`는 `PROFILE`, `WALLET`, `RUNE_STATE`, 실제 `RUNE#{ownedRuneId}`만 반환한다. 룬의 1,000-slot local JSON 배열은 서버 저장 형식이 아니다.

`POST /commands`는 다음 공통 envelope를 사용한다.

```json
{
  "requestId": "stable-command-id",
  "command": "SellRune",
  "expectedProfileVersion": 0,
  "expectedWalletVersion": 4,
  "expectedRuneVersion": 9,
  "payload": { "ownedRuneId": "rune-instance-id" }
}
```

- `MigrateLegacyWalletV1`은 gold/gem만 한 번 가져온다. key·energy는 아직 로컬 소유다.
- `BeginLegacyRunesMigrationV1` → `UploadLegacyRunesBatchV1`(최대 25개) → `FinalizeLegacyRunesMigrationV1`이 실제 룬 인스턴스를 이관한다. source fingerprint가 다른 중단 이관은 자동 덮어쓰지 않는다.
- `RenameProfile`은 profile update와 gem 300 차감, `SellRune`은 inventory rune 삭제와 gold 지급, `EquipRune`/`UnequipRune`은 rune item 위치와 장착 슬롯을 하나의 DynamoDB transaction으로 갱신한다.
- 모든 command는 operation ledger에 결과를 남긴다. Unity outbox는 응답을 잃어도 동일 requestId를 재전송하며, 성공·확정 실패 뒤 `GET /economy` snapshot만 local JSON cache에 적용한다.
- 현재 Rune catalog는 24개 content ID와 sellPrice 100을 서버에서 검증하는 dev 고정값이다. 정식 콘텐츠 export가 배포되기 전에는 이 범위를 벗어난 RuneData를 허용하지 않는다.
- hero ownership/level은 현재 rune migration snapshot으로만 검사한다. HeroProgress가 서버 소유로 이관되기 전에는 internal tester 범위 밖으로 켜지 않는다.

## Unity 연결 범위

`UserProfileManager`는 `user_profile.json`을 전체 cache로 계속 유지하되, 현재 서버가 소유하는 projection만 write-through 한다.

- 서버 소유 후보: `uid`(서버 playerId), `userName`, `equippedProfileIconId`
- 아직 로컬 전용: level, exp, highestCombatPower, unlockedProfileIconIds
- `RemotePlayerCommandOutbox`에는 서버 확인 전인 Profile 명령 하나와 원래 requestId가 PlayerPrefs에 보관된다.

기존 Profile write-through는 `Enable User Profile Remote Ownership For Internal Testers`가 켜진 Editor/Development Build에서만 동작한다. Wallet/Rune 검증은 별도 `Enable Wallet And Rune Remote Ownership For Internal Testers` flag가 켜진 경우에만 시작되며, 이 flag가 켜지면 standalone profile PUT 대신 `RenameProfile`을 사용한다. 기본값은 `false`다.

## 배포 및 검증

CloudFormation 출력값의 API endpoint와 Identity Pool ID를 Unity 환경 설정에 넣는다. 이 값들은 비밀이 아니지만, AWS 액세스 키나 Lambda 권한을 클라이언트에 넣어서는 안 된다.

CLI 세션이 유효한 상태에서 dev stack을 업데이트한 뒤, API Gateway REST stage를 명시적으로 새 deployment로 publish한다. route 추가는 Lambda code update만으로 stage에 노출되지 않을 수 있기 때문이다.

현재 inline Lambda source가 CloudFormation 직접 request body 제한(51,200 bytes)을 넘으므로, deploy가 새 해시 경로로 template를 업로드할 수 있도록 승인된 dev artifact bucket을 명시해야 한다. 기존 object를 덮어쓰지 않는 prefix를 사용한다.

```sh
aws cloudformation deploy \
  --stack-name project-s-dev-guest-crud \
  --template-file Infrastructure/cloudformation/project-s-dev-guest-crud.yml \
  --s3-bucket cdk-hnb659fds-assets-820697997074-ap-northeast-2 \
  --s3-prefix project-s/dev/cloudformation \
  --parameter-overrides EnvironmentName=dev \
  --capabilities CAPABILITY_NAMED_IAM \
  --region ap-northeast-2

aws apigateway create-deployment \
  --rest-api-id <GuestCrudApiId output> \
  --stage-name dev \
  --description profile-wallet-rune-command-v3 \
  --region ap-northeast-2
```

배포 후 기존 게스트와 격리된 새 dev 게스트로 아래를 확인한다.

1. `/bootstrap`이 `profileMigrationVersion: null`인 새 상태를 반환한다.
2. `POST /profile/migrations/legacy-v1`이 `migrationStatus: "applied"`, 증가한 version을 반환한다.
3. 같은 requestId 재전송은 version을 다시 올리지 않고 `replayed: true`를 반환한다.
4. 새 requestId의 같은 migration은 `migrationStatus: "alreadyMigrated"`로 끝난다.
5. 현재 version으로 `PUT /profile`을 수행하고, 이전 version으로 재시도하면 `409 STATE_REVISION_CONFLICT`가 나온다.
6. `GET /economy`의 wallet/runes가 null인 새 guest에서 Wallet/Rune explicit migration을 한 번만 수행한다.
7. 같은 migration requestId 재전송, 25개 batch 재전송, finalize 재시도에서 count와 version이 중복 증가하지 않는지 확인한다.
8. RenameProfile의 gem 300 차감, SellRune의 inventory 삭제+gold 지급, Equip/Unequip의 위치 변경을 확인한다.
9. 같은 ownedRuneId를 두 요청에서 동시에 Sell/Equip하여 하나만 200이고 다른 하나가 `409 STATE_REVISION_CONFLICT` 또는 `CONFLICT`인지 확인한다.
10. Unity internal-tester flag를 마지막에만 켜고 `[RemoteEconomy] status=Migrated` 또는 `Ready` 로그와 local cache 반영을 확인한다.

Google/Apple 연동, key/energy, 뽑기·보상·스테이지, HeroProgress authority, 관리자 권한은 이 템플릿 범위에 포함하지 않는다.
