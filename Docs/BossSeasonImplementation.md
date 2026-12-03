# 보스 시즌 운영 구현 및 배포 안내

## 2026-12-01 라이브 월간 자동화 복구

- 라이브 시즌 01의 마감 시각이 지났지만 자동 전환이 꺼져 있어 시즌 02와 시즌 01 정산이 시작되지 않았다. 정산 작업이 없는 상태를 확인한 후 `recover_live_boss_rewards.py`로 시즌 01과 예정 시즌 02의 보상 스냅샷을 젬 전용 `boss-rank-v3`로 변경하고 감사 기록을 남겼다. 기존 시즌 일정과 랭킹 기록은 유지했다.
- 자동화를 활성화한 후 시즌 01은 `CLOSED`, 시즌 02는 `ACTIVE`, 시즌 03은 `PLANNED`로 전환됐다. 시즌 02는 2027-01-01 00:00 KST에 종료되고 시즌 03은 같은 시각에 시작해 2027-02-01 00:00 KST에 종료될 예정이다. 두 시즌은 Boss04와 v3 보상표를 사용한다.
- 시즌 01 정산은 `COMPLETED`이고 대상 1명에게 젬 1,000개 우편 1건을 발행했다. 발행 기준 시각은 2026-12-01 16:04:42 KST, 만료 시각은 2026-12-31 16:04:42 KST다. 우편 발행과 유저의 수령은 별도다.
- 작업자는 매분 `SeasonAutomationDisabled` 지표를 기록한다. 자동화가 꺼져 있거나 지표가 3분간 없으면 `boss-automation-disabled` 경보가 발생한다. 알림 SNS 토픽은 존재하지만 구독자는 없으므로 운영자 구독 및 수신 확인이 필요하다. 라이브 관리자 API는 시즌 수정에 대해 조회 전용이다.
- 신규 라이브 환경 최초 시드의 기본 보상표는 v3다. 시드 재실행은 기존 시즌 보상 스냅샷을 변경하지 않는다. 복구 도구는 자동화 중지, 마감 후 미정산, 예상 버전과 해시, 정산 작업 부재를 확인하고 현재·다음 스냅샷과 감사 기록을 조건부 트랜잭션으로 변경한다. 기존 개발용 마이그레이션의 환경 제한은 유지한다.

작성일: 2026-10-17  
상태: 로컬 구현·검증 완료. dev 배포 기록과 2026-10-25의 180초 시즌 설정 마이그레이션은 아래에 기록했다. live는 변경하지 않았다.

기획 기준: [보스 시즌 운영 기획서](BossSeasonOperationsPlan.md)

## 2026-10-25 시즌 보스 전투 성장과 HUD

시즌 보스는 일반 몬스터 없이 고정 보스 한 마리를 공격하는 180초 전투다. 시즌 01의 timed 스폰 CSV와 에셋 목록을 비웠으며, 실행 중인 보스 세션의 콘텐츠 프로필과 현재 스테이지 프로필이 정확히 일치할 때 일반·시간·웨이브 스폰을 차단한다. 빈 스폰 일정에서도 전투 타이머와 종료 처리는 계속 동작한다. 일반 스테이지의 스폰 규칙은 유지한다.

`GameStartSetupManager.PrepareAndStartBossRunAsync`는 도전 버튼을 누르면 공통 로딩을 한 번 표시한다. 이 안에서 전투 오브젝트와 이전 런타임 스킬을 정리하고, 영웅 기본 스킬·영구 성장 효과와 장착 정보 저장을 처리한 뒤 대기 점수 전송·시즌 확인·서버 실행권 발급을 끝낸다. 로딩이 완전히 닫힌 다음 시작 레벨업을 3회 진행한다. 각 선택의 성공을 확인하고 다음 후보를 다시 생성한다. 선택 완료 후 표시 Lv3, 경험치 0, 다음 요구 경험치 105다. 초기 레벨업도 최대 표시 Lv20에 포함된다.

준비 중에는 공격·스폰·전투 시간이 진행되지 않는다. 3회 선택이 끝나면 계정·준비한 시즌·남은 시즌 시간을 로컬 검증하고 추가 통신이나 로딩 없이 전투를 시작한다. 실제 180초 카운트다운은 전투 시작부터 흐른다. 서버 실행권의 만료 시각은 시즌 종료 시각이므로 스킬 선택 시간은 전투 시간에 포함되지 않는다. 같은 계정·환경·시즌의 자동 조회는 준비한 실행권을 유지하며, 계정이나 시즌이 바뀌면 무효화한다. 마지막 시작에서는 영구 효과를 재초기화하지 않아 준비 중 선택한 특성을 보존한다. 로비 UI가 숨겨져도 영속 setup 매니저가 준비를 계속 소유하며, 초기화·취소·실패·계정 변경은 늦은 시작을 차단한다.

2026-10-25 진입 로딩 변경 검증: 격리된 Unity 6000.3.13f1 프로젝트에서 EditMode 156건과 실제 PlayMode 16건을 통과했다. 서버 허가 대기 중에는 보스와 선택 화면이 없고, 로딩이 닫힌 뒤 실제 선택 3회가 이어지며 마지막 선택 직후 고정 보스 1마리가 생성되는 것을 확인했다. 준비 실행권 25개 경계 사례와 취소·거절·실패 복구를 포함한다. 실제 프로젝트 참조의 Runtime 427개·Editor 39개 소스도 컴파일했다. 전체 `Main` 씬을 수동 플레이하거나 서버 설정을 변경한 검증은 아니다.

보스 경험치는 최종 적용 피해량에 `BossContentConfig.ExperiencePerDamage`를 곱해 직접 지급한다. 시즌 01 초기 계수는 **0.01(피해 100당 EXP 1)**이며 콘텐츠 에셋의 Inspector에서 조정할 수 있다. 이는 초기 설정값으로, 목표 성장 속도의 실기기 밸런스 검증은 별도로 필요하다. 점수의 정수화·상한과 독립적인 double 누적으로 소수와 초과 경험치를 보존하고, 여러 레벨 분량은 선택 큐로 순서대로 처리한다. 전투 중인 현재 보스의 유효 피해만 인정하고 일시정지·선택·종료 중에는 추가 지급하지 않는다. 기본 공격·스킬·지속 피해 모두 공통 `DamageApplied` 경로를 사용한다. 최대 레벨 이후에도 피해 점수는 계속 누적한다. 일반 스테이지의 경험치 처리 방식은 유지한다.

