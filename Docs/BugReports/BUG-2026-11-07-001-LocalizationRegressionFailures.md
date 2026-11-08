# BUG-2026-11-07-001 — 다국어 일반화 후 남아 있던 Unity 2건·관리자 API 7건

| 항목 | 내용 |
| --- | --- |
| 기록일 | 2026-11-07 KST |
| 범위 | 앞선 일반화 보고서의 Unity 미통과 2건과 Admin API 실패 5건·오류 2건 |
| 확인 환경 | 원본 ProjectS, Unity 6000.3.13f1/macOS Editor·실제 PlayMode, 로컬 Python/Moto |
| 재현 | Admin API 79개 실행에서 같은 7건 재현. Unity의 실제 바인딩·글자 경계를 원본 Editor에서 대조 |
| 상태 | 9건 해결·관련 자동 검사 모두 통과. 실기기·운영 서버 미검증 범위는 하단 참고 |
| 선행 작업 | [네 번째 언어 출시 전 일반화 구현](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07.md) |

## 결론

9건은 같은 종류의 오류가 아니었다. **로비 설정 도움말 1건은 실제 번역 연결 누락**, **보상 수량 1건은 행 메트릭을 표시 글자 경계로 오인한 검사**, **관리자 API 7건은 탈퇴 보호가 추가된 뒤 갱신되지 않은 테스트·mock**이었다.

로비 도움말에는 실제 콜백을 추가했다. 보상 수량의 폰트·자동 크기·배치는 유지했고, 실제 glyph와 SDF 효과로 검사하도록 수정했다. 관리자 API에서는 기존 탈퇴 보호·버전 검사·감사 기록·멱등 처리를 유지하면서 테스트를 수정하고 DynamoDB 조건·원자성 검사를 보강했다. 서버 제품 코드를 바꿔 보호 조건을 우회하지 않았다.

## 1. Unity 도움말 — 실제 연결 누락

실패한 `ReviewedStaticLabelsHaveLiveLocalizationCallbacksIncludingInheritedPrefabs`는 다음 두 화면을 구분해야 했다.

- 누락: `UIRoot/Canvas/Settings/Popup08_Topbar_Divided/Button_Help/Text (TMP)`
- 정상: `UIRoot/Canvas/InGameCanvas/PauseSafeArea/Settings/Popup08_Topbar_Divided/Button_Help/Text (TMP)`

같은 `ButtomUI/settings.help` 키가 씬에 존재한다는 사실만으로 로비 텍스트의 연결을 보장할 수 없었다. 원본 Main을 preview scene으로 읽어 모든 해당 이벤트의 소유자와 persistent target을 확인한 결과, 전투 중 설정만 자신의 텍스트를 갱신하고 로비에는 이벤트가 없었다. 따라서 원래 정적 검사의 요구를 완화하지 않았다.

[Main 씬](/Users/kimseungki/Unity/ProjectS/Assets/Scenes/Main.unity)에 로비 텍스트용 `LocalizeStringEvent`를 연결했다. 테이블·키는 기존 번역을 사용하고 persistent callback은 해당 TMP의 `SetText`를 가리킨다. 씬 변경은 **54줄 추가**이며, 기존 prefab instance의 AddedComponent 연결 1개와 이벤트·TMP stripped 참조만 추가했다. 기존 오브젝트의 폰트·RectTransform·UI 상태 데이터는 바꾸지 않았다.

기존 정적 manifest 검사와 함께 실제 PlayMode 검사를 추가했다. 원본 Settings를 복제한 격리 UI에서 `en → ko → ja → en`, 재활성화와 복제 후의 실제 locale/OnEnable 이벤트를 검사한다. 검사 코드가 도움말 문구를 직접 넣거나 콜백을 수동 호출하지 않는다. clone의 callback target도 자신의 TMP인지 확인한다.

현재 번역은 영어 `Help & Support`, 한국어 `도움말`, 일본어 `ヘルプ`다. visible alpha·culling·실제 크기와 버튼 안 glyph+SDF 경계도 확인한다. 다른 게임 핸들러를 끈 격리 UI 검사이므로 전체 설정 화면의 온라인 동선이나 모든 컨트롤러 동작을 인증하는 결과는 아니다.

## 2. 보상 수량 — 원본 배치를 바꾸지 않은 측정 수정

실패한 `RewardCountsStayInsideAdjacentCardsAfterDeferredGridSizing`는 `TMP_Text.textBounds`를 표시 글자의 경계로 사용했다. 이 값에는 글자가 칠해지지 않는 폰트의 ascender/descender 공간도 포함된다.

원본 Cairo_Line_Black, 38 크기, `1000`, 200×214 카드에서의 실측은 다음과 같다.

| 비교 대상 | 하단 y | 카드 하단과 비교 |
| --- | --- | --- |
| 카드 | -107.000 | 기준 |
| `textBounds` | -109.306 | 빈 행 메트릭이 2.306 벗어남 |
| 실제 glyph와 SDF 효과 | -89.081 | 카드 안에 17.919 여유 |

