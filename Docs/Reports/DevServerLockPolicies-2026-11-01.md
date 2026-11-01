# dev 서버 잠금·제한 정책 검토 보고서

후속 변경: 사유·우편 다국어 입력 강제 조건은 [관리자 입력 간소화 기록](AdminInputSimplification-2026-11-01.md)에서 제거했다. 아래 표는 조사 시점의 정책 목록을 보존한다.

확인 기준: 2026-11-01 21:32 KST의 AWS dev 배포본과 운영 설정. 목적은 **삭제·완화·유지할 정책을 결정하는 것**이다. 이번 조사에서는 서버 설정, 사용자 데이터, 게임 코드를 변경하지 않았다.

## 1. 먼저 결정할 항목

현재 서버에는 콘텐츠 해금뿐 아니라 입장료, 성장 상한, 보상 조건, 전투 세션, 접속 버전 제한이 각각 존재한다. 한 군데의 `CONTENT_LEVEL_LOCKED` 검사만 없애면 다른 조건과 클라이언트 UI 잠금이 계속 남는다.

| 우선 검토 | 현재 상태 | 제안하는 결정 |
|---|---|---|
| G01 콘텐츠 레벨 제한 | 골드·젬 던전 Lv.2, 시즌 보스 Lv.5 | 개발 동선에 불필요하면 **dev에서 해제**. 정식 게임의 성장 설계와 별도로 결정 가능 |
| G03 스킬 레벨 해금 | 토네이도 Lv.3, 화염 분출 Lv.5, 배럴 롤 Lv.7, 강화 서클 Lv.10 | 모든 출시 스킬을 처음부터 쓸지 결정. 조각 수집·영구 강화와 해금은 별도 조건 |
| G05·G06 스테이지 순차 해금 | 일반 스테이지와 일일 던전 난이도 모두 선행 클리어 필요 | 일반 스테이지와 일일 던전을 각각 유지/삭제 선택 |
| G07 룬 슬롯 레벨 제한 | 1~3번 기본, 4번 Lv.5, 5번 Lv.10, 6번 Lv.15 | **상충 조건 우선 수정**. 서버 영웅 상한은 Lv.10이므로 정상 성장으로 6번 슬롯을 열 수 없음 |
| O05 보스 전용 최소 빌드 | 일반 접속 기준과 별도로 빌드 213341510 요구 | dev에서 별도 제한을 유지할 필요 검토. 일반 접속 정책과 통합하는 방향 권장 |
| E03 에너지 우편 수령 제한 | 수령 후 에너지가 30을 넘으면 수령 거절 | 초과 보관/일부 수령/현재 방식 중 선택. 단순 보상 지급 실패를 줄일 후보 |
| D01 관리자 데이터 수정 제한 | 전투 중 수정 금지. 새 전투 경로는 만료 여부도 검사하지 않음 | 만료된 전투의 복구 수단 추가 검토. 정상 전투와 동시에 수정하는 것은 계속 차단 권장 |
| O10 구형 전투 최소 시간 | 일반 400초·던전 200초가 지나야 구형 완료 API 허용 | 현재 주 경로에는 적용되지 않음. 구형 경로 사용 여부 확인 후 제거/폐기 후보 |

위 제안은 조사 의견이며 승인된 변경 사항이 아니다. 항목 ID로 삭제 범위를 지정할 수 있다. 중복 지급 방지, 소유권, 동시 저장 충돌 처리는 뒤의 I 항목으로 따로 분리했다.

## 2. 실제 배포에서 확인한 사실

| 대상 | 확인 결과 |
|---|---|
| 환경 | AWS 계정 820697997074 / ap-northeast-2 / dev |
| 게임 API | `project-s-dev-guest-crud`, 마지막 변경 2026-11-01 21:28:15 KST |
| 게임 도메인 레이어 | `project-s-dev-boss-season-domain:8`, 진행 정책 `player-level-v2` |
| 게임 코드 대조 | 배포 `index.py`와 저장소 CloudFormation 인라인 코드가 동일. 내려받은 도메인 Python 모듈 8개도 저장소와 모두 동일 |
| 관리자 API | `project-s-dev-admin-api`, 마지막 변경 2026-10-29 16:02:29 KST, 연결 도메인 레이어는 4 |
| 관리자 정책 불일치 | **배포된 관리자 `player_mutations.py`는 v1: 던전 3/5, 보스 10. 로컬 관리자 소스와 게임 배포본은 v2: 던전 2/2, 보스 5** |
| 일반 접속 제어 | `OPEN`, iOS·Android·macOS 모두 최소 버전 0.1.0 / 최소 빌드 1 |
| 현재 보스 시즌 | `season-02`, `ACTIVE`, 2026-11-01 00:00 ~ 2026-12-01 00:00 KST, 전투 180초, 최소 빌드 213341510 |
| 다음 보스 시즌 | `season-03`, `PLANNED`, 2026-12-01 ~ 2027-01-01 KST, 최소 빌드도 213341510 |
| 현재 로컬 클라이언트 | 설정 에셋의 빌드 215666387로, 조사 시점 보스 최소 빌드보다 높음. 실제 설치된 기기의 빌드까지 확인한 것은 아님 |