TOP_Slider는 기존 제목·레벨·경험치 바·일시정지·시간 배치를 사용한다. 시즌 보스 타이머는 `03:00`에서 `00:00`까지 남은 시간을 표시하며, 일반 스테이지는 기존 경과 시간을 표시한다. `GameTimeManager`가 같은 TMP 시간 레이블을 사용하는 경우 HUD에 표시를 맡겨 Update 순서와 무관하게 카운트다운을 보존한다. 바로 아래에는 `현재 점수 1,234,567` 한 줄을 표시한다. 준비 시 점수는 0이며, 선택 시간은 180초에서 제외된다. 서버 시즌 마감 시각은 계속 흐르며 마감 이후 신규 제출을 거부하는 기존 정책은 유지한다.

전투 종료 판정은 `InGameTopSlider.GameClock`과 같은 시계를 사용한다. Main 씬의 `MonsterManager.gameTimeManager`도 TOP_Slider의 시계에 명시적으로 연결했다. 이전에는 비활성 `EXP_Slider/Timer_01`의 시계를 전역 검색으로 선택할 수 있어, HUD가 0초여도 종료 판정의 시간이 진행되지 않았다. 이제 HUD의 직렬화된 시계 또는 같은 오브젝트의 시계를 우선하고, 전역 검색은 활성 시계만 대상으로 한다. 180초에 도달하면 Clear 상태와 보스 세션 Finished를 한 번 처리하고 기존 승리 결과·점수를 표시한다. 승리 연출은 게임 시간이 정지한 상태에서도 unscaled time으로 재생된다.

점수 행은 `Assets/Scenes/Main.unity`의 **`UIRoot/Canvas/InGameCanvas/TOP_Slider/SeasonBossScoreRow`**에 영구 배치했고 `InGameTopSlider.bossScoreText`에 연결했다. 씬에서 RectTransform, 색상, 폰트와 크기를 직접 편집할 수 있으며 런타임은 문구와 표시 여부만 갱신한다. 다른 씬에 설치할 때는 `Tools > ProjectS > Season Boss > Install Score Row in Active Scene`을 사용한다. 기존 행이 있으면 디자인을 유지하고 연결만 복구한다.

제목과 점수는 Unity Localization의 `Stage` String Table에 등록한 Smart String `boss.hud.title`, `boss.hud.score`를 사용한다. 시즌 번호는 서버의 시즌 sequence를 두 자리로 표시하며, 한·영·일 번역과 언어 변경을 지원한다. 예: `시즌 보스 · 시즌 01`, `SEASON BOSS · SEASON 01`, `シーズンボス · シーズン 01`. 번역은 `Assets/_Locale/Tables/Stage_en.asset`, `Stage_ko.asset`, `Stage_ja.asset` 또는 Localization Tables 창에서 편집한다.

밸런스 설정은 `Assets/Scripts/Stage/Boss/BossContent_Season01.asset`의 Inspector에서 조정한다. **Boss Scale Multiplier**를 낮추면 보스가 작아진다(최소 1). 기준 크기는 `Assets/Scripts/Monster/SO/BossSeason01_Bos04.asset`의 `MonsterScale`이며 최종 크기는 두 값의 곱이다. **Experience Per Damage**는 초기값 0.01이며 피해 100당 EXP 1을 지급한다.

같은 에셋의 **Boss Collider** 영역에서 시즌 보스 전용 피격 판정을 조절한다. **Override Collider**를 켜면 **Collider Size**와 **Collider Offset**을 생성된 보스의 Capsule Collider 2D에 적용한다. 시즌 01은 이 옵션을 켜고 기존 판정과 같은 Size `(1, 1.1)`, Offset `(0, 0)`으로 설정했다. 옵션을 끄면 공통 프리팹의 원래 콜라이더를 사용한다. 설정 변경은 다음 보스 생성부터 반영된다.

Size와 Offset은 로컬 좌표 기준이며 최종 판정 크기에는 MonsterScale과 Boss Scale Multiplier가 반영된다. 콜라이더 설정을 바꿔도 외형 크기나 자동 조준점은 이동하지 않는다. 공통 `Assets/Prefabs/Monster/Monster.prefab`은 수정하지 않는다. `MonsterColliderOverride`는 원래 크기와 오프셋을 기억해 비활성화 시 복원하며, `MonsterSpawner`도 재사용 직전에 다시 복원을 확인한다. 보스가 일반 몬스터로 재사용되는 경우와 다른 보스 설정으로 재사용되는 경우 모두 이전 보스의 피격 판정을 남기지 않는다.

콜라이더 변경 검증은 별도 Unity 프로젝트에서 신규 10개를 포함한 최신 관련 EditMode 53개를 모두 통과했다. 실제 Physics2D 피격 영역 이동, 외형·공통 프리팹 보존, Runtime 컴포넌트 유무와 활성/비활성 계층에서의 동일 개체 재사용을 포함한다. 별도 PlayMode 1개로 실제 실행 중 `SetActive(false)`만으로 원래 크기·오프셋이 자동 복원되는 것도 확인했다. 본 프로젝트 참조를 사용한 전체 런타임·Editor C# 컴파일도 통과했다.

전투 성장·HUD 변경 자체는 서버 API 변경을 요구하지 않는다. 전투 시간을 180초로 바꾸는 환경은 아래 절차에 따라 서버 시즌 콘텐츠도 맞춰야 한다.

[실제 씬의 TOP_Slider와 점수 행을 사용한 HUD 렌더 미리보기](Previews/SeasonBossCombatHud.png). 표시값은 Lv3, EXP 45%, 경과 28초에 남은 시간 02:32, 점수 1,234,567로 설정한 검증용 값이다.

검증: Unity 6000.3.13f1의 별도 임시 프로젝트에서 실제 런타임 소스로 준비 통합 3개·스폰 4개·세션 11개·성장 9개·HUD 9개·설치 도구 2개·씬의 TOP_Slider와 영구 점수 행 렌더 1개, 총 39개를 모두 통과했다. 실제 한·영·일 String Table의 Smart String, 카운트다운 경계, 시간 레이블 소유권, 디자인 수정값 보존을 포함한다. 런타임과 Editor 코드는 본 프로젝트의 컴파일 참조로도 확인했다. 본 Main 씬의 전체 플레이 및 실기기 성장 속도 검증을 의미하지 않는다.

