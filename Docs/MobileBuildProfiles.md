# 모바일 빌드 프로필

Android DEV·LIVE와 iOS DEV·LIVE의 저장된 빌드 선택지는 [프로필 설정](../ProjectSettings/ProjectSMobileBuildProfiles.json)에 있다. 프로필은 패키지·서버 환경·버전·광고 방식·배포 용도를 고정하고, 빌드는 기존 프로젝트를 복사한 격리 작업본에서 만든다. 원본 씬과 Player Settings를 전환하거나 저장하지 않는다.

| 프로필 | 앱 식별자 | 서버 | 광고 | 결과물 |
| --- | --- | --- | --- | --- |
| `android-dev` | `com.ninedragonsgames.shootshoothero.dev` | DEV | Google 테스트 광고 | Google Play AAB |
| `android-live` | `com.komopirates.shootshoothero` | LIVE | Android 운영 광고 설정 | Google Play AAB |
| `ios-dev` | `com.ninedragonsgames.shootshoothero.dev` | DEV | Google 테스트 광고 | 내부 TestFlight 전용 |
| `ios-live` | `com.komopirates.shootshoothero` | LIVE | iOS 운영 광고 ID | App Store 제출 가능한 후보; 같은 빌드를 TestFlight에서 먼저 검증 |
| `ios-live-testflight` | `com.komopirates.shootshoothero` | LIVE | Google 테스트 광고 | 정식 앱의 내부 TestFlight 전용 |

개발 앱의 TestFlight는 `ios-dev`와 DEV 서버를 사용한다. 정식 앱에는 두 경로가 있다. `ios-live-testflight`는 Google 샘플 광고를 사용하는 내부 전용 빌드이며 App Store에 제출할 수 없다. `ios-live`는 정식 앱·LIVE 서버·iOS 운영 광고 ID를 사용하며, 내부 전용 제한 없이 TestFlight에 업로드해 같은 빌드를 App Store 심사 후보로 사용할 수 있다. 어느 빌드든 Apple TestFlight 결제는 Sandbox다. 실제 제출 가능 여부는 Apple의 처리 및 메타데이터·출시 준비 상태를 따로 확인한다.

Android 테스트는 사용자의 2026-12-06 지시에 따라 Google Play **비공개 테스트**를 기본으로 한다. 정식 앱은 기존 `alpha` 비공개 트랙과 LIVE 서버를 사용한다. 내부 테스트는 별도 요청이 있을 때만 사용하며, 같은 Play 계정이 내부 테스트에 참여하면 비공개 테스트 빌드를 받을 수 없으므로 트랙 전환에 앞서 비공개 테스트 참여와 출시 요건을 확인한다.

운영 광고 ID는 Android의 `ProjectSettings/ProjectSAndroidLiveAds.json`과 iOS의 `ProjectSettings/ProjectSIosLiveAds.json`에 플랫폼별로 저장한다. Android LIVE는 기존 Unity 광고 에셋과 저장된 값이 일치해야 빌드하며 빌드 전후 설정 사본을 대조한다. iOS LIVE는 격리 빌드에서 별도 저장된 iOS 값을 적용한다. 의도적으로 광고 단위를 바꿀 때는 해당 플랫폼의 AdMob 설정과 Unity 설정을 함께 검토한다.

운영 ID를 사용하는 사전 광고 테스트에는 AdMob의 테스트 기기나 테스트 앱 설정을 사용한다. 2026-12-13에 iOS `1.0.9`의 앱 테스트 모드를 끄고 Android와 iOS의 `1.0.11`에는 앱 테스트 설정이 없음을 확인했다. Android 운영 광고 ID는 유지했다. 각 스토어 연결과 AdMob 검토가 완료되기 전에는 광고 게재가 제한될 수 있다.

## 사용

```sh
bash Tools/BuildProfiles/build.sh list
bash Tools/BuildProfiles/build.sh check android-dev
bash Tools/BuildProfiles/build.sh check android-live
bash Tools/BuildProfiles/build.sh check ios-dev
bash Tools/BuildProfiles/build.sh check ios-live

bash Tools/BuildProfiles/build.sh android-dev <Play_DEV_최고_업로드_versionCode>
bash Tools/BuildProfiles/build.sh android-live <Play_LIVE_최고_업로드_versionCode>
bash Tools/BuildProfiles/build.sh ios-dev <DEV_iOS_앱의_ASC_최고_업로드_빌드번호>
bash Tools/BuildProfiles/build.sh ios-live-testflight <정식_iOS_앱의_ASC_최고_업로드_빌드번호>
bash Tools/BuildProfiles/build.sh ios-live <정식_iOS_앱의_ASC_최고_업로드_빌드번호>
```

