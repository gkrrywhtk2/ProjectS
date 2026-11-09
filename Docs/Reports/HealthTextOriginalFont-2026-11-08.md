# 전투 하단 체력 숫자의 원본 폰트 유지

2026-11-08 KST. 사용자 요청에 따라 Main의 `Box_Health.healthText`(`Text_HP`, 예: `3000`)에 연결된 `UiTextStyle`을 제거했다. 이미 연결돼 있던 `LocalizedFontIgnore`를 유지한다. 원본 `Sen_LIne_l_Black SDF`·공유 머티리얼·자동 크기·자간·행간·배치와 `Box_Health`의 실제 값 갱신 코드는 변경하지 않았다.

기존에는 두 컴포넌트가 함께 연결돼 있었고, 명시적 `UiTextStyle`이 원본 폰트 유지 표시보다 우선하므로 언어를 바꾸면 체력 숫자도 언어 프로필로 변경됐다. 이번에는 해당 스타일 연결만 제거했다. 소스·Unity 감사 도구는 `Box_Health.healthText`의 실제 참조와 Ignore 표시로 이 예외를 확인한다.

원본 Unity 6000.3.13f1 Editor·Metal·iOS 대상에서 관련 Edit Mode **25/25**가 통과했다. ko/en/ja/pt-PT/pt-BR 및 한국어 복귀, 재활성화·복제·실제 FontManager 재적용 후에도 원본 폰트·공유 머티리얼·자동 크기·배치가 유지됐다. `Box_Health.SetMaxHealth`의 실제 이벤트로 `3000`, `2875.5 → 2876`, `1`, `0`의 표시 갱신을 확인했다. 일반 MonoBehaviour의 Awake는 Edit Mode에서 명시 호출했으며 실제 전투 PlayerLoop 검증으로 간주하지 않는다.

다섯 언어의 원본 체력 텍스트 Unity 캡처에서 같은 폰트·크기 80과 넘침·잘림·글리프/SDF 경계 위반 0건을 확인했다. 씬 비교에서도 대상 GameObject의 스타일 참조와 스타일 블록 1개만 제거됐고 TMP·RectTransform·체력 소유자 블록은 동일하다. 기존 상점·등급 라벨 수정과 사용자 폰트 변경을 보존했으며 폰트 파일의 SHA-256도 동일하다.

소스 감사는 이 체력 예외 1개를 확인했다. 기존의 다른 미분류 정의 15개는 수정 전과 같은 블록이며 이번 변경으로 추가된 미분류는 없다. 전체 소스 감사가 모두 통과했다고 보고하지 않는다.

근거는 `Logs/HealthTextOriginalFont/verification.json`, `EditModeTests.xml`, `source-audit.json`과 언어별 PNG/JSON이다. 실제 Play Mode 전투·물리 iOS 기기·TestFlight 빌드 및 업로드는 미검증이다.
