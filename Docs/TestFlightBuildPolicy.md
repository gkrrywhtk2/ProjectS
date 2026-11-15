# ProjectS TestFlight 빌드 정책

“TestFlight에 최신 버전 빌드해줘”는 **현재 저장된 Unity 작업본을 [Shoot Shoot Hero Dev](https://appstoreconnect.apple.com/teams/3ff96226-1527-4a56-b9b7-f980e73982f6/apps/6830482659/testflight)에 올려 기존 내부 테스터가 설치할 수 있게 한다**는 뜻이다. 기본값은 개발 API, Unity Development Build, `com.ninedragonsgames.shootshoothero.dev`, 내부 테스트 그룹 `Dev Internal`과 `TEST`다.

## 매번 확인할 항목

- [ ] **소스:** 저장된 `Assets`, `Packages`, `ProjectSettings`와 상점 가격 워크북을 격리 작업본에 반영한다. 로컬라이제이션 사전 검사용 `Infrastructure/boss-season-domain/python/project_s_languages.json`과 `project_s_localized_defaults.json`도 함께 복사하고 실행 폴더에 보관한다. 커밋되지 않은 변경도 포함하고, 열린 에디터와 원본 설정은 보존한다. 클라이언트 변경이 새 서버 계약을 요구할 때만 개발 API에 그 계약이 배포됐는지 확인한다.
- [ ] **버전:** App Store Connect에서 개발 앱의 최고 빌드 번호와 처리 중인 업로드를 한 번 확인한다. 버전은 Unity `bundleVersion`을 따른다. 빌드 번호는 명령이 새로 잡고 Xcode에서 다시 매기지 않는다. 동일 소스의 설치 가능 빌드가 있으면 그 빌드를 사용하고, 처리 중인 업로드가 있으면 그 결과를 확인한다.
- [ ] **산출물:** Unity 사전 검사와 내보내기, Xcode 아카이브, 번들 ID·버전·빌드 번호·Apple 팀·서명을 확인한다. 광고 변경을 테스트하는 경우 [광고 기획의 iOS 테스트 ID](RewardedAdsPlan.md)를 확인하고, 광고 재생과 보상 저장은 iPhone에서 검증한다.
- [ ] **설치 가능:** 업로드 로그와 [TestFlight](https://appstoreconnect.apple.com/teams/3ff96226-1527-4a56-b9b7-f980e73982f6/apps/6830482659/testflight)에서 같은 번호를 확인한다. Apple 처리가 끝나면 빠진 내부 그룹만 추가하고 `테스트 중`인지 확인한다. 수출 규정 준수 질문이 나오면 현재 바이너리와 기존 신고 내용을 대조해 처리한다. 처리 중, 설치 가능, 실기기 검증 완료는 따로 보고한다.

## 실행과 재시도

```sh
bash Tools/TestFlight/build.sh build <App_Store_Connect에서_확인한_최고_빌드_번호>
bash Tools/TestFlight/build.sh upload <출력된_버전-빌드번호>
```

[빌드 명령](../Tools/TestFlight/build.sh)은 프로젝트에 지정된 Unity와 iOS 모듈, Mac에 로그인된 Xcode 팀, CocoaPods를 사용한다. 광고 Pods는 CDN으로 받고, Xcode 27.2에서 거부하는 Pods의 iOS 12.0 타깃은 생성된 프로젝트에서만 15.0으로 맞춘다. 배포용 앱 아이콘은 `Assets/OriginSprite/Logo/ShootShootHero_Logo.png`를 원본으로 사용한다. 아카이브 전에 이 정사각형·불투명 원본을 1024×1024 PNG로 축소해 Unity 내보내기의 아이콘을 교체한다.

- **아카이브 실패:** Unity 내보내기가 성공했다면 실패 원인을 고친 뒤 `bash Tools/TestFlight/build.sh archive <버전-빌드번호>`로 이어간다.
- **이동된 캐시 경로 오류:** 격리 작업본의 Unity 내보내기에서 `DirectoryNotFoundException`이 예전 임시 프로젝트의 `Library/Bee` 경로를 가리키면, 해당 Unity 프로세스 종료 후 `Builds/TestFlight/Support/UnityProject/Library/Bee` 생성 캐시만 비우고 다시 내보낸다. 원본 프로젝트의 `Library`와 전체 에셋 캐시는 보존한다.
- **업로드 실패 또는 응답 끊김:** 새 번호를 만들기 전에 TestFlight에서 접수 여부를 확인한다. 접수되지 않았다면 같은 아카이브를 재시도한다. 접수된 번호에 다른 바이너리를 올려야 하면 새 번호로 빌드한다. [Apple 업로드 상태 안내](https://developer.apple.com/help/app-store-connect/manage-builds/upload-builds/)
- **로그인 만료:** 고정 주소는 [Apple App Store Connect](https://appstoreconnect.apple.com/)와 [AWS 개발 계정 포털](https://d-9b675d7d1c.awsapps.com/start)이다. 임시 코드가 들어간 인증 링크는 저장용 주소로 안내하지 않는다. AWS 브라우저 로그인 후에도 CLI 세션이 만료돼 있으면 `aws sso login --profile easy-calendar-dev`로 기존 세션을 갱신한다. 로그인 갱신을 이유로 이미 성공한 아카이브를 다시 만들지 않는다.
- **기록과 보관:** `Builds/TestFlight/<버전-빌드번호>/`에 소스 상태, 의존성 잠금 파일, 아카이브, 로그와 `uploaded.txt`를 모은다. 최신 성공 아카이브와 직전 성공 아카이브를 보관한다. 공간이 필요하면 이전 실행의 재생성 가능한 `Xcode`와 `DerivedData`부터 정리한다.

정상 경로에서는 이 문서, 해당 빌드 로그의 결과, TestFlight 상태만 확인한다. 오류가 나면 그 단계의 로그와 관련 파일만 읽는다. 마무리는 **버전(빌드 번호), 내부 그룹 상태, 이번에 남은 기기 검증** 세 가지면 충분하다.
