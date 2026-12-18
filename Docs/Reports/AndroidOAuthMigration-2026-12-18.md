# Android 정식 Google 로그인 이전 준비

## 2026-12-18 실기기 서명 추가 확인

- 사용자가 Play에서 설치한 정식 패키지를 조사한 결과 버전 코드 24, 설치 프로그램 `com.android.vending`, Android API 34였고 해당 API에 적용되는 APK 서명 SHA-1은 `FC:44:C6:3A:3D:90:26:56:46:9E:42:4D:1C:12:2E:F7:CB:5F:6C:43`이었다. Source Stamp 서명은 APK 서명자와 구분한다.
- 이 패키지와 지문은 `shoot-shoot-hero-dev`의 Android 클라이언트 `539488297113-4bh05i8gsqg1mhdta9t5c2icusosa5pb.apps.googleusercontent.com`에 묶여 있었다. 사용자가 기존 Google 연동이 끊겨도 괜찮다고 승인한 범위에서, 이 클라이언트의 패키지를 `com.komopirates.shootshoothero.retired`로 변경했다.
- `shoot-shoot-hero-live`에 Android 클라이언트 `50561603142-9q2lmso3t9if7vrgm0u1jbuoh6rt58ei.apps.googleusercontent.com`을 만들어 실제 정식 패키지 및 해당 지문을 등록하고 Cloud Console에서 다시 확인했다. 기존의 `63:46:...:30:67` 지문 등록은 유지했다. 서로 다른 지문의 발생 원인은 확인되지 않았다.
- 사용자가 등록 변경 후 동일한 정식 Android 버전 24와 Google 계정으로 다시 시도해 로그인에 성공했다고 보고했다. 따라서 서명 이전과 로그인 성공의 연관성이 높지만, 세부 오류 로그로 실패 원인을 확정한 것은 아니다. 게임 계정·재화·광고 제거 권한 및 iOS 회귀 테스트는 별도로 확인해야 한다.

## 2026-12-18 진행 결과

- 개발 프로젝트의 Android 클라이언트 `539488297113-0510ak3qiasmuih59pf0m2l9k8irs75h.apps.googleusercontent.com`에 등록된 패키지 이름을 `com.komopirates.shootshoothero.retired`로 변경했다. 변경된 등록을 콘솔에서 다시 확인했다. 기존 클라이언트를 삭제하지는 않았다.
- 운영 프로젝트에 Android 클라이언트 `50561603142-9jgfj027n4iprjo4drus73spcemj27r1.apps.googleusercontent.com`을 생성해 정식 패키지 `com.komopirates.shootshoothero`와 Play 앱 서명 SHA-1 `63:46:F6:FC:CE:75:26:80:2B:B0:C0:B9:0D:02:0A:B7:D7:FC:30:67`을 등록하고 콘솔에서 확인했다. Google 안내에 따르면 설정 적용에 5분에서 몇 시간이 걸릴 수 있다.
- `ProjectSettings/ProjectSLiveGoogleOAuth.json`의 Android용 `webClientId`를 운영 웹 클라이언트 `50561603142-slhtos4685ambhmnjo60u1os4j0h10h4.apps.googleusercontent.com`으로 변경했다. iOS 전용 클라이언트 설정과 LIVE 서버 audience 설정은 변경하지 않았다.
- 사용자가 `android-live`로 `1.0.11 (24)` AAB를 생성했다. 구조·패키지·버전·필수 권한·광고 App ID·운영 웹 OAuth ID, 번들 체크섬 및 서명 무결성을 확인했다. 업로드 서명 인증서는 기존 23번과 일치한다. Play 앱 배포 서명은 업로드 서명과 별개다.
- Google Play의 기존 비공개 테스트 Alpha에 버전 24 AAB를 업로드하고 100% 출시로 저장한 뒤 변경사항 1개를 검토 대상으로 제출했다. 콘솔은 자동 빠른 검사를 실행 중이며 검사가 성공하면 Google 검토로 전송한다고 표시한다. 관리형 게시가 켜져 있어 승인 후 게시가 별도로 필요하다. 테스터 제공은 아직 확인되지 않았다. 선택된 테스터 이메일 목록 2개와 국가/지역 1곳은 보존했다.
- Play는 난독화 가독화 파일 및 네이티브 디버그 기호 미업로드 경고 2건을 표시했다. 검토 화면에 출시를 막는 오류는 표시되지 않았다.
- 새 Android와 기존 iOS의 실제 기기 로그인, 게임 계정·재화·광고 제거 권한 유지와 Android 구매 복원 버튼 미표시는 아직 실기기에서 검증하지 않았다. 기존 Android 23번은 서명 등록 이전으로 Google 로그인이 영향을 받을 수 있다.

## 2026-12-18 사용자 방향 변경

