# 영웅 조각 보상 등록과 지급

작업일: 2026-11-02. 사용자 후속 범위는 **지급 구조와 검증까지**이며, 영웅 조각의 실제 스테이지 보상표·상자 편입·확률·수량 변경은 보류한다. 서버 코드와 배포 입력은 준비했으나 원격 서버에 배포하지 않았다.

## 등록된 아이템

`RewardItemType.HeroExp`와 `RewardItemData.HeroData`를 사용한다. 조각 수량은 해당 영웅의 저장 EXP에 적립하며 자동 해금·자동 레벨업·선택 영웅 변경은 하지 않는다. 미보유 영웅과 최대 레벨 영웅도 저장 상한 1,000,000까지 적립한다. 중복 스택도 합산하여 상한을 검사하고, 초과하면 지급 전에 실패한다.

| 영웅 표시명(ko/en/ja) | 아이템 ID | 대상 영웅 ID |
| --- | --- | --- |
| 모키 / Moki / モキ | `hero_cozic_exp` | `hero_cozic` |
| 덩크 / Dunk / ダンク | `hero_dunk_exp` | `hero_dunk` |
| 펑키 / Funky / ファンキー | `hero_enerzen_exp` | `hero_enerzen` |
| 이그니 / Igni / イグニ | `hero_firero_exp` | `hero_firero` |
| 캐논 / Cannon / キャノン | `hero_hook_exp` | `hero_hook` |
| 테코 / Teco / テコ | `hero_opti_exp` | `hero_opti` |
| 수리 / Suri / スーリ | `hero_shuri_exp` | `hero_shuri` |
| 피코 / Pico / ピコ | `hero_soni_exp` | `hero_soni` |

새 7종은 `Assets/Scripts/Stage/Result/RewardsItem/HeroExp/`에 등록했다. 기존 펑키 에셋과 GUID·ID·출석 7일차 50개는 유지한다. 아이콘은 기존 HeroData의 카드 스프라이트를 재사용하고 이름·설명은 Reward 테이블의 실제 ko/en/ja 문구로 연결한다. 폰트/TMP·화면의 텍스트 역할·수령 수량의 원본 유지 정책은 변경하지 않았다.

## 지급 경로

- 클라이언트 공통 지급: `ResultRewardGrantService` → `HeroProgressManager.TryAddExp`. 영웅 참조·진행 데이터·중복 스택 합산 상한을 사전 검사한다. 룬이 없는 보상은 룬 인벤토리 적재 검사를 실행하지 않는다.
- 현재 노말/고급 상자: 기존 클라이언트 추첨·공통 지급·서버 스냅샷 저장 경계를 유지한다. 상자 추첨의 서버 권위 전환은 이번 범위에 포함하지 않는다.
- 서버 전투 정산: `ProgressionGame.settle` → `apply_reward_grant`. 영웅 상태의 버전 조건부 쓰기와 전투 정산·재화·스테이지 기록·영수증을 같은 DynamoDB 트랜잭션으로 커밋한다. 충돌 시 최신 데이터를 읽어 재시도한다.
- 서버 일회성 상자/기존 스테이지 명령: `claim_stage_reward`와 `complete_stage`도 영웅 상태를 같은 수령 트랜잭션에 포함하고 응답에 반영한다.
- 출석: 7일차 펑키 50개를 유지하면서 영웅 대상은 카탈로그로 해석한다. 다른 영웅 설정도 처리 가능하며 상한 초과 시 출석 수령 기록을 남기지 않는다.
- 우편: 게임 API와 관리 API의 지원 목록에 8종을 등록했다. 기존 일반 영웅 EXP 지급 경로를 재사용한다.

## 등록·배포 입력 갱신 순서

1. 보상 에셋에 고유 ItemId, `HeroExp`, 실제 HeroData, 아이콘, ko/en/ja 번역을 지정한다. ID에서 대상 영웅을 추측하지 않는다.
2. Unity 메뉴 `ProjectS > Hero Fragments > Rebuild Catalog and Export`를 실행한다. `MailRewardCatalog`와 `Docs/BackendContent/content.v1.json`을 갱신한다. export는 `heroId`를 포함하고 없는 대상 영웅·대상이 다른 동일 아이템 ID를 거부한다.
3. `python3 Infrastructure/scripts/sync_hero_reward_catalog.py`로 게임/관리 서버의 영웅 보상 목록과 콘텐츠 버전을 동기화한다. `--check`는 읽기 전용이며 실제 배포 스크립트의 사전 검사에도 연결했다. 이 도구는 보상표·확률과 다른 타입의 지원 목록을 바꾸지 않는다.
4. Unity 메뉴 `ProjectS > Hero Fragments > Run Reward Tests`와 관련 Python 테스트를 실행한다. 캡처 메뉴는 원본 Main의 보상 팝업을 별도 preview scene에 복제하고 실제 `ItemReward_Popup.Open`으로 바인딩한다.
5. 게임 API 템플릿·관리 API·`project_s_progression`이 포함된 도메인 레이어를 같은 변경으로 배포하고, 별도 테스트 계정의 온라인 지급/재접속을 확인한다. 이번에는 실행하지 않았다.
6. 이후 승인한 수량·위치가 정해지면 일회성 보상은 `StageRewardBoxTable`, 클리어 보상은 `StageSpawnProfile.ResultReward`에 연결한다. 일반/퍼펙트 클리어는 별도 목록이며 합산하지 않는다.
7. 노말 상자 확률은 별도 확정 후 `ShopBoxDropPool`에 연결한다. 현행 방식은 티어 가중치 추첨 → 티어 안 균등이다. 2026-11-02 후속 지시로 기존 노말/에픽 보상의 낮은 티어·높은 티어 확률은 각각 80%·20%이며, 영웅 조각의 실제 편입·확률·수량은 계속 보류한다. 양수 weight의 크기로 티어 안 확률을 조정할 수 없다.