iOS DEV는 `bash Tools/TestFlight/build.sh upload <version-build>`로 개발 앱에, 정식 앱의 내부 전용 빌드는 `bash Tools/TestFlight/build.sh upload <version-build> live`로 업로드한다. App Store 심사 후보는 `bash Tools/TestFlight/build.sh upload <version-build> release`를 사용한다. 아카이브·업로드에서 반드시 빌드할 때와 같은 경로 인자를 지정한다. Apple 처리 완료와 내부 그룹 설치 가능 상태는 App Store Connect에서 따로 확인한다. 이전의 프로필 없는 DEV 아카이브 재처리는 명시적 `dev` 인자가 필요하다.

스토어의 최고 빌드 번호는 프로필에 고정하지 않는다. 각 앱에서 현재 번호와 처리 중인 업로드를 확인한 뒤 전달해야 한다. `version`은 프로필에 저장하며 새 출시 버전으로 바꿀 때 명시적으로 수정한다. 2026-12-13에 정식 앱의 `android-live`와 `ios-live` 버전을 `1.0.11`로 맞췄다. [Android 21번의 제출 및 확인 기록](Reports/GooglePlayRelease-1.0.11-2026-12-13.md)과 [iOS 심사 접수 기록](Reports/IosAppReview-1.0.11-2026-12-13.md)을 구분해 관리한다. 정식 iOS 앱의 격리 빌드는 iPhone 전용이다. 심사 후보의 아카이브와 업로드 때 앱의 `UIDeviceFamily`가 `[1]`인지 검사한다. iOS 내부 전용 및 환불 QA 프로필과 개발 앱 버전은 유지했다.

## 보호와 제한

- 각 명령은 환경·패키지·앱 종류·버전의 불일치, LIVE에 개발 도구 포함, 서버 접속 및 진입 게이트 비활성화, 운영 Android에 테스트 광고 ID 사용을 차단한다. Android AAB는 빌드·서명 후 실제 번들의 패키지, 버전, target API, 인터넷·결제 권한, AdMob App ID를 검사한다.
- Android 설치 이름은 정식 앱에서 `ShootShootHero`, 개발 앱에서 `ShootShootHero Dev`다. Android 빌드 전에 `ProjectSBuildIdentityProcessor`가 설정하고, 서명 후 `Tools/BuildProfiles/verify_android.py`가 AAB의 앱 라벨, 런처 액티비티와 별칭, 인텐트 필터 및 모든 언어의 `app_name` 값을 검사한다. Play 스토어에 등록한 현지화 제목은 별도로 관리한다.
- iOS 아카이브는 Bundle ID·버전·빌드 번호·Apple 팀·프로필별 광고 App ID와 서명을 검사한다. `ios-live`는 생성된 광고 설정 및 저장된 운영 광고 ID가 일치하는지, 아카이브와 업로드 전 원본 설정이 바뀌지 않았는지도 검사한다. 다른 경로의 아카이브를 선택하지 못하도록 실행 폴더와 업로드 용도를 분리한다.
- iOS 저장 프로필의 CocoaPods 의존성은 `Tools/TestFlight/Podfile.lock`으로 고정한다. Unity 내보내기 중 이 잠금 파일을 적용하고, 아카이브와 업로드 전에 실제 결과 및 저장된 파일과 일치하는지 검사한다. SDK를 바꾸려면 잠금 파일을 의도적으로 갱신하고 검토한 후 새 빌드를 만들어야 한다. Unity 패키지와 네이티브 SDK 모두에 대한 완전한 재현성을 이 파일 하나로 보장하는 것은 아니다.
- Android Google Web OAuth의 공개 클라이언트 ID는 DEV의 `ProjectSettings/ProjectSGoogleOAuth.json`, LIVE의 `ProjectSettings/ProjectSLiveGoogleOAuth.json`에 보관한다. 2026-12-13에 `1.0.11 (21)`의 AAB와 LIVE 서버에서 허용한 audience가 저장된 LIVE 값과 일치함을 확인했다. 이후 운영 빌드 전에도 현재 서버 설정과 다시 대조해야 한다. 클라이언트 시크릿·서명 키 비밀번호는 이 파일에 넣지 않는다.
- 생성 결과물의 `identity.txt`, 프로필 사본과 SHA-256을 남긴다. 해시는 설정 사본의 동일성 근거이며 스토어 승인이나 실기기 성공을 의미하지 않는다.
- 이 보호는 위 프로필 명령과 이를 호출하는 기존 스크립트에 적용된다. Unity 일반 Build 버튼이나 다른 외부 빌드 스크립트까지 이 프로필을 자동 강제하는 것은 아니다. 빌드 전에 서버 실상태·스토어 앱·서명·버전 번호를 별도로 확인해야 한다.
