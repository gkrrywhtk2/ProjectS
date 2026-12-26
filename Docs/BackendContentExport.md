# 서버 콘텐츠 export

`Assets/Scripts/Editor/BackendContentExport`는 Unity의 ScriptableObject와 코드 상수를 서버가 읽을 JSON으로 내보낸다. 출력물은 기본적으로 `Docs/BackendContent/content.v1.json`이며, `contentVersion`은 시간 정보 없이 계산한 SHA-256이다. 같은 게임 규칙이면 같은 버전이 유지된다.

## 설정과 생성

`Assets/BackendContent/BackendContentExportSettings.asset`가 이 프로젝트의 export 설정 기준이다. 현재 hero progression 기본값은 `HeroHomeController`의 기본 직렬화 값(최대 레벨 10, 레벨당 exp 100, 등급별 gold 비용)으로 맞춰 두었다.

1. 설정 자산이 없는 새 브랜치에서만 Unity 메뉴 `ProjectS > Backend > Create Content Export Settings`를 실행한다.
2. HeroHomeController 또는 출시 밸런스가 바뀌면 설정 자산의 hero progression도 같은 변경에서 갱신하고 리뷰한다.
3. `stageProfilePathPrefixes`에는 실제 출시용 StageSpawnProfile 경로만 남긴다. 기본값은 일반 스테이지(1~5)와 DailyDungeon이며, 루트의 레거시 `StageSpawnProfile0`/`StageSpawnProfile_Basic20`은 제외한다.
4. `ProjectS > Backend > Export Content v1`을 실행하고, 생성된 JSON과 contentVersion을 backend 배포 입력으로 커밋한다.

## 영웅 구매 가격 변경

1. Unity에서 `Assets/Scripts/Hero/SO`의 해당 `HeroData` 에셋에 있는 `price`를 젬 단위로 수정하고 저장한다. 기본 지급 영웅은 0, 나머지는 양의 정수를 사용한다.
2. 에셋을 저장하거나 다시 가져오면 Unity가 Python 3으로 `Infrastructure/scripts/sync_hero_prices.py`를 실행한다. 가격만 바꾸면 기존 콘텐츠 JSON의 영웅 가격과 관련 버전, 서버 템플릿의 영웅 가격표와 관련 버전만 갱신된다. 수동으로 다시 생성하려면 `ProjectS > Backend > Sync Hero Prices`를 사용한다. 영웅 추가·삭제는 전체 콘텐츠 내보내기와 호환성 검토가 필요하다.
3. `python3 Infrastructure/scripts/sync_hero_prices.py --check`로 저장된 에셋과 생성 결과를 비교한다. 배포 스크립트도 이 검사를 수행한다. 에셋과 변경된 `Docs/BackendContent/content.v1.json`, `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`을 함께 검토하고 커밋한다. 서버 배포는 별도 작업이다.

DEV의 서버 관리 젬 구매는 서버가 가격 확인을 지원하는 경우에만 새 주문을 보낸다. 요청의 `expectedGemCost`와 서버 가격이 다르면 차감하지 않는다. 기존에 완료된 구매는 당시 영수증의 금액을 유지한다. 기존 구매 기록 판독용 가격은 현재 가격을 바꿀 때 수정하지 않는다. 일반 LIVE 경로는 기존처럼 앱에 포함된 영웅 가격으로 차감한다.

## 포함되는 서버 권위 콘텐츠

- 영웅 ID, 등급, 구매 gem 가격, 핵심 전투 스탯
- 영웅 강화 최대 레벨/경험치 규칙/등급별 gold 비용
- 룬 ID, 등급, 판매 gold, 효과
- 스킬 최대 레벨과 레벨별 exp/gold 비용
- 보상 item ID와 대상 스킬/룬/영웅 ID
- ShopBox 가격, draw count, weight, min/max 지급량
- 스테이지 보상 상자 테이블과 출시용 스테이지 해금 조건
- 일일 특가 가격, 결제 수단, 보상, weight
- Box 강화 레벨별 가격/체력

동일한 `itemId`를 가진 RewardItemData가 여러 개여도 서버 의미(item type, skill ID, rune ID, hero ID)가 같으면 하나로 정규화한다. 의미가 다르면 export가 실패한다. 빈 ID, 중복 hero/rune/box/daily-deal ID, 없는 보상 참조도 export를 막는다.

이 export는 배포 파일이지 런타임 클라이언트 저장본이 아니다. 백엔드는 이 파일을 버전별로 보관하고, 명령 요청의 `contentVersion`과 대조해야 한다.


## 영웅 조각 보상

`HeroExp` 보상은 `heroId`를 명시한다. 존재하지 않는 HeroData 대상과 동일 ItemId의 서로 다른 영웅 대상은 export 검증에서 거부한다. 기존 펑키의 `hero_enerzen_exp` ID는 유지한다.

Unity의 `ProjectS > Hero Fragments > Rebuild Catalog and Export` 실행 후 `python3 Infrastructure/scripts/sync_hero_reward_catalog.py`로 게임/관리 API 영웅 보상 목록과 콘텐츠 버전을 갱신한다. `--check`는 읽기 전용이며 배포 사전 검사에 포함한다. 이 명령은 실제 스테이지 보상표·상자 확률·원격 서버를 변경하지 않는다. 지급 경로·기존 진행 호환·검증/미검증 범위는 [영웅 조각 보상 문서](HeroFragmentRewards.md)를 따른다.


## 관리자 우편 전체 보상과 표시명

`MailRewardCatalogBuilder`는 Resources의 플레이어 경험치를 포함한 모든 RewardItemData와 모든 등급의 RuneData를 반영한다. `Docs/BackendContent/mail-rewards.v1.json`에는 실제 게임의 ko/en/ja 이름과 지급 대상을 export한다. 그다음 `python3 Infrastructure/scripts/sync_mail_reward_catalog.py`로 게임/관리 우편 목록과 이름을 갱신한다. `--check`는 누락·번역·대상을 검사하며 관리자 API 패키징에도 연결돼 있다. 상세와 DEV 배포 검증은 [관리자 우편 전체 보상](MailRewardCatalog.md)을 참고한다.


## 상자 티어 확률

2026-11-02 확정: 노말은 1티어 80%·2티어 20%, 에픽은 2티어 80%·3티어 20%다. 두 DropPool 에셋의 해당 티어 가중치는 4:1이다. 티어 내부는 균등하며 현재 각 16종이므로 개별 최종 확률은 5%·1.25%다. `GetSelectionWeight()`가 티어 가중치와 항목 수를 정수 가중치로 환산하므로 실제 추첨·정보 팝업·v1 export가 같은 최종 확률을 사용한다. 티어별 항목 수가 달라도 티어 확률은 유지하며 빈 티어 또는 정수 범위를 넘는 설정은 유효한 풀로 취급하지 않는다. JSON 스키마와 지급 수량은 그대로다. 영웅 조각의 상자 편입은 별도 보류 상태다.
