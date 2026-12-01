# 테이블 관리 (게임 비용·설정 값)

게임 안의 비용·설정 값을 서버 배포나 앱 업데이트 없이 AdminPortal의 **테이블** 메뉴에서 엑셀(CSV)로 바꾸는 구조다.

## 관리하는 표

| 표 ID | 내용 | 형식 | 서버가 쓰는 곳 |
|---|---|---|---|
| `hero_upgrade` | 히어로 레벨업 골드 (등급 4종 × 레벨 1~9) | `costId,currency,level,amount` | 히어로 레벨업 차감 |
| `box_upgrade` | 박스 레벨업 골드 (레벨 1~29) | `costId,currency,level,amount` | 박스 강화 차감 |
| `costs` | 프로필 이름 변경 젬, 스테이지 입장 에너지, 일일던전 입장 키 | `key,value[,description]` | 이름 변경 차감. 입장 비용은 클라이언트의 입장 가능 여부 확인에만 사용 |
| `energy` | 에너지 최대치, 1회 회복 시간(초) | `key,value[,description]` | 에너지 계산 전체 |

## 구조

| 위치 | 역할 |
|---|---|
| `project-s-<env>-player-state` 테이블 `system#table#<id> / CURRENT` | 표별 게시 값 (`{version, values}`). 행이 없으면 서버 내장 기본값 사용 |
| `system#table#<id> / HISTORY#<version>` | 게시 때마다 남는 불변 이력. 되돌리기에 사용 |
| 게임 Lambda (`project-s-dev-guest-crud.yml`) | `read_tables()`가 5초 캐시로 읽어 각 비용 함수(`hero_upgrade_gold_cost`, `box_upgrade_gold_cost`, `energy_max()` 등)에 적용. 클라이언트 응답의 `balance`에 표시용 값 포함 |
| 관리자 API (`Infrastructure/admin-api/src/tables.py`) | `/v1/tables…` — CSV 검증·미리보기·게시·되돌리기, 감사 로그(`TABLE_PUBLISHED` / `TABLE_ROLLED_BACK`), 멱등성, 버전 충돌 방지 |
| AdminPortal `/<env>/tables`, `/<env>/tables/<tableId>` | 목록, 다운로드·업로드·변경 비교·게시·이력 |
| Unity `ServerBalanceCache` | 서버가 내려준 값을 UI 표시·로컬 확인에 사용. 서버 값이 없으면 기존 로컬 값으로 폴백 |

표마다 버전이 따로 올라간다. 실제 차감은 항상 서버가 한다.

## CSV 규칙

- 레벨 표: 모든 등급·레벨 행이 있어야 한다. amount 1~100,000,000. 박스 최대 레벨(30)은 강화 불가라 표에 없다.
- 설정 표: 모든 key 행이 있어야 한다. 허용 범위는 포털의 현재 값 표에 표시된다(예: energy_max 1~1000).
- 중복·누락·범위 오류는 게시 전에 행 번호와 함께 표시된다. 엑셀 CSV(BOM, CRLF, 빈 행, `#` 주석)도 읽는다.

## DEV 값을 LIVE로 복사

LIVE 포털 화면(`/live/tables/<표>`)의 “DEV 값으로 LIVE 맞추기”에서 DEV에 게시된 값을 LIVE에 그대로 게시한다.

- 순서: “DEV 값과 비교” → 변경 내용 확인 → `LIVE` 입력 → “DEV 값을 LIVE에 적용”. admin 역할만 가능하다.
- 비교 후 DEV 값이 바뀌면 적용되지 않는다(`TABLE_SOURCE_CHANGED`). LIVE 버전이 달라져도 거부된다.
- 이력·감사 로그에 `TABLE_COPIED_FROM_DEV`와 DEV 버전이 남는다. LIVE에서의 되돌리기는 막혀 있고, 복사만 허용된다.
- 스위치: CloudFormation 파라미터 `EnableLiveTableCopy`(기본 false). `deploy_dev_admin_portal.sh`는 기본으로 true를 넘기며, `PROJECT_S_ENABLE_LIVE_TABLE_COPY=false`로 끌 수 있다.
- 권한: 관리자 API 역할에 LIVE PlayerState의 `system#table#*` 행과 LIVE 감사·멱등성 행(`GLOBAL`, `OPERATION#*`)에 대한 PutItem만 추가된다. 유저 데이터는 쓸 수 없다. 그 밖의 LIVE 쓰기는 계속 막혀 있다.