영웅 보상 메타데이터 추가로 stageContentVersion이 바뀌지만 기존 진행 데이터의 의미는 같다. 서버는 직전 `5648ce51…` 버전의 저장된 스테이지 기록을 호환 목록으로 인정하고 조건부 쓰기는 실제 읽은 contentVersion과 비교한다. 진행·수령 기록을 초기화하거나 재지급하지 않는다. 무관한 임의 버전은 허용하지 않는다.

## 검증과 한계

- 원본 Unity 6000.3.13f1 Editor의 Edit Mode **46/46** 통과. 8종 등록/카탈로그/번역/대상별 지급/저장 후 재로드/미보유 보존/중복 스택 상한/일회성 수령 재시도/임시 노말 드랍 풀의 실제 조각 추첨과 표시 확률/export 오류 검출 및 기존 상자 확률·초기 계정·서버 스냅샷 회귀를 포함한다. 공통 지급 디스패치는 로컬 테스트 저장소로 검사하며 실제 온라인 구매나 PlayerLoop 검증을 뜻하지 않는다.
- 서버 전투 정산 통합 테스트 **37/37** 통과. Moto DynamoDB에서 같은 정산 재요청, 영웅 버전 충돌, 상한 초과 시 전체 취소, 이전 stageContentVersion의 일회성 상자 단일 지급, 응답 후 재조회 및 8종 대상별 적립을 검사한다.
- 출석 테스트 **7/7**, 실제 export/서버 목록 테스트 **3/3**, 관리 API 테스트 **77/77** 통과.
- Infrastructure 전체는 **114개 중 113개 통과**, 기존 `test_mail.MailClaimTests.test_admin_game_and_unity_catalogs_agree` 1개 실패. 작업 전 HEAD에도 존재하는 룬 `101102/101103/102102/102103/103102/103103`의 보상 에셋과 서버 우편 지원 목록 불일치다. 영웅 8종의 export·게임·관리 서버 매핑은 별도 검사를 통과했다. 기존 룬 지원 범위는 확장하지 않았다.
- Unity 원본 씬·실제 스테이지 보상표·상자 에셋·기존 펑키 보상·타이포그래피 에셋의 해시 보존을 검사했다. 작업 시작 전부터 존재하던 `NotoSansKR-Bold SDF.asset`의 사용자 변경은 유지한다.

| 언어 | 검사 결과 |
| --- | --- |
| 한국어 | 실제 번역 및 보상 팝업 8종 × 두 비율 16장. 자동 글자 경계/잘림 검사 0건. 모키 대표 캡처 시각 확인. 기존 한국어 폰트/프로필 보존. |
| 영어 | 실제 번역 및 보상 팝업 8종 × 두 비율 16장. 자동 글자 경계/잘림 검사 0건. Cannon 대표 캡처 시각 확인. |
| 일본어 | 실제 번역 및 보상 팝업 8종 × 두 비율 16장. 자동 글자 경계/잘림 검사 0건. スーリ 대표 캡처 시각 확인. |

캡처는 1170×2532와 1170×2080의 격리 렌더이며 모든 캡처를 사람이 검수했다는 뜻은 아니다. 실제 전투/상자 온라인 동선·실제 Play Mode 풀링/씬 이동·iOS 실기기·원격 배포는 미검증이다. 증거는 `Logs/HeroFragments/`의 테스트 결과·캡처·소스 해시·보존 결과를 참고한다.


## 2026-11-02 관리자 우편 후속 작업

이 문서의 초기 검증 이후 [관리자 우편 전체 보상 작업](MailRewardCatalog.md)에서 49종 전체의 이름/지급 지원을 연결하고 DEV 관리자페이지·게임 서버에 배포했다. 위에 기록한 기존 룬 목록 불일치 1건은 이 후속 작업에서 해결됐으며 Infrastructure 전체 119/119, 관리 API 77/77, 관련 Unity 85/85를 통과했다. 영웅 조각의 실제 상자 편입·확률·수량과 스테이지 보상표는 계속 보류 상태다. 기존 상자 보상의 티어 확률 변경은 [상점 기획의 내부 보상 티어](md/ShopPlanning.md#내부-보상-티어-2026-11-01)를 따른다.
