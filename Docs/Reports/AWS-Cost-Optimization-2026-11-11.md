# ProjectS AWS 비용 최적화 보고서

작성일: 2026-11-11 (KST)  
조회 대상: AWS 계정 `820697997074`, 프로필 `easy-calendar-dev`; 비용은 계정 전체, 리소스 확인은 주로 서울과 CloudFront용 버지니아 북부 리전. 조회는 읽기 전용이다.

## 결론

2026년 10월 계정 비용은 세전 **$6.8913**, 세금 포함 **$7.5813**다. WAF가 세전 $6.0001로 약 **87.1%**를 차지한다. WAF는 실제 ProjectS 개발 관리자 포털에 연결된 IP 요청 제한 보호 기능이므로, $6을 절감하기 위해 제거하는 것은 보안 요구와 대안을 먼저 검토해야 한다. 현재 호출량 감소나 Lambda 조정의 직접 청구 절감 효과는 작다.

11월에는 Apple 탈퇴 토큰 암호화 용도로 설명된 고객 관리 KMS 키 두 개가 확인되며, 그중 하나만 현재 게임 CloudFormation 스택에 연결되어 있다. 나머지 키가 과거 암호문이나 다른 리소스에서 사용되는지 확인하는 것이 실질적인 점검 후보다. 미사용이 입증되기 전에는 비활성화하거나 삭제하지 않는다.

## 청구 현황

Cost Explorer `UnblendedCost`, USD 기준. 기간 종료일은 제외하며 서비스별 금액은 계정 전체다. 10월은 AWS가 `Estimated=false`로 반환했고, 11월은 조회 시점의 `Estimated=true`다. 청구 데이터 갱신 지연이 있어 11월 값을 11일 전체 실적으로 해석하지 않는다. 비용에는 조회된 세금이 포함되며, 아래 서비스 항목은 세전이다. 10월 레코드 유형은 Usage와 Tax로 조회되었고 별도 credit 행은 없었다.

| 서비스 | 10월 | 11월 1일~11일 조회 누계 |
| --- | ---: | ---: |
| AWS WAF | $6.00014 | $1.91673 |
| Secrets Manager | $0.80000 | $0.34055 |
| KMS | $0.00838 | $0.28056 |
| DynamoDB | $0.04505 | $0.03774 |
| API Gateway | $0.00671 | $0.00563 |
| Cost Explorer | $0.03000 | $0.00000 |
| S3 및 CloudWatch | 약 $0.00103 | 약 $0.00059 |
| Lambda, CloudFront 등 기타 | $0.00000 | $0.00000 |
| 세전 합계 | $6.89131 | $2.58180 |
| 세금 | $0.69000 | $0.26000 |
| **합계** | **$7.58131** | **$2.84180** |

