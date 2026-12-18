# Android 정식 앱 비공개 테스트 1.0.11 (23)

2026-12-15 18:38 KST 기준 · 정식 앱 `com.komopirates.shootshoothero` · LIVE 서버

## 빌드와 검증

- Play Console에서 기존 Alpha의 최고 업로드 버전 코드가 22임을 확인하고, 사용자가 `bash Tools/BuildProfiles/build.sh android-live 22`를 실행하여 23번 빌드를 생성했다.
- 결과물: `Builds/GooglePlay/1.0.11-23-attempt-2/ShootShootHero.aab`. SHA-256: `6ea60ff5cfd2d986b0dd1126bab88d08535de7a0a1a82b0697b4e58fcf5af2b8`.
- Unity Android 내보내기 성공, 오류 0건. 프로필은 `android-live`, 버전은 `1.0.11`, 빌드 유형은 release, Unity Development Build는 꺼짐, 대상 API는 36, Google 로그인은 켜짐으로 확인했다.
- AAB 구조·매니페스트·패키지·버전·대상 API·권한·광고 앱 ID 검사, 업로드 서명 및 AAB 해시 검증을 통과했다. 업로드 인증서는 기존 22번 빌드의 인증서와 일치했다. 프로필 검사 테스트 20건과 Android 번들 검사 테스트 6건도 통과했다.
- LIVE 서버에 설정된 Google 로그인 대상과 빌드 설정이 일치하고, LIVE Google Play 결제·광고 제거 관련 활성화 설정을 확인했다. 지정 Drive 백업 완료 표시를 확인했다.
- 빌드 당시 Git HEAD는 `1d38b48088eaf34c724c8c7643f395c807da6600`이었으며 기존 미커밋 변경 사항이 있었다. 따라서 이 결과물은 해당 커밋만으로 완전히 특정되지 않는다.

## Play Console 상태

- 기존 비공개 테스트 `Alpha`에 `LIVE closed test 1.0.11 (23)`을 업로드하고 100% 출시로 저장했다. 기존 두 테스터 이메일 목록과 국가 한 곳을 유지했다. 이메일 목록 항목 수는 실제 참여자 수가 아니다.
- 게시 개요에서 이번 Alpha 출시 항목 1건만 검토 대상으로 제출했다. Google은 자동 빠른 검사를 진행 중이며, 성공하면 검토를 위해 전송된다고 표시했다. 관리형 게시는 꺼져 있다.
- 이는 업로드와 검토 요청을 확인한 상태다. Google의 심사 완료, 테스터에 대한 제공 및 실제 Android 기기 검증은 아직 확인하지 않았다. 프로덕션 승급이나 출시는 하지 않았다.
- Play 미리보기에서 버전 22 대비 지원 기기 감소는 0대였다. 난독화 가독화 파일과 네이티브 디버그 기호가 없다는 경고 2건이 표시되었고, 출시를 막는 오류는 표시되지 않았다. 이 파일이 없으면 비정상 종료 및 ANR 분석이 어려워질 수 있다.

## 최종 기기 점검에서 확인할 사항

- Android 광고 제거 팝업은 소스상 Apple 전용 경로에서만 구매 복원 버튼을 만든다. Android 실기기에서 버튼이 없는지와 구매·재설치·계정 전환 후 권한 복구 동작은 확인하지 않았다. 기존 [구매 검증 시나리오](AndroidUidNoAdsAcceptanceScenario-2026-12-14.md)를 사용한다.
- 정식 Android 빌드의 Web OAuth 클라이언트는 Google Cloud의 `shoot-shoot-hero-dev` 프로젝트에 있는 `Shoot Shoot Hero Live Server` 항목과 일치한다. 이 Google Cloud 프로젝트의 OAuth 동의 화면은 `테스트 중`이며 테스트 사용자 2명이 등록되어 있다. **2026-12-18 정정:** 앞서 테스트 사용자 외에는 로그인할 수 없다고 단정했으나, [Google 공식 안내](https://support.google.com/cloud/answer/15549945?hl=en)의 기본 신원 정보 또는 Sign in with Google 예외를 빠뜨린 잘못된 설명이었다. 이 Android 빌드는 Google ID 토큰으로 로그인하며 코드에서 추가 OAuth 범위 요청은 확인되지 않아 예외에 해당하는 것으로 보인다. 명단 외 계정의 실제 기기 로그인과 서버 접속은 별도 검증이 필요하다. 프로젝트 이름이 Dev인 것은 빌드의 게임 서버가 LIVE라는 사실과 별개다.
- Google Cloud에는 앱을 게시하려면 브랜딩 페이지의 구성을 완료해야 한다고 표시되고, 앱 게시 버튼은 비활성 상태다. 홈페이지·개인정보처리방침·서비스 약관 필드는 비어 있다. 동의 화면은 개발 및 정식 Android OAuth 클라이언트가 공유하므로 변경 시 양쪽에 미치는 영향을 확인해야 한다. 설정은 변경하지 않았다.
- 별도의 iOS 운영 OAuth 프로젝트 `shoot-shoot-hero-live`도 테스트 중이며 이쪽은 테스트 사용자 1명이다. Android의 테스트 사용자 수와 혼동하지 않는다.
- 테스트 결제는 Play Console에 등록된 라이선스 테스터 계정과 테스트 결제 수단을 확인한다. 실제 결제 및 LIVE 서버 데이터 변경 가능성을 고려한다.
- AdMob에서 해당 Android 앱의 스토어 세부정보 연결이 표시되지 않고 앱 설정이 완료되지 않은 상태로 표시됐다. 정식 광고 송출은 별도로 확인해야 한다.