0초 종료 수정에서는 수정 전 코드로 두 시계의 시간 불일치에 따른 종료 실패를 실제 PlayMode 2건에서 재현했다. 수정 후 격리 Unity 프로젝트의 최신 EditMode 58개·PlayMode 6개를 모두 통과했다. 추가 Editor 회귀 5건은 초기 비활성 HUD의 시계 선택, 잘못 캐시된 시계 교정, 180초 종료 후 실제 ResultManager의 VICTORY 표시·승리 효과 시작·중복 종료 방지, Main 씬의 시계 직렬화 일치를 포함한다. PlayMode에서는 실제 코루틴 스케줄러의 종료, 스킬 선택과 같은 반복 일시정지·재개, timeScale 0에서 승리 연출 진행과 종료를 확인했다. 본 프로젝트의 런타임·Editor 참조로 신규 회귀 테스트를 포함한 C# 컴파일도 통과했다.

### 180초 전투 설정과 기존 서버 시즌 전환

`BossContentConfig` 기본값, 시즌 01 콘텐츠 에셋과 전투 프로필, 최초 시즌 시드는 `season-01-3min-v1` 콘텐츠의 180초다. 신규 환경의 최초 시드에는 이 값이 적용된다. 이미 300초로 초기화한 환경에서 시드를 다시 실행해도 현재·다음 시즌이나 등록된 콘텐츠는 바뀌지 않으며, 시드 도구가 콘텐츠 ID·시간 불일치를 경고한다. 클라이언트는 서버 `contentId`와 전투 시간의 일치를 검사하므로 300초 서버에 180초 클라이언트만 연결하면 도전할 수 없다.

진행 중인 시즌을 지금부터 180초로 바꾸면서 기존 시즌·랭킹을 유지할 때는 `migrate_current_boss_duration.py`를 사용한다. 관리자 HTTP API의 일반 콘텐츠 변경은 여전히 예정 시즌에만 허용된다. 이 CLI는 새 불변 콘텐츠 버전, 현재 시즌 META·목록 투영, 감사 이벤트와 멱등 원장을 한 DynamoDB 트랜잭션으로 기록한다. 시즌 ID, 기존 점수와 순위, 보상표, 시작·종료 시각, 자동화 포인터는 유지한다. 새 콘텐츠는 기존 보스와 최소 빌드를 계승하며 원래 300초 카탈로그는 보존한다.

기본 실행은 읽기 전용 미리보기다. 계정, 환경, 현재 시즌 ID·버전·기존 콘텐츠 ID·기존 시간, 요청 UUID와 변경 사유를 명시한다. 다음 시즌도 같은 기존 보스·콘텐츠를 계승한다면 `--include-next`와 해당 버전을 함께 전달하여 180초로 원자 갱신한다. 다음 시즌의 별도 보상표·일정은 유지하며, 다른 보스로 준비된 시즌은 이 옵션으로 덮어쓰지 않는다.

```sh
python3 Infrastructure/scripts/migrate_current_boss_duration.py \
  --environment dev --profile easy-calendar-dev \
  --expected-account <12-digit-account-id> \
  --season-id season-01 --expected-version <current-version> \
  --expected-content-id season-01 --expected-duration-seconds 300 \
  --content-id season-01-3min-v1 --duration-seconds 180 \
  --include-next --expected-next-version <next-version> \
  --request-id <uuid> --reason "현재 시즌과 랭킹을 유지하고 보스 전투를 3분으로 변경"
```

미리보기의 before/after를 확인한 뒤 같은 인자에 `--apply`를 추가한다. 응답 유실 시 같은 UUID·같은 내용으로 재요청하면 기존 결과를 반환한다. 다른 내용의 UUID 재사용과 현재 시즌 전환·버전 경합은 거부하며, 실패한 트랜잭션은 카탈로그나 시즌 일부만 남기지 않는다. 다음 시즌을 함께 바꾸지 않아 `nextCompatible: false`이면 이후 시즌 전환 전에 별도 콘텐츠 준비가 필요하다. 이 변경은 조기 시즌 마감이나 랭킹 초기화를 하지 않는다.

이미 발급된 300초 실행권은 같은 시즌 종료까지 점수를 제출할 수 있다. 변경 후 새 실행권은 `season-01-3min-v1`과 180초+제출 여유 10초 조건을 사용하며, 이전 콘텐츠 ID의 신규 도전은 거부한다. 기존 300초 앱은 업데이트가 필요하다. 적용 후 게임 API의 현재 시즌 ID·종료일·랭킹 유지, 새 콘텐츠 ID·180초, 클라이언트 180초 종료와 190초 신규 도전 경계를 확인한다.

2026-10-25 12:53:46 KST에 dev의 현재 `season-01`과 예정 `season-02`를 같은 트랜잭션으로 적용했다. 두 시즌의 콘텐츠는 `season-01-3min-v1`, 시간은 180초, 버전은 2가 되었다. 요청 ID는 `5ef613ae-7c42-4ed6-9c74-38df66922f0b`다. 적용 후 일관 읽기로 두 META와 목록 투영의 일치, 새 콘텐츠·감사 원장 생성, 기존 300초 카탈로그 보존을 확인했다. 각 시즌의 변경 키는 `contentId`, `durationSeconds`, `version`뿐이며, SERIES 버전 2·현재/다음 포인터·자동화 상태도 유지했다. 현재 시즌 종료는 `2026-11-01 00:00:00 KST`로 그대로다. 이 트랜잭션은 기존 랭킹 행을 변경하지 않으며, 시즌 초기화·조기 마감·AWS 리소스 재배포·live 변경은 하지 않았다.

로컬 검증에서는 도메인·작업자 전체 38개 테스트를 통과했다. 현재 시즌 미리보기의 무변경, 기존 랭킹·보상·일정과 300초 실행권 보존, 새 180초 실행권의 190초 경계, 멱등 재요청, 계정 역할·시즌·버전 가드, 포인터 경합 시 전체 롤백과 다른 예정 보스 보호를 포함한다.