같은 기준으로 `1000`, `50`, `9999999`를 ko/en/ja 각각 측정한 **9개 모두 실제 표시 영역은 카드 안**이었고 text overflow도 없었다. 보상 프리팹 수량을 줄이거나 위치를 옮길 이유가 없었다.

[KoreanTypographyTests](/Users/kimseungki/Unity/ProjectS/Assets/Tests/Editor/KoreanTypographyTests.cs)는 기존 도구의 `TryDrawingBounds`로 glyph metrics와 실제 SDF face/outline padding을 함께 계산한다. 경계 허용값을 임의로 늘리거나 검사를 삭제하지 않았다. 검사는 오히려 다음을 추가했다.

- 기존 200×214 fixture와 Main의 실제 Grid 190×190, 간격 31.3×19를 세 언어에서 검사: 총 6케이스.
- 두 줄·6개 카드의 실제 수량 갱신, deferred Grid sizing 뒤의 경계와 인접 수량 비겹침.
- `LocalizedFontIgnore`와 실제 `ItemFrameData.count` 소유권, `UiTextStyle` 미연결.
- 원본 폰트·공유 머티리얼·자동 크기 한도·위치·크기 보존과 폰트 관리자 재적용.

사용자 지시대로 보상 수량과 다른 Numeric의 정책을 구분했다. 수량 프리팹·일반 가격·타이머의 제품 코드는 변경하지 않았다.

## 3. 관리자 API — 7건의 정확한 원인과 수정

공통 원인은 [account_guard.py](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/src/account_guard.py)의 탈퇴 보호가 정상 경로에 추가된 후 테스트가 예전 계약을 가정한 것이다. 보호는 현재 탈퇴 상태를 읽고, 트랜잭션에서도 부재 상태 또는 `ACTIVE + sessionEpoch`의 일치를 확인한다. 읽기와 쓰기 사이의 탈퇴·재로그인도 차단하는 조건이다.

| 기존 실패 테스트 | 원인 | 수정 |
| --- | --- | --- |
| `test_removal_keeps_player_record_and_restore_is_explicit` | 랭킹 fake가 모든 ConditionCheck를 시즌 테이블로 가정 | 실제 wire 형식의 계정 보호 키·조건을 별도로 검사하고 시즌 보호도 유지 |
| `test_score_edit_reorders_and_replays_without_duplicate_audit` | 위와 같은 fake 제약 | 같은 수정. 기존 정렬·version·중복 감사 방지 assertion 유지 |
| `test_update_creates_login_row_and_audit_in_one_transaction` | 보호 추가로 4개가 5개가 됐고 고정 인덱스도 이동 | 계정·플레이어 조건과 login/event/ledger를 실제 키·역할로 식별하고 조건·동일 transaction을 검사 |
| `test_update_existing_row_checks_version_and_preserves_history` | index 1에서 Put을 찾았으나 현재는 플레이어 ConditionCheck | daily-login Put과 감사 event를 의미로 찾고 version·createdAt·before 이력 검사를 유지 |
| `test_targeted_mail_checks_existing_player_in_transaction` | 계정 보호 추가로 5개가 6개로 증가 | 보호·플레이어 존재 조건과 delivery Put을 구분해 검사 |
| `test_targeted_unclaimed_mail_cancels_atomically` | 계정 보호 추가로 receipt 검사와 Put 인덱스가 이동 | 보호·미수령 receipt 조건·delivery/index/event/ledger를 구분하고 TTL·취소 중복 방지도 유지 |
| `test_unprocessed_provider_keys_do_not_mark_a_player_as_guest` | mock이 탈퇴 상태 조회에도 Apple provider의 UnprocessedKeys를 반환 | provider 재시도와 정상 탈퇴 조회를 분리해 응답. 연동 상태는 unknown, 계정은 확인된 ACTIVE로 검사 |

행 개수만 바꾸고 통과시킨 수정이 아니다. 새로운 보호 조건을 구체적으로 검사하며, 읽기 실패를 ACTIVE나 게스트로 처리하지 않는다. 계정 상태를 확인하지 못하면 기존대로 503 `WITHDRAWAL_STATUS_UNAVAILABLE`을 유지한다. 이 실패와 부분 응답의 남은 키만 재조회하는 경우도 별도 테스트로 추가했다.

## 4. 계정 보호·동시 실행 보강

새 [test_account_guard.py](/Users/kimseungki/Unity/ProjectS/Infrastructure/admin-api/tests/test_account_guard.py)는 단순히 transaction 배열만 기록하는 fake가 아니라 **Moto의 실제 DynamoDB 조건식 평가와 원자적 쓰기**를 사용한다. 실제 AWS 호출은 없다.

