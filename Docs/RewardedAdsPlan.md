# ProjectS 보상형 광고 도입 기획

2026-11-06 · 개발 빌드에서 Google 테스트 광고로 검증하는 1차 기획안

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

광고 SDK는 시청 결과를 알려 주고, 에너지 지급은 게임의 재화 처리 경로가 소유한다. 광고 보상용 날짜와 횟수(`energyAdDayKey`, `energyAdsClaimedToday` 가칭)를 젬 구매 필드와 별도로 둔다. 에너지 증가와 횟수 증가를 같은 재화 변경에서 처리한 후 기존 값 변경 이벤트로 알린다. `Reward_Open`은 저장된 결과를 표시한다. [기존 에너지 구매 트랜잭션](../Assets/Scripts/UI/EnergyPurchaseTransaction.cs) · [재화 관리자](../Assets/Scripts/Others/CurrencyManager.cs)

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
