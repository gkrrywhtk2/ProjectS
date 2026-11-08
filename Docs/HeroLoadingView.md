# 선택 히어로 로딩창

`Assets/Prefabs/UI/HeroLoadingView.prefab`은 원하는 Canvas/패널에 배치하는 로딩 UI다.
`Assets/Prefabs/UI/HeroLoadingOverlay.prefab`은 같은 View를 포함한 전체 화면용 Canvas 래퍼다.
게임의 기본 진입·퇴장 시점은 아래와 같이 연결되어 있다. 다른 위치에서도 View를 별도로 배치해 사용할 수 있다.

## 게임에 연결된 표시 시점

- 앱 실행: `BackendStartupLoadingView.Awake`에서 첫 타이틀 프레임을 가린다. 자동 로그인 계정은 로딩창이 표시되는 동안 기존 핸드셰이크·Main·언어 준비를 진행하고, 준비 완료 및 최소 2초를 만족한 뒤 타이틀을 표시한다. 첫 로그인은 최소 2초 후 기존 로그인 선택 화면을 표시한다.
- 타이틀 시작 터치: 준비된 로비(첫 접속이면 기존 튜토리얼 분기)를 공개하기 전에 별도로 최소 2초 표시한다. 연속 터치를 막는다.
- 일반·일일 골드·일일 젬 던전 입장: 기존 검은 히어로 그림자가 확대되어 화면을 덮고, 새 로딩창을 표시한다. 서버 입장 승인·비용 확정·런타임 준비와 로딩 최소 2초 후 로딩창이 검은 배경으로 페이드 아웃하고, 그림자가 축소되면서 전투 화면을 드러낸 뒤 전투를 시작한다.
- 시즌 보스 입장: 같은 그림자 → 새 로딩창 → 그림자 축소 연출을 사용한다. 입장 승인·전투 준비와 최소 2초 후 그림자가 걷힌 뒤 기존 시작 스킬 선택을 진행한다.
- 결과 확인 후 퇴장: 결과 화면의 로비 복귀 버튼에서 표시한다. 저장·정산이 확인되고 로비 초기화와 최소 2초가 끝나면 닫는다. 중도 포기의 기존 결과 확인도 유지한다.

시간은 unscaled real time 기준이며 2초는 최소값이다. 준비가 길면 계속 표시하고, 실패는 기존 오류·재시도 화면으로 돌린다.
모든 연결된 전환은 **0.2초 페이드 인 → 최소 표시 시간·준비 완료 대기 → 0.25초 페이드 아웃** 순서다.
페이드 인은 최소 2초에 포함되며, 페이드 아웃까지 기본 총 시간은 약 2.25초다.
화면 교체는 완전히 불투명한 프레임이 표시된 후에만 수행한다. 앱 시작 시에는 타이틀을 미리 숨기고,
시작 터치 뒤에는 불투명한 로딩창 아래에서 숨겨 로비·첫 튜토리얼이 자연스럽게 드러나도록 한다.
페이드와 히어로·패턴 애니메이션은 일시정지 중에도 동작하며, 페이드가 끝날 때까지 입력 차단과 로비 집계 지연을 유지한다.
`HeroLoadingTransition.Session`은 취소·씬 종료·새 표시로 교체된 작업이 이후 화면을 닫지 못하게 한다.
Main은 공용 프리팹 인스턴스 하나를 재사용한다. 예전 팁 화면 인스턴스는 제거했으며, 기존 실루엣 이미지·확대/축소 곡선은 Overlay 내부의 `StageEntrySilhouette`에 미리 배치하여 재사용한다.
입장 그림자 확대 0.7초와 축소 0.56초는 기존 연출 시간이다. 그 사이의 새 로딩창은 별도로 최소 2초를 유지하고 0.25초 동안 페이드 아웃한다. 따라서 준비가 빠른 스테이지 입장은 기본 약 3.51초이며, 앱·타이틀·퇴장은 기존 페이드만 사용한다.
`StageEntryLoading.IsVisible`의 기존 로비 집계 지연 조건도 새 로딩창의 표시 상태를 포함한다.

시작 전 히어로는 기기의 `ProjectS.Loading.LastHeroId.v1` 표시용 기록을 사용하고, 기록이 없거나 히어로가 삭제됐으면
신규 계정 기본 히어로 `hero_shuri`를 사용한다. 이 기록은 장착·보유 권한이나 서버 저장 데이터를 변경하지 않는다.
실제 장착 선택 변경 시 기록을 갱신하고 앱 일시정지·종료 경계에서 저장한다. 튜토리얼의 임시 히어로 변경은 기록하지 않는다.
타이틀 터치 후와 스테이지 전환에서는 현재 계정의 HeroManager 선택을 사용한다.