**관리자 기준이 오래됐다는 사실이 곧 기존 사용자의 재잠금을 뜻하지는 않는다.** 관리자 보정은 이미 지급된 콘텐츠 권한을 합집합으로 보존하며, 게임 API도 v2 권한을 재계산한다. 다만 관리자가 새 진행 레코드를 만들거나 보정할 때 다른 기준을 적용하므로, 정책을 삭제하거나 완화할 때 관리자 배포도 함께 맞춰야 한다.

이전 일일 던전 오류의 원인이었던 게임 레이어 v1의 던전 3/5 제한은 앞선 수정으로 v2에 반영된 상태다. 이번 보고서는 **수정 이후에도 남아 있는 제한**을 대상으로 한다.

## 3. 콘텐츠·성장 잠금

`플레이어 레벨`은 계정 레벨, `영웅 레벨`은 개별 영웅의 영구 레벨이다. 전투 안에서 오르는 레벨과 구분해야 한다.

| ID | 정책과 현재 값 | 차단 상황 / 서버 근거 | 삭제·완화 시 영향 및 함께 수정할 곳 |
|---|---|---|---|
| G01 | 콘텐츠 해금: 일반 Lv.1, 골드 Lv.2, 젬 Lv.2, 보스 Lv.5 | 진행 데이터의 `unlockedContentIds`에 없으면 입장 거절, `CONTENT_LEVEL_LOCKED`. S01 `start` | 서버 허용만 바꾸면 클라이언트 잠금이 남을 수 있음. `level_rights`, 기존 계정 권한 갱신, 관리자 정책, C01·C02를 함께 변경 |
| G02 | 콘텐츠 탭 전체는 플레이어 Lv.2부터 표시/진입 | **클라이언트 조건**. 서버의 콘텐츠별 권한과 별개로 `CanAccessContents()`가 레벨만 검사. C02 | G01을 해제해도 Lv.1은 탭에서 막힐 수 있음. 탭, 바로가기, 토스트도 함께 변경 |
| G03 | 출시 스킬의 계정 레벨 해금: 0·1·3·4·5·6 → Lv.1, 9 → Lv.3, 7 → Lv.5, 8 → Lv.7, 10 → Lv.10 | 서버가 `unlockedSkillIds`와 `isOwned`를 관리. 조각을 받아도 소유권이 자동으로 생기지 않음. S01 `level_rights`·`protect_snapshot`, S02 `SKILL_CATALOG` | 처음부터 소유로 줄지, 조각 수집 후 획득으로 바꿀지 먼저 결정. 서버 진행·초기 상태·관리자·스킬 정의·알림 C01·C04 동시 수정 |
| G04 | 미출시 스킬 2: 전기 충격 비활성 | 카탈로그 `released=false`, 요구 레벨 int 최대값. 관리자도 신규 지급 거부. S02·S06 | 레벨 제한 삭제에 포함해 자동 출시하지 않는 것이 적절. 사용 가능 상태와 스킬 완성도를 별도 확인 |
| G05 | 일반 스테이지 순차 해금 | 1-2는 1-1, 2-1은 1-9 등 선행 클리어 필요. 서버 5개 지역 × 9단계. `STAGE_LOCKED`. S01 `start`, S02 `STAGE_CATALOG` | 전 지역·단계 직접 선택 가능해짐. 서버 카탈로그와 C03 선행 조건을 함께 수정 |
| G06 | 골드·젬 던전 난이도 순차 해금 | 각 던전 1단계는 선행 조건 없음. 2~9단계는 같은 던전 이전 단계 클리어 필요. G01과 별개. S01·S02 | 던전을 열어도 고난도가 잠기는 현상을 없앨지 결정. 골드/젬 각각 독립 선택 가능 |
| G07 | 영웅 룬 슬롯 6개: 요구 영웅 레벨 1 / 1 / 1 / 5 / 10 / 15 | `EquipRune` 및 구형 룬 이관 중 슬롯 검사, `LOCKED`. S02 `slot_is_unlocked` | 영웅 상한 10과 6번 슬롯 요구 15가 충돌. 슬롯 조건 완화 또는 영웅 성장 확장이 필요. C05와 관리자 장비 정리도 함께 수정 |
| G08 | 영웅 영구 레벨 상한 10 | `UpgradeHero`가 `MAX_LEVEL`, 정상 영웅 데이터 검증도 10 초과를 거부. S02 `normalized_hero_progress_by_id`·`upgrade_hero` | 검사 한 줄만 지우면 상위 레벨이 데이터 오류가 됨. 성장 곡선·스탯·카탈로그·정규화·UI를 함께 확장 |
| G09 | 박스 영구 레벨 상한 30 | 30레벨 업그레이드 비용 0을 상한 표시로 사용, `BOX_MAX_LEVEL`. 저장 스키마도 1~30. S02 | 상한 삭제만으로 31레벨 데이터가 생기지 않음. 비용·HP·스킨·클라이언트 ClampLevel까지 확장 필요 |
| G10 | 박스 스킨 해금 | 4000 기본 / 4001은 1-5 클리어 / 4002는 1-9 클리어 / 4003·4004·4005는 박스 Lv.10·20·30. `BOX_SKIN_LOCKED`. S02 | 모두 기본 해금 가능. 이미 선택된 스킨·기존 권한은 보존하고 서버 스킨 상태와 C06 표시를 같이 수정. 4000은 데이터에 1-2 조건이 있어도 기본 스킨 예외가 우선함 |
| G11 | 스테이지 보상 상자 해금 및 완벽 클리어 보상 | 클리어 후 상자 1/2/3은 HP 0% / 50% / 100% 기준. 메인 클리어 보상도 HP 100%와 그 외로 분기. `REWARD_BOX_LOCKED`. S01 `settle`, S02 `claim_stage_reward` | 체력 조건 삭제와 중복 수령 허용은 다른 결정. 조건을 없애도 상자별 1회 수령 기록은 보존 가능. 일일 던전 즉시 보상은 현재 완벽/일반 값이 동일 |
| G12 | 플레이어 EXP 지급 자격 | 일반 클리어 EXP + 첫 클리어 보너스 1회. 일반 패배는 보고 시간 ≥60초 및 ≥1웨이브일 때만 일부 EXP. 던전은 클리어만. 보스는 유효 피해가 있는 Clear에 KST 하루 1회 60 EXP. GiveUp은 0. S01 `settle` | 입장 차단이 아니라 성장 보상 제한. 패배 EXP·보스 일일 제한을 독립적으로 완화 가능. 보스 0피해도 정산 자체는 허용됨 |
| G13 | 플레이어 레벨 상한 30 | 필요 EXP `5L²+25L+70`, 30 도달 후 EXP 0, 추가 적용 EXP 0. S01 `grant` | 콘텐츠 잠금을 지워도 이 상한은 남음. 확장 시 관리자 레벨 검증·표시·보상 설계도 변경 |

