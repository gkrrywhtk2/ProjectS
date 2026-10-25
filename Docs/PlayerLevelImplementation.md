# 플레이어 레벨 구현

작성일: 2026년 10월 25일

대상 기획: [플레이어 레벨 최종 기획](PlayerLevelDesign.md).

플레이어 EXP, Lv.30 상한, 콘텐츠·스킬 레벨 해금과 결과 연출을 Unity와 게임 API에 연결했다. 서버 템플릿과 도메인 레이어는 저장소에 구현했으며 원격 환경에는 배포하지 않았다. 새 클라이언트를 실제 서버와 플레이하려면 도메인 레이어와 게임 API를 먼저 함께 배포해야 한다.

## 적용한 규칙

- 일반 스테이지는 Lv.1, 골드 던전은 Lv.3, 젬 던전은 Lv.5, 시즌 보스는 Lv.10에서 열린다. 일반 지역·단계와 던전 단계의 선행 클리어 조건도 유지한다.
- 기본 스킬 6종을 유지하고 토네이도·플레임 버스트·오크통 투척·강화 마법진은 각각 Lv.3·5·7·10에 자동 해금한다. 전기 쇼크는 실사용 등록에서 제외한다.
- 스킬 조각 수령은 소유권을 부여하지 않는다. 미해금 조각은 보관하며, 영웅의 고유 시작 스킬은 해당 영웅의 전투 안에서 사용할 수 있다.
- 스킬 NEW는 계정·환경별 확인 정보로 저장한다. 레벨업과 콘텐츠 해금 연출에는 스킬 카드를 넣지 않는다.
- 일반 클리어 EXP는 `100 + 20 × (9 × (지역−1) + 단계−1)`, 최초 클리어 추가분은 기본의 50%다. 패배 EXP는 60초 이상·실제 완료 웨이브 기준이며 포기는 0이다.
- 골드·젬 던전은 클리어 시 `60 + 10 × (단계−1)` EXP를 받는다.
- 시즌 보스는 KST 하루 첫 유효 완주에 60 EXP를 받는다. 시즌 변경으로 같은 날 보너스를 다시 받지 않는다.
- 최대 레벨의 초과 EXP는 적립하지 않는다. 기존 상한 초과 계정의 표시 레벨과 기존 보유 권한은 보존한다.

## 전투와 저장 연결

[PlayerProgressionClient](../Assets/Scripts/PlayerProgression/PlayerProgressionClient.cs)가 전투 실행권, 정산, 영수증 확인과 재접속 복구를 관리한다. [서버 도메인](../Infrastructure/boss-season-domain/python/project_s_progression.py)은 다음 경로를 제공한다.

| 경로 | 동작 |
| --- | --- |
| `GET /player-progression` | 현재 레벨·EXP·권한·미확인 영수증·미정산 실행권과 최신 스냅샷 |
| `POST /battle-runs` | `start`, `begin`, `settle`, `cancel`, `acknowledge` 명령 |

일반 에너지 5와 던전 키 1은 실행권 발급에서 한 번 소비한다. 준비 취소는 한 번 환불하고, 이미 시작한 전투의 중단은 포기로 정산한다. 보상과 최초 클리어·일일 보너스·레벨·해금은 서버 트랜잭션에서 확정한다. 결과 아이템의 수량과 선택도 영수증의 `grantedRewards`를 표시한다.

전송 전에 명령을 계정·환경별 outbox에 기록한다. 응답만 유실되면 같은 명령을 재생하고, 앱 종료 후 준비 중인 실행권은 취소, 진행 중이던 실행권은 포기로 복구한다. 정산 영수증은 전투 ID에 영구 연결하여 요청 ID가 달라져도 재지급하지 않는다.

프로필과 dev 전체 스냅샷은 서버 레벨·EXP·스킬 소유권·클리어 진도를 덮어쓸 수 없다. 오래된 진행 버전의 저장은 거절한다. 해당 거절을 받은 outbox 항목은 최신 서버 상태를 확인한 뒤에만 폐기하며, 오래된 런타임 재화를 새 버전으로 재전송하지 않는다. live의 클라이언트 전체 스냅샷 쓰기 차단도 유지한다.

[BattleWaveProgress](../Assets/Scripts/PlayerProgression/BattleWaveProgress.cs)는 스폰 종료와 소속 몬스터의 사망을 함께 추적한다. 분열로 나온 몬스터도 원래 웨이브에 포함하며, 웨이브 시작 번호를 실패 보상의 완료 개수로 사용하지 않는다.

