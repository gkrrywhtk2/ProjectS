# DEV/LIVE 안전 기준선 구현 — 2026-12-03

> 이 문서는 구현 시점의 기록이다. 이후 DEV 배포와 Android 테스트 준비가 진행되었으며, 최신 상태는 [Android DEV 기능 동등성 점검](DevAndroidServiceParity-2026-12-03.md)을 확인한다.

## 범위와 상태

이 문서는 [구현 전 준비 기록](DevLiveReleaseBaselinePreparation-2026-12-03.md)의 후속이다. AWS 실제 상태를 읽어 공통 후보와 로컬 배포 보호를 만들었다. **DEV와 LIVE에 배포하지 않았으며, Unity 프로젝트·씬과 운영 데이터는 변경하지 않았다.** 아래 로컬 후보는 아직 DEV에서 설치 가능한 앱으로 검증한 릴리스 후보가 아니다.

조회한 계정은 기존 `easy-calendar-dev`의 서울 리전이고, 시작한 소스 HEAD는 `b566a8b6e90bb1b7ed6725256085454bb6c7d037`이다. 기존 미추적 Unity 설정 파일을 보존했다. 사용자 데이터, 비밀값, 임시 다운로드 URL은 기록하지 않았다.

## 1. 배포된 코드와 설정 기준선

준비 기록의 해시 비교를 다시 확인했다. 게임 Lambda는 저장소 내 코드가 DEV에 배포된 소스와 같고, LIVE 소스는 DEV 광고 제거 테스트 capability와 route, LIVE 결제 capability 계산 표현에서 다르다. LIVE 보스 워커는 현재 저장소 소스와 같고, DEV 보스 워커에는 `SeasonAutomationDisabled` 지표 두 호출이 없다.

게임 CloudFormation 원본을 구조 비교할 때 YAML의 `!Condition` 및 `Fn::GetAtt` 표현을 정규화했다. DEV 배포 템플릿은 현재 저장소 템플릿과 비교 대상 섹션이 일치했다. DEV와 LIVE에는 동일한 리소스 논리 ID가 있으며, 정규화 후 다음 차이가 남았다.

- DEV에 `GooglePlayDevNoAdsCheckoutEnabled` 파라미터와 `DevNoAdsCheckoutRequiresDevIap` 규칙, Lambda 환경 변수가 추가되어 있다.
- `GooglePlayLiveNoAdsCheckoutEnabled` 파라미터 설명 및 LIVE no-ads 규칙의 설명 문구가 다르다. 비교한 규칙의 실제 조건은 같다.
- `GuestCrudFunction`의 내장 코드가 다르다. 다른 리소스·조건·출력의 정규화 결과는 동일했다. 이는 실제 배포 설정·IAM·API 동작의 전체 drift가 없다는 주장이 아니다.