스킬 ID 대응: 0 수리검, 1 디스코볼, 3 화염구, 4 끈적한 부패구, 5 볼 라이트닝, 6 물대포, 7 화염 분출, 8 배럴 롤, 9 토네이도, 10 강화 서클. 이름보다 ID를 변경 기준으로 사용한다.

기존 계정 이관에도 주의가 필요하다. 현재 `refresh_content_rights`는 콘텐츠 권한을 갱신하지만 스킬 권한을 새 기준으로 즉시 재계산하지 않는다. G03을 완화한다면 기존 계정의 `unlockedSkillIds`와 스킬 소유 상태를 갱신하는 경로도 명시적으로 추가해야 한다.

## 4. 재화·보상·수용량 제한

| ID | 정책과 현재 값 | 실제 동작 / 근거 | 삭제·완화 영향 |
|---|---|---|---|
| E01 | 일반 입장 에너지 5, 골드·젬 던전 공통 던전 키 1, 보스 입장 비용 0 | S01 `start`, 부족 시 `NOT_ENOUGH_ENERGY` / `NOT_ENOUGH_DUNGEONKEY` | dev 무료 입장 여부 결정 가능. 차감과 입장 취소 환불을 함께 수정해야 함. 던전은 별도 서버 일일 횟수보다 **보유 키 수량**으로 입장을 제한 |
| E02 | 에너지 자연 회복 상한 30, 300초당 1 | S02 `materialized_resource_values`. 30 이상이면 회복 중단. 이미 저장된 초과 에너지를 이 함수가 30으로 깎지는 않음 | 회복 상한과 보유 상한을 분리할지 결정. 상한 변경 시 클라이언트 타이머·최대치·스냅샷 검증도 변경 |
| E03 | 에너지 우편 수령 후 30 초과 금지 | S02 `mail_reward_changes`, `MAIL_REWARD_FULL`. 예: 25 보유 +10 우편은 거절 | 초과 보관을 허용하거나 일부 수령 기능 필요. G01 제거와 무관한 보상 수령 차단 |
| E04 | 영웅 구매 젬 비용 | shuri 0, cozic/dunk/soni 1000, hook/opti 1500, enerzen 2000, firero 3000. `PurchaseHero`, S02 | dev 기본 소유/무료 구매로 바꿀 수 있음. 가격을 없애더라도 이미 소유한 영웅의 중복 구매 처리 필요 |
| E05 | 영웅 업그레이드 EXP·골드 조건 | 요구 EXP는 **현재 영웅 레벨 ×100**. 골드 `기본 + 증가량×(현재 레벨−1)`: Normal 100/+20, Rare 150/+30, Epic 200/+40, Legend 300/+50. S02 `upgrade_hero` | 성장 상한 G08과 별도. 무료 강화/EXP 면제는 각각 선택 가능 |
| E06 | 박스 강화 골드·이름 변경 비용 | 박스 Lv.1 강화 1000부터 레벨당 +100, Lv.29 강화 3800. 이름 변경 젬 300. S02 `upgrade_box`·`rename_profile` | 비용만 0으로 바꾸면 박스는 `BOX_MAX_LEVEL`로 처리되므로 무료 강화 로직도 수정 필요 |
| E07 | 룬 수용량 | 총 인스턴스 1000, 인벤토리 종류별 스택 최대 100종. 우편·이관·장비 해제/교체 경로에 `INVENTORY_FULL`. S02 | 실제 카탈로그는 24종이라 현재 100종 한도는 통상 먼저 닿지 않음. 1000개 보유 한도는 별개. 무제한 대신 저장 크기·UI·목록 처리량과 함께 확대 |
| E08 | 출석 보상 KST 하루 1회, 7일 순환 | `ClaimDailyLogin`, `DAILY_LOGIN_ALREADY_CLAIMED`. S02 | 개발용 날짜/출석 리셋이나 반복 수령 모드로 대체 가능. **일일퀘스트와 다른 기능** |
| E09 | 우편 만료·취소 후 수령 불가 | `MAIL_EXPIRED` / `MAIL_CANCELLED`. 관리자 일반 우편 유효기간은 생성 시점 +60초 이상, 90일 이하. 보스 시즌 보상 우편은 30일. S02·S04·S06 | 만료 기한을 늘리거나 없애는 결정과 수령 영수증 보존 정책을 함께 검토 |
| E10 | 우편 수량·아이템 허용 목록 | 우편당 룬 10개, 에너지 30개, 그 외 1,000,000개까지. 등록된 보상 ID만 허용. S02·S06 | 대량 테스트 지급을 방해할 수 있음. 수량 정책과 지원되지 않는 아이템은 구분해 수정 |
| E11 | 보스 시즌 순위별 보상 자격 | 현재 설정은 1·2·3위, 4~10위, 11~100위 고정 보상 우선. 그 밖에는 상위 10/20/30/50% 보상이며 해당 구간 밖에는 보상 없음. 백분위 인원은 올림 계산. S04 `reward_for` + 현재 시즌 설정 | 모든 참가자에게 기본 보상을 줄지 결정 가능. 보스 일일 EXP G12와 별개. 점수 0의 신규 기록은 순위 행을 만들지 않으므로 단순 참가만으로 시즌 보상 대상이 되지는 않음 |

