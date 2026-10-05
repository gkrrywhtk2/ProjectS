# NewPlayerBaselineV1

`NewPlayerBaselineV1`은 서버 전용 게스트 플레이어가 처음 생성될 때 딱 한 번 적용되는 초기 상태 계약이다. 기존 게스트, 이미 생성된 서버 플레이어, 이전 로컬 JSON을 자동으로 수정하거나 병합하지 않는다.

## V1 초기값

| 영역 | 값 |
| --- | --- |
| version | `1` |
| 프로필 | 이름 `Player`, 프로필 아이콘 없음, 튜토리얼 미완료 |
| 재화 | gold `0`, gem `0` |
| Resource | normal/epic/dungeon key `0`, energy `0/30`, 5분 회복 |
| 기본 영웅 | `hero_shuri` 보유, 레벨 `1`, 선택 영웅 `hero_shuri` |
| 다른 영웅 | 미보유, 레벨 `1`, 경험치 `0` |
| 스킬 | 모든 스킬의 최저 레벨 `1`, 경험치 `0`; 보유 여부는 콘텐츠의 `ownedOnFirstLaunch`를 따른다 |
| 스테이지 | 진행/상자 수령 기록 없음 |
| Box | 레벨 `1`, 기본 스킨 `4000` 선택·해금, 나머지 스킨 잠김 |
| 룬 | 인스턴스와 장착 상태 없음 |

## 생성과 검증 경계

1. Cognito guest identity가 `/bootstrap`을 호출한다.
2. Lambda는 `PlayerState`, Wallet, Resource, Hero, Skill, Stage, Box, Rune 상태를 DynamoDB transaction으로 함께 만든다.
3. PlayerState에 `storageMode: SERVER_ONLY_V1`, `newPlayerBaselineVersion: 1`을 기록한다.
4. Unity는 첫 bootstrap의 `created: true` 응답에서 `/economy` snapshot을 함께 검증한다. Suri 소유/선택, 스킬 레벨 1, 빈 stage/rune, Box 레벨 1·기본 스킨, 0 재화와 0 key/energy 중 하나라도 다르면 게임 진입을 허용하지 않는다.
5. Unity는 snapshot을 실행 중인 각 Manager에만 투영한다. `SERVER_ONLY_V1`에서는 player JSON cache를 생성·읽기·쓰기하지 않는다. gameplay 변경은 런타임 cache에 적용되며, 아이템 구매와 스테이지 종료 같은 설정된 이벤트에서 `/save-all`로 저장한다.

## Box 서버 소유권

`BOX_STATE`는 `/economy` snapshot에 포함되는 별도 aggregate다. `UpgradeBox`는 서버 catalog의 현재 레벨 비용만 사용해 gold 차감과 레벨 증가를 하나의 transaction으로 확정하고, `SelectBoxSkin`은 해금된 스킨만 선택할 수 있게 한다. 스테이지 클리어 시의 StageClear 스킨 해금도 `CompleteStage` transaction 안에서 함께 반영된다.

`BOX_STATE`가 없던 기존 서버 플레이어는 첫 server read에서 조건부로 서버 기본 row를 만들며, 유효한 기존 Stage 상태가 있으면 이미 클리어한 StageClear 조건까지 서버에서 다시 계산한다. 이 과정은 `box_progress.json`을 읽거나 이식하지 않는다.

## Resource 서버 소유권

`RESOURCE_STATE`는 `normalKey`, `epicKey`, `dungeonKey`, energy와 energy 회복 기준 시각을 별도 revision으로 가진다. `/economy`와 command patch에는 현재 서버 시각, 다음 회복 시각, 최대 energy, 회복 주기가 함께 포함된다.

`SERVER_ONLY_V1`에서 Unity는 `currency.json`의 key/energy를 읽거나 저장하지 않는다. 에너지 회복은 런타임 cache에서 진행되며 다음 전체 snapshot 저장 때 서버에 반영된다. 기존 서버 플레이어에게 row가 없으면 첫 server read에서 위의 중립 기본 row를 조건부로 만든다.

## 변경 규칙

V1 값은 불변이다. 시작 경험을 바꿀 때는 V1 상수를 수정하거나 기존 유저에게 자동 보정을 하지 않고 `NewPlayerBaselineV2`를 새로 만들고, 서버와 Unity 검증을 그 버전에 맞춰 추가한다.

`Docs/BackendContent/content.v1.json`은 이 계약을 포함한 버전 관리 콘텐츠 export다. CloudFormation의 Lambda catalog를 배포할 때는 export의 `contentVersion`과 baseline 값을 함께 반영한다.