서버는 전투 시간·웨이브 수·피해 이벤트 보고를 제한하고 현재 2배속까지 고려한다. 이 보고는 클라이언트 전투 기록이며 서버 전투 시뮬레이션이나 완전한 부정행위 검증을 제공하지 않는다.

상세 API 계약과 배포 연결은 [Player progression API](../Infrastructure/boss-season-domain/PLAYER_PROGRESSION.md)에 기록한다.

## 화면과 에셋

결과 보상 확인 뒤 기존 승리·패배 화면과 플레이어 EXP 내역을 표시하고, EXP 게이지 → 레벨업 → 새 콘텐츠 카드 순으로 연출한다. 다중 레벨업은 하나의 레벨업 화면으로 합치며 복귀 시 여러 미확인 영수증도 하나의 성장 연출로 묶는다. 연출 스킵과 종료는 보상에 영향을 주지 않는다.

로비에는 EXP 바·잔여량·다음 콘텐츠 목표를 추가했다. 콘텐츠 카드에는 필요한 레벨을 표시하고 진입 경로에서도 같은 조건을 검사한다. 기존 계정에 보존된 권한은 레벨 미달로 다시 잠그지 않는다.

주력 에셋은 `AssetDownloads/CasualUI0/GUI Pro-SuperCasual`의 `PopupFull_LevelUp`과 별·방사광·색종이다. 프로젝트 리소스에 연결된 파생 프리팹을 만들며 다운로드 원본과 Main 씬을 연출 설치 목적으로 다시 쓰지 않는다. Canvas 효과는 unscaled time으로 재생한다.

Unity 메뉴:

- `Tools > ProjectS > Player Level > Install UI Resources`
- `Tools > ProjectS > Player Level > Validate UI Resources`
- `Tools > ProjectS > Player Level > Preview and Verify in Play Mode`

프리뷰 메뉴는 별도 씬에서 실제 다운로드 에셋과 URP UI를 재생하고, 기존 시작 씬 설정을 복구한다. 게임 보상이나 서버 계정 상태는 변경하지 않는다.

미리보기: [레벨업](Previews/PlayerLevelUp.png), [콘텐츠 해금](Previews/PlayerContentUnlocks.png), [전투 결과 EXP](Previews/PlayerBattleResultExp.png), [프로필 성장 표시](Previews/PlayerProfileGrowth.png).

## 검증

새 회귀 테스트는 레벨 경계·상한·기존 권한·조각 보관·영웅 시작 스킬·선택지 보충, 실제 웨이브와 분열, 계정별 outbox, 입장·시작·정산 응답 유실, 계정 전환, 오래된 저장 충돌을 검증한다. 정지된 실제 UI에서는 단일 레벨업 화면·콘텐츠 카드 순서·스킬 카드 제외·확인 후 종료를 확인한다.

검증 결과:

| 검증 | 결과 |
| --- | --- |
| 전체 프로젝트 C# 컴파일 | 런타임 446개·Editor 43개 소스 통과 |
| 격리 Unity EditMode | 285/285 통과 |
| 격리 Unity PlayMode | 42/43 통과 |
| 최신 레벨업 UI PlayMode 재검증 | 2/2 통과 |
| Infrastructure Python | 88/88 통과 |
| 보스 도메인 Python | 52/52 통과 |
| 실제 Unity UI 미리보기 | 정지 중 재생·다중 콘텐츠 순서·스킬 제외·확인 종료·계정 변경 취소 통과 |

PlayMode의 남은 1건은 기존 `StageEntryLoadingPlayModeTests.StyleUsesExistingDownloadedArtworkAndHasTipsForAllThreeLanguages`다. 복제한 검증 프로젝트에서 로딩 스프라이트의 `AssetDatabase.GetAssetPath`가 빈 경로를 반환하는 검사이며, 로딩 동작 8개와 신규 성장 테스트는 통과했다. 본 프로젝트에서의 해당 에셋 경로 검사는 별도 확인 대상으로 남긴다.

격리 Unity 결과는 `/private/tmp/project-s-player-level-tests-20261025`에 보관했다. 실제 서버 배포 후 전체 신규 계정 전투와 첫 해금 흐름, 에너지 제약을 포함한 세션 수, 실기기 난이도·EXP/분 확인은 별도 실환경 검증이다.