EXP 세부값: 일반 기본 EXP는 `100+20×(9×(지역−1)+단계−1)`, 첫 클리어 보너스는 그 절반. 던전 Clear EXP는 `60+10×(단계−1)`. 보스 일일 EXP 기준은 시즌이 아닌 계정/환경 범위라 시즌이 바뀌어도 같은 KST 날짜에 재지급되지 않는다.

## 5. 전투 세션·시즌·서비스 접속 제한

| ID | 정책과 현재 값 | 차단 상황 / 근거 | 삭제·완화 시 고려사항 |
|---|---|---|---|
| O01 | 계정당 진행 전투 1개 | 미만료 PREPARING/RUNNING 전투가 있으면 `BATTLE_RUN_ALREADY_ACTIVE`. S01 `start` | 강제 종료 뒤 잔여 전투가 개발 입장을 막을 수 있음. 다중 전투 허용보다 복구/종료 동선 개선을 우선 검토 |
| O02 | 새 전투 유효기간 2시간 | 준비→시작→정산 상태 순서 및 만료 검사. 기한 후 Clear/Defeat 정산 거절, GiveUp 정산은 허용. S01 | 장시간 중단/디버깅 시 영향. 기한 완화는 가능하나 오래된 결과와 현재 계정 변경을 조정해야 함 |
| O03 | 입장 취소 환불은 PREPARING에서만 | RUNNING 이후에는 시간이 지나도 준비 취소 환불 불가. S01 `cancel` | dev에서 복구 명령을 별도로 두는 선택 가능. 무조건 환불은 사용한 입장료 반환까지 의미 |
| O04 | 활성 보스 시즌·시간 창 | 현재 시즌 ID, ACTIVE, 시작≤현재<종료 필요. 종료 전 `전투 시간+10초`보다 시간이 적으면 신규 입장 금지. 현재 180초라 종료 전 190초 구간. 점수 신규 제출도 시즌 종료 후 거절. S03·S04 | 상시 테스트 시즌/종료 유예로 완화 가능. 시즌 경계 삭제는 랭킹 집계·보상 정산 기준을 다시 정해야 함 |
| O05 | 보스 전용 최소 빌드 | 현재/다음 시즌 모두 213341510 미만이면 `UPDATE_REQUIRED`. S03 + DynamoDB 읽기 확인 | 일반 최소 빌드 1을 통과해도 보스만 막힐 수 있음. 현재 로컬 빌드는 이 기준을 통과. 시즌별 별도 기준을 없앨지 결정 |
| O06 | 랭킹 제외 계정은 해당 시즌 보스 입장/점수 제출 금지 | 개인 시즌 순위 상태 REMOVED면 `BOSS_RANKING_REMOVED`. S03 | 랭킹 숨김만 원한다면 입장 차단과 분리하는 후보. 기존 제재 기능에 미치는 영향 확인 |
| O07 | 전체 서비스 모드 | OPEN / UPDATE_REQUIRED / SOFT_MAINTENANCE / HARD_MAINTENANCE / READ_ONLY. S02 `enforce_service_access` | 조사 시점 OPEN. 점검 때도 개발 플레이를 허용할 별도 예외/환경 분리가 필요한지 결정 |
| O08 | 플랫폼별 최소 버전·빌드 및 환경 일치 | 미달/환경 불일치 시 `CLIENT_UPDATE_REQUIRED`. 알려지지 않은 플랫폼/잘못된 메타데이터도 통과하지 못할 수 있음. S02 | 현재 최소 0.1.0·빌드1. 버전 제한 완화와 dev/live 환경 분리는 별도로 판단 |
| O09 | 명령별 콘텐츠 버전 정확히 일치 | 영웅·스테이지·박스 등의 기대 해시가 다르면 `CONTENT_VERSION_MISMATCH`. S02 `require_content_version` | 기획 데이터만 바꿔도 구매/강화/보상 명령이 막힐 수 있음. 삭제보다 정책 데이터 배포 동기화 또는 명시적인 호환 버전 범위가 적절 |
| O10 | 구형 전투 완료 최소 실제 시간 | `/commands` StartStageRun → CompleteStage에서 일반 400초, 던전 200초 전 완료 거절, `STAGE_RUN_TOO_SHORT`. S02 | **현재 서버 진행 활성 경로 `/battle-runs`에는 최소 실제 시간 제한이 없음.** 구형 경로의 제한을 현재 에러 원인으로 단정하면 안 됨 |