랭킹 수정, 출석 보정, 대상 우편 발송, 대상 우편 취소 네 경로에서 총 **28개 시나리오**를 검사한다.

- 8개: legacy 계정/ACTIVE 계정의 정상 반영, event+ledger 생성, 같은 요청 replay 시 추가 쓰기 없음.
- 8개: PENDING_DELETION/DELETING 계정의 사전 409 거부와 transaction·감사 쓰기 없음.
- 12개: 상태 읽기 뒤 탈퇴 행 생성, ACTIVE→탈퇴 전환, 재로그인의 ACTIVE epoch 변경. 실제 ConditionCheck의 `ConditionalCheckFailed`를 확인하고 업무 행과 감사·ledger의 부분 반영이 없는지 비교.

한 DynamoDB item에 중복 operation이 없는지도 검사한다. 이 결과는 보호 조건의 실제 취소·원자성을 확인한 것이며, 현재 경쟁 실패의 사용자용 오류 코드를 새로 설계하거나 운영 환경의 동시성 부하를 측정한 결과는 아니다.

## 5. 검증과 보존

| 검사 | 결과 |
| --- | --- |
| 수정 전 Admin API 전체 | 79개 중 기존 실패 5·오류 2 재현 |
| 수정 후 Admin API 전체 | **84/84 통과** — 기존 79개 + Reader 2개 + 조건식/원자성 3개 테스트 메서드 |
| 기존 게임 탈퇴 회귀 | **7/7 통과** |
| 관련 Unity EditMode 17개 스위트 | **218/218 통과** — 수량 1케이스를 6케이스로 확장 |
| 관련 Unity PlayMode 5개 스위트 | **51/51 통과** — 도움말의 실제 표시·언어 이벤트·재활성화·복제 포함 |
| Localization 전수 검사 | **오류 0, 경고 52**, 991키·2,973번역·정적 참조 933개 |

앞선 932개에서 참조 1개 증가는 도움말 연결 복구에 따른 것이다. 기존 경고는 선택적 legacy fallback이며 이번 9건의 실패와 별개다.

작업 전 변경 사항을 snapshot으로 보존하고 대조했다. Main의 기존 오브젝트 데이터는 AddedComponent 연결 외에 동일하다. 보상 프리팹, 언어 프로필, 폰트 설정과 GUID, 번역 자료 및 서버 제품 소스는 이번 후속에서 변경하지 않았다. Unity 저장 중 함께 기록된 동적 폰트 cache는 작업 시작 SHA-256과 정확히 같은 바이트로 복원했다. UI 원본을 바꿔 수량 검사를 통과시키지 않았다.

PlayMode 최초 캡처에서 fixture의 Settings CanvasGroup이 투명하게 남는 문제를 확인해 실제 opener에 해당하는 visible 상태를 제공하고, alpha·culling 검사를 추가했다. 이 최초의 빈 캡처는 통과 화면 증거로 사용하지 않는다. 최종 도움말 캡처와 보상 카드 화면을 직접 시각 확인한다.

## 6. 증거·재실행·남은 범위

[검증 요약·소스 해시](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationRegressionFix-2026-11-07/verification.json) · [바인딩/수량 전후 실측](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationRegressionFix-2026-11-07/binding-and-geometry.json) · [Main 변경 보존](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationRegressionFix-2026-11-07/scene-patch-preservation.json)

원본 로그와 XML·화면은 `/Users/kimseungki/Unity/ProjectS/Logs/LocalizationRegressionFix`에 있다. UI 진단과 선택 테스트는 [원본 Editor 검증 브리지](/Users/kimseungki/Unity/ProjectS/Assets/Editor/Localization/ProjectSRegressionFailureValidation.cs)가 `Library/RegressionFailure.request`의 명시적인 JSON 요청을 읽어 실행한다. 자동 번역이나 역할 추측을 수행하지 않는다. 테스트 요청 원본은 같은 Logs 폴더의 `native-edit-request.json`, `native-play-request.json`이다.

관리자 검사는 저장소 루트에서 테스트 의존성이 설치된 Python으로 실행한다.

```sh
PYTHONPATH=Infrastructure/boss-season-domain/python python3 -m unittest discover -s Infrastructure/admin-api/tests -v
PYTHONPATH=Infrastructure/tests:Infrastructure/boss-season-domain/python:Infrastructure/country-lookup/python python3 -m unittest test_account_withdrawal.WithdrawalTests -v
```

이 9건의 해결을 전체 게임 UI나 모든 동적 언어의 합격으로 확대하지 않는다. 이전 보고서의 다른 overflow 후보는 이번 범위에 포함하지 않았다. iOS/Android 실기기, 실제 서버 왕복, Player·Addressables 빌드와 배포는 수행하지 않았다. 서버 제품 코드는 그대로이므로 이번 관리자 테스트 수정에 필요한 서버 배포는 없다. 도움말 씬 변경은 이후 클라이언트 빌드에 포함해야 한다.