적용 후 실제 dev API 검증도 통과했다. 별도 게스트의 bootstrap, 현재·다음 시즌 180초 조회, 랭킹 메타데이터, 이전 콘텐츠 ID의 신규 실행권 거부, 새 콘텐츠 실행권 발급·동일 요청 재시도, 0점 제출·중복 방지를 확인했다. 테스트 전후 기존 랭킹 1명의 점수와 순위는 같았으며 테스트 게스트는 랭킹에 등록되지 않았다. 테스트 게스트와 실행권은 감사 기록으로 남겼다.

## 구현된 동작

- 관리자 페이지 `/:environment/boss-ranking`에서 현재·다음·지난 시즌을 선택한다. 종료 시각은 KST로 표시하고 서버 시각을 기준으로 남은 시간을 계산한다.
- `admin`은 진행 중이며 아직 종료되지 않은 시즌의 종료일을 변경할 수 있다. 새 종료일은 최소 5분 뒤여야 하며, 변경 사유·설정 버전·요청 ID를 검사한다. `viewer`와 `operator`는 조회만 가능하다.
- 월말 기본값은 다음 달 1일 00:00:00 KST다. 사용자 지정 종료일을 저장하면 다음 시즌은 그 시각부터 시작하여 이후 첫 월초에 끝난다. 다음 시즌 일정도 같은 트랜잭션으로 수정한다.
- 1분마다 서버가 마감을 확인한다. 마감 시즌의 점수 접수를 닫고 정산 작업을 저장하면서 다음 시즌을 개방한다. 이전 시즌 점수는 삭제하지 않는다.
- 전체 순위를 고정한 뒤 고정 순위 → 비율 구간 순서로 보상을 계산한다. 동점은 Player ID 오름차순이다. 상위 3명은 아이템별 우편 2개, 나머지 대상자는 우편 1개를 받는다.
- 우편은 공통 발행 시각부터 30일 동안 수령 가능하다. 실제 재화 반영은 기존 `ClaimMail` 처리에서 수행한다. 자동 시즌 보상 우편은 관리자 우편 취소 기능으로 취소할 수 없다.
- 보상 원장, 모든 아이템 우편, 관리용 우편 색인, 감사 로그, 정산 체크포인트를 유저별로 한 트랜잭션에 저장한다. 응답 유실·중복 호출·작업 재시작 시 중복 발행을 막는다. 영구 `AWARD` 원장에는 TTL이 없다.
- 현재 시즌 보상표는 고정한다. 새 콘텐츠·보상표는 별도 버전으로 등록하고 관리자 화면의 다음 시즌 준비본에서 선택한다.
- Unity는 서버 시즌 번호·종료일·보상표를 표시한다. `Button_Info`와 보상 탭은 같은 서버 보상표를 사용한다. 도전 시작은 서버 실행권 발급 후 가능하고, 마감 190초 전부터 새 도전을 차단한다(전투 시간 180초 + 여유 10초). 이전 300초 콘텐츠가 활성인 서버는 해당 콘텐츠의 310초 기준을 계속 사용한다.
- 클라이언트 미전송 점수는 환경·계정별로 보관하고 각 항목에 시즌·실행권·요청 ID를 기록한다. 마감 후 새 점수는 거부하지만 이미 성공한 제출의 재요청에는 기존 결과를 반환한다. 최고 점수 캐시는 서버가 확인한 값만 반영하며 서버의 하향 정정도 적용한다.

## 구현 위치

| 영역 | 파일 |
| --- | --- |
| 공통 시즌·요청·보상 규칙 | `Infrastructure/boss-season-domain/python/project_s_boss/` |
| 마감과 정산 실행 진입점 | `Infrastructure/boss-season-worker/src/handler.py` |
| 관리자 HTTP 경로 | `Infrastructure/admin-api/src/boss_seasons.py` |
| 관리자 화면 | `AdminPortal/src/components/BossSeasonPanel.tsx`, `AdminPortal/src/pages/BossRankingPage.tsx` |
| 게임 시즌·실행권 API | `Infrastructure/cloudformation/project-s-dev-guest-crud.yml`의 `boss_game()` 어댑터 |
| 클라이언트 연동 | `Assets/Scripts/Stage/Boss/BossRankingClient.cs`, `BossRunSession.cs`, `BossContentController.cs` |
| 공유 Lambda Layer | `Infrastructure/cloudformation/project-s-boss-season-domain.yml` |
| 스케줄·정산·알람 | `Infrastructure/cloudformation/project-s-boss-season-worker.yml` |
| 시즌 테이블 | 기존 control-plane 템플릿의 `BossSeasonTable` |

공통 도메인은 버전이 고정된 Lambda Layer로 게임 API·관리자 API·작업자가 함께 사용한다. 계정과 환경은 서버 설정으로 선택하며 요청 본문으로 테이블 이름을 지정할 수 없다. 관리자 조회 커서는 환경과 시즌 범위를 확인한다.

## API

게임 경로는 기존 게스트 인증과 서비스 접근 정책을 적용한다.

| 경로 | 동작 |
| --- | --- |
| `GET /boss-season` | 현재 시즌, 보상표, `serverNow`, 다음 시즌 |
| `POST /boss-runs` | `seasonId`, `contentId`, `requestId`로 해당 플레이어의 실행권 발급 |
| `GET /boss-ranking` | 현재 시즌 상위 50명과 본인 순위·서버 시즌 메타데이터·각 최고기록 당시 영웅과 스킬 |
| `POST /boss-ranking` | `seasonId`, `runId`, `requestId`, `score` 제출. 기록 당시 영웅·스킬의 `recordLoadout`을 선택적으로 첨부 |

### 기록 당시 영웅·스킬 계약 (2026-10-25)

`POST /boss-ranking`의 기존 네 필드 요청은 그대로 허용한다. 새 클라이언트는 전투가 끝났을 때 복사한 다음 객체를 `recordLoadout`으로 함께 보낸다. 스킬 `level`은 영구 스킬 레벨이 아니라 **해당 전투에서 적용한 특성 노드 수**이며 기본 스킬은 0일 수 있다.