서비스 모드의 세부 예외도 있다. READ_ONLY는 일부 GET만 허용하며 `/player-progression`은 허용 목록에 없다. SOFT_MAINTENANCE는 지정된 유예 시각 전까지 구형 정산 명령, `StageEnded` 저장, 새 전투의 settle/cancel/acknowledge를 허용한다. HARD_MAINTENANCE에는 이 정산 예외가 없다. 따라서 점검 모드 종류를 바꾸면 이미 시작한 전투의 마무리 가능 여부도 달라진다.

현재 클라이언트는 백엔드 세션 Ready일 때 새 전투 진행을 사용한다. C07 `RequiresRemoteStageRun`은 이 경우 구형 경로를 사용하지 않도록 되어 있다. 새 경로는 보고 elapsed 0~7200초, HP 0~1000, 웨이브 범위와 Clear 시 전체 웨이브 완료 등을 검사한다. **최소 실제 전투 시간 검사와 결과 형식 검사는 서로 다른 조건**이다.

## 6. 보존하거나 대체 설계가 필요한 검증

이 항목들도 요청을 거절하지만, 성장 동선을 잠그는 정책과는 목적이 다르다. 기능을 바꾸려면 해당 데이터 계약도 같이 바꿔야 한다.

| ID | 검증 | 현재 영향 | 검토 의견 |
|---|---|---|---|
| I01 | 영웅·룬 소유권, 장비 위치/중복 검사 | 미소유 선택·판매·장착, 다른 위치의 룬 사용을 거절. S02 | 레벨 잠금 제거와 독립적으로 유지 가능 |
| I02 | 요청 ID·영수증·전투별 1회 정산 | 같은 요청 재시도는 재지급 없이 결과 재사용. 다른 내용에 ID 재사용은 거절. 보스 티켓도 진행 전투 1개에만 연결. S01·S03 | 유지 권장. 제거 시 중복 재화/EXP 지급 및 중복 차감 가능 |
| I03 | 예상 리비전과 트랜잭션 조건 | `STATE_REVISION_CONFLICT`, `PROGRESSION_REVISION_CONFLICT` 등. 오래된 화면이 최신 저장을 덮지 못하게 함. S01·S02 | 유지하면서 재조회·재시도 UX 개선 권장. 잠금 정책 불만과 별개로 판단 |
| I04 | 계정 성장·스킬 소유·스테이지 클리어의 서버 권한 | `/save-all`로 이 필드를 임의 해금/변경할 수 없음. dev에서도 적용. S01 `protect_snapshot` | G01/G03을 서버 기준으로 해제해야 함. 클라이언트 저장 값만 수정하는 방식은 반영되지 않음 |
| I05 | 마이그레이션 완료 조건 | PROFILE/WALLET/HERO/SKILL/STAGE/RUNE 마이그레이션 미완료 시 관련 명령 거절. 룬 업로드는 한 번에 최대 25개. S02 | 현재 신규 계정은 서버 기본 상태를 생성. 구형 계정 오류는 복구/이관 개선 대상으로 분리 |
| I06 | 유효 ID·숫자·자료 크기·결과 형식 | 미등록 콘텐츠·음수·오버플로·깨진 데이터 거절. 예: 재화 10억 상한, 스킬 카탈로그 영구 레벨 10, 보스 점수 상한 999,999,999,999. S01~S03 | 기획 수치 상한은 조정 가능. 타입/범위와 저장 크기 검증 자체의 일괄 삭제는 권장하지 않음 |
| I07 | 게스트 식별·계정 초기화 후 이전 계정 쓰기 차단 | identity가 없거나 은퇴한 계정으로 쓰면 거절. S02·S05 | 계정 접근 및 초기화 동작 유지에 필요 |
| I08 | `/save-all`은 dev만 허용, 저장 트리거 3종만 허용 | ItemPurchased / StageEnded / ExplicitlyConfigured 외 저장 거절. 다른 환경은 `CLIENT_SNAPSHOT_WRITE_DISABLED`. S02 | dev의 현행 상점/강화 저장 흐름과 연결됨. 이 경로 삭제와 잠금 해제는 서로 다른 작업 |

