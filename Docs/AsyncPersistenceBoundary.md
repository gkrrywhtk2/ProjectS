# 비동기 플레이어 데이터 경계

## 목적

게임 규칙은 기존 Manager와 Service에 남기고, 저장 대상과 저장 방식은 `PlayerDataCoordinator`와 `IAsyncPlayerDataStore<T>` 뒤로 분리한다. 따라서 `Local*DataStore`를 AWS API 구현으로 교체해도 UI와 게임 규칙이 파일 경로 또는 `File.WriteAllText`를 알 필요가 없다.

## 현재 경로

```text
UI / 결과 보상 / 상점
  -> PlayerDataCoordinator.TryRequestSave(도메인)
  -> PlayerDataCoordinator.SaveAsync
  -> Manager.SaveAsync
  -> IAsyncPlayerDataStore<T>.SaveAsync
  -> Local*DataStore (현재) / Remote*DataStore (향후)
```

`GameDataSaveManager`는 이 경로의 저장을 직접 실행하지 않는다. 전체 로드·저장을 요청하고 성공 이벤트에서 화면을 갱신하는 호환용 진입점이다.

현재 Main 씬에서는 `GameDataSaveManager`가 시작 시 `PlayerDataCoordinator`를 찾거나 생성한다. 별도 씬에서 저장 가능한 UI를 열 경우에는 해당 씬에도 Coordinator 또는 GameDataSaveManager bootstrap이 있어야 한다.

기존 Manager의 동기 `Load`/`Save`는 아직 게임 규칙과 이전 호출부의 호환을 위해 남아 있다. 새 UI와 command 흐름은 이를 호출하지 않고 Coordinator의 Task 기반 경로를 사용한다.

## 도메인 매핑

| Coordinator 도메인 | 현재 데이터 |
| --- | --- |
| Wallet | currency.json |
| Resources | currency.json (`normalKey`, `epicKey`, `dungeonKey`, `nowEnerge`) |
| Heroes | hero_progress.json |
| Runes | hero_runes.json, rune_inventory.json |
| Skills | skill_progress.json |
| Box | box_progress.json |
| Profile | user_profile.json |
| Stages | stage_progress.json |

## 실패와 재시도

Coordinator는 동시 요청을 하나씩 처리하고, 저장소 예외를 기본 3회까지 재시도한다. 각 결과는 `PlayerDataOperationResult`로 `LoadCompleted` 또는 `SaveCompleted` 이벤트에 전달된다. UI는 실패한 파일명을 직접 판단하거나 재시도하지 않는다.

`Assets/Tests/Editor/AsyncPlayerDataStoreContractTests.cs`는 8개 Local/Mock 저장소의 같은 비동기 round-trip 결과와, 첫 쓰기 실패 뒤 두 번째 시도에서 성공하는 Coordinator 재시도 경로를 검증한다.

원격 저장소 구현은 네트워크 오류를 예외 또는 명시적 실패로 변환하고, 명령 ID를 이용해 서버에서 멱등성을 보장해야 한다. 여러 도메인을 바꾸는 경제 명령은 이 로컬 저장 순서에 의존하지 않고 서버 트랜잭션 하나로 확정한다.

## AWS 전환 시 JSON의 역할

1. 최초 게스트 부팅 시에는 도메인별 명시적 migration command만 실행한다. 첫 구현은 `UserProfile`의 닉네임·장착 아이콘 projection이며, 8개 JSON 전체를 서버로 가져오지 않는다.
2. 서버가 반환한 해당 도메인의 확정 projection만 실행 중인 Manager에 적용한다. legacy migration 계정만 필요하면 local JSON cache에도 기록하지만, `SERVER_ONLY_V1`은 player JSON을 생성·읽기·쓰기하지 않는다.
3. `SERVER_ONLY_V1`은 오프라인 cache로 게임 진입하지 않는다. entry handshake와 snapshot이 성공해야 하며, 재화·Resource·인벤토리·보상 변경은 서버 명령으로만 확정한다. 특히 key/energy는 `RESOURCE_STATE` patch/snapshot만 Manager에 투영하고 `currency.json`을 읽거나 저장하지 않는다.
4. 계정 연동 또는 다른 기기에서 더 최신 서버 상태가 있으면 서버 상태가 우선하며, 로컬 JSON을 다시 병합하지 않는다.

`DailyDealsStateData`는 아직 PlayerPrefs에 별도 저장된다. 계정 간 일일 특가 구매 상태를 동기화할 시점에는 이를 별도 async store와 `DailyDeals` 도메인으로 추가한다.