```json
{
  "schemaVersion": 1,
  "heroId": "hero_shuri",
  "heroLevel": 7,
  "skills": [{"skillId": 0, "level": 0}, {"skillId": 3, "level": 2}]
}
```

객체는 위 네 필드만, 각 스킬은 `skillId`, `level` 두 필드만 허용한다. 스키마 버전은 정수 1, 영웅 ID와 스킬 ID는 기존 게임 API 카탈로그의 허용 ID, 영웅 레벨은 정수 1~1000, 스킬 개수는 1~5개, 스킬 레벨은 정수 0~20이다. 중복 스킬·bool·소수·알 수 없는 필드·명시적 null은 `BOSS_RECORD_LOADOUT_INVALID` HTTP 422로 거절한다. `BossGame`에는 게임 API 어댑터의 `HERO_CATALOG`, 정수로 변환한 `SKILL_CATALOG` 키를 주입하여 별도 ID 목록을 중복 관리하지 않는다. 전체 요청의 누락/알 수 없는 필드는 기존 `BOSS_REQUEST_INVALID` HTTP 422를 유지한다.

새 최고점일 때만 `score`, `recordId`(해당 `runId`), `recordedAt`(서버 제출 확정 시각), `recordLoadout`을 개인 기록과 정렬 랭킹 행에 같은 트랜잭션으로 저장한다. 동점·낮은 점수는 기존 기록 전체를 유지한다. 스킬 정보가 없는 구형 클라이언트가 더 높은 점수를 제출하면 새로운 기록의 `recordLoadout`은 null로 교체한다. 이전 점수의 스킬을 새 점수에 붙이지 않는다.

`GET /boss-ranking`의 각 `entries`와 `myEntry`는 `seasonId`, `recordId`, `recordedAt`, `recordLoadout`을 추가 반환한다. 기존 기록에 참조와 스냅샷이 없으면 각각 null, 0, null을 반환한다. 팝업은 클릭한 랭킹 항목의 점수와 스냅샷을 함께 표시하므로 이후 신기록이나 오래된 랭킹 캐시에도 서로 다른 도전의 데이터를 섞지 않는다. 새 공개 조회 경로나 쿼리 파라미터는 필요하지 않다. 기존 공개 프로필의 룬 세팅은 최신 저장값이므로 기록 당시 영웅·스킬과 구분한다.

요청 해시는 `recordLoadout`을 포함한 실제 요청 전체에 적용하며 배열 순서도 유지한다. 성공 응답이 유실된 기존 네 필드 요청에 새 필드를 추가하면 `REQUEST_ID_REUSE_MISMATCH`로 거절된다. 기존 pending은 원래 네 필드 그대로 재전송하고 새 pending은 종료 시 복사한 요청을 보존한다. 이미 성공한 요청은 카탈로그 변경·시즌 마감·30일 작업 원장 만료 후에도 기존 run 원장으로 같은 결과를 재생한다. snapshot 형식 검증은 실제 전투를 서버에서 재현해 인증하는 기능은 아니다.

관리자 점수 수정과의 호환을 위해 서버는 기록의 원래 점수를 `recordScore`로 함께 저장하며 이 필드는 공개 응답에 노출하지 않는다. 현재 점수와 기록 점수가 달라지면 기록 참조·시각·영웅·스킬을 정보 없음으로 반환한다. 기존 관리자 코드가 만든 정렬 행에 `seasonId`가 없어도 조회 중인 시즌 ID를 사용하므로 랭킹 조회를 계속할 수 있다.

공용 관리자 API는 `/v1/environments/{dev|live}` 접두사를 사용한다. 기존 dev 전용 `/v1` 경로도 유지한다.

| 접두사 다음 경로 | 동작 |
| --- | --- |
| `GET /boss-seasons` | 시즌 목록·정산 요약, 페이지 조회 |
| `GET /boss-seasons/current` | 현재·다음 시즌, 서버 시각, 전환 상태 |
| `GET /boss-seasons/catalog` | 등록된 콘텐츠·보상표 버전 |
| `GET /boss-seasons/{id}` | 해당 시즌 설정 |
| `PATCH /boss-seasons/{id}/schedule` | 현재 종료일 변경 |
| `PATCH /boss-seasons/{id}/configuration` | 준비 중 시즌의 콘텐츠·보상표 선택 |
| `PATCH /boss-seasons/automation` | 자동 시즌 전환 활성화/중지 |
| `GET /boss-seasons/{id}/settlement` | 정산 단계·집계·실패 원인 |
| `GET /boss-seasons/{id}/awards[/{playerId}]` | 확정 순위·발행 결과·우편 수령 상태 |
| `POST /boss-seasons/{id}/settlement/retry` | 실패한 작업을 저장된 지점부터 재개 |

모든 관리자 변경은 `requestId`, `expectedVersion`, `reason`을 요구한다. 동일 ID·동일 내용 재전송은 기존 결과를 반환하고, 같은 ID에 다른 내용을 담으면 거부한다. 일정과 콘텐츠 변경은 시즌 버전, 자동화 변경은 현재 포인터 버전, 재개는 작업 버전을 사용한다.

## 정산과 장애 복구

```mermaid
flowchart LR
    A[마감: 시즌 CLOSED] --> B[다음 시즌 ACTIVE]
    A --> C[SNAPSHOTTING: 전체 순위 고정]
    C --> D[PLANNING: 보상 계산]
    D --> E[DELIVERING: 우편 발행]
    E --> F[VERIFYING: 원장 합계 검증]
    F --> G[COMPLETED]
```

한 번에 최대 25행을 읽는다. DynamoDB가 1MB 경계에서 더 짧은 페이지를 반환해도 마지막 키를 따라 계속 읽는다. 페이지 내용이 비었더라도 다음 키가 있으면 완료로 처리하지 않는다. 발행 단계는 각 유저를 원자적으로 처리한 뒤 커서를 저장한다.

Standard Step Functions는 한 실행에서 최대 400회 처리 후 임대를 반환한다. 다음 스케줄 호출이 저장된 지점에서 이어 간다. 180초 임대, 소유자, 세대, 버전 조건으로 늦게 살아난 이전 작업자의 쓰기를 차단한다. 실행이 강제 종료되더라도 임대가 만료되면 새 실행이 이어 간다.