## 운영 절차

1. 포털에서 환경(DEV/LIVE)을 고르고 `테이블` 메뉴에서 표를 연다. 현재 값을 CSV로 내려받는다.
2. 엑셀에서 값 열(amount/value)을 수정해 UTF-8 CSV로 저장한 뒤 업로드한다. 변경 전후 비교와 경고(비용 역전, 5배 이상 변화)를 확인한다.
3. 게시한다(admin 역할만). 라이브는 `LIVE` 입력 확인이 필요하다. 게임 서버는 약 5초 안에 새 값을 쓴다.
4. 문제가 있으면 이력에서 이전 버전으로 되돌린다(새 버전으로 기록된다).

LIVE 포털이 조회 전용(`EnableLiveAdminReadOnly`)이면 라이브 게시·되돌리기는 막힌다. 미리보기는 허용된다.

## 최초 배포 순서 (코드 반영)

게시 전에는 기존 값과 동일하게 동작하므로 코드 배포만으로 유저에게 보이는 변화는 없다.

1. DEV: `Infrastructure/scripts/deploy_game_environment.sh` (PROJECT_S_ENVIRONMENT=dev) → 관리자 API/포털 배포 (`deploy_admin_portal.sh`) → 포털에서 게시·되돌리기 확인
2. LIVE: 포털에서 ServiceControl을 `HARD_MAINTENANCE`로 전환 → `deploy_game_environment.sh` (PROJECT_S_ENVIRONMENT=live) → 관리자 API/포털 배포 → 점검 해제(`OPEN`)
   (live 갱신 스크립트는 `HARD_MAINTENANCE`가 아니면 스스로 중단한다.)
3. 클라이언트 빌드는 새 `balance` 필드를 읽는 버전부터 표시 값이 따라간다. 이전 빌드는 기존 표시값을 쓴다(차감은 서버 값).

## 알려진 제약

- 스테이지 입장 에너지·일일던전 키는 서버가 입장 시점에 차감하지 않는다. 표 값은 클라이언트가 입장 가능 여부를 미리 확인할 때만 쓰인다.
- 에너지 최대치를 바꾸면 서버 계산과 클라이언트 표시는 따라가지만, 관리자 API의 유저 조회(`player_reader.py`)와 신규 유저 기본값(`NEW_PLAYER_INITIAL_ENERGY`)은 아직 고정 상수를 쓴다.
- 클라이언트는 `expectedGoldCost`를 보내지 않는다(서버는 선택 필드로 지원). 값이 바뀐 직후 화면에 이전 가격이 남아 있어도 실제 차감은 서버 값이다.
- 서버 `HERO_MAX_LEVEL`은 10, Main 씬의 `maxHeroLevel`은 20이다. 서버 표는 레벨 1~9만 다룬다.
- 관리자 API의 기본값 상수(`tables.py`)는 게임 Lambda 상수와 같아야 한다. `Infrastructure/tests/test_tables_admin_game_contract.py`가 어긋남을 잡는다.

## 서버 상태 토글 (활성화 ↔ 점검중)

- 관리자 페이지 `서비스 제어` 상단의 "서버 상태" 카드에서 `OPEN`(서버 활성화) ↔ `HARD_MAINTENANCE`(점검중)을 즉시 전환합니다. admin 전용이며 감사 로그에 기록됩니다.
- LIVE는 `LIVE`를 입력해야 버튼이 활성화됩니다. LIVE 쓰기는 CFN 파라미터 `EnableLiveServiceToggle`(배포 스크립트 기본 true, `PROJECT_S_ENABLE_LIVE_SERVICE_TOGGLE=false`로 끔)로 열리며, 서버는 admin + `OPEN`/`HARD_MAINTENANCE`만 허용합니다.
- 점검중에는 클라이언트의 서버 요청이 점검 팝업을 띄우고, 확인을 누르면 앱이 종료됩니다(저장 없음).
- 권장 순서: LIVE 점검중 전환 → 테이블 복사/게시 → 확인 후 활성화.

## 일일던전 보상 테이블 (골드 던전 / 젬 던전)