## 7. 관리자 화면에서 개발 작업을 막는 제약

| ID | 현재 제약 | 영향 / 선택지 |
|---|---|---|
| D01 | 진행 중 전투가 있으면 계정 데이터 편집 금지 | 새 전투는 PREPARING/RUNNING이면 **기한이 지났어도** 거절. 구형 전투는 미만료 ACTIVE만 차단. 만료 전투 복구 기능 또는 기한 판정 보완 후보. S06 `PlayerMutations._active` |
| D02 | admin만 계정 보정·출석 보정·우편·시즌 설정 변경 가능 | viewer/operator 역할 제한. operator는 일부 서비스 모드만 변경 가능하며 HARD_MAINTENANCE/READ_ONLY는 admin 전용. S06 `authz.py` |
| D03 | 수정 사유 10~500자, 예상 버전, 요청 UUID 필수 | 개발 중 반복 편집이 번거로울 수 있음. UI 기본 사유/템플릿으로 줄일 수 있고 감사 이력을 없앨 필요는 없음. S06 |
| D04 | 데이터 구조와 소유/해금 정합성 강제 | 기존 영웅·스킬 목록 전체 유지, 미출시 스킬 신규 소유 금지, 잠긴 스킬의 영구 레벨>1 금지, 클리어하지 않은 스테이지의 보상 해금 금지 등. 임의 조합 테스트에는 제약. S06 `player_mutations.py` |
| D05 | 시즌 콘텐츠/보상 버전 불변 및 활성 시즌 변경 범위 제한 | 같은 버전명에 다른 내용을 덮어쓰기 불가. 콘텐츠·보상 구성 교체는 PLANNED만 허용. 현재 시즌 종료 시각 변경은 ACTIVE에서만 가능하며 최소 5분 뒤로 지정해야 함. 정산 재시도는 FAILED만 가능. 관리자 레이어 4의 `seasons.py`를 내려받아 게임 레이어 8과 동일함을 확인. S04 |

관리자 정책 v1 복사본은 삭제 대상 선정과 별개로 동기화가 필요하다. 레벨 조건을 데이터 파일 한 곳으로 통합하더라도 실제 게임 API·관리자 API·클라이언트가 같은 버전을 사용하는 배포 검사가 있어야 재발을 막을 수 있다.

## 8. 잠금으로 오해하기 쉬운 미구현·데이터 부족