| 상황 | 처리 |
| --- | --- |
| 스케줄러 지연 | 게임과 관리자 API가 종료 시각을 직접 검사하므로 늦은 점수·수정은 차단된다. 다음 스케줄이 마감·전환을 수행한다. |
| 다음 시즌 설정 오류/누락 | 현재 시즌은 닫고 정산은 진행한다. `WAITING_NEXT`와 지연 알람을 표시한다. 준비본/등록본을 복구하면 다음 호출이 다음 시즌을 연다. |
| 일시적인 DB·Lambda 오류 | Step Functions가 재시도한다. 재시도 소진 시 `FAILED`에 원인과 재개 단계를 저장한다. |
| 지급 대상 계정 누락·스냅샷 불일치 | 지급을 건너뛰지 않고 실패를 표시한다. 원인을 복구한 후 관리자가 사유를 입력하고 재개한다. |
| 우편 발행 후 응답 유실 | 원장과 커서가 이미 같은 트랜잭션으로 저장되어 다음 재시도가 해당 유저를 다시 발행하지 않는다. |
| 자동화 중지 | 새 시즌 전환은 중지한다. 이미 닫힌 시즌의 정산과 임대 만료 복구는 계속 진행한다. 게임의 종료 시각 검사는 계속 적용된다. |
| 발행 작업이 30일 이상 지연 | 원래 공통 만료 시각을 늘리지 않는다. `BOSS_AWARD_WINDOW_EXPIRED`로 멈추며 자동 재발행하지 않는다. 별도 운영 보상 판단이 필요하다. |
| 완료된 정산 재개 요청 | 거부한다. 기존 우편이 수령·만료·TTL 삭제되어도 영구 원장을 유지한다. |

SNS 알람은 전환 2분 이상 지연, 정산 5분 이상 진행 정지, 정산 실패, Lambda 오류, 워크플로 실패, Scheduler DLQ를 감시한다. 배포 스택은 SNS Topic을 생성하지만 운영자의 이메일·메신저 구독은 자동 생성하지 않는다. 배포 후 `AlertsTopicArn` 출력에 운영 알림 구독을 연결하고 수신을 확인해야 한다.

`CLAIMED`는 기존 수령 영수증이 남아 있을 때만 확정한다. 만료 후 30일이 더 지나 영수증 보존 기간을 넘으면 `HISTORY_EXPIRED`로 표시한다. 장기간 지난 수령 여부를 영구 발행 원장만으로 추정하지 않는다.

## 배포 순서

2026-10-17에 dev의 control-plane, 공통 도메인 Layer, 게임 API, 정산 작업자·스케줄러, 관리자 API·웹 배포를 완료했다. 시즌 01은 `2026-11-01 00:00:00 KST` 종료, 시즌 02는 같은 시각 시작으로 초기화했으며 실제 API 검증 후 dev 자동 전환을 활성화했다. live에는 이번 변경을 배포하지 않았다. 일반적인 최초 시드는 자동 전환이 **중지**된 상태로 생성되며 명시적으로 활성화해야 한다. 기존 시즌 또는 점수 행은 시드 재실행으로 덮어쓰지 않는다.

