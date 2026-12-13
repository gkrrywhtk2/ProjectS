# Apple Sandbox 알림 이력 조회 오류와 복구 확인

2026년 12월 13일 조사 · 서울 리전 `ap-northeast-2` · 모든 시각은 한국 시간

**12월 10일 09시 19분에 알림 이력 조회가 한 번 실패했고 09시 20분에 자동 복구됐다.** 재시도 구간의 알림은 0건이었다. 같은 구간을 Apple에 다시 조회한 결과도 0건이다. 확인한 범위에서 누락된 알림이나 이번 오류로 인한 결제·계정 피해의 근거가 없다. 수동 재처리, 재화 조정, 경보 완화, 운영 배포는 하지 않았다.

## 시간순 근거

- [CloudWatch 경보](https://ap-northeast-2.console.aws.amazon.com/cloudwatch/deeplink.js?region=ap-northeast-2#alarmsV2:alarm/project-s-live-apple-iap-notifications-SandboxHistoryErrors-aL8QvZ2tTbUA)는 `AWS/Lambda Errors` 합계가 900초 동안 1 이상이면 발동한다. 평가 구간은 1개이고 누락 데이터는 `notBreaching`이다.
- 로그 그룹은 `/aws/lambda/project-s-live-apple-notification-sandbox-history`다. 실패와 재시도의 요청 ID는 모두 `ccdb0ea5-619a-4110-b088-09b313203c67`이다.

| 12월 10일 | CloudWatch 및 Lambda에서 확인한 내용 |
|---|---|
| 09:04:46 | 직전 회차가 08:59:43까지 조회하고 다음 시작 시각을 저장했다. |
| 09:19:43 ~ 09:19:51 | 이력 조회에서 `AppleNotificationHistoryError: HISTORY_LOOKUP_UNAVAILABLE`이 발생했다. 전체 실행 시간은 8,464.45ms였다. 1분 단위 오류 지표도 09:19에만 1이다. |
| 09:20:46 ~ 09:20:50 | 같은 요청의 재시도가 08:59:43 ~ 09:15:47을 조회했다. `advanced=true`, `seen=0`이고 실행 시간은 4,221.54ms였다. |
| 09:21:43 | 경보가 ALARM으로 전환됐다. 09:06은 이때 평가한 15분 구간의 시작이다. 두 번의 실행 중 한 번 실패해 합계가 1이었다. |
| 09:34:46 | 다음 정기 실행이 09:15:47부터 09:29:43까지 이어서 조회했다. |
| 09:35:43 | 09:20부터의 평가 구간에서 오류 합계가 0으로 내려가 OK로 복귀했다. |

Lambda에 별도 비동기 재시도 설정은 없었다. 관측한 재실행 간격은 [AWS Lambda의 비동기 오류 재시도](https://docs.aws.amazon.com/lambda/latest/dg/invocation-async-error-handling.html)와 일치한다. 성공한 재시도가 있어도 [CloudWatch 평가 구간](https://docs.aws.amazon.com/AmazonCloudWatch/latest/monitoring/alarm-evaluation.html)에 앞선 실패가 포함되면 경보가 울린다.

## 원인과 실행 경로

배포본의 스택 추적은 `history_handler` 161행 → `recover_next_window` 119행 → `recover_window` 41행이다. Apple SDK의 `get_notification_history` 호출에서 발생한 모든 예외를 같은 오류로 바꾸고 원래 예외 출력을 차단했다. 이 지점까지는 설정 로드와 클라이언트 생성이 완료됐다. [Apple API 클라이언트](../../Infrastructure/boss-season-domain/python/project_s_apple_server_api.py)의 연결 제한은 2.5초, 읽기 제한은 8초다. 총 실행 시간이 읽기 제한과 비슷해 일시적인 응답 지연이 의심되지만, 당시 HTTP 상태나 원본 예외가 없어 네트워크·Apple 응답·SDK 처리 중 어느 원인인지 확정할 수 없다. Lambda 자체의 300초 제한에 도달하지 않았고 호출 제한도 없었다.

AWS에서 실제 함수 진입점과 연결 레이어 3개의 해시를 확인했다. 로컬 수정 전 복구·수신·대기열 처리·Apple API 관련 Python 파일은 배포된 도메인 레이어 16과 바이트가 일치했다. Apple 검증 레이어 2의 SDK는 3.1.2이며 요청 라이브러리는 2.34.2였다. 로컬의 별도 Apple 로그인 모듈은 배포본과 차이가 있어 일괄 교체하지 않는다.

1. [EventBridge 및 Lambda 설정](../../Infrastructure/cloudformation/project-s-apple-iap-notifications.yml)과 실제 규칙을 대조했다. Sandbox 이력 복구는 매시 04·19·34·49분에 실행되고 대기열 처리는 5분마다 실행된다. Production 수신과 대기열 처리는 별개이며 Production 이력 스케줄은 비활성이다.
2. [실행 코드](../../Infrastructure/boss-season-domain/python/project_s_apple_notification_runner.py)는 환경별 잠금을 획득한다. DynamoDB의 `apple-notification-history#Sandbox / watermark`에 기록한 다음 시작점부터 현재 시각의 5분 전까지 최대 1시간을 조회한다. 전체 구간 검증과 등록이 성공해야 다음 시작점을 조건부로 저장한다.
3. [Apple의 이력 API](https://developer.apple.com/documentation/appstoreserverapi/get-notification-history)는 서버로 전송을 시도한 V2 알림을 반환한다. Sandbox 보관 기간은 30일이다. [이력 조회](../../Infrastructure/boss-season-domain/python/project_s_apple_notification_history.py)는 각 페이지에서 서명을 검증하고 [수신함](../../Infrastructure/boss-season-domain/python/project_s_apple_notification_inbox.py)에 실시간 경로와 같은 방식으로 기록한다. 환경과 알림 UUID, 검증한 내용의 해시로 중복을 확인한다.
4. [후속 작업자](../../Infrastructure/boss-season-domain/python/project_s_apple_notification_worker.py)는 구매 영수증을 확인하고 환불과 환불 취소 등을 처리한다. 알림만으로 구매를 새로 지급하지 않는다. 기기에서 제출한 거래의 검증과 지급은 별도 게임 API인 `/apple-iap/claim`이 담당한다.

## 영향과 대조 결과

12월 10일 09:00부터 13일 17:15 직전까지 CloudWatch 지표와 성공 로그를 대조했다.

| 점검 대상 | 관측값 |
|---|---|
| Sandbox 이력 | 호출 322회, 실패 1회, 성공 321회. 성공한 구간끼리 공백 0건, 호출 제한 0건 |
| 실시간 수신과 API Gateway | Sandbox 호출 6회, Lambda 오류 0건, API 4xx·5xx 0건. Production 수신 호출은 관측되지 않음 |
| 대기열 처리 | 환경별 963회 실행, Sandbox 6건 방문, Production 0건 방문, 양쪽 처리 실패 0건 |
| DynamoDB 대기열 | 조사 시 양쪽 각각 16개 파티션에서 일관된 읽기로 미처리 항목이 없음을 확인 |
| 추가 확인 | 13일 17:19:47에도 성공했다. 다음 조회 시작점은 17:14:44이고 DynamoDB 버전 670과 로그가 일치했다. 17:22 기준 관련 경보 6개 모두 OK |

**별도 발견 사항** — 12월 12일 15:14:43 ~ 15:29:43의 이력 조회에서 당시 1건이 보였고, 13일 같은 범위로 재조회하니 2건이 보였다. 두 건 모두 최초 이력 조회 전에 이미 실시간 경로에서 처리됐다. 차이가 생긴 정확한 시점과 이유는 알 수 없다. [Apple은 Sandbox 알림의 전송을 한 번 시도한다](https://developer.apple.com/documentation/appstoreservernotifications/responding-to-app-store-server-notifications). 실시간 전달까지 실패하면 단 한 번의 이력 조회로는 뒤늦게 보이는 알림을 놓칠 수 있다.

Apple Sandbox에 12월 10일 08:44:44부터 13일 16:59:43까지 구간을 나누어 읽기 전용으로 다시 조회했다. 반환된 6건 모두 서명 검증에 성공했고 저장된 알림의 해시와 일치했으며 상태는 모두 `PROCESSED`였다. 당시 성공 로그의 `seen` 합계는 5건이었다. 10일 재시도 구간은 별도로 재조회해 0건을 확인했다. 키와 서명 원문은 출력하거나 저장하지 않았다. 실제 결제나 환불을 새로 만들지 않았으며, 모든 사용자의 구매 원장과 잔액을 전수 대조한 결과는 아니다.

현재 게임 Lambda의 Sandbox는 켜져 있고 Apple Production 신규 구매와 구매 복구는 꺼져 있다. [기존 출시 점검 기록](IosProductionIapPreflight-2026-12-10.md)과도 일치한다. 정식 앱의 전체 계정 Sandbox 허용 정책은 12월 20일 16:20:59까지 유효하다. Sandbox와 Production은 영수증과 알림 키가 분리되지만 같은 LIVE 테이블을 사용한다. [테스트 젬 환불](../../Infrastructure/boss-season-domain/python/project_s_apple_refund_ledger.py)은 해당 계정의 젬 지갑에 반영될 수 있고 [테스트 광고 제거](../../Infrastructure/boss-season-domain/python/project_s_apple_sandbox_no_ads_refund.py)는 테스트 전용 권한을 다룬다.

## 로컬 수정과 적용 판단

- 실패 시 환경, 조회 범위, 페이지, 소요 시간, 고정된 오류 분류와 해당되는 HTTP 상태·알려진 Apple 오류 코드만 기록한다. 원문, URL, 토큰, 계정 정보는 남기지 않는다. 기존 오류를 다시 발생시켜 경보와 Lambda 재시도를 유지한다.
- Sandbox에서 평상시 앞선 두 회차에 해당하는 최대 30분을 같은 요청에 포함한다. 초기 시작점과 보관 기한을 지키고 조회 폭은 1시간 이내로 제한한다. 페이지 한도에 도달하면 겹친 부분부터 제외하고 필요하면 새 구간을 줄인다. 원래 진행 위치가 조건부 저장 기준이다. Production 조회 범위는 유지한다.
- 성공 로그의 `startMillis`는 기존 진행 위치, `lookupStartMillis`는 실제 조회 시작점이다. `seen`에는 재등장한 항목도 포함되므로 `inserted`와 `replayed`를 구분한다. `overlapReduced`는 페이지 제한 때문에 겹친 구간을 제외한 경우를 나타낸다. 30분은 두 회차를 추가 확인하려는 설계값이다. 더 늦게 나타나거나 조회량이 많아 겹치는 구간이 줄어든 경우에는 별도 대조가 필요할 수 있다.
- Python 3.12와 모의 AWS 환경에서 [이력 조회](../../Infrastructure/boss-season-domain/tests/test_apple_notification_history.py)와 [실행기](../../Infrastructure/boss-season-domain/tests/test_apple_notification_runner.py)를 포함한 Apple 도메인 131건, Apple API·인프라 22건, 패키징·레이어 검사 8건이 통과했다. 실제 AWS에는 수정본을 배포하거나 실행하지 않았다.

**긴급 복구는 완료됐다.** 보완 코드를 적용할 때는 배포 중인 도메인 레이어에서 위 두 모듈만 바꾼 새 버전을 준비하고, 알림 스택의 공유 레이어를 참조하는 함수 6개와 변경 목록을 먼저 검토한다. 게임 API, 결제 스위치, 경보와 기존 진행 위치는 유지한다. 적용 후 정기 실행 3회 이상에서 조회 구간·중복 처리·대기열을 대조하고 문제가 있으면 기존 레이어로 되돌린다. Production 결제와 이력 스케줄 활성화는 기존 출시 절차에서 별도로 검토한다.
