# 스킬 목록 레벨·수량의 로컬라이제이션 제외

2026-11-09 KST. 사용자 요청에 따라 `Assets/Scripts/Skill/SkillPage/SkillFrame.prefab`의 `SkillFrame.lv_Text`(`LV.1`)와 `SkillFrame.slider_Text`(`0/100`, 최대 레벨의 `MAX` 포함)에 연결된 `UiTextStyle`을 `LocalizedFontIgnore`로 교체했다. 실제 소유 참조 두 개로 예외를 식별하도록 소스·Unity 감사 도구와 공통 정책을 갱신했다. 해금 안내의 Label 역할과 번역 소유 코드, 상세 UI와 다른 Numeric은 유지한다.

프리팹의 해당 컴포넌트 블록 두 개만 변경했다. 원본 `Cairo_Line_Black SDF`·공유 머티리얼·TMP 자동 크기·자간·행간·RectTransform과 `SkillFrame.Refresh`의 레벨·수량 갱신 코드는 동일하다. 실제 Main의 SkillPage는 이 프리팹을 참조해 카드를 생성한다. 기존 Main 씬 변경과 폰트 파일 39개의 작업 전 해시도 보존했다. 새 폰트/TMP 에셋과 런타임 검색·반복 계산은 추가하지 않았다.

원본 Unity 6000.3.13f1 Editor·Metal·iOS 대상의 격리 복사에서 실제 `Refresh`와 Main의 `LocalizedFontManager.ApplyFonts`를 사용했다. ko→en→ja→pt-PT→pt-BR→대상 언어 왕복, 비활성 상태 바인딩·재활성화·복제 후에도 두 텍스트의 원본 폰트·공유 머티리얼·자동 크기·배치가 유지됐다. `LV.1 / 0/100`, `LV.12 / 101/100`, `LV.100 / MAX` 값 갱신도 확인했다. 일반 MonoBehaviour의 실제 PlayerLoop 생명주기 검증으로 간주하지 않는다.

| 언어 | 격리 캡처·속성 대조 | 기존 언어 회귀 구분 |
| --- | --- | --- |
| 한국어 | 3개 샘플 통과 | 원본 유지 예외의 복원·왕복 확인 |
| 영어 | 3개 샘플 통과 | 다른 역할·프로필 에셋 변경 없음 |
| 일본어 | 3개 샘플 통과 | 다른 역할·프로필 에셋 변경 없음 |
| pt-PT | 3개 샘플 통과 | 기존 프로필 에셋 변경 없음 |
| pt-BR | 3개 샘플 통과 | 기존 프로필 에셋 변경 없음 |

15개 Unity 캡처의 레벨·수량 텍스트 30개에서 넘침·잘림·글리프/SDF 자체 영역 위반은 0건이다. 같은 샘플은 다섯 언어에서 PNG 해시가 같으며 일본어 기본값·영어 증가값·한국어 최대값 캡처를 시각 확인했다. 슬라이더는 아이콘 버튼 아래에 놓이는 기존 배치이므로 버튼 영역 밖이라는 진단과 텍스트 자체 잘림을 구분한다. 업그레이드 가능한 `101/100` 샘플에서는 기존 화살표가 수량 끝부분과 겹치며, 이번 작업에서 그 배치는 변경하지 않았다.

근거는 `Logs/SkillFrameOriginalFont/verification.json`, `source-verification.json`, `source-audit.json`, `captures.json`, `captures/`의 PNG와 작업 전 백업에 있다. 원본 Editor의 `Library/KoreanTypography.request`에 `skill-frame-font`를 기록하면 격리 검증을 다시 실행할 수 있다. 소스 감사의 기존 미분류 15개는 이번 변경으로 늘어나지 않았다.

실제 Play Mode 스킬 페이지 동선·물리 iOS 기기·Safe Area·TestFlight 빌드 및 업로드는 미검증이다.