| 대상 | 확인 결과 | 의미 |
|---|---|---|
| 노말/에픽 박스 추첨·보상 티어 | 현재 클라이언트 `ShopBoxManager`가 추첨·지급 후 dev `/save-all` 저장. 배포 `/commands`에 `OpenLootBox` 없음 | 최근 박스 티어 규칙을 서버 잠금으로 분류하면 안 됨. 서버 저장 검증의 영향은 별도 |
| 일일 상품, 에너지 구매 횟수·광고 대기, 룬 합성 | `BuyDailyDeal`, 에너지 구매 명령, `FuseRunes`가 배포 명령 디스패치에 없음. 일부 상태 필드는 스냅샷에 보관 | 관련 계약 문서의 계획을 서버 강제 정책으로 보고하지 않음. 클라이언트 제한은 별도 조사 범위 |
| 일일퀘스트 | 조사한 배포 명령 경로에 퀘스트별 수령/레벨 잠금 명령이 없음 | 출석 E08과 구분. 이전 UI 번역 문제를 서버 정책 문제로 연결할 근거 없음 |
| 스테이지 보상 상자 카탈로그 | 입장/클리어 정의는 63개지만 별도 상자 보상 정의는 1지역 9단계×3상자=27개뿐 | 다른 단계에서 `ClaimStageReward`가 `REWARD_NOT_AVAILABLE`이면 해금 조건 제거로 해결되지 않음. 실제 해당 API 호출/UI 노출은 별도 재현 필요 |
| 추가 룬 보상 ID | 룬 자체 카탈로그는 4종×6레벨=24개. 배포 우편/보상 아이템 목록은 공격 룬 Lv.1~6 + 나머지 3종 Lv.1만 지원 | 최근 추가한 나머지 룬 Lv.2·3 보상 ID는 서버 우편 카탈로그에도 추가해야 우편 지급 가능. 현재 박스는 클라이언트 추첨 경로이므로 이 사실만으로 박스 지급 실패라고 단정하지 않음 |

## 9. 선택할 변경 범위

### 선택 A — dev 테스트 입장만 편하게 만들기

G01·G03·G05·G06·G07의 dev 해제, E01 무료 입장, O05 빌드 기준 통합을 각각 선택한다. 계정 소유권·중복 지급·리비전 검증은 유지한다. 게임 API, 관리자 API, 클라이언트 탭/버튼에 같은 테스트 정책을 적용하고 일반 게임 설정과 구분한다.

장점은 기존 게임 설계를 보존하면서 테스트 동선을 줄이는 것이다. 단점은 dev에서 실제 성장 해금 동선을 검증할 수 없으므로, 원래 정책으로 실행하는 검증 환경/모드가 별도로 필요하다는 점이다.

### 선택 B — 게임 설계에서도 잠금을 없애기

어떤 콘텐츠·스킬·난이도를 처음부터 열 것인지 결정한 뒤 기본 권한과 기존 계정을 함께 갱신한다. 레벨업 해금 연출·신규 알림·퀘스트 이동·잠금 문구도 맞춘다. 재화 비용, 성장 상한, 완벽 클리어 보상은 독립적으로 유지할 수 있다.

### 선택 C — 규칙은 유지하고 중복 관리만 줄이기

클라이언트/게임 API/관리자 API의 하드코딩을 공통 정책 원본에서 생성하고 배포 버전을 대조한다. 이번 일일 던전 문제와 관리자 v1 잔존을 막는 방향이다. 단, 해금 조건 자체가 불필요하다는 요구는 이 선택만으로 해결되지 않는다.

변경 승인 예시: `G01·G03 삭제, G05 유지, G06 삭제, G07 전 슬롯 기본 해금, E01 dev만 무료, 나머지 유지`. 이처럼 지정하면 게임 전체의 저장/보안 검증까지 삭제하는 것으로 해석하지 않고 작업 범위를 확정할 수 있다.

## 10. 근거와 검증 범위

### 서버 소스

