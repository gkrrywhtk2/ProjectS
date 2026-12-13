# iOS 광고 제거 구매와 게임 계정 확인

2026-12-13 · Shoot Shoot Hero

## 동작 기준

게스트와 연동 계정 모두 서버의 `playerId`가 구매 기준이다. 현재 게스트를 Apple 로그인에 연동할 때는 기존 ID가 유지되어야 한다. 앱에서 새로 만든 게스트는 별도 ID를 가진다. Apple은 [비소모품을 한 번 구매하고 계속 사용하는 상품](https://developer.apple.com/help/app-store-connect/reference/in-app-purchases-and-subscriptions/in-app-purchase-types/)으로 정의한다. 게임 계정을 바꿔도 같은 App Store 계정에 이미 있는 상품을 다시 구매하도록 유도하지 않는다.

| 상황 | 광고 제거 처리 |
|---|---|
| 현재 게임 계정에 서버 권한이 있음 | 구매 완료로 표시한다. |
| 같은 계정의 Apple 구매가 있음 | 서버가 서명된 거래와 지급 결과를 확인하면 복원한다. 미완료 주문은 지급 확인 후에만 완료 처리한다. |
| 다른 계정의 Apple 구매가 있음 | 가격 자리에 안내를 표시한다. 구매와 계정 간 이전을 막고 해당 거래를 지급 요청하거나 완료 처리하지 않는다. |
| 계정 정보나 서명 누락, 검증 실패 | 재시도할 수 있다. 결제창을 열지 않는다. |
| Apple 승인 대기 | 가격 대신 대기 상태를 표시한다. 같은 세션에서 빈 목록이 반환돼도 다시 청구하지 않는다. |
| 미구매 | 가격을 눌렀을 때 StoreKit과 서버를 다시 확인한다. 같은 세션에서 두 결과가 모두 미보유인 경우에만 결제를 시작한다. |

[구매 서비스](../../Assets/Scripts/Shop/AppleSandboxPurchaseService.cs)는 결제 직전에 현재 계정 ID를 [appAccountToken](https://developer.apple.com/documentation/storekit/transaction/appaccounttoken)으로 설정한다. [광고 제거 복원](../../Assets/Scripts/Shop/AppleNoAdsRecovery.cs)은 젬 정산과 분리했다. [상점 패널](../../Assets/Scripts/Shop/AdFreeShopPopup.cs)을 닫으면 진행 중인 결제 전 확인을 취소한다. 명시적인 구매 복원만 Apple 동기화를 요청한다.

## 관찰과 검증

- 기존 TestFlight 1.0.10 빌드 219226031에서 광고 제거를 누른 시점에 StoreKit이 `projects.ios.noads.permanent`의 거래 1건을 조회했다. 로그에는 게임 계정 토큰이 없어 당시 계정 불일치 여부는 확정할 수 없다.
- 최종 Unity Edit Mode 테스트 109건이 통과했다. Apple 구매 45건, 게스트 및 Google Play 계정과 구매 41건, 보상형 광고 22건, 상점 번역 1건이다. 결과는 `Logs/LocalizationRegressionFix/applefix-final.xml`에 있다.
- 서버 모의 테스트 47건이 통과했다. 구매 검증·정산·권한·환불 40건과 API 7건이다. [게스트 간 복원 거부 사례](../../Infrastructure/tests/test_apple_iap_api.py)에서 구매자의 반복 요청은 중복 지급 없이 처리하고 다른 게스트의 요청은 거부했다.
- Unity 6000.3.13f1의 iOS 플레이어 설정으로 런타임 C# 소스 562개를 컴파일했다. 수정본은 TestFlight에 배포하지 않았으며 실제 iPhone에서 결제·복원을 다시 확인하지 않았다. 운영 데이터와 서버 코드는 변경하지 않았다.
- 별도 상품 가격 검사에서 한국 `gems_vault` 단가 테스트 1건이 실패했다. 작업 전 `Logs/ShopPriceWorkbookTests.xml`과 이번 `Logs/LocalizationRegressionFix/applefix-1.xml`의 실패 값이 같다. 가격은 유지했다.

## 언어별 검증

Unity 에디터에서 Main 씬의 상점 패널을 복제해 다시 활성화하고 실제 Shop 테이블을 바인딩했다. 1170×2080과 1170×2532에서 계정 안내·검증 실패·승인 대기·복원 내역 없음 네 상태를 렌더링했다. 계정과 주문은 테스트용이며 기기 인증을 거치지 않아 캡처에서는 복원 버튼이 비활성 상태다.

- 한국어 회귀 8개 화면과 영어·일본어 각 8개 화면에서 잘림, 영역 넘침, 해당 글꼴의 누락 글리프가 없었다. 언어 순회 후 한국어로 돌아오는 경우도 검사했다.
- 포르투갈어 두 지역, 프랑스어, 독일어, 중남미 스페인어, 러시아어, 베트남어, 태국어의 64개 화면도 같은 검사를 통과했다. 캡처와 측정값은 `Logs/AppleNoAds/`에 있다.
- 프로젝트 번역 검사에서 오류는 0건이고 기존 텍스트를 사용하는 선택 항목 경고는 52건이다. Main 미리보기 중 다른 UI에서 태국어 글리프 경고가 있었다. 광고 제거 화면에 실제로 사용된 9개 글꼴은 표시 문자와 대조했다.

## 11개 언어의 안내 문구

### 다른 게임 계정

| 언어 | 상점 문구 |
|---|---|
| ko | 이 구매는 다른 게임 계정에 연결되어 있습니다. 구매한 계정으로 로그인해 주세요. |
| en | This purchase belongs to another game account. Sign in to that account to restore it. |
| ja | この購入は別のゲームアカウントに連携されています。購入時のアカウントでログインしてください。 |
| pt-BR | Esta compra está vinculada a outra conta do jogo. Entre nessa conta para restaurá-la. |
| pt-PT | Esta compra está associada a outra conta do jogo. Inicia sessão nessa conta para a restaurar. |
| fr | Cet achat est lié à un autre compte de jeu. Connectez-vous à ce compte pour le restaurer. |
| de | Dieser Kauf ist mit einem anderen Spielkonto verknüpft. Melde dich mit diesem Konto an, um ihn wiederherzustellen. |
| es-419 | Esta compra está vinculada a otra cuenta del juego. Inicia sesión en esa cuenta para restaurarla. |
| ru | Эта покупка связана с другой учётной записью игры. Войдите в неё, чтобы восстановить покупку. |
| vi | Giao dịch này thuộc về tài khoản trò chơi khác. Hãy đăng nhập vào tài khoản đó để khôi phục. |
| th | การซื้อนี้ผูกกับบัญชีเกมอื่น โปรดเข้าสู่ระบบด้วยบัญชีนั้นเพื่อกู้คืนการซื้อ |

### 검증 실패

| 언어 | 상점 문구 |
|---|---|
| ko | 구매 내역을 확인할 수 없습니다. 다시 시도해 주세요. |
| en | We couldn't verify your purchase. Please try again. |
| ja | 購入を確認できませんでした。もう一度お試しください。 |
| pt-BR | Não foi possível verificar a compra. Tente novamente. |
| pt-PT | Não foi possível verificar a compra. Tenta novamente. |
| fr | Impossible de vérifier votre achat. Veuillez réessayer. |
| de | Der Kauf konnte nicht bestätigt werden. Versuche es erneut. |
| es-419 | No se pudo verificar la compra. Inténtalo de nuevo. |
| ru | Не удалось проверить покупку. Повторите попытку. |
| vi | Không thể xác minh giao dịch. Vui lòng thử lại. |
| th | ตรวจสอบการซื้อไม่ได้ โปรดลองอีกครั้ง |

### 구매 승인 대기

| 언어 | 상점 문구 |
|---|---|
| ko | 구매 승인 대기 중입니다. 승인 후 다시 확인해 주세요. |
| en | This purchase is awaiting approval. Check again after approval. |
| ja | 購入は確認待ちです。しばらくしてからもう一度ご確認ください。 |
| pt-BR | A compra aguarda aprovação. Confira novamente após a aprovação. |
| pt-PT | A compra aguarda aprovação. Verifica novamente após a aprovação. |
| fr | Achat en attente d’approbation. Vérifiez à nouveau après approbation. |
| de | Der Kauf wartet auf Freigabe. Prüfe ihn nach der Freigabe erneut. |
| es-419 | La compra está pendiente de aprobación. Vuelve a comprobarla cuando se apruebe. |
| ru | Покупка ожидает одобрения. Проверьте её после одобрения. |
| vi | Giao dịch đang chờ phê duyệt. Hãy kiểm tra lại sau khi được duyệt. |
| th | การซื้อนี้รอการอนุมัติ โปรดตรวจสอบอีกครั้งหลังได้รับอนุมัติ |

### 복원 내역 없음

| 언어 | 상점 문구 |
|---|---|
| ko | 복원할 광고 제거 구매 내역이 없습니다. |
| en | No ad removal purchase was found to restore. |
| ja | 復元できる広告削除の購入はありません。 |
| pt-BR | Nenhuma compra de remoção de anúncios para restaurar. |
| pt-PT | Não há compras de remoção de anúncios para restaurar. |
| fr | Aucun achat de suppression des publicités à restaurer. |
| de | Kein Kauf zum Entfernen von Werbung gefunden. |
| es-419 | No hay compras para restaurar la eliminación de anuncios. |
| ru | Нет покупок для восстановления отключения рекламы. |
| vi | Không tìm thấy giao dịch bỏ quảng cáo để khôi phục. |
| th | ไม่พบการซื้อเพื่อนำโฆษณาออกที่กู้คืนได้ |
