# ProjectS 보상형 광고 도입 기획

2026-11-06 · 개발 빌드에서 Google 테스트 광고로 검증하는 1차 기획안

현재 광고 연결 4곳과 Stage SO 66개의 리롤 설정은 [광고 관리 엑셀](Ads/outputs/01a1b0cd-e607-7eb3-a20b-e03db24fbd4e/ProjectS_AdManagement.xlsx)에서 확인한다. 확인일의 코드·씬을 추출한 파일이며, 기기 확인 상태·변경 희망 횟수·메모는 노란 칸에서 관리한다. 엑셀 수정은 게임에 자동 적용되지 않는다.

첫 적용 위치는 Main의 에너지 구매 팝업이다. 로비 상단 에너지를 누르면 열리는 기존 팝업에서 광고 한 편의 보상 조건을 충족하면 **에너지 15개**를 지급한다. 계정별로 **하루 5회**까지 받을 수 있으며, 두 값은 현재 Main 씬의 설정을 사용한다. [Main 씬](../Assets/Scenes/Main.unity) · [팝업과 버튼 연결](../Assets/Tests/Editor/EnergyPurchaseSceneTests.cs)

에너지 구매 팝업의 광고 버튼은 공통 광고 파이프라인에 연결된다. 광고는 팝업이 처음 열릴 때 준비하고, 남은 횟수는 당일 지급 기록으로 계산한다. 로그인한 개발 계정은 광고 지급 필드를 지원하는 개발 서버에서 시청할 수 있다. Editor 오프라인 모드에서는 Google 모의 광고와 로컬 저장으로 검증할 수 있다. [EnergyPurchaseUI](../Assets/Scripts/UI/EnergyPurchaseUI.cs) · [광고 파이프라인](../Assets/Scripts/UI/RewardedAdPipeline.cs)

## 플레이어 동선과 보상 규칙