`Tools > ProjectS > UI > Hero Loading > Install Startup and Stage Transitions`가 씬 참조를 연결한다.
기존 Stage Entry 배치 메뉴도 같은 Main 구성을 설치하므로 이전 팁 화면을 다시 넣지 않는다.

## 배치와 호출

페이드를 포함한 기본 전환은 Overlay의 `HeroLoadingTransition`을 사용한다.

```csharp
[SerializeField] HeroLoadingTransition transition;

async System.Threading.Tasks.Task TransitionAsync(System.Threading.CancellationToken token)
{
    using var session = transition.Begin(token);
    await session.WaitForCoverAsync(); // 완전히 가린 프레임 이후 화면 교체·준비
    await PrepareContentAsync();
    await session.CompleteAsync(token); // 최소 2초 및 페이드 아웃까지 대기
}
```

같은 전환을 다시 열면 현재 투명도에서 페이드 인을 이어 간다. 이전 작업은 취소되고 다음 화면의 투명도·표시 상태를 바꾸지 못한다.
스테이지 그림자 연출을 포함하려면 `transition.BeginStageEntry(token)`을 호출한다. 같은 Session API로 대기·완료·취소하며 그림자가 걷힐 때까지 입력 차단과 로비 집계 지연을 유지한다.
취소·실패·소유자 파괴 시에는 즉시 닫아 오류나 재시도 화면을 가리지 않는다.
`View.Show()` / `Hide()`는 페이드 없는 직접 표시 API이며, 특정 영역에 View와 Transition을 함께 배치하면 동일한 페이드를 재사용할 수 있다.

1. 전체 화면은 `HeroLoadingOverlay`를 씬에 한 번 배치한다. Canvas 루트는 활성, 내부 `HeroLoadingView`는 비활성이 기본값이다.
2. 특정 영역은 기존 Canvas 아래에 `HeroLoadingView`를 배치하고 루트 RectTransform으로 영역을 지정한다. 부모 Canvas의 GraphicRaycaster가 필요하다.
3. 호출 스크립트의 `HeroLoadingView` 필드에 내부 View를 연결한다. 부모 계층이 활성인 상태에서 `Show()` / `Hide()`를 호출한다. 두 메서드는 UnityEvent에서도 사용할 수 있다.

```csharp
[SerializeField] HeroLoadingView loading;
[SerializeField] HeroManager heroManager;

void PrepareLoading()
{
    loading.BindHeroSource(heroManager); // 선택 사항: 씬 자동 탐색 대신 명시적으로 주입
}

void OpenLoading() => loading.Show();
void CloseLoading() => loading.Hide();
```

`Show()`는 현재 `HeroManager.GetSelectedHeroData()`를 사용한다. 표시 중 선택이 바뀌어도 다음 프레임에 갱신한다.
연결된 매니저가 없으면 표시 시작·씬 로드 경계에서 한 번 탐색한다. 매니저가 아직 없는 초기 화면에서는
프리팹의 `Default Hero`를 사용한다. 표시 중 같은 씬에서 매니저를 새로 만들거나 계정을 다른 매니저로
교체하는 호출자는 `BindHeroSource(newManager)`로 재연결한다. 소유자 파괴 후에는 이전 선택을 재사용하지 않는다.
특정 영웅을 지정하려면 `ShowHero(heroData)`를 사용한다. 다음 `Show()`는 다시 현재 선택을 따른다.

비동기 작업의 취소·재시도가 겹칠 수 있으면 표시 토큰을 사용한다.

```csharp
async System.Threading.Tasks.Task LoadAsync()
{
    uint ticket = loading.ShowFor();
    try
    {
        // 메인 스레드를 양보한 뒤 실제 비동기 작업을 시작한다.
        await System.Threading.Tasks.Task.Yield();
        await PrepareContentAsync(); // 적용할 기능의 실제 비동기 작업
    }
    finally
    {
        if (loading != null) loading.HideIfCurrent(ticket);
    }
}
```

`HideIfCurrent`는 이후 열린 로딩창을 이전 작업이 닫지 못하게 한다. 외부 `SetActive(false)`도 이전 토큰을
무효화한다. 작업의 취소·예외 처리와 씬 생명주기는 호출자가 소유한다. Unity API는 메인 스레드에서 호출한다.
화면을 띄운 뒤 메인 스레드를 동기 작업으로 막으면 애니메이션도 멈추므로 씬 로드는 `LoadSceneAsync`,
긴 준비는 프레임 분할 등 해당 작업에 맞는 비동기 경로를 사용한다.

## 디자인 조절