- 테이블 메뉴의 `골드 던전 보상`(`gold_dungeon`), `젬 던전 보상`(`gem_dungeon`)에서 레벨 1~9의 클리어/퍼펙트 클리어 보상을 CSV로 관리합니다. 형식은 `costId,currency,level,amount`이고 costId는 `gold_dungeon.clear`, `gold_dungeon.perfect`(젬은 `gem_dungeon.*`), currency는 각각 `gold`, `gem`입니다.
- 게시 전에는 기존 값(골드 500~1300, 젬 50~130)이 그대로 적용됩니다. 값은 1 이상이며, 퍼펙트가 클리어보다 낮거나 5배 이상 바뀌면 미리보기에서 경고합니다.
- 서버가 정산(`stage_reward_pairs`)할 때 이 표를 읽어 지급합니다. 클라이언트의 던전 선택 화면 예상 보상도 서버가 보낸 값(`balance.dungeonRewards`)으로 표시되며, 에셋의 보상 값은 서버 값이 오기 전의 기본값으로만 쓰입니다.
- 보상 아이템 종류(골드/젬)와 던전 레벨 수, 해금 조건은 이 표에서 바꾸지 않습니다(콘텐츠 export 대상).
- 배포: 게임 서버(`deploy_game_environment.sh`)와 관리자 포털(`deploy_dev_admin_portal.sh`)을 모두 배포하고 Unity 클라이언트를 다시 빌드해야 합니다.

## 스킬 레벨업 비용 테이블

- 테이블 메뉴의 `스킬 레벨업 비용`(`skill_upgrade`)에서 스킬 레벨 1~9 → 다음 레벨에 드는 골드(`skill_upgrade.gold`, currency `gold`)와 스킬 조각(`skill_upgrade.exp`, currency `piece`)을 CSV로 관리합니다. 모든 스킬에 같은 값이 적용됩니다.
- 게시 전 기본값은 골드 (레벨+1)×500, 조각 (레벨+1)×50 입니다.
- 서버가 이 값을 클라이언트에 내려주고(`balance.skillUpgradeGold/Exp`), 스킬 화면의 표시와 차감에 쓰입니다. 서버 값이 오기 전에는 기존 계산식이 쓰입니다.
- 주의: 현재 스킬 레벨업은 클라이언트가 처리하고 서버는 그 결과(스냅샷)를 저장하는 구조라, 서버가 비용을 강제 검증하지 않습니다. 서버 검증이 필요하면 `UpgradeSkill` 서버 명령을 따로 만들어야 합니다.
- 배포: 게임 서버(`deploy_game_environment.sh`)와 관리자 포털(`deploy_dev_admin_portal.sh`)을 배포하고, Unity 클라이언트를 다시 빌드해야 합니다.

## 스테이지 클리어 상자 보상 테이블

- 테이블 메뉴의 `스테이지 클리어 상자 보상`(`stage_box`)에서 메인 스테이지 클리어 상자 3개의 보상을 CSV로 관리합니다. 형식은 `stageId,box,itemId,count`이고, 한 상자에 아이템을 여러 개 넣으려면 같은 `stageId`/`box`로 행을 여러 개 만듭니다(행 순서가 표시 순서, 상자당 최대 8개).
- 상자가 열리는 조건(상자1 클리어, 상자2 체력 50% 이상, 상자3 체력 100% 클리어)과 존재하는 상자(1-1~1-9, 각 3개)는 이 표에서 바꾸지 않습니다. 모든 상자에 최소 1개 아이템이 있어야 합니다.
- 지급 가능한 itemId는 `gold`, `gem`, `normal_key`, `epic_key`, `dungeon_key`, `energe`, `skill_*_piece`, `hero_*_exp` 입니다(룬 등은 불가). count는 1 이상(골드는 최대 1억, 그 외 최대 100만)입니다.
- 서버는 상자 수령(`ClaimStageReward`) 시 이 표를 읽어 지급합니다. 이미 열려 있는(미수령) 상자도 수령 시점의 값으로 지급됩니다. 스테이지 선택 화면의 상자 보상 표시는 서버가 보낸 값(`balance.stageBoxRewards`)으로 표시되고, 에셋 값은 서버 값이 오기 전의 기본값입니다.
- 배포: 게임 서버와 관리자 포털을 배포하고 Unity 클라이언트를 다시 빌드해야 합니다.
