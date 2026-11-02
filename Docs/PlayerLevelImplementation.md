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
- 2026-11-02 사용자 정책 변경: 시즌 보스 종료는 기록 전용이다. 클리어·패배·포기, 날짜·시즌·피해량과 관계없이 플레이어 EXP와 아이템을 지급하지 않는다. 기존 일일 첫 완주 60 EXP 규칙은 폐기했다.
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

## 2026-11-02 시즌 보스 결과 후속 수정

시즌 보스 전투 종료는 기록 전용으로 변경했다. 서버 `project_s_progression.py`의 하루 첫 완주
60 EXP 분기를 제거했으며 클리어·패배·포기 모두 EXP·아이템 0으로 정산한다. 확정된 과거
영수증은 재시도 때 그대로 반환하고 다시 지급하지 않는다. `ResultManager`도 시즌 보스의
보상 프레임·보상 안내를 표시하지 않는다. 일반 스테이지·던전 보상, 전투 중 피해량에 따른
영웅 레벨/스킬 선택, 시즌 순위 보상은 기존 경로를 유지한다.

결과 점수는 `SeasonBossResultScoreView`와 `Resources/UI/SeasonBossResultScore.prefab`에서
이번 점수와 최고 기록을 두 행으로 표시한다. 코드로 만들던 단색 패널·영어 고정 rich text를
제거했다. Main의 기존 보상 영역을 기준으로 결과 리본과 간격을 두며, 한 번 생성한 뷰는 다음
결과에 재사용한다. 최고 기록의 서버 갱신이 늦어도 현재 점수보다 낮게 표시하지 않는다.
기존 ko/en/ja의 Label·Numeric 역할과 공유 머티리얼을 적용한다. 신기록은 밝은 노란 리본의
어두운 글자로 표시하고 실제 Stage 테이블의 세 번역 키로 언어 변경에 대응한다.

이미지 원본은 모두 `Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/` 아래의 기존 에셋이다.
`Popup_Leaderboard_Reward`의 `ListFrame02_Blue` 프레임·Inner·Obilque, `Icon_Trophy02.png`,
`Title_Ribbon01_Yellow.png`를 조합했다. 새 그림·스프라이트·폰트 에셋을 생성하지 않았다.
`ProjectSSeasonBossResultInstaller`는 Main을 다시 쓰지 않고 이 파생 프리팹과 해당 번역 테이블만
저장한다. 기존 일본어 Noto Sans JP Bold TMP에는 새 번역의 U+4ECA(今) 글리프를 추가했고,
GUID·원본 서체를 유지했다. Main 및 나머지 폰트 파일은 작업 전 해시를 유지한다.

검증 근거는 `Logs/SeasonBossResult/`에 있다. 원본 Editor Edit Mode 30/30, 서버 진행도 46/46,
우편 지급 회귀 24/24를 통과했다. 계정·날짜·시즌·피해량·종료 사유와 재시도에 따른 무보상을
검사했다. DEV 도메인 레이어 v14와 게임 API 배포 후 별도 신규 테스트 계정으로 Clear/Defeat/GiveUp,
각 재시도의 0 EXP·0 아이템 및 레벨·보유 데이터 보존을 실제 IAM HTTP API에서 확인했다.
기존 플레이어 데이터는 변경하지 않았고 live에는 배포하지 않았다.

실제 Main 결과 UI 복제본과 점수 프리팹을 Editor에서 렌더했다. 한국어·영어·일본어를 각각
1170×2532/1170×2080, 승리·패배·신기록으로 검사했으며 총 18장과 수치 보고서를 남겼다.
신기록 리본과 기존 승리 문구 사이 간격을 캡처로 조정했다. 역할별 폰트·문자 지원·언어 왕복·재열기,
점수 최대치 999,999,999,999 및 뷰 재사용도 검사했다. 최종 한국어 두 비율, 영어·일본어 전체 화면을
시각 확인했으며 잘림·겹침이 없다. 이 캡처는 실제 Play Mode 전투 애니메이션이나 실기기 검증을
대체하지 않는다. 실기기 및 온라인 전투를 직접 완료하는 동선은 미검증이다.
