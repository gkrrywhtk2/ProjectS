# 서버 콘텐츠 export

`Assets/Scripts/Editor/BackendContentExport`는 Unity의 ScriptableObject와 코드 상수를 서버가 읽을 JSON으로 내보낸다. 출력물은 기본적으로 `Docs/BackendContent/content.v1.json`이며, `contentVersion`은 시간 정보 없이 계산한 SHA-256이다. 같은 게임 규칙이면 같은 버전이 유지된다.

## 설정과 생성

`Assets/BackendContent/BackendContentExportSettings.asset`가 이 프로젝트의 export 설정 기준이다. 현재 hero progression 기본값은 `HeroHomeController`의 기본 직렬화 값(최대 레벨 10, 레벨당 exp 100, 등급별 gold 비용)으로 맞춰 두었다.

1. 설정 자산이 없는 새 브랜치에서만 Unity 메뉴 `ProjectS > Backend > Create Content Export Settings`를 실행한다.
2. HeroHomeController 또는 출시 밸런스가 바뀌면 설정 자산의 hero progression도 같은 변경에서 갱신하고 리뷰한다.
3. `stageProfilePathPrefixes`에는 실제 출시용 StageSpawnProfile 경로만 남긴다. 기본값은 일반 스테이지(1~5)와 DailyDungeon이며, 루트의 레거시 `StageSpawnProfile0`/`StageSpawnProfile_Basic20`은 제외한다.
4. `ProjectS > Backend > Export Content v1`을 실행하고, 생성된 JSON과 contentVersion을 backend 배포 입력으로 커밋한다.

## 포함되는 서버 권위 콘텐츠

- 영웅 ID, 등급, 구매 gem 가격, 핵심 전투 스탯
- 영웅 강화 최대 레벨/경험치 규칙/등급별 gold 비용
- 룬 ID, 등급, 판매 gold, 효과
- 스킬 최대 레벨과 레벨별 exp/gold 비용
- 보상 item ID와 대상 스킬/룬 ID
- ShopBox 가격, draw count, weight, min/max 지급량
- 스테이지 보상 상자 테이블과 출시용 스테이지 해금 조건
- 일일 특가 가격, 결제 수단, 보상, weight
- Box 강화 레벨별 가격/체력

동일한 `itemId`를 가진 RewardItemData가 여러 개여도 서버 의미(item type, skill ID, rune ID)가 같으면 하나로 정규화한다. 의미가 다르면 export가 실패한다. 빈 ID, 중복 hero/rune/box/daily-deal ID, 없는 보상 참조도 export를 막는다.

이 export는 배포 파일이지 런타임 클라이언트 저장본이 아니다. 백엔드는 이 파일을 버전별로 보관하고, 명령 요청의 `contentVersion`과 대조해야 한다.