1. 로비 상단 에너지를 눌러 구매 팝업을 연다. 광고 카드에 **광고 보기**, **에너지 ×15**, **오늘 남은 횟수**를 함께 표시한다. 광고 준비와 지급 조건이 모두 충족되면 버튼을 활성화한다. 플레이어가 버튼을 직접 눌렀을 때만 광고가 열린다. [AdMob 보상형 광고 정책](https://support.google.com/admob/answer/7313578?hl=ko)
2. 광고가 시청 보상 조건을 충족하면 에너지 15개와 광고 사용 횟수 1회를 한 번에 반영한다. 젬 차감은 0이며 젬 구매 횟수와 광고 횟수는 독립이다. 팝업에 표시한 보상량을 지급 규칙으로 사용한다. Google 샘플 광고의 콜백 보상량은 테스트 결과에 기록할 수 있다.
3. 광고가 닫히고 저장까지 완료되면 기존 `Reward_Open`에 에너지 보상 카드를 표시한다. 상단 에너지 잔액과 광고 남은 횟수는 기존 값 갱신 경로와 지급 결과를 통해 갱신한다. 플레이어는 보상 확인 후 로비에서 다음 행동을 선택한다.

일일 횟수는 기존 `DailyDealsCalendar`의 **한국시간 00:00** 기준을 사용한다. 연결 계정은 `CurrencyManager.ResourceUtcNow`의 서버 시각 추정을 사용하고, 자정을 넘겨 시청하면 보상 콜백을 처리한 날에 횟수를 기록한다. 같은 지급의 저장 재시도에는 최초 계산한 날짜를 사용한다. 에너지 30은 기본 자연 회복 상한이다. 예를 들어 `30/30`에서 받으면 `45/30`이며, `MaxStoredEnergy`까지 15개 전량을 담을 수 있을 때 시청을 허용한다. [일일 리셋 기준](../Assets/Scripts/Shop/DailyDealsClock.cs) · [에너지 저장 및 회복](../Assets/Scripts/Others/CurrencyManager.cs)

| 광고 카드 상태 | 표시와 동작 |
| --- | --- |
| 준비 중 | `광고 준비 중…`을 표시하고 시청 버튼을 잠근다. |
| 시청 가능 | `광고 보기` 버튼과 지급 수량, 남은 횟수를 보여 준다. 팝업을 닫아 로비로 돌아갈 수 있다. |
| 로드·표시 실패 또는 광고 없음 | `광고를 불러올 수 없어요`를 표시한다. 다시 불러오기는 광고를 준비하는 동작이고, 표시할 때는 플레이어가 시청 버튼을 다시 누른다. |
| 시청 중 또는 지급 저장 중 | 시청·젬 구매·팝업 닫기를 잠근다. 광고가 닫힌 뒤 저장이 진행 중이면 `보상 저장 중…`을 표시한다. |
| 보상 콜백 없이 닫힘 | 팝업 조작을 복구한다. 에너지와 광고 사용 횟수 변화는 0이다. |
| 저장 응답 미확인 | `보상 저장 다시 시도`로 같은 지급을 정산한다. 새 시청은 기존 건의 정산 뒤에 가능하다. |
| 일일 한도 도달 또는 보관 한도 부족 | 현재 사유를 안내하고 시청 버튼을 잠근다. 광고 한도를 소진했더라도 젬 구매는 자체 조건에 따라 이용할 수 있다. |

## 공통 광고 파이프라인과 게재 위치

게임 이벤트는 광고를 제안할 시점을 정한다. 화면에서 광고를 보면 무엇을 받는지 먼저 보여 주고, 플레이어가 시청을 선택하면 **게재 위치 ID**(`placementId`)와 필요한 게임 상황 ID를 공통 파이프라인에 넘긴다. 예를 들어 전투 결과는 해당 플레이의 `runId`를 함께 넘긴다. [AdMob 보상형 광고 정책](https://support.google.com/admob/answer/7313578?hl=ko)

게재 위치마다 광고 단위 키, 보상 규칙, 표시 가능 조건과 이용 한도를 설정한다. 게재 위치 ID는 게임에서 사용하는 이름이고, 광고 단위 ID는 그 위치에 매핑된 플랫폼별 AdMob 설정이다. 첫 게재 위치 `lobby_energy`는 기존 씬의 에너지 15개와 계정당 하루 5회를 사용한다. 이후 예를 들어 특정 이벤트 버튼에 고정 골드 보상을 연결하거나, 결과 화면에 `runId`당 한 번의 추가 보상을 연결할 수 있다. 두 예시는 향후 추가할 위치다.

공통 파이프라인은 광고 준비·표시·종료와 시청 시도별 중복 처리를 맡는다. 지급 단계는 게재 위치에 연결된 규칙으로 대상과 횟수를 검사하고, 해당 보상의 저장 경로를 호출한다. 정액 재화·아이템은 지원되는 보상 정의와 수량을 설정해 연결할 수 있도록 `RewardItemData`와 `RewardItemStack`을 재사용한다. 부활처럼 전투 상태를 바꾸는 보상은 해당 게임 기능의 처리기를 연결한다. 두 경우 모두 같은 광고 호출 흐름을 사용한다. [기존 보상 정의](../Assets/Scripts/Stage/Result/RewardItemData.cs) · [보상 수량 구조](../Assets/Scripts/Stage/Result/ResultRewardTypes.cs)

## 광고 SDK와 게임 연결

### 재사용 버튼 설정

`RewardedAdButton`은 버튼에 붙이는 공통 컴포넌트다. `Rewards`에서 기존 `RewardItemData`와 수량을 여러 개 지정하고, `Daily Limit`으로 하루 지급 횟수를 설정한다. `0`은 횟수 제한을 사용하지 않는 설정이다. `Placement Id`는 영문·숫자·밑줄·하이픈으로 된 고유 이름을 사용한다. 서로 다른 위치는 다른 ID를 쓰고, 같은 ID를 쓰는 버튼은 사용 횟수를 공유한다.

플랫폼별 광고 단위 ID는 `Assets/Resources/RewardedAdSettings.asset` 한 곳에서 관리한다. `Ios Ad Unit Id`와 `Android Ad Unit Id`에 각 플랫폼의 보상형 광고 단위 ID를 넣으면 모든 `RewardedAdButton`에 적용된다. `Placement Id`는 게임의 보상·횟수를 구분하는 이름이다. AdMob 앱 ID는 기존 Google Mobile Ads Settings에서 관리한다. 중앙 광고 설정이 없거나 현재 플랫폼 ID가 비어 있으면 광고 요청을 시작하지 않는다.

1. 원하는 로비 버튼에 `RewardedAdButton`을 추가한다. `Currency`, `Game State`, `Reward Grant Service` 참조를 확인한다.
2. `Placement Id`를 `free_gold`처럼 지정하고 `Rewards`에 아이템과 수량을 넣는다.
3. `Daily Limit`을 설정한다. 기본으로 켜진 `Connect Button Automatically`가 버튼 클릭을 연결한다. `On Click()`에 직접 `WatchAd()`를 연결할 때는 자동 연결을 끈다.
4. 상태 문구를 바꾸려면 `Button Text`를 지정한다. 획득 창을 표시하려면 `Reward Open View`와 `Reward Frame Prefab`에 기존 `Reward_Open` 및 아이템 카드 프리팹을 연결한다.

에너지 구매 팝업의 `Button_WatchAd`에는 이 컴포넌트가 연결되어 있다. 보상은 에너지 15개, 하루 제한은 5회다. 앞으로 이 두 값은 `RewardedAdButton`에서 수정한다. `lobby_energy` ID는 기존 계정의 에너지 광고 횟수를 이어 쓰며, 새 위치의 횟수는 `rewardedAdClaims`로 구분해 저장한다. 새로운 위치를 모바일에서 사용하려면 개발 API가 `rewardedAdVersion = 1`을 반환해야 한다.

### 추후 광고 제거 상품 연결

`RewardedAdButton`은 중앙 `RewardedAdEntitlements`를 통해 두 경로를 선택한다. 기본 공급자는 없으므로 현재 빌드는 기존 광고 시청 방식으로 동작한다. 상품·구매·복원·서버의 소유권 검증은 아직 구현하지 않았다.

| 보유 판정 | 버튼 동작 | 공통으로 유지하는 처리 |
| --- | --- | --- |
| 공급자 없음 또는 `CanSkipAd(placementId) == false` | 광고 준비 후 시청 완료 콜백에서 지급 | 보상 규칙·하루 제한·계정 확인·저장·중복 지급 방지·획득 연출 |
| `CanSkipAd(placementId) == true` | 광고 초기화·로드·재생 없이 클릭으로 지급 | 위와 동일 |

상품을 구현할 때 `IRewardedAdEntitlementProvider`를 구현한 계정 소유권 서비스를 연결한다. `CanSkipAd(string placementId)`는 검증을 마친 현재 계정의 메모리 상태를 동기적으로 읽으며, 호출 중 서버 요청·씬 전체 검색·저장을 하지 않는다. 아직 확인되지 않은 소유권은 `false`를 반환한다. 상품 정책에 따라 일부 게재 위치에만 혜택을 적용할 수도 있다.

```csharp
// 로그인과 상품 소유권 확인을 마친 뒤 현재 계정용 공급자를 등록한다.
RewardedAdEntitlements.SetProvider(verifiedOwnershipProvider);
```

구매·복원·환불 등으로 소유권이 바뀌면 공급자의 `Changed` 이벤트를 Unity 메인 스레드에서 발생시킨다. 활성화된 버튼은 즉시 다시 판정하며, 숨겨진 버튼은 다음 활성화 때 현재 값을 읽는다. 공급자는 등록 당시의 BackendSession 상태와 handshake에 묶이고, 계정 전환 이벤트에서 자동 해제된다. 새 계정의 소유권 검증 후 다시 등록해야 한다. `SetProvider(null)`로 명시 해제할 수도 있다. 파괴된 Unity 객체 공급자의 권한은 사용하지 않는다. [중앙 소유권 연결부](../Assets/Scripts/UI/RewardedAdEntitlements.cs)

생략 경로는 광고 설정이 비어 있거나 기존 광고가 로딩 중이어도 사용할 수 있다. 로비·저장 가능 여부와 일일 한도 검사는 그대로 적용한다. 지급 시작 직전에 계정과 생략 권한을 다시 확인하며, 이미 지급된 보상의 저장이 실패한 경우에는 소유권이 바뀌어도 원래 보상·횟수를 중복 반영하지 않고 저장만 재시도한다. 표시용 `Button Text`가 연결된 버튼은 `rewarded_ad.claim`의 ko/en/ja 번역으로 `보상 받기` / `Claim` / `受け取る`를 표시한다. 상자 버튼의 기존 `무료` 문구는 유지한다.

### 상점의 일반·고급 상자

Main 상점의 두 `무료` 광고 버튼도 `RewardedAdButton`을 사용한다. 광고 ID는 중앙 `RewardedAdSettings`를 그대로 사용하며, 준비된 광고는 광고 단위 ID가 같은 버튼끼리 공유한다.

| 상자 | Placement Id | 하루 제한 | 보상 |
| --- | --- | --- | --- |
| 일반 | `shop_box_normal` | 1회 | `NormalShopBox`의 기존 드롭 테이블에서 1회 추첨 |
| 고급 | `shop_box_epic` | 1회 | `EpicShopBox`의 기존 드롭 테이블에서 1회 추첨 |

`ShopBoxAdButton`은 상자의 드롭 테이블과 기존 열기 연출을 연결하는 어댑터다. 광고 시작 전에 보상 한 건을 추첨하고, SDK의 보상 콜백을 받으면 공통 지급 서비스로 지급한 뒤 사용 기록과 함께 저장한다. 저장 재시도에서는 같은 추첨 결과를 사용한다. 저장을 마치면 해당 등급의 상자 열기 연출과 보상 획득 화면을 표시하며, 이 화면에서 보상을 다시 지급하지 않는다. 광고에는 열쇠나 젬을 소비하지 않는다.

각 버튼의 사용 기록은 계정별로 독립 저장되며 KST 자정에 초기화된다. 사용을 마친 버튼은 비활성화하고 `CanvasGroup.alpha = 0.45`로 아이콘·문구·배경을 함께 흐리게 한다. 중도 종료나 광고 표시 실패로 보상 콜백을 받지 못하면 보상과 사용 횟수는 바뀌지 않는다. 저장 실패로 지급이 대기 중이면 같은 버튼으로 저장을 재시도할 수 있다. 기존 `무료`의 ko/en/ja 번역과 폰트는 유지한다.

상자 보상을 바꾸려면 해당 `ShopBoxData`의 드롭 테이블을 수정한다. 하루 제한은 광고 버튼의 `RewardedAdButton.Daily Limit`에서 관리한다. 이 두 상자는 동적 추첨을 사용하므로 일반 컴포넌트의 고정 `Rewards` 배열 대신 `ShopBoxAdButton.Box Data`를 설정한다. Main 연결을 복원할 때는 `Tools > ProjectS > UI > Connect Shop Box Rewarded Ads`를 사용한다. [상자 어댑터](../Assets/Scripts/Shop/ShopBox/ShopBoxAdButton.cs) · [상자 연출](../Assets/Scripts/Shop/ShopBox/ShopBoxManager.cs) · [씬 연결 도구](../Assets/Editor/ProjectSShopBoxRewardedAdInstaller.cs)

### 스킬 선택 이벤트의 다시 뽑기

Main의 기존 리롤 버튼은 `SkillChoiceRewardedReroll`을 통해 공통 `RewardedAdPipeline`·`RewardedAdSettings`·`RewardedAdEntitlements`를 사용한다. 게재 위치 ID는 `skill_choice_reroll`이며, 보상은 현재 선택지 재추첨이다. 광고 단위 ID는 중앙 설정을 그대로 읽는다.

횟수는 현재 스테이지의 `StageSpawnProfile.SkillChoiceRerollCount`(`skillChoiceRerollCount`)가 정한다. `ChoiceSkillManager`가 한 판의 남은 횟수를 소유하며, 다음 레벨의 선택창을 열어도 차감된 값을 유지한다. 새 판에서는 기존 `GameRuntimeResetter.ResetForNewGame()` → `ResetRerollRuntimeState()` 경로로 SO 설정 횟수를 복원한다. SO 원본 값은 바꾸지 않는다. 소진 시에는 기존처럼 리롤 버튼을 숨기며, 횟수가 0인 스테이지에서는 광고를 준비하지 않는다. [Stage SO](../Assets/Scripts/Stage/StageSpawnProfile.cs) · [스킬 선택 관리자](../Assets/Scripts/UI/SelectEvent/ChoiceSkillManager.cs)

선택지가 표시되고 게임이 일시정지된 동안 광고 한 건을 준비한다. 준비 완료 후 버튼을 누르면 광고가 열리고, 보상 콜백을 받은 뒤 광고까지 닫히면 한 번만 재추첨하고 횟수를 1 줄인다. 중도 종료·로드 실패·표시 실패는 선택지와 횟수를 유지한다. 광고 시청 중에는 리롤 연타와 기존 카드 선택을 막는다. 광고가 끝난 뒤에도 선택창의 일시정지는 유지되며, 스킬을 선택하면 기존 흐름대로 진행한다.

리롤 시도는 선택창 버전·현재 Stage SO·계정·튜토리얼 세대에 묶인다. 창을 닫거나 같은 SO로 새 판을 시작하거나 계정·스테이지가 바뀌면 이전 광고 결과로 새 선택지를 재추첨하지 않는다. 광고 제거 공급자가 이 게재 위치에 `true`를 반환하면 광고 준비·시청을 생략하고 같은 한 판의 횟수 제한 안에서 즉시 재추첨한다. 매 리롤마다 새 디스크·서버 저장을 추가하지 않으며, 이번 한 판의 런타임 상태로 관리한다. [리롤 광고 어댑터](../Assets/Scripts/UI/SelectEvent/SkillChoiceRewardedReroll.cs)

이 게재 위치만 **열린 스킬 선택창의 Paused 상태**에서 요청을 허용한다. 일반 Playing·다른 일시정지 화면·입장 팁·튜토리얼·결과 화면에서는 새 광고 요청을 하지 않는다. 에너지·상자 광고의 기존 로비 조건은 유지한다. 현재 모바일 요청은 기존 개발 환경·내부 테스트 빌드 범위에서만 허용한다.

지급 대상은 기존 보상 서비스가 지원하는 재화·열쇠·스킬 조각·룬·영웅 경험치다. 계정 경험치는 서버의 진행 처리 경로를 사용한다. 광고 준비와 표시는 로비에서만 시작하며, 시청 후 보상 저장은 팝업이 비활성화되어도 같은 계정에서 완료한다. 저장 재시도는 이미 정한 보상과 횟수를 유지한다.

구현 시 OpenUPM의 `com.google.ads.mobile`을 사용하고, Google 공식 릴리스 `11.6.0`을 첫 고정 버전 후보로 둔다. ProjectS의 Unity `6000.3.13f1`, iOS 타깃 `15.0`, Android 최소 API `25`는 확인했다. 네이티브 빌드에서 iOS Xcode·CocoaPods 연동 및 `GADApplicationIdentifier`, Android Gradle 의존성·병합 매니페스트의 App ID와 실제 타깃 API를 검증한다. 현재 Android 타깃은 자동 선택이다. [프로젝트 버전](../ProjectSettings/ProjectVersion.txt) · [플레이어 설정](../ProjectSettings/ProjectSettings.asset) · [Unity 설치 가이드](https://developers.google.com/admob/unity/quick-start?hl=ko) · [플러그인 릴리스](https://github.com/googleads/googleads-mobile-unity/releases/tag/v11.6.0)

| 플랫폼 | Google 샘플 App ID | Google 보상형 테스트 광고 단위 ID |
| --- | --- | --- |
| iOS | `ca-app-pub-3940256099942544~1458002511` | `ca-app-pub-3940256099942544/1712485313` |
| Android | `ca-app-pub-3940256099942544~3347511713` | `ca-app-pub-3940256099942544/5224354917` |

이 구성으로 AdMob 계정 승인 전에 내부 테스트를 진행할 수 있다. App ID는 플랫폼별 플러그인 설정에 넣고, 광고 단위 ID는 `RewardedAd.Load()`에 넘긴다. 모바일에서는 `dev` 빌드·개발 백엔드·테스트 기능 설정이 모두 맞을 때 광고를 연다. Editor 자동 검증에서는 콜백과 오류를 제어할 수 있는 대역을 주입한다. [Google Unity 샘플 App ID](https://raw.githubusercontent.com/googleads/googleads-mobile-unity/main/samples/HelloWorld/Assets/GoogleMobileAds/Resources/GoogleMobileAdsSettings.asset) · [형식별 테스트 광고 단위](https://developers.google.com/admob/unity/test-ads?hl=ko)

- 광고 서비스는 앱 실행 중 한 번 초기화한다. 로그인과 로비 준비가 끝난 뒤 광고 한 개를 미리 불러오고, 버튼을 누르는 시점에 `CanShowAd()`와 지급 조건을 다시 확인한다. 광고를 사용하거나 만료되면 `Destroy()`로 정리하고, 다음 로비 진입 또는 팝업이 열린 상태에서 필요한 경우에만 한 건을 불러온다. 로드 실패 후에는 사용자 재시도에 짧은 간격 제한을 둔다. [보상형 광고 수명주기](https://developers.google.com/admob/unity/rewarded?hl=ko)
- 시청 시작 전에 시도 ID, 게재 위치와 게임 상황 ID, 플레이어·세션, 시청 전에 안내한 보상 규칙을 묶어 한 건만 진행한다. 광고 종료와 보상 콜백을 별도 신호로 처리하고, 테스트 광고는 `Show()` 보상 콜백으로 지급을 시작한다. Unity 객체와 재화 갱신은 메인 스레드에서 처리한다. 콜백이 중복되거나 씬·계정이 바뀐 경우에는 캡처한 소유자와 게재 위치를 대조한다. 팝업이 비활성화되어도 같은 세션의 지급 저장은 진행한다. [보상 콜백](https://developers.google.com/admob/unity/rewarded?hl=ko) · [Unity 메인 스레드 처리](https://developers.google.com/admob/unity/global-settings?hl=ko)
- 에너지 게재 위치의 광고 준비·재시도·표시는 로비에서만 허용한다. `Ready`에서도 입장 예약·팁 표시·튜토리얼 중에는 광고 요청을 미룬다. 첫 구현에서는 `Playing`·`Paused`·`Clear`·`GameOver` 중 새 광고 요청이 0회다. 기존 팝업의 주기적 `Refresh()`는 표시값만 다루며, 광고 서비스는 상태 변화와 사용자 입력으로 동작한다. 이미 발생한 보상의 저장은 화면 상태와 별개로 진행한다. [로비 표시 제한](../Assets/Scripts/UI/RewardNotifications/RewardNotificationService.cs) · [기존 전투 끊김 사례](BugReports/BUG-2026-11-01-001-PeriodicLobbyRewardStutter.md)

## 개발 계정의 보상 저장

광고 SDK는 시청 결과를 알려 주고, 보상 지급은 게임의 재화 처리 경로가 소유한다. 에너지 광고의 날짜와 횟수(`energyAdDayKey`, `energyAdsClaimedToday`)는 젬 구매 필드와 별도로 유지한다. 새 위치의 날짜와 횟수는 `rewardedAdClaims`에 저장한다. 광고 시청 보상과 횟수 변경을 함께 저장한 뒤 `Reward_Open`에 결과를 표시한다. [광고 지급 트랜잭션](../Assets/Scripts/UI/RewardedAdClaimTransaction.cs) · [재화 관리자](../Assets/Scripts/Others/CurrencyManager.cs)

- Editor 로컬 검증은 `CurrencyData`와 기존 저장소를 사용한다. 개발 서버에 연결된 실기기에서는 `RemoteResourceState`의 입출력, 서버의 재화 저장 및 bootstrap 응답까지 광고 필드를 연결하고, `SaveAllAtTriggerAsync(RewardedAd)`로 같은 스냅샷에 저장한다. 기존 계정의 새 필드 기본값은 빈 날짜와 0회다. 구버전 클라이언트가 광고 필드를 생략한 저장은 기존 서버 값을 보존한다. 광고 필드 지원을 응답에 명시하는 서버에서 시청을 활성화하고, 저장 결과에 에너지와 횟수가 함께 반영됐는지 확인한다. [스냅샷 저장 경계](../Assets/Scripts/PlayerData/Remote/RemoteEconomyCoordinator.cs) · [개발 서버 스냅샷 구현](../Infrastructure/cloudformation/project-s-dev-guest-crud.yml)
- 저장 응답이 유실되면 현재 지급 건의 상태를 유지하고, 전송 전 저장함(outbox)에 기록된 `requestId`와 본문으로 먼저 이전 요청을 재확인한다. 재시도 중 재화는 한 번만 반영된다. 서버 revision이 충돌하면 기존 충돌 처리 규칙을 적용한다. 서버 상태를 복원할 수 있는 경우 잔액과 횟수를 대조하고, 해결되지 않은 요청은 저장함에 보존해 충돌 상태로 안내한다. 재시작 복구의 기준점은 저장함에 요청이 기록된 시점이다. SDK가 보상 콜백을 전달하기 전이나 저장함에 기록하기 전에 앱이 종료된 경우는 개발 검증의 복구 보장 범위 밖이다. [저장 재전송과 충돌 처리](../Assets/Scripts/PlayerData/Remote/RemoteSnapshotSaveService.cs) · [현재 저장 방식의 경계](StoreEconomyReleaseReadiness.md)

## 문구와 화면 검증

광고 버튼은 `Shop` 테이블의 ko/en/ja 번역을 사용한다. 시청 버튼 문구는 `광고 보기` / `Watch ad` / `広告をみる`를 초안으로 잡는다. 카드에 에너지 아이콘과 보상 수량, 남은 횟수를 함께 표시한다. 버튼은 `Action`, 수량은 `Numeric`, 남은 횟수와 상태 안내는 카드 안의 `Label` 또는 `Body` 문맥으로 연결한다. 기존 언어별 폰트와 공유 머티리얼을 재사용한다. `Group_ResourceBar`의 수량·회복 시간과 `ItemFrameData.count`의 원본 표현은 각각의 기존 예외를 유지하고 실제 값은 갱신한다. [다국어 정책](TypographyReferences/MultilingualTypographyPolicy.md) · [FontManager 가이드](../Assets/_Locale/FontManagerGuide.md)

한국어는 기존 에너지 팝업과 상단 자원 바를 회귀 기준으로 두고, 영어·일본어는 실제 번역으로 버튼과 상태별 글자 경계·글리프·외곽선을 각각 확인한다. 길이가 다른 화면 비율과 팝업 재열기, 광고 복귀, 언어 왕복에서 같은 지급 상태가 표시되어야 한다. 부족한 공간은 해당 카드나 버튼 영역부터 조정한다. 설치 도구 재실행 후에도 씬 연결과 번역·표현이 유지되는지 검사한다. [영어 계획](TypographyReferences/EnglishTypographyPlan.md) · [일본어 계획](TypographyReferences/JapaneseTypographyPlan.md) · [팝업 설치 도구](../Assets/Editor/ProjectSEnergyPurchaseInstaller.cs)

## 구현 순서와 완료 기준

1. **iOS 테스트 광고부터 확인한다.** `.dev` 빌드에서 공식 테스트 광고를 로드하고 열기·보상·닫힘·표시 실패 이벤트를 확인한다. Unity Editor 대역으로 로드 실패와 콜백 중복을 재현하고, 두 테스트 게재 위치가 같은 광고 서비스에서 각자 연결된 보상으로 이어지는지 확인한다. 실제 게임 화면에는 에너지 게재 위치 한 곳을 연결한다. [iOS 개발 설정](../ProjectSettings/ProjectSettings.asset)
2. **에너지 팝업부터 저장까지 연결한다.** `30/30 → 45/30`, `남은 횟수 5 → 4`, `젬 변화 0`을 확인하고 앱을 재시작해 동일 값을 확인한다. 중도 닫힘과 로드 실패는 지급 0회, 연타 및 중복 콜백은 유효한 시청 한 건당 지급 1회가 기준이다. 광고와 젬 구매의 한도 분리, 5회 소진과 KST 자정, 보관 한도, 저장 응답 유실과 충돌, 구버전 스냅샷, 계정 전환을 각각 확인한다.
3. **기기와 화면을 검증한다.** iOS와 Android 실기기에서 테스트 광고 및 앱 백그라운드·복귀를 각각 확인한다. 로비 반복 진입, Ready+입장 팁과 전투·일시정지·결과 동선에서 실제 PlayerLoop의 광고 초기화·로드·표시 호출 횟수를 기록한다. 팁·전투·일시정지·결과에서 새 광고 요청은 0회가 기준이다. 언어별 화면 결과와 기존 한국어 회귀 결과는 따로 기록한다.

## 운영 광고 전환 조건

AdMob 계정·앱 승인과 `app-ads.txt` 확인 후 플랫폼별 운영 App ID와 보상형 광고 단위를 사용한다. 운영 환경은 UMP 동의 상태를 확인한 뒤 광고 요청을 허용하고, 필요한 경우 개인정보 옵션과 iOS ATT를 연결한다. 개발 샘플 설정과 운영 설정을 빌드에서 구분한다. [앱 등록과 인증](https://support.google.com/admob/answer/15948559?hl=ko) · [UMP 가이드](https://developers.google.com/admob/unity/privacy?hl=ko) · [iOS 개인정보 보호](https://developers.google.com/admob/unity/privacy/strategies?hl=ko)

운영 계정의 재화와 아이템은 서버가 지급한다. 서버가 발급한 일회성 보상 요청 ID로 플레이어와 게재 위치를 연결하고, AdMob 서버 측 검증(SSV) 콜백의 서명, 광고 단위와 `transaction_id`를 확인한다. 서버에 등록한 게재 위치 규칙으로 이용 한도와 지급 수량을 결정하고, 잔액과 카운터를 한 트랜잭션에 반영한다. 클라이언트는 확인된 결과를 읽어 표시한다. 이 경로는 기존 서버 권위 경제 전환과 라이브 빌드 조건이 충족된 뒤 연다. [AdMob SSV 가이드](https://developers.google.com/admob/unity/ssv?hl=ko) · [ProjectS 출시 조건](StoreEconomyReleaseReadiness.md)

## 개발 검증 결과

격리된 Unity Editor의 Main 씬에서 실제 에너지 팝업을 열고 Google SDK 모의 광고를 시청했다. 보상 카드에 에너지 15개가 표시됐고, 에너지 45와 사용 횟수 1이 로컬 파일에 함께 저장됐다. 같은 동선에서 연타 후 젬 잔액과 젬 구매 횟수를 대조했다. 입장 예약과 Playing·Paused·Clear·GameOver 상태에서는 광고 로드가 시작되지 않았다. Unity 에너지·스냅샷 회귀 41개와 서버 저장·라이브 쓰기 정책 테스트 50개가 통과했다.

- 한국어는 기존 Main 팝업의 버튼·보상 카드와 상단 자원 바를 확인했다.
- 영어와 일본어는 각각 실제 번역으로 시청 버튼·보상량·남은 횟수의 글리프와 영역을 확인했다. 언어 전환 후 한국어 복귀도 확인했다.
- iOS 개발용 Xcode 산출물에서 Google 테스트 App ID와 광고 SDK 의존성을 확인했다. CocoaPods의 공식 CDN을 사용해 격리 산출물의 의존성을 해석했다. 개발 서버 연결 및 iOS·Android 실기기 검증은 광고 지급 필드를 포함한 개발 API 배포 후 진행한다.

## 2026년 11월 7일 범용 버튼 전환

`RewardedAdButton`을 구현하고 Main 에너지 광고 버튼의 클릭 연결과 보상 설정을 이 컴포넌트로 옮겼다. 기존 에너지 광고 사용 기록을 유지하며, 개발 API에는 새 위치별 횟수 저장과 이전 클라이언트 저장의 호환 처리를 배포했다. 배포한 Lambda 코드가 서버 검사 52개를 통과한 후보와 일치하는 것을 확인했다.

Unity Edit Mode 63개와 Play Mode 5개가 통과했다. 검사 범위는 여러 보상과 위치별 횟수 저장, 저장 재시도·중복 콜백·계정 취소, Main의 실제 버튼 연결, 입장 예약·팁 표시 및 Playing·Paused·Clear·GameOver에서 SDK 요청 차단, 로비 복귀 후 입력 가능 상태다. 이번 전환의 iOS 광고 재생과 보상 저장은 새 모바일 빌드에서 확인한다. [버튼 검사](../Assets/Tests/Editor/RewardedAdButtonTests.cs) · [씬 연결 검사](../Assets/Tests/Editor/EnergyPurchaseSceneTests.cs) · [PlayerLoop 검사](../Assets/Tests/PlayMode/Frames/RewardedAdButtonContextPlayModeTests.cs)

## 2026년 11월 7일 상점 상자 광고 연결 검증

Main의 일반·고급 상자 광고 버튼에 위 설정을 연결했다. 상자 광고 검사 7개와 기존 상자·에너지·스냅샷·상점 검사 90개가 Edit Mode에서 통과했다. 추가로 실행한 기존 `ShopLocalizationTests.DailyCardRefreshesFreePurchasedAndNumericStatesAcrossLanguagesAndReopening` 1개는 영어 가격 폰트를 다른 언어에서도 그대로 기대해 실패했다. 상점 광고 변경 전 Main과 `ShopBoxManager`·`RewardPageColorSet` 코드로 되돌린 격리 프로젝트에서도 같은 Sen/GmarketSans 기대값 불일치가 재현됐다. 이 광고 작업에서는 해당 폰트 구현과 테스트를 변경하지 않았다. 결과는 `Logs/ShopBoxAds/EditModeTests.xml`, 변경 전 결과는 `BaselineLocalizationTests.xml`에 있다.

Play Mode 9개도 통과했다(`Logs/ShopBoxAds/PlayModeTests.xml`). SDK의 실제 `RewardedAd` 객체에 네이티브 클라이언트 대역을 연결해 일반·고급 각각의 완료·중도 종료 4개를 검사했고, 기존 지급 경로·광고 허용 상태 5개를 함께 확인했다. 완료 시 한 번 지급·저장·소진 처리, 중복 콜백 무시, 젬·열쇠 미소비, 보상 창 표시와 소진 후 재실행 차단을 확인했다. 영상 재생과 네트워크 요청은 발생시키지 않았다. [광고 지급 경로 검사](../Assets/Tests/PlayMode/ShopBoxRewardedAdPlayModeTests.cs)

UI 상태를 재현한 Editor 렌더에서 ko/en/ja의 실제 번역, 사용 전·일반만 소진·둘 다 소진 상태를 각각 확인했다. 번역은 실제 Shop 테이블 값을 사용하고, 소진 상태는 저장된 횟수를 주입한 화면이다. 실기기의 광고 복귀 화면이나 광고 재생 통과 결과를 대신하지 않는다. 이미지와 로그는 `Logs/ShopBoxAds`에 있으며 iOS·Android 광고 재생과 연결된 개발 서버의 실제 상자 보상 저장은 새 모바일 빌드에서 확인한다.

## 2026년 11월 7일 광고 제거 분기 준비 검증

상품 구현 없이 중앙 소유권 공급자와 광고 생략 분기만 추가했다. 서로 다른 Edit Mode 검사 91개와 Play Mode 15개가 통과했다. 기존 에너지·상자·저장 회귀에 공급자 미등록, 위치별 권한, 계정 전환·handshake 교체, 공급자 교체 후 이벤트 해제, 로그인 이벤트 중 새 계정 공급자 등록, ko/en/ja 수령 문구·기존 버튼 영역 검사를 포함했다.

Play Mode에서는 광고 설정이 없는 상태의 에너지·일반·고급 지급과 저장, 이미 로딩 중인 광고와 무관한 수령, 소유권 변경 후 버튼 자동 갱신을 확인했다. 지급 직전 권한 해제 시 보상과 사용 횟수가 바뀌지 않았고, 지급 후 저장 실패에서는 권한 해제 후에도 같은 보상을 중복 지급하지 않고 저장만 재시도했다. 생략 경로에서도 Playing·Paused·Clear·GameOver 차단과 기존 일일 한도를 확인했다. SDK 네이티브 클라이언트와 상품 소유권은 대역이며 영상 재생·상품 구매·연결된 서버의 실기기 동선은 검사하지 않았다.

결과는 `Logs/RewardedAdEntitlements/EditModeTests.xml`, `CaptionTests.xml`, `PlayModeTests.xml`에 있다. Edit Mode 두 묶음에서 겹치는 공급자 검사 5개는 위 91개 합계에 중복 계산하지 않았다. [소유권·문구 검사](../Assets/Tests/Editor/RewardedAdEntitlementsTests.cs) · [두 지급 경로의 Play Mode 검사](../Assets/Tests/PlayMode/ShopBoxRewardedAdPlayModeTests.cs)

에너지 팝업 복제 화면의 실제 수령 분기를 ko/en/ja로 렌더링해 확인했다(`Logs/RewardedAdEntitlements/*-claim.png`). 영어는 아이콘과 충분한 간격을 두도록 `Claim`을 사용한다. 기존 언어별 폰트·공유 머티리얼·버튼 영역을 유지했고 잘림·겹침을 확인했다. 이 화면은 Editor에서 소유권 대역을 주입한 UI 검증이며, 실제 상품 소유권이나 실기기 통과 결과가 아니다.

## 2026년 11월 7일 스킬 리롤 광고 연결 검증

Main의 기존 리롤 입력을 공통 광고 파이프라인에 연결하고, `ChoiceSkillManager`에 시청 후 재추첨과 선택창 버전 검사를 추가했다. 씬 변경은 선택창 GameObject·관리자·새 광고 어댑터의 세 레코드에 한정했다. 기존 Stage SO의 설정값·폰트·번역·텍스트 배치는 수정하지 않았다.

Play Mode 25개가 통과했다. 새 스킬 리롤 검사 14개에서 완료·중도 종료·보상만 먼저 받은 상태·중복 콜백·연타·시청 중 카드 선택 차단·일시정지 유지·SO 횟수 0·판 안의 한도·새 판 초기화·광고 제거를 확인했다. 선택창 재열기, 같은 SO로 재시작, SO 교체, 계정 상태·handshake 교체, 입장 예약·튜토리얼 전환, Clear·GameOver 이후의 늦은 콜백도 적용되지 않았다. 기존 상자 광고와 로비 상태 검사 11개를 함께 통과했다. SDK는 네이티브 클라이언트 대역을 사용했으며 네트워크 요청이나 영상 재생은 하지 않았다. [리롤 지급 경로 검사](../Assets/Tests/PlayMode/SkillChoiceRewardedRerollPlayModeTests.cs)

Edit Mode는 Main 연결과 기존 보스 시작 선택·기록·광고·에너지 회귀 66개를 통과했다. 추가로 실행한 기존 등급 범례 검사 3개는 영어 `Legendary`의 글자 경계가 허용 기준을 약 0.0175 Canvas 단위 초과해 실패했다. 변경 전 `ChoiceSkillManager`와 Main 씬으로 복원한 격리 프로젝트에서도 같은 세 해상도에서 같은 값으로 재현됐다. 이 광고 연결에서는 범례 레이아웃과 검사 기준을 변경하지 않았다. [Main 연결 검사](../Assets/Tests/Editor/SkillChoiceRewardedRerollSceneTests.cs)

결과·소스 해시는 `Logs/SkillChoiceAds`의 `EditModeTests.xml`, `PlayModeTests.xml`, `BaselineLegendTests.xml`, `verification.json`에 있다. iOS·Android 실기기의 실제 광고 재생·복귀 및 원본 Main의 전체 화면은 새 모바일 빌드에서 확인한다.
