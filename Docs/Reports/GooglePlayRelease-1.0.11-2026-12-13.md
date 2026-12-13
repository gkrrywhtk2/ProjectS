# 슛슛히어로 Android 1.0.11 (21) 출시 준비

2026-12-13 KST · `com.komopirates.shootshoothero` · `android-live` · LIVE

## Google Play 접수

- [프로덕션 액세스](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/app-dashboard) 신청이 16시 51분에 접수됐다. Google은 결과를 계정 소유자 이메일로 안내한다. [프로덕션 트랙](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/tracks/production)은 아직 잠겨 있다. 정식 출시를 시작하지 않았다.
- [비공개 테스트 Alpha](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/tracks/4699519819227879999)의 기존 19번과 첫 업로드 20번에서 설치 이름에 가제가 남아 있는 것을 확인했다. 20번을 배포 전에 검토에서 회수하고, 최고 업로드 코드 20을 확인한 뒤 21번으로 교체했다. 한국, 기존 이메일 목록 두 개와 Alpha 대상 100%를 유지했다. 한국어와 영어 출시 노트에 홈 화면 이름 변경을 반영했다.
- [게시 개요](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/publishing)에서 검토 요청한 변경사항은 `LIVE closed test 1.0.11 (21)` 한 건이다. 17시 6분 기준 Alpha의 상태는 21번 ‘검토 중’, 20번 ‘다른 버전으로 대체됨’, 19번 ‘선택한 테스터에게 제공됩니다’였다. 정식 출시 후보는 21번이며 20번을 사용하지 않는다. 21번 실기기 설치와 해외 접속은 미검증이다. 관리형 게시는 꺼져 있으므로 정식 공개 전에 검토 및 게시 범위를 다시 확인한다.

콘솔에서 비공개 버전 게시, 참여 선택 12명 이상, 14일 이상 요건을 모두 확인했다. 이메일 목록의 인원수와 실제 플레이 인원은 다르다. 신청서에는 규랩스 및 자체 이메일 목록을 통한 모집, 모집 난이도 보통, 첫해 예상 설치 0~1만, 만 13세 이상 대상을 기재했다. 사용자가 전달한 외부 테스터의 구두 제보 중 첫 실행, 보상 화면, 영웅 조각, 글꼴, 언어, 광고 제거 창 닫기와 상자 체력 관련 내용이 반영됐다. iOS 전용 결제 문제는 포함하지 않았다.

## 빌드 검증