정식 출시 전이므로 사용자는 기존 Google 연동이 사라져도 괜찮다고 밝혔다. 따라서 구버전 Android의 로그인 연속성을 필수 조건으로 두지 않고, 새 Android 빌드를 운영 웹 클라이언트 하나로 구성하는 단순 이전을 우선 검토한다. 이 발언을 게임 계정·재화·구매 기록 삭제 지시로 확대 해석하지 않는다.

구버전은 서명 등록 이전 후 로그인이 실패할 수 있다. 동일 Google 계정의 기존 게임 데이터 연결이 유지될 가능성은 별도로 확인하되, 유지된다고 단정하지 않는다. 기존 iOS의 운영 웹 클라이언트와 LIVE 서버의 허용 설정은 그대로 두고 실제 기기에서 확인한다.

기존 Play 서명 등록을 운영 프로젝트로 옮기고, 운영 웹 클라이언트를 Android 빌드에 설정한 후 기존 비공개 테스트 트랙에 새 버전을 배포하는 방향으로 전환했다. 운영 동의 화면은 확인 시 테스트 중이었으며, 등록 전후 로그인 영향과 실기기 검증은 별도로 확인해야 한다.

## 이전 전 확인된 상태

- 정식 Android 비공개 테스트 `1.0.11 (23)`은 `shoot-shoot-hero-dev` 프로젝트의 웹 클라이언트 `539488297113-kaq6n5777i37412v3719aj6k284bkjc1.apps.googleusercontent.com`을 빌드에 고정한다. iOS 정식 앱은 `shoot-shoot-hero-live` 프로젝트의 웹 클라이언트 `50561603142-slhtos4685ambhmnjo60u1os4j0h10h4.apps.googleusercontent.com`을 사용한다.
- 2026-12-18 LIVE CloudFormation 스택을 직접 확인한 결과, `GoogleAuthAudience`는 기존 Android 웹 클라이언트이고 `GoogleAuthAdditionalAudience`는 운영 프로젝트의 웹 클라이언트다. 기존 값을 바꾸지 않아도 백엔드 audience 설정상 두 ID가 허용된다. 실제 기기 인증 성공 여부는 별개다.
- 사용자가 제공한 Google Play 앱 서명 SHA-1 `63:46:F6:FC:CE:75:26:80:2B:B0:C0:B9:0D:02:0A:B7:D7:FC:30:67`과 정식 패키지 `com.komopirates.shootshoothero` 조합은 개발 프로젝트의 Android 클라이언트 `Shoot Shoot Hero Komopirates Android - Play signing 2`에 이미 등록되어 있다. 해당 항목에는 2026-12-17 활성 사용 이력이 표시됐다.
- [Google의 안내](https://support.google.com/firebase/answer/6401008?hl=en)에 따르면 Android 패키지명과 SHA-1 조합은 모든 Google Cloud 및 Firebase 프로젝트에서 유일해야 한다. 따라서 이 등록을 유지하는 동안 동일 조합을 운영 프로젝트에 동시에 등록할 수 없다.

## 초기 이전 계획 참고

아래는 구버전 로그인 연속성을 필수로 삼았던 초기 계획이다. 사용자의 방향 변경에 따라 이중 클라이언트 전환 빌드를 구현하지 않고 단순 이전으로 진행했다. 현재 진행 결과는 문서 상단을 기준으로 한다.

1. 새 Android 빌드가 기존 및 운영 웹 클라이언트 ID를 선택할 수 있도록 전환 방식을 설계한다. 현재 23번은 ID가 고정되어 있으므로 새 빌드의 변경이 23번까지 소급 적용되지는 않는다.
2. 전환 전 새 빌드가 기존 ID로 로그인하는지 기존 Alpha 트랙에서 확인한다. Google 계정의 게임 UID·재화·광고 제거 권한을 기록하고 iOS에서도 같은 계정으로 순차 확인한다. LIVE 단일 세션 동작에 유의한다.
3. 기존 Android 등록의 패키지 변경과 운영 프로젝트 등록을 수행하기 전에 기존 23번 테스터의 로그인 영향과 대응을 결정한다. [Google의 이관 예시](https://developer.android.com/games/pgs/console/cloud-platform)는 Play Games Services 맥락이지만 Google 로그인 클라이언트의 웹 ID 전환 준비와 Android 등록 변경 시 로그인 영향 가능성을 명시한다.
4. 전환 후 새 Android와 기존 iOS로 동일 계정·권한을 검증한다. 구버전 23의 로그인도 별도로 시험한다. 기존 Android 웹 audience는 검증이 끝나기 전에 제거하지 않는다.
5. 실패 시 새 Android 등록을 해제하고 이전 등록을 되돌리는 롤백을 준비한다. Google 설정 전파 시간과 복구 성공은 실측 전 보장할 수 없다. 기존 클라이언트를 무작정 삭제하지 않는다.