LIVE 게임의 레이어 연결 순서는 도메인 v12, 국가 조회 v1, Google 운영 결제 v6다. 도메인과 Google 결제 레이어에는 중복 파일 41개가 있고, 그중 `project_s_google_live_iap.py`와 `project_s_google_live_session.py` 두 개의 바이트가 다르다. AWS는 지정한 순서로 레이어를 병합하므로 배포 시 전체 레이어 조합을 살펴야 한다. 현재 구성이 작동하는지 여부는 이 비교만으로 단정하지 않는다. [AWS 레이어 병합 순서](https://docs.aws.amazon.com/lambda/latest/dg/adding-layers.html)

LIVE 게임과 보스 워커가 쓰는 도메인 레이어는 각각 v12와 v10이며, LIVE 소비 워커와 무효 구매 워커의 Google 결제 레이어는 각각 v5와 v6다. 숫자를 맞추기 위해 일괄 교체하지 않는다. 관련 함수와 워커의 호환성·배포 순서를 검증해야 한다.

## 2. 공통 코드 후보와 결제 회귀

현재 저장소의 게임 Lambda와 보스 워커를 후보의 출발점으로 삼았다. 두 코드에 DEV 기능과 LIVE 보스 관측 지표가 이미 포함되어 있어 이 파일들을 임의로 덮어쓰지 않았다. DEV와 LIVE에서 실제 결제에 사용하는 레이어와 설정은 서로 다르므로 같은 동작으로 간주하지 않는다.

LIVE 결제 레이어 v6의 무효 구매 처리와 로컬 도메인 코드를 비교하면서 확인한 사항과 수정:

1. 광고 제거 무효 구매 처리에 내부 테스트 계정 범위를 전달할 때, LIVE 레이어는 정규화된 UUID 집합을 전달하지만 로컬 코드는 원본 입력을 전달했다. 정규화된 `scope`를 전달하도록 LIVE의 동작을 보존했다.
2. 광고 제거 소유권의 `version`은 DynamoDB resource API에서 정수도 `Decimal`로 반환하는데, 기존 코드는 Python `int`만 허용했다. 모의 DynamoDB에서 기존 권한을 가진 계정의 무효 구매 처리가 `NO_ADS_ENTITLEMENT_INVALID`로 실패하는 것을 재현했다. 정수형 `Decimal`은 허용하고 소수·범위 밖 값은 계속 거절하도록 로컬 후보를 수정했다.
3. 모의 DB·가짜 Google 응답에서 광고 제거 첫 구매, 결제 중단 후 기존 구매 재확인, 다른 계정 범위 제외, 무효 구매와 중복 재처리를 검사했다. 실제 Google 구매·환불이나 실제 LIVE 장애를 확인한 것은 아니다.

변경 소스는 `project_s_google_live_iap.py`와 `project_s_google_no_ads.py`다. 이를 DEV/LIVE에 배포하거나 실제 거래를 수정하지 않았다.

### 로컬 레이어 조합 검사

수정 후 로컬 도메인·LIVE Google 결제 후보 아카이브를 임시 디렉터리에서 만들고, 조회한 LIVE 국가 레이어와 함께 기존 `verify_live_iap_layers.py`로 검사했다.

- 도메인 후보 SHA-256: `98471f688b72b55445f44e3b9b722d2e6191c6f718656686dbb333589e1138ae`
- Google LIVE 결제 후보 SHA-256: `0e01c9423b8a0ea7cc65189da0db7e884cba3e56030ce7b80d58619f65979b3b`
- 후보의 중복 파일 42개 바이트 일치, Google 레이어의 Linux ARM64 네이티브 파일 4개 형식 검사 통과. 국가 레이어와 충돌 없음.
- 이 파일들은 임시 로컬 실험 산출물이며 영구 보관·서명·릴리스 승격이 구현된 것은 아니다. 빌드 환경의 pip 의존성 경고가 있었고 실제 Lambda 런타임 import는 확인하지 않았다. 변경이 생기면 위 해시와 결과를 재사용하지 않는다.

## 3. 일반 배포의 기능 플래그 보호

[게임 배포](../../Infrastructure/scripts/deploy_game_environment.sh)와 [DEV 이름의 공용 관리자 배포](../../Infrastructure/scripts/deploy_dev_admin_portal.sh)가 [공통 검사](../../Infrastructure/scripts/deployment_capabilities.sh)를 사용한다.

- 기존 스택의 보호 대상 플래그를 사전에 조회한다. 일반 배포에서 명시하지 않은 값은 CloudFormation에 전달하지 않아 기존 값을 사용한다. AWS CLI의 기존 스택 갱신 동작을 사용한다. [AWS CLI deploy](https://docs.aws.amazon.com/cli/latest/reference/cloudformation/deploy.html)
- 명시한 값이 기존 값과 다를 때는 `PROJECT_S_ALLOW_CAPABILITY_CHANGES=true`와 비어 있지 않은 `PROJECT_S_CAPABILITY_CHANGE_REASON`이 모두 있어야 한다. 변경 전후 값과 사유를 출력한다. 출력 저장 및 변경 승인·감사는 운영 절차의 책임이며, 이 스크립트만으로 별도 승인 시스템이 구축되는 것은 아니다.
- 불리언 이외의 값, 조회 실패·파라미터 누락 또는 중복은 쓰기 전에 중단한다. 신규 게임 스택의 해당 플래그는 모두 템플릿의 `false` 기본값을 사용한다.
- LIVE 공개 API와 제한 테스트 모드를 동시에 허용하지 않고, 구매·복구 관련 플래그 간의 필수 관계를 검사한다. 개발용 server-owned gem 테스트 플래그는 LIVE에서 활성화할 수 없다. LIVE 판매 기능을 꺼야 할 때 공개 API를 자동으로 끄거나 다른 플래그를 임의로 바꾸지는 않는다.
- 관리자 UI 배포도 LIVE 기능 플래그 조회가 실패하거나 유효하지 않으면 임의로 `false`로 간주하지 않고 중단한다.

이 보호는 수정된 스크립트를 통한 파라미터 전달에 한정된다. AWS 콘솔, 직접 CloudFormation 호출 및 다른 스크립트에는 동일한 보호가 자동 적용되지 않는다. 변경 세트 검토와 동시 운영자 변경에 대한 잠금은 아직 구현하지 않았다.

기존 LIVE 게임 업데이트의 대기 시간은 배포된 게임 Lambda의 timeout + 10초로 조정했다. 현재 확인된 timeout 28초에서는 38초이며, 10초는 현재 코드의 서비스 제어 캐시 5초와 여유 5초다. 이 시간은 예약 워커의 종료나 점검 상태의 동시 변경까지 보장하지 않는다.

## 4. 배포 절차와 복구 기준

현재 일반 게임 배포는 계정·카탈로그 확인 → 기능 플래그 사전 검사 → LIVE 점검 모드 확인과 게임 요청 대기 → control-plane·도메인·보스 워커·국가 레이어 → 게임 스택 → API stage 재게시 순서다. 자세한 기존 작업 및 복구 대상은 준비 기록의 4절과 [인프라 배포 안내](../../Infrastructure/README.md#배포-및-검증)를 따른다.

조회된 LIVE 게임 Lambda는 `$LATEST`만 있고 게시된 Lambda 버전·별칭이 없다. 현재 DEV/LIVE 도메인과 보스 워커의 스택이 지정한 S3 객체의 존재·버전 ID, LIVE 플레이어 테이블의 PITR 활성화는 읽기 전용으로 확인했다. 이는 복구에 필요한 전체 템플릿·코드·레이어·파라미터·API stage를 영구 보관하거나 복원 훈련에 성공했다는 의미는 아니다. 코드 롤백은 이미 수행된 결제·보상·데이터 변경을 되돌리지 않는다.

## 5. 검증과 남은 일

- `Infrastructure/tests/test_deployment_capabilities.py`: 실제 bash helper와 가짜 AWS CLI로 기존값 보존, 의도하지 않은 변경의 최초 쓰기 전 중단, 최초 생성 기본값, 제한 테스트·결제 설정 조합, 게임 timeout 기반 대기, 관리자 플래그를 검증한다.
- LIVE 결제 레이어 검증 테스트 fixture에 새 필수 `project_s_google_no_ads.py` 모듈이 빠져 있던 점을 보정했다. 워커의 준비 상태 테스트는 이미 운영 코드의 준비 플래그가 켜져 있는 상태에 맞춰, 준비되지 않은 상황을 명시적으로 모의하고 외부 호출이 없는지 확인한다.
- 인증·구매 API, 결제·환불 워커, 레이어 검증, 서비스 제어, 관리자 인프라와 보스 워커를 포함한 로컬 관련 테스트 실행: **192개 통과**. 이후 추가한 플래그 보호 테스트를 포함해 해당 테스트 파일 **13개 통과**, DEV/LIVE 광고 제거 capability 추가 테스트 **2개 통과**. 수치는 서로 중복되므로 합산하지 않는다.
- 실제 LIVE CloudFormation 파라미터를 읽어 기능 플래그 preflight가 변경값 없이 통과하는지 확인했다. AWS 쓰기, 실제 스토어 거래, 실기기, DEV 배포 및 LIVE 복구 훈련은 하지 않았다.

후속으로는 공통 후보를 고정 가능한 산출물로 만들고 DEV에 배포하기 전에 전체 레이어·환경별 설정 조합을 확인해야 한다. 특히 실제로 서로 다른 LIVE 레이어의 중복 파일, Google 결제 워커 및 관리자 API 의존성을 함께 검토해야 한다. 일반 배포 스크립트는 아직 ‘DEV에서 검증한 동일 아티팩트만 LIVE에 승격’하는 시스템이 아니다.
