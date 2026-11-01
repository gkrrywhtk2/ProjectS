# 일본어 타이포그래피 작업 기록

2026-10-31 · 단계: Applied · 원본 Unity Editor/Play Mode Verified. 플레이어 빌드·실기기는 미검증.
공통 규칙은 [다국어 실무 정책](MultilingualTypographyPolicy.md), 구현·예외·캡처는
[구현 기록](MultilingualImplementation/ImplementationReport.md), 실제 API는 `Assets/_Locale/FontManagerGuide.md`를 따른다.
작업 전 서체 해시·실제 굵기·문자 지원·기존 TMP 설정은 `JapaneseTypographyBaseline.json`에 보존했다.

기존 Noto Sans JP 800/700/500 TMP와 원본을 사용했다. 추가 다운로드·새 TMP 제작은 필요하지 않았다.
폰트 GUID/원본 해시를 보존하고 역할별 중복 아틀라스를 만들지 않았다. Dynamic/Multi Atlas를 유지하며
실제 번역을 예열하고 빌드에서 예열 데이터를 보존한다. 합성 Bold/Spacing은 0, 실제 굵기 에셋을 연결한다.

역할의 실제 굵기·크기·최소값·외곽선·행 높이는 `UiTypographyTheme`의 japaneseStyles에서 독립 관리한다.
Numeric/Timer/CombatNumeric도 같은 정책을 적용한다. 공통 presentation과 언어별 localeOverrides로
한국어에서 확정한 정렬·열·보상 수량·배속 배지·아이콘+비용 버튼 관계를 유지한다.

2026-11-01 후속 사용자 지시: 몬스터 피격·박스 HP 피해 두 연출은 언어 독립 프리팹 표현으로 분리한다.
이 두 프리팹에는 CombatNumeric 언어 프로필을 적용하지 않는다. 가격·타이머·스탯 정책은 유지한다.

보정은 `MultilingualImplementation/layout-calibrations.json`에 기록했다. 좁은 로비 버튼, 알림 배지,
큰 경험치 분수, 보상 제목, 던전 설명, 스탯 열 등을 포함한다. 작은 컨트롤의 최소값과 Auto Size 90% 하한을 지키며
영역·여백·줄 수부터 조정한다. Title/Action의 중앙과 설명/스킬 선택/던전 제목의 왼쪽 시작선을 문맥별로 유지한다.

실제 번역·스킬 데이터·긴 이름/최대값, 두 화면 비율, 반복 팝업·적용 상태 복제·씬 이동·언어 왕복,
추가 아틀라스·공유 머티리얼·Builder 반복 실행을 Unity에서 검사했다. Edit 130/130, Play 50/50 통과다.
일본어는 두 캡처 세트 각 62장에 실제 표시 글자의 잘림·넘침 0이며, CJK 금칙과 고정 크기 fixture도 검사했다.
결과와 예외는 최종 XML/JSON과 실제 캡처에 기록했다.
실기기·온라인 서버 동선·모바일 플레이어 빌드는 미확인으로 남긴다. 한국어는 별도 회귀 결과로 보존한다.

룬 퓨전 후속 보정과 버튼 경계 검사는 [후속 기록](MultilingualImplementation/ButtonContainment/README.md)에 있다.