dev 관리자 화면: [보스 시즌·랭킹 관리](https://d36wp6oa3fomki.cloudfront.net/dev/boss-ranking).

1. Python 3.12, AWS CLI, Node/npm 환경을 준비하고 아래 로컬 검증을 실행한다.
2. `deploy_game_environment.sh`를 dev에 실행한다. 이 스크립트가 control-plane → 공유 도메인 Layer → 게임 API → 정산 작업자·스케줄러 순으로 배포한다. live 갱신에는 기존 `HARD_MAINTENANCE` 절차가 그대로 적용된다.
3. 실행권 API를 사용하는 새 Unity 빌드의 `ClientBuild`를 확인한다. 최초 시즌 시드의 `minimumClientBuild`에는 이 빌드를 지정한다. 서비스 재개 전에 기존 ServiceControl의 플랫폼별 최소 빌드도 새 클라이언트 기준으로 설정한다. 이전 앱의 실행권 없는 점수 제출은 거부되므로 업데이트 정책과 함께 적용한다.
4. 아래 조건부 시드를 실행한다. 기존 `season-01` 랭킹을 계속 사용하고 시즌 메타데이터만 최초 생성한다. `--starts-at`을 생략하면 서버 현재 시각, `--ends-at`을 생략하면 다음 달 1일 00:00 KST가 적용된다.
5. 관리자 API·웹을 배포하고 시즌 01의 종료일, 현재 보상표, 다음 시즌 일정을 확인한다. 공용 ops 포털 배포는 dev/live 두 도메인 Layer의 코드 해시가 현재 체크아웃과 일치할 때만 진행한다.
6. dev에서 종료일 변경 → 마감 → 순위 고정 → 우편 수령 → 시즌 02 시작을 실제 게스트 계정으로 검증한다. SNS 알람 구독도 확인한다.
7. 같은 검증된 버전을 live에 배포·시드하고 관리자가 자동화를 활성화한다. 이후 기존 서비스 점검 절차에 따라 서비스를 연다.

```sh
PROJECT_S_ENVIRONMENT=dev \
PROJECT_S_AWS_PROFILE=<aws-profile> \
PROJECT_S_EXPECTED_ACCOUNT_ID=<12-digit-account-id> \
PROJECT_S_CLOUDFORMATION_BUCKET=<private-artifact-bucket> \
bash Infrastructure/scripts/deploy_game_environment.sh

python3 Infrastructure/scripts/seed_boss_season.py \
  --environment dev --profile <aws-profile> \
  --expected-account <12-digit-account-id> \
  --minimum-client-build <new-client-build>
```

시드·카탈로그 CLI는 `boto3`가 설치된 Python 환경에서 실행한다. 앱에서 보는 종료일은 실제 시드/관리자 변경값이며 소스 코드에 특정 날짜를 하드코딩하지 않았다.

새 Unity 코드에서 `GET /boss-season`이 404를 반환하면서 랭킹 응답에 시즌 메타데이터가 없으면 기존 백엔드가 연결된 상태다. 클라이언트 설정의 환경·API 주소와 실제 스택을 확인한 뒤 해당 환경의 게임 API를 배포하고 API Gateway stage를 갱신해야 한다. `BOSS_SEASON_NOT_CONFIGURED`는 새 API는 있으나 최초 시드가 빠진 상태다. 클라이언트는 이 경우 `시즌 준비 중`을 표시하고 60초마다 다시 확인하며, 로컬 종료일로 대체하거나 도전을 허용하지 않는다.

`BackendStartup` 로딩 씬은 로그인 성공 후 기존 인증 저장소로 보스 랭킹을 한 번 미리 조회한다. 이 응답에는 시즌 일정·보상표·본인 최고 점수도 포함된다. 메모리 캐시는 계정·환경별로 구분하고 실제 응답 수신 시각을 유지하여 Main 진입 후에도 카운트다운이 늦춰지지 않게 한다. 60초가 지나거나 시즌 마감 시각을 넘으면 다시 조회하며, 앱 재시작·재연결·실제 백그라운드 복귀·점수 제출 때는 캐시를 무효화한다. Boss 화면은 유효한 캐시로 즉시 표시하고 시즌·랭킹 조회와 대기 점수 전송은 전체 화면 로딩창 없이 수행한다. 초기 보스 조회는 최대 5초로 제한하며 보스 조회 자체의 실패는 화면 내 재시도로 이어진다. 점검·업데이트 등 서비스 차단 응답에는 기존 게임 진입 차단 정책을 유지한다. 실제 도전 실행권은 도전 버튼을 누를 때 서버에서 새로 확인한다.

dev 배포 후 다음 명령은 새 테스트 게스트로 시즌/랭킹 메타데이터, 실행권 발급, 0점 제출과 중복 방지, 구형 요청 거부를 실제 API에서 확인한다. 테스트 게스트·실행권은 감사 기록으로 남으며 랭킹에는 등록되지 않는다.

```sh
python3 Infrastructure/tests/verify_boss_season_api.py \
  --profile <aws-profile> --expected-account <12-digit-account-id> \
  --client-build <new-client-build>
```

도메인 Layer를 변경할 때는 게임 API·작업자·관리자 API를 같은 버전으로 갱신한다. 개별 스택 갱신이 필요한 경우 `deploy_boss_season.sh domain`, 게임 API, `deploy_boss_season.sh worker`, 관리자 순서를 유지한다. Layer ZIP은 내용 해시를 S3 키로 사용하며 기존 버전을 보존한다.

장애 대응 중에는 관리자 자동 전환을 중지하고 원인을 조사할 수 있다. 실행 중인 정산까지 멈춰야 하면 Scheduler와 해당 Step Functions 실행을 함께 중지한 뒤 임대 만료를 확인해야 한다. `CLOSED`를 `ACTIVE`로 되돌리거나 원장·확정 순위를 삭제하는 롤백은 하지 않는다. 정정 지급은 기존 관리자 우편 기능으로 별도 기록한다.

## 다음 시즌 보상·콘텐츠 등록

기존 Excel 보상표와 같은 표를 서버 JSON으로 내보낸다. 수식, 잘못된 구간, 중복 아이템, 지원하지 않는 아이템, 수량 초과를 거부한다. 현재 공유 카탈로그에서 지원하는 아이템은 `epic_key`, `gem`이다.

```sh
python3 Infrastructure/scripts/export_boss_rewards.py \
  Assets/Scripts/Stage/Boss/Rewards/BossRankRewards_Season01.xlsx \
  /tmp/boss-rank-v2.json --version boss-rank-v2

python3 Infrastructure/scripts/register_boss_catalog.py \
  --environment dev --profile <aws-profile> \
  --expected-account <12-digit-account-id> \
  --rewards /tmp/boss-rank-v2.json \
  --reason "다음 시즌 보상 구간 조정 검토 완료"
```

동일 버전·동일 내용 재실행은 안전하며 다른 내용으로 덮어쓰면 거부한다. 등록한 뒤 관리자 화면에서 예정 시즌을 선택하고 보상표 버전을 저장한다. 현재 시즌에는 소급 적용하지 않는다.

새 콘텐츠는 다음 JSON 형식을 `--content <file>`로 등록한다. 해당 콘텐츠를 포함한 앱을 먼저 배포해야 한다. 현재 Unity는 설정된 로컬 보스 콘텐츠와 서버 `contentId`·전투 시간이 일치하고 최소 빌드를 충족할 때만 도전을 허용한다.

```json
{"contentId":"boss-content-v2","bossId":"Boss05","durationSeconds":180,"minimumClientBuild":213400000}
```

## 검증과 남은 실환경 확인

```sh
python3.12 -m venv /tmp/project-s-boss-tests
/tmp/project-s-boss-tests/bin/pip install -r Infrastructure/boss-season-domain/requirements-test.txt
/tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/boss-season-domain/tests -q
PYTHONPATH=Infrastructure/boss-season-domain/python /tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/admin-api/tests -q
PYTHONPATH=Infrastructure/boss-season-domain/python /tmp/project-s-boss-tests/bin/python -m unittest discover -s Infrastructure/tests -q
npm test --prefix AdminPortal
npm run build --prefix AdminPortal
npm run test:e2e --prefix AdminPortal
```

자동 검증에는 KST 달력 경계·동점·비율 경계, 전체 페이지와 1MB 경계, 빈 페이지의 다음 키, 종료 트랜잭션과 점수/관리자 수정의 경합, 우편 응답 유실, 임대 소유권 교체, 계정 누락 복구, 장기 중복 발행 방지, 환경·권한 분리, 관리자 브라우저 동작을 포함한다. CloudFormation 6개 템플릿은 `cfn-lint`를 통과했다. IAM 트랜잭션 권한은 개별 작업 권한을 사용한다([AWS 문서](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/transaction-apis-iam.html)).

로컬 결과: 시즌 도메인·작업자 27개, 관리자 API 44개, 기존 게임·인프라 43개, 웹 단위 테스트 11개, 브라우저 테스트 7개 통과. 관리자 웹의 타입 검사·프로덕션 빌드, 보상 Excel 내보내기 일치, 배포 ZIP 구조·재현성, 배포 스크립트 구문도 확인했다.

2026-10-17 dev 실환경 검증: 새 Cognito 게스트로 시즌·랭킹 API의 전체 시즌 메타데이터, 실행권 발급·재요청, 0점 제출·재요청, 완료된 실행권 재사용 및 구형 요청 거부를 확인했다. 0점 검증 계정은 랭킹에 등록되지 않는다. IAM으로 호출한 관리자 Lambda의 조회 경로와 실제 작업자의 시즌·정산 큐 접근을 확인했고, 세 Lambda가 같은 도메인 Layer를 사용하는 것도 확인했다. 매분 Scheduler는 ENABLED, Standard Step Functions는 ACTIVE이며 작업자 오류 로그가 없었다. 자동 전환 활성화는 실제 AWS 운영자 ARN으로 감사 기록을 남겼다. 관리자 웹의 배포 HTML과 로컬 빌드 파일이 일치하고, 관리자 HTTP 경로의 미인증 요청은 401을 반환한다. 관리자 브라우저 로그인 흐름을 이 실환경 검증에서 다시 수행하지는 않았다.

Unity 변경 코드와 Editor 테스트 소스는 별도 C# 컴파일로 확인했다. Unity Test Runner 실행·실제 디바이스 플레이, 실제 시즌 마감을 앞당기는 전환 및 우편 수령 시험은 수행하지 않았다. 기존 프로젝트의 별도 컴파일 확인 설정을 사용했으므로 이를 Unity 전체 빌드 성공으로 해석하지 않는다. 실제 월말 전환·보상 수령의 전체 흐름과 SNS 알람 구독 수신은 추가 실환경 확인 범위다.

클라이언트가 제출한 피해량의 전투 적합성을 서버에서 재현하는 부정행위 검증은 기존 시스템에도 없으며 이번 시즌 자동화 범위에 포함하지 않았다. 실행권은 계정·시즌·중복 제출과 마감 조건을 검증한다.

## 랭킹 국가·프로필 표시 (2026-10-18)

`GET /bootstrap`에서 API Gateway의 `requestContext.identity.sourceIp`(HTTP API는 `requestContext.http.sourceIp`)를 오프라인 국가 DB로 조회한다. 확인된 ISO 국가 코드를 PlayerState의 `profile.countryCode`와 UserDirectory에 저장한다. `countrySource=IP`, `countryUpdatedAt`도 기록하고 원문 IP를 새 데이터 필드에 보관하지 않는다. 언어·기기 지역·클라이언트 헤더는 국가 판정에 사용하지 않는다. API Gateway 요청 구조는 [AWS 문서](https://docs.aws.amazon.com/apigateway/latest/developerguide/set-up-lambda-proxy-integrations.html)를 따른다.

국가는 가장 최근에 성공한 로그인 조회를 기준으로 갱신한다. 국가 조회 실패나 사설 IP에서는 기존 국가를 유지하고, 한 번도 확인하지 못한 유저의 국기는 숨긴다. 기존 계정은 다음 로그인부터 채워지며 언어로 소급 추정하지 않는다. 프로필 저장·전체 스냅샷에 담긴 국가 값은 무시한다. 국가 변경도 PlayerState 버전을 올리고 조건부 저장하므로 동시에 저장한 이름·프로필 아이콘을 덮어쓰지 않는다.

랭킹 응답은 최신 PlayerState에서 국가와 `equippedProfileIconId`를 읽는다. 점수를 다시 올리지 않아도 프로필 변경이 반영된다. 본인 행은 로컬의 최신 장착 아이콘을 우선하여 기존 60초 랭킹 캐시로 인한 표시 지연을 피한다. 다른 유저의 변경은 다음 랭킹 조회 때 반영된다. UI는 로비의 `UserIcon.prefab`과 `ProfileIconDefinitionSO`를 그대로 사용하고, 데모 영웅 이미지를 비활성화한다. 프리팹 전체를 비율대로 축소하여 고정 크기의 상자 그림이 잘리지 않게 한다.

국기 250개는 `Assets/Resources/CountryFlags/{ISO}.png`에 포함되며 런타임 다운로드가 없다. [Flagpedia / FlagCDN](https://flagpedia.net/download/api) 원본 PNG와 체크섬은 `Infrastructure/country-lookup/flags.json`에 기록한다. 다시 가져오는 도구는 `Infrastructure/scripts/import_country_flags.py`다.

국가 조회 Layer는 [DB-IP IP to Country Lite](https://db-ip.com/db/download/ip-to-country-lite)의 2026-10 MMDB와 MaxMind reader 3.2.0을 포함한다. DB와 ARM64 Python 3.12 wheel은 해시를 고정한다. DB-IP의 CC BY 4.0 출처 표시는 랭킹 목록 하단 링크, 배포 Layer의 NOTICE, 앱의 `ThirdPartyNotices.txt`에 포함한다. DB를 갱신할 때는 새 월별 파일의 출처와 해시를 검토하여 `Infrastructure/country-lookup/database.json`을 수정하고 재배포한다. 유저 IP를 외부 조회 서비스로 전송하지 않는다.

`deploy_game_environment.sh`는 국가 Layer를 먼저 배포하고 게임 Lambda에 연결한다. 단독 패키징은 `python3 Infrastructure/scripts/package_country_lookup.py`로 수행한다. 이전 Layer 버전은 보존한다. 개발 서버에는 게임 API·보스 도메인·작업자와 국가 Layer를 반영하고, 관리자 API도 같은 보스 도메인 Layer 버전으로 맞췄다.

검증 결과: 국가·언어·저장 충돌 등을 포함한 게임/인프라 테스트 50개, 보스 도메인/작업자 테스트 30개, 실제 랭킹 프리팹·국기·상자 렌더러를 이용한 Unity EditMode 테스트 10개 통과. Unity 테스트는 별도 임시 프로젝트에서 인증·세션 등 무관한 협력 객체를 대체했으며, 본 프로젝트의 런타임/Editor 코드는 원래 컴파일 참조로 별도 확인했다. 실제 행 렌더링도 확인했다. 기기 전체 플레이 테스트를 의미하지는 않는다.

dev의 새 테스트 게스트로 실제 IP 국가 저장, 위조 헤더 무시, 언어/전체 스냅샷 변경 후 국가 유지, 현재 랭킹의 프로필 값 일치를 확인했다. `verify_boss_season_api.py`가 이 검증과 기존 0점 보스 실행권 검증을 함께 수행한다. 테스트 계정은 랭킹에 등록되지 않는다.