- [저장된 빌드 프로필](../../ProjectSettings/ProjectSMobileBuildProfiles.json)의 Android 정식 버전을 1.0.11로 변경했다. 21번 빌드 명령은 `bash Tools/BuildProfiles/build.sh android-live 20`이었다. 새 바이너리가 필요하면 콘솔의 최고 코드를 다시 확인한다.
- `Builds/GooglePlay/1.0.11-21/ShootShootHero.aab`의 SHA-256은 `02ea0fadf8fd000ad28805ce5ca58e7cc67d2e9e030c0efa7b8b86c87fea88ea`이다. Unity 빌드 오류 0건, 프로필 테스트 20건과 Android 검증 테스트 6건 통과. 번들 구조와 서명, 19번과 동일한 업로드 인증서, API 25 이상, 타겟 SDK 36, arm64-v8a 및 이전 버전 대비 지원 기기 감소 0대를 확인했다. 빌드 스크립트가 Drive 백업을 검증했다.
- [Android 빌드 처리](../../Assets/Editor/ProjectSBuildIdentityProcessor.cs)에서 에디터의 임시 제품명을 상속하던 경로를 수정했다. 설치 이름을 정식 앱 `ShootShootHero`, 개발 앱 `ShootShootHero Dev`로 지정했다. [서명 후 검증](../../Tools/BuildProfiles/verify_android.py)은 앱과 런처의 라벨 및 언어별 리소스를 확인한다. 이전 20번 AAB는 이 검사에서 실패했고 21번은 통과했다.
- 21번 AAB에서 bundletool로 임시 universal APK를 만들었다. `aapt2 dump badging` 출력에서 한국어와 기본값을 포함한 앱 이름 86개 항목이 모두 `ShootShootHero`였고 런처의 별도 이름은 없었다. Play 스토어 제목은 한국어 `슛슛히어로`, 미국 영어 `Shoot Shoot Hero`를 유지했다. iOS 심사본의 홈 화면 표시 이름도 `ShootShootHero`다.
- 출시용 게임 언어는 11개다. 첫 실행 시 기기 언어에 맞추고 지원하지 않으면 영어를 사용한다. 앱 리소스의 86개 이름 항목과 게임 번역 언어 수는 별개다.
- 실제 AAB에서 LIVE 환경, 운영 Android AdMob 앱 ID 끝자리 `5262375353`, 보상형 단위 끝자리 `4105653463` 및 Google 로그인 클라이언트 ID를 대조했다. LIVE 서버의 로그인 대상 ID도 일치한다. 앱 테스트 모드는 Android 1.0.11에 지정되지 않았다.
- 사전 검사 경고는 난독화 매핑과 네이티브 기호 파일 2건이다. Release 코드 축소는 꺼져 있고 생성된 매핑 파일은 없다. Unity의 `libmain`, `libunity`, `libil2cpp`에 대해 AAB와 ELF 빌드 ID가 같은 공개 기호를 `Builds/GooglePlay/1.0.11-21/ShootShootHero-1.0.11-21-public-symbols.zip`으로 따로 보관했다. 기호 파일은 Play에 전송하지 않았다. [Google의 진단 파일 안내](https://support.google.com/googleplay/android-developer/answer/9848633?hl=ko)

## 광고와 결제

1. [Play 스토어 설정](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/store-settings)에 [공식 홈페이지](https://d2wx9yigc6yy84.cloudfront.net/)를 게시하고 새로고침 후 저장값을 확인했다. [app-ads.txt](https://d2wx9yigc6yy84.cloudfront.net/app-ads.txt)는 HTTP 200, text/plain이며 등록된 판매자 ID와 일치했다.
2. [AdMob의 app-ads.txt](https://admob.google.com/v2/apps/appadstxt)에서 업데이트 확인을 요청했으나 Google이 Play 웹사이트를 아직 인식하지 못했다. 정식 패키지명과 스토어 URL 모두 검색 결과가 없고 인증 버튼은 비활성이다. [스토어 연결 요건](https://support.google.com/admob/answer/10037806?hl=ko)에 따라 공개 후 기존 [Android 앱 설정](https://admob.google.com/v2/apps/5262375353/settings)에서 정확한 패키지를 연결하고 [인증 및 검토](https://support.google.com/admob/answer/14538460?hl=ko)를 요청한다. 현재 광고 게재가 제한된다.
3. [광고 제거 상품](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/one-time-products/sku/projects.noads.permanent)에 미국 영어 `Remove Ads`와 영구 건너뛰기, 동일 보상, 기기 변경 시 복구 설명을 저장했다. 다시 읽어 한국어와 영문 저장값을 확인했다. 활성 구매 옵션, 판매 지역과 가격은 유지했다.
4. [일회성 상품 6종](https://play.google.com/console/u/1/developers/7554027747293995220/app/4972717717894395028/one-time-products)은 각각 174개 지역에서 활성화되어 있다. 한국 가격은 젬 120·330·720·1,560·4,200개 순으로 1,500·3,000·6,000·12,000·36,000원이며 광고 제거는 4,900원이다. LIVE 서버의 젬 전 상품, 광고 제거, 구매 복구, 전체 계정 허용 설정은 켜져 있었다. 결제 설정은 변경하지 않았다. [라이선스 테스트와 실제 결제](https://developer.android.com/google/play/billing/test?hl=ko)를 구분해야 한다.
5. AdMob 유럽 규정 메시지는 Android에서 게시되어 있고 iOS에서는 초안 상태였다. 이번에 메시지 설정을 변경하지 않았다. 유럽 출시 전에 두 플랫폼의 동의 화면 노출과 처리 동작을 확인한다.

## 남은 확인 순서

1. Alpha에서 버전 코드 21이 테스터에게 제공되는지 확인한다. 실제 Android 기기에서 업데이트 후 홈 화면과 설정의 앱 이름, 약관 동의 후 튜토리얼 진입, 기기 언어와 영어 대체, 영웅 조각, 보상 화면 터치 차단, 광고 제거 창 닫기, 강화 후 전투 HP 및 재접속 저장을 확인한다. 결제·복구는 라이선스 테스터 계정과 테스트 결제수단을 확인한 뒤 검증한다. 실제 운영 광고는 클릭하지 않는다.
2. 프로덕션 액세스 승인 뒤 [국가 및 지역](https://support.google.com/googleplay/android-developer/answer/7550024?hl=ko)에서 배포 가능한 지역을 최대한 포함한다. Alpha와의 국가 동기화 여부를 먼저 확인한다. 테스트 지역은 그대로 유지한다. Android는 프랑스를 포함 후보로 둔다.
3. 콘솔에서 확인한 앱 지역 선택지 178개에는 ‘기타 국가’가 포함된다. 상품 6종의 가격표에는 수단·이란·중국·쿠바·기타 국가가 없고 중앙 아프리카 공화국이 별도 표시된다. 앱과 상품 양쪽에 이름이 같은 지역은 173개다. 이 수는 정식 배포 확정 수가 아니다. [러시아 등 결제 제한](https://support.google.com/googleplay/android-developer/answer/11950272?hl=ko)과 무료 앱 배포 가능 여부는 별도로 판단한다.
4. 별도 승인과 게임 기능에 영향을 주는 지역을 점검한다. [중국 본토의 수입 게임 승인](https://www.nppa.gov.cn/bsfw/xksx/xwcbxzxkbccl/27015/27015001/fwzn_353/201803/t20180309_5273.html) 및 [베트남의 온라인 게임 허가](https://support.google.com/googleplay/android-developer/answer/6223646?hl=en) 근거가 없으면 우선 보류한다. 유료 젬으로 확률형 상자를 여는 구조이므로 [벨기에의 유료 전리품 상자 제한](https://news.economie.fgov.be/251677-acht-op-de-tien-van-de-gecontroleerde-games-manipuleert-spelers/)과 [브라질의 미성년자 보호 요건](https://support.google.com/googleplay/android-developer/answer/6223646?hl=ko)을 검토한다. 이번 작업에서 앱이나 상품의 국가 선택을 변경하지 않았다.
5. 정식 공개는 별도로 확인한다. 공개 후 AdMob 스토어 연결과 인증, 광고 게재 상태를 다시 점검한다.
