# 룬 퓨전 버튼과 유사 구조 후속 검증

2026-10-31 · 원본 ProjectS / Unity 6000.3.13f1. 이전 전체 적용 기록 이후의 수정이다.

## 수정

`Hero_HomeAndRune/RunePage/Bottom/Topbar/Button_Fusion/Text_Fusion`의 영어 글리프 폭은
179.1이었고 버튼 폭은 152.33이었다. 기본 Hero 탭에서는 RunePage가 비활성이어서 이전 페이지 캡처에서 빠졌다.
TMP 자신의 Rect 검사만으로 물리적인 버튼 안쪽 배치를 보증할 수도 없었다.

Main의 해당 UiTextStyle에만 en/ja 보정을 추가했다. 영어는 140×75 영역에서 Rune / Fusion을
단어 사이에 두 줄로 표시하고, 일본어는 같은 영역에서 27포인트(작성 배율 반영 시 40.5 Canvas 단위) 한 줄이다.
버튼·다른 요소의 아트/위치와 한국어 스타일은 변경하지 않았다. 전체 축소나 자간 압축을 사용하지 않았다.

추가한 실제 합성 결과 화면에서도 완료 제목, 등급, 효과 설명의 누락을 찾았다.
공유 프리팹의 제목 영역을 900×110, 등급 배지를 110×50으로 확보하고, 효과명/수치를 60%/40% 열로 나눴다.
긴 효과 설명은 125 높이에서 줄바꿈하며 짧은 설명과 단일 수치는 같은 세로 중심을 쓴다.
이 결과 화면 보정은 한국어에도 있던 제목 넘침과 긴 등급 문제를 함께 고친 의도된 공통 변경이다.
한국어 서체·역할별 크기·색·외곽선 정책은 유지한다. Main의 등급 폭 상속 오버라이드도 공유 프리팹과 일치시켰다.

## 유사 누락 점검

- Main과 최신 감사에 포함된 프리팹의 버튼 정의/인스턴스 426개 × ko/en/ja = 1,278개 조합을 조사했다.
  비활성 화면도 포함하고 실제 LocalizeStringEvent의 테이블·대상 콜백을 사용했다.
- 실제 글리프+SDF 경계를 버튼 좌표로 바꿔 `controlBoundsOverflow`를 기록한다. 투명 CanvasGroup은 실제 표시에서 제외한다.
- RunePage와 합성 결과 화면을 페이지 캡처에 추가했다. 두 캡처 세트는 각 186장, 총 372장이다.
- 버튼 바깥 배지·아이콘 옆 캡션·보상 조건·비활성 템플릿의 62개 정적 경고를 분류했다.
  이것을 새로운 버튼 라벨 실패로 일괄 처리하거나 기계적으로 안쪽으로 옮기지 않았다.
  비바인딩 템플릿은 실제 런타임 표시의 통과 증거가 아니다. 원본 경고와 판정은 `control-warning-classification.json`에 남긴다.
- 부모가 크기를 정하는 0 Rect 소스 9개는 `unresolvedControls`에 보존한다. 이 개수 자체를 0개로 위장하지 않는다.
  카드/Grid/전체 화면은 기존 실제 부모의 캡처와 관련 생성 순서 테스트를 함께 확인했다.

## 결과

- Edit Mode 130/130, Play Mode 50/50 통과. 실패·건너뜀 0.
  프레임 기반 3개 시나리오는 전용 `ProjectS.Typography.FrameTests` 테스트 어셈블리의 실제 플레이어 루프에서 실행한다.
  기존 Assembly-CSharp 픽스처는 반사 호출로 연결해 일반 게임 어셈블리에 UnityTest 참조를 추가하지 않는다.
- 현재 프로젝트의 모든 RuneData와 등급을 실제 결과 UI에 바인딩해 ko/en/ja의 글리프 경계·줄바꿈·이름/수치 열과 세로 중심을 검사했다.
- Rune Fusion은 ko/en/ja 모두 자신의 텍스트 영역과 실제 버튼 안에 들어온다. 실제 테이블 문구로 언어 왕복을 검사했다.
- 수정 직전/직후 한국어는 62개 중 61개가 픽셀까지 동일하다. 합성 결과 1개는 위의 의도된 공통 배치 수정이다.
  이전 전체 구현 전 기준 41장과 다른 비교 집합이다.
- Device Simulator의 실제 Game backbuffer(1284×2778)에서 룬 화면을 3개 언어로 캡처했다.
  테스트 데이터/탭 활성화 fixture이며 온라인 인벤토리나 거래를 검증한 화면으로 해석하지 않는다.
- UnityTest 참조를 별도 테스트 어셈블리로 옮겨 일반 편집 설정(playModeTestRunnerEnabled=0)에서 재컴파일이 통과한다.
  테스트용 전체 어셈블리 참조가 일반 빌드에 남지 않게 한다.
  [Unity 테스트 어셈블리 가이드](https://docs.unity.cn/Packages/com.unity.test-framework%401.1/manual/workflow-create-playmode-test.html).

[버튼 전후 비교](comparison.png) · [검증 집계](verification.json) · [한국어 픽셀 비교](korean-regression.json)

`Tools > ProjectS > Typography > Audit Button Label Containment`로 재검사할 수 있다.
물리 기기·플레이어 빌드·온라인 구매/합성 동선은 이번에도 미검증이다.