| 위치 | 설정 |
| --- | --- |
| View 루트 Image | 푸른 배경색. 기본 `#1B65BE` |
| `Pattern` RawImage | 지정한 원본 `bg_pattern.png`와 색·알파. 원본 자체 약 12% 알파를 유지 |
| `Pattern` DiagonalPatternScroll | Tile Size 800×800 Canvas 단위, Speed 48, Angle 45° — 오른쪽 위 이동 |
| `Content` RectTransform | 히어로와 문구 묶음의 앵커·위치·전체 배율 |
| `Content/HeroAnchor` | 히어로 위치와 배율. 기본 Scale 1.5로 최초 크기의 1.5배. 발 위치를 유지하며 위로 확대. 개별 캐릭터는 View의 Heroes 항목에서 보정 |
| `Content/LoadingLabel` | 문구 영역. Label 역할, 독립 상태 안내 중앙 정렬, 자동 축소 없음. Scale 1.5로 각 언어의 기존 표시 크기에서 1.5배 확대 |
| Overlay Canvas | 정렬 순서 32760, 1170×2532 기준 CanvasScaler |
| Overlay HeroLoadingTransition | Minimum Display Seconds 2, Fade In Seconds 0.2, Fade Out Seconds 0.25. 0이면 해당 페이드 생략 |
| Overlay StageEntrySilhouette | 기존 검은 히어로 이미지, Cover Seconds 0.7, Reveal Seconds 0.56. 입장 시에만 활성화 |

Overlay Canvas 루트의 CanvasGroup은 `Ignore Parent Groups`를 유지한다. 부모 타이틀을 숨겨도 로딩 Canvas가 함께 숨지 않도록 하는 설정이며,
실제 페이드는 내부 View의 CanvasGroup에서 처리한다. 미등록 히어로의 대체 초상화도 1.5배이고 기존 발 기준선을 유지한다.

Main 로비의 명시적 HeroData ↔ Spine 매핑을 가져와 8종의 실제 `Run` 애니메이션을 연결했다.
한 바퀴의 최대 경계로 크기를 맞추며 애니메이션에 따라 매 프레임 배율을 바꾸지 않는다.
캐릭터·패턴은 unscaled time을 사용하므로 `Time.timeScale = 0`에서도 움직인다.
새 영웅을 추가할 때는 View의 Heroes에 같은 HeroData와 SkeletonDataAsset, Run 이름, 스킨·배치를 연결한다.
등록되지 않은 영웅은 자신의 CardImage를 표시한다.

문구의 원본은 `ButtomUI/system.loading`이다. 한국어 `로딩중...`, 영어 `Loading...`, 일본어 `読み込み中...`,
브라질 `Carregando...`, 포르투갈 `A carregar...`를 연결했다. `SystemUiLocalizedLabel`이 언어 변경을 구독하며
`UiTextStyle(Label)`이 기존 언어별 서체·공유 머티리얼·크기를 적용한다. 새 폰트/TMP 에셋을 만들지 않았다.
`로딩중...`에 필요한 `딩`(U+B529)은 기존 Gmarket Sans Bold TMP의 Dynamic 아틀라스에 준비했다.

표시마다 Instantiate/Destroy하지 않고 배치한 인스턴스를 재사용한다. 숨기면 Update와 Spine 갱신도 정지한다.
같은 영웅을 다시 표시할 때 초기화된 스켈레톤·메시를 재사용하고, 선택이 바뀔 때만 해당 Spine 데이터를 초기화한다.
실제 진행·정산·저장과 게임 시간은 이 UI가 변경하지 않는다. 씬 이동 후에도 유지하려면 호출자가 수명을 관리한다.

## 편집기 도구와 검증

`Tools > ProjectS > UI > Hero Loading`에서 누락 프리팹 생성, Edit/Play Mode 검사와 캡처를 실행한다.
생성 도구는 기존 프리팹의 디자인 수정과 기존 번역을 덮어쓰지 않고, 실제 테이블에서 bootstrap snapshot을 다시 생성한다.
게임 씬을 자동 수정하거나 Font Builder를 실행하지 않는다.

검증 기록: `Docs/Reports/HeroLoading-2026-11-08/`.
페이드 및 히어로 확대 후속 검증: `Docs/Reports/HeroLoadingFade-2026-11-08/`.
스테이지 그림자 연출 복구 검증: `Docs/Reports/StageEntrySilhouette-2026-11-08/`.
2026-11-08 후속 변경: 공용 최소 표시 시간을 2초로 조정했다. 기존 Edit Mode 47개와 Play Mode 6개를 2초 기준으로 재검증했으며 모두 통과했다. 결과는 `Logs/HeroLoadingTwoSeconds/`에 남겼다.
Editor 렌더·PlayerLoop 검증과 실제 iOS 기기/온라인 로딩 동선의 검증은 구분한다.