9월은 소액 정산 차이로 합계가 약 $0이고, 8월은 결과에 청구 항목이 없었다. 이를 근거로 8월 사용이 없었다고 단정할 수 없다. 이 계정에는 ProjectS 외 Easy Calendar 리소스가 있어 계정 전체 비용과 프로젝트 비용을 구분해야 한다. 서비스별 집계만으로 개별 리소스에 비용을 확정 배분할 수 없다. 이번 조회에 사용한 Cost Explorer API의 과금은 추후 청구에 반영될 수 있다. [AWS Cost Explorer 안내](https://docs.aws.amazon.com/cost-management/latest/userguide/ce-what-is.html)

## 우선순위별 분석

### 1. WAF: 비용은 크지만 현재 보호 기능이 사용 중

10월 WAF 사용 유형은 Web ACL $5.00, 규칙 $1.00, 요청 약 $0.00014였다. CloudFront 배포 `E31OS910CVWH2T`는 활성화되어 있고 `project-s-dev-admin-portal` Web ACL을 연결한다. 저장소의 [엣지 템플릿](../../Infrastructure/cloudformation/project-s-admin-edge.yml)은 관리자 포털의 IP 기준 요청 제한 규칙을 정의한다. 이 계정에서 확인된 CloudFront WAF와 비용 유형은 일치하지만, 청구 데이터의 리소스 단위 귀속까지는 확인하지 않았다.

운영자가 관리자 포털 접근 방식, 방어 목적과 허용 위험을 먼저 판단한다. 포털을 유지한다면 보안 기능에 대한 월 $6 내외의 비용을 기준선으로 둔다. 포털 자체가 사용되지 않는다면 의존 관계와 복구 절차를 검토한 후 관련 자원 정리를 별도로 결정한다. **WAF 제거 시 $6/월은 10월 청구 기준 상한에 가까운 단순 시나리오일 뿐, 권장 절감액이나 순절감 보장은 아니다.**

### 2. KMS 중복 가능성: 사용 관계 조사 우선

고객 관리 키 `e7cc298f-8d95-484f-9541-022683156f54`는 dev 게임 스택의 `AppleWithdrawalTokenKey`다. 키 `8bdd527c-022e-4eca-b682-cd0148607540`도 동일한 Apple 탈퇴용 설명으로 활성화되어 있으나 해당 스택의 현재 키가 아니다. 템플릿은 교체 시 키를 보존하도록 설정되어 있다. 두 키의 생성 시각은 11월 6일이다. 11월 KMS 키 사용 유형은 누계 $0.28056이며 두 키 각각의 비용과 사용 이력은 확인하지 않았다.

CloudTrail의 Encrypt/Decrypt 이력, 현재·과거 Lambda 환경 설정, 암호화된 refresh token과 다른 스택 의존성을 조사한다. 이전 키로 암호화된 토큰이 남으면 새 키만으로 복호화할 수 없으므로 계정 탈퇴와 Apple 권한 철회에 영향을 줄 수 있다. 정말 불필요한 키인지 확인하고 키 보존·복구 기간과 AWS 요금을 검토한 후에만 별도 변경을 결정한다. 현 단계 절감액은 산정하지 않는다.

### 3. Secrets Manager: 타 프로젝트 비용과 분리

서울 리전에는 `easy-calendar/dev/google-oauth`, `easy-calendar/dev/apple-sign-in`, `project-s/dev/apple-sign-in` 세 시크릿이 조회됐다. 10월 $0.80은 시크릿 저장 사용 유형이다. ProjectS 시크릿은 11월 4일 생성됐으므로 10월 청구를 ProjectS 시크릿 비용으로 볼 수 없다. 메타데이터의 마지막 접근일만으로 미사용을 판정하지 않는다. Easy Calendar 소유자와 OAuth 의존성 및 복구 요건을 확인하고 실제 불필요한 시크릿만 별도 정리 후보로 삼는다. 시크릿 값은 조회하지 않았다.

### 4. 반복 작업과 데이터 비용: 현재는 후순위

`project-s-dev-boss-season` Scheduler는 활성화되어 있고, 10월 CloudWatch의 해당 Lambda 호출 합계는 **20,806회**다. 5분 계정 탈퇴 EventBridge 규칙도 활성화되어 있다. 10월 Lambda와 EventBridge Scheduler 청구는 $0, DynamoDB 전체는 $0.04505였다. 무료 제공량과 실제 비용 구조가 바뀌면 재평가한다. 보스 작업은 시즌 전환과 정산 복구, 탈퇴 작업은 계정 삭제에 관여하므로 빈도만 일괄 축소하지 않는다. [작업자 코드](../../Infrastructure/boss-season-worker/src/handler.py), [게임 템플릿](../../Infrastructure/cloudformation/project-s-dev-guest-crud.yml).

DynamoDB 10월 읽기 요청은 약 $0.03212, 쓰기는 $0.01281, PITR은 약 $0.00012다. 백업이나 트랜잭션을 줄여 얻을 수 있는 현재 절감보다 데이터 복구·원자성 위험이 클 수 있다. [AWS 트랜잭션 요청 단위 설명](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/read-write-operations.html)

### 5. 비용 감시

계정에 월 $10 비용 예산 `EasyCalendar-Monthly-10USD`와 실제 비용 50%, 80%, 100% 알림 조건이 있으며, Cost Anomaly Detection 서비스 모니터와 일별 구독도 존재한다. 예산의 상세 필터와 수신자의 실제 수신 가능 여부, 이상 탐지 구독의 대상과 알림 수신은 별도 검증이 필요하다. ProjectS와 Easy Calendar의 계정 공유를 반영한 책임 및 태그 기준을 정한다. 이상 탐지는 청구 데이터 처리 지연이 있으므로 실시간 차단으로 취급하지 않는다. [AWS 이상 탐지 안내](https://docs.aws.amazon.com/cost-management/latest/userguide/manage-ad.html)

## 다음 조치와 검증 범위

1. KMS 이전 키의 실제 사용·암호문 의존성을 조사하고, 미사용이 입증되면 보존과 복구 계획을 포함한 구체적 정리안을 마련한다.
2. 관리자 포털의 사용 여부와 WAF 보호 요구를 확인하고, 대안을 도입할 경우 추가 비용과 접근 통제·복구를 비교한다.
3. 시크릿과 계정 전체 비용을 프로젝트 소유자별로 구분하고 예산·이상 탐지 알림 수신을 검증한다.
4. 11월 월말 확정 비용 및 무료 제공량 변화와 함께 DynamoDB·주기 작업을 재평가한다.

조회한 것은 Cost Explorer 집계, 서울 리전의 스택·함수·테이블·시크릿 메타데이터·키·스케줄, CloudFront/WAF, 예산과 이상 탐지 설정이다. 전 리전의 모든 자원, 키 사용 이력, 시크릿 의존성, 수신자, 보안 대체안 및 실제 절감액은 미검증이다. AWS 리소스와 데이터는 변경하지 않았다.