- **S01** [서버 진행·입장·정산 정책](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_progression.py:15): `CONTENT_LEVELS`, `SKILL_LEVELS`, `protect_snapshot`, `start`, `validate_result`, `settle`, `cancel`.
- **S02** [게임 API CloudFormation 인라인 소스](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:262). 실제 배포 `index.py`와 동일. 배포 index.py 줄 번호에 **242를 더하면** 이 파일의 해당 줄이다. 핵심 위치: [접속 제어](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:739), [에너지 우편](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:2563), [dev 스냅샷](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:2969), [룬 슬롯](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:3543), [영웅 강화](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:4436), [스킨 조건](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:5314), [보상 상자 수령](/Users/kimseungki/Unity/ProjectS/Infrastructure/cloudformation/project-s-dev-guest-crud.yml:6357).
- **S03** [보스 입장·빌드·랭킹 제약](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_boss/game.py:50).
- **S04** [시즌 활성·카탈로그 정책](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_boss/seasons.py:43), [시즌 변경 제약](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_boss/seasons.py:194), [보상 우편 정산](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_boss/settlement.py:130), [순위 보상 선택](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_boss/domain.py:135). 관리자 레이어 4도 내려받아 대조했다. `seasons.py`·`domain.py`·`game.py`는 게임 레이어 8과 동일하고, `progression.py`·`settlement.py`에는 차이가 있다. 워커의 실제 정산 실행까지 검사한 것은 아니다.
- **S05** [계정 초기화·은퇴 계정 쓰기 방지](/Users/kimseungki/Unity/ProjectS/Infrastructure/boss-season-domain/python/project_s_account_reset.py:17).
- **S06** 실제 관리자 배포 코드 사본: [이전 레벨 정책](/Users/kimseungki/Unity/ProjectS/Logs/DevPolicyAudit/admin/player_mutations.py:22), [전투 중 보정 제한](/Users/kimseungki/Unity/ProjectS/Logs/DevPolicyAudit/admin/player_mutations.py:261), [관리자 권한](/Users/kimseungki/Unity/ProjectS/Logs/DevPolicyAudit/admin/authz.py:6), [우편 수량·기간](/Users/kimseungki/Unity/ProjectS/Logs/DevPolicyAudit/admin/mail.py:30). 비교 대상 [로컬 관리자 v2 정책](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/src/player_mutations.py:24).

### 함께 바뀌어야 하는 클라이언트 소스

- **C01** [콘텐츠·스킬 해금 기준](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/PlayerProgression/PlayerContentAccess.cs:10).
- **C02** [콘텐츠 탭·잠금 안내](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/UI/PlayerContentGate.cs:35).
- **C03** [스테이지 선행 클리어 검사](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Stage/StageProgressManager.cs:116).
- **C04** [스킬 출시·요구 레벨 정의](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/SkillDefinitionSO.cs:147), [영구 강화 처리](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Skill/UserData/SkillProgressService.cs:214).
- **C05** [룬 슬롯 레벨 검사](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Rune/RuneManager.cs:880).
- **C06** [박스 성장 상한](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Box/BoxProgressManager.cs:10), [스킨 해금 검사](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Box/BoxSkin/BoxSkinUnlockService.cs:1).
- **C07** [새 전투 시작 호출](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/GameStartSetupManager.cs:125), [구형 경로 선택 조건](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/GameStartSetupManager.cs:447).
- **C08** [박스 클라이언트 추첨](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Shop/ShopBox/ShopBoxManager.cs:208), [dev 저장](/Users/kimseungki/Unity/ProjectS/Assets/Scripts/Shop/ShopBox/ShopBoxManager.cs:251).

### 조사 방법 및 한계

1. AWS Lambda `GetFunction`/`GetLayerVersionByArn`으로 게임·관리자 배포 소스와 각각의 도메인 레이어를 내려받았다. 일반 플레이 API나 Lambda Invoke는 호출하지 않았다.
2. DynamoDB의 서비스 제어, 현재/다음 보스 시즌 **설정 레코드만 GetItem**으로 읽었다. 사용자 데이터 수정, 입장, 키 소모, 보상 수령을 수행하지 않았다.
3. 게임 인라인 소스·도메인 모듈의 배포/로컬 동일성을 확인했다. 관리자 코드의 v1 잔존은 실제 내려받은 모듈로 확인했다.
4. 배포된 `slot_is_unlocked` 함수만 격리 실행해 영웅 Lv.1~10 전체에서 6번 슬롯이 잠기는 것을 확인했다. 게임 화면이나 실제 계정 장착까지 재현한 결과는 아니다.
5. Python 예외 발생 지점을 함수 단위로 수집해 제한을 기능별로 묶었다. 함수 간 중첩·반복 오류를 독립 정책 수로 세지 않았다.
6. 이번 결과는 dev 플레이어 API와 관련 관리자 경로에 대한 소스·설정 조사다. live 환경, 모든 AWS IAM/네트워크 정책, 실제 iOS/Android 전체 동선을 검증한 보고서는 아니다. 조건이 존재한다는 확인과 모든 사용자가 지금 차단된다는 판단을 구분했다.

지속 보관 근거: [배포 해시·운영 설정·정책 추출 JSON](/Users/kimseungki/Unity/ProjectS/Docs/Reports/DevServerLockPolicyEvidence-2026-11-01.json). 원본 ZIP/소스, 설정 읽기 결과, 예외 목록은 `Logs/DevPolicyAudit/`에 있으며 이 폴더는 Git 추적 대상이 아니다. JSON에는 사용자 식별자와 임시 다운로드 URL을 넣지 않았다.
