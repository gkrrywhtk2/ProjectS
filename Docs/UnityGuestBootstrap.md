# Unity 게스트 Bootstrap · UserProfile Migration

Unity는 Cognito 게스트 ID와 IAM 서명된 `/bootstrap`이 성공한 뒤에만 Main을 연다. Local JSON이 있더라도 네트워크 실패를 게임 진입 성공으로 취급하지 않는다.

## 진입 Gate

```text
앱 시작
  -> BackendStartup
  -> Cognito 게스트 Identity / 단기 자격 증명
  -> IAM 서명 GET /bootstrap
  -> 성공: BackendSession.Ready -> Main
  -> 실패: BackendSession.Failed -> 재시도 UI 유지
```

- `BackendStartup`은 Build Settings의 첫 씬이다.
- 운영 빌드는 항상 fail-closed다. 설정이 없거나 handshake가 실패하면 Main을 열지 않는다.
- Editor/Development Build에서는 `Enable For Internal Testers`와 `Block Gameplay Entry Until Handshake For Internal Testers`를 함께 켜야 같은 동작을 검증한다.
- `CognitoGuestCredentialsProvider`는 게스트 ID만 PlayerPrefs에 보관한다. AWS 단기 자격 증명은 메모리에만 둔다.

## 개발/라이브 접속 환경과 앱 설치

`Assets/Resources/ProjectSBackendSettings.asset`에는 dev와 live 각각의 Region, Cognito Identity Pool ID,
API endpoint를 입력한다. endpoint의 마지막 stage 경로도 `dev` 또는 `live`여야 한다.

- Unity Editor는 asset의 모바일 빌드 선택값과 관계없이 항상 dev profile로 접속한다.
- Android/iOS player를 만들 때 asset의 `Mobile Build Environment`에서 dev 또는 live를 선택한다.
  CI에서는 `PROJECTS_ENVIRONMENT=dev|live`로 해당 선택을 덮어쓸 수 있다.
- live profile의 세 값이 누락되거나 endpoint stage가 환경과 다르면 player build가 실패한다.
- live profile로 `Development Build`를 만들 수 없다. Development Build는 dev에만 연결한다.
- dev 빌드는 base application ID에 `.dev`, 표시 이름에 ` Dev`가 붙는다. live 빌드는 원래 ID와
  이름을 유지하므로 Android/iOS 기기에 두 앱을 함께 설치할 수 있다.
- 설정을 live로 바꿔도 Editor 접속은 dev로 고정된다. 실제 live 확인은 live로 만든 모바일 빌드에서 한다.

## 서버 API와 공통 명령 규칙

`RemotePlayerDataStore`는 다음 계약만 노출한다.

- `GET /bootstrap`
- `GET /profile`
- `POST /profile/migrations/legacy-v1`
- `PUT /profile`

Profile 쓰기와 migration에는 `requestId`와 `expectedVersion`이 필수다. Lambda는 상태 변경과 operation ledger 기록을 한 DynamoDB transaction으로 처리한다. Unity의 `RemotePlayerCommandOutbox`는 응답을 받기 전 앱이 종료되어도 같은 requestId를 유지하므로, 재시도는 새 변경이 아니라 이전 명령의 결과 조회가 된다.

## UserProfile 1회 이관

`UserProfileManager`가 Main에서 활성화된 뒤, dev 내부 테스터 flag가 켜져 있으면 `RemoteUserProfileSyncService`가 아래 순서로 동작한다.

1. handshake에서 받은 서버 상태를 읽는다.
2. 서버 profile이 비어 있으면 `user_profile.json`의 **닉네임과 장착 아이콘만** `legacy-user-profile-v1` 명령으로 보낸다.
3. 서버 응답의 playerId·닉네임·장착 아이콘을 로컬 cache에 반영한다.
4. 이후 Profile 저장은 로컬 cache 저장 후 같은 작은 projection을 outbox에 넣고 서버에 write-through 한다.

이 과정은 일반적인 8개 JSON snapshot 업로드가 아니다. `level`, `exp`, `highestCombatPower`, `unlockedProfileIconIds`와 나머지 7개 파일은 계속 로컬 소스다.

서버에 profile 값이 이미 있으나 migration marker가 없으면 Unity는 이를 덮어쓰지 않고 `ExistingServerProfile` 상태로 기록한다. cache 비교는 `ServerProfileMigrationConflict`를 표시하므로, 해당 dev 계정은 수동으로 확인해야 한다.

## 내부 테스트 설정

`Assets/Resources/ProjectSBackendSettings.asset`의 dev 설정에서는 아래 세 항목을 켠다.

1. **Enable For Internal Testers**
2. **Block Gameplay Entry Until Handshake For Internal Testers**
3. **Enable User Profile Remote Ownership For Internal Testers**

배포된 최신 CloudFormation 템플릿으로 API를 업데이트한 뒤, `BackendStartup`부터 실행한다. 첫 대상 계정은 다음처럼 진행된다.

```text
[RemoteBootstrap] status=ServerProfileUninitialized ...
[RemoteUserProfile] status=Migrated, stateVersion=2, replayed=False
```

재실행 시에는 migration marker가 있으므로 `Active`가 보이고, 같은 Profile 명령의 응답이 유실된 경우에는 `replayed=True`가 보일 수 있다.

## 운영 전 주의점

현재 닉네임 변경 UI는 gem을 소비하지만 Wallet은 아직 로컬 데이터다. 따라서 이 Profile write-through는 **dev 검증 전용**이다. 출시 전에 `RenameProfile`과 gem 차감을 하나의 서버 command/transaction으로 옮긴 뒤에만 운영 빌드에서 활성화한다.

Google/Apple 연동은 이 게스트 경로와 Profile 명령이 안정화된 뒤, 같은 server `playerId`를 유지하는 별도 단계로 추가한다.
