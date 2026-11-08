# 선택 히어로 로딩 프리팹 검증 — 2026-11-08

Unity 6000.3.13f1 Editor에서 새 `HeroLoadingView`와 `HeroLoadingOverlay`를 검증했다.
기존 게임 씬에 표시 시점을 연결하는 작업은 포함하지 않는다.
배치·호출 방법은 [사용 가이드](../../HeroLoadingView.md)에 있다.

## 결과

| 검사 | 결과 | 근거 |
| --- | --- | --- |
| Edit Mode | 7/7 통과 | [테스트 결과](EditModeTests.xml) |
| 실제 PlayerLoop Play Mode | 1/1 통과 | [테스트 결과](PlayModeTests.xml), [실행 기록](runtime-validation.txt) |
| 한국어·영어·일본어·pt-BR·pt-PT | 실제 테이블 문구, 언어별 서체·공유 머티리얼, 언어 왕복 통과 | [세부 결과](verification.json), [텍스트 측정](captures.json) |
| 화면 | 1170×2532, 1170×2080 렌더 및 1284×2778 Simulator 실행 | `Captures/`, `Runtime/` |
| 기존 자산 보존 | Main 씬·언어 프로필·지정 패턴의 작업 시작 시점 해시 유지 | [보존 기록](verification.json) |
| 생성 도구 반복 실행 | 기존 두 프리팹 해시 유지 | [보존 기록](verification.json) |

Play Mode에서는 `timeScale = 0`의 달리기·45도 패턴 이동, 선택 히어로 8종, 12회 재사용,
스켈레톤·계층 재사용, 이전 표시 토큰의 닫기 차단, 숨김 중 애니메이션 정지,
복제 후 언어 왕복, 씬 이동, 히어로 소유자 파괴·교체 및 입력 차단 수명을 검사했다.
실제 계정 데이터는 변경하지 않았다.

5개 언어의 실제 실행 캡처와 한국어 세로 렌더, 히어로 8종의 영역 렌더를 눈으로 확인했다.
이 로딩창에서 누락 글리프·잘림·겹침은 발견되지 않았다.
한국어 완료 프로필과 기존 다른 언어 프로필은 유지했으며, 새 문구에 필요한 `딩`(U+B529)만
기존 Gmarket Sans Bold TMP의 Dynamic 아틀라스에 준비했다. 새 폰트/TMP 에셋은 만들지 않았다.

## 확인하지 않은 범위

- iOS 빌드·실제 기기.
- 온라인 로딩 및 기존 게임의 실제 씬 전환 동선에 연결한 결과.
- 전체 게임의 FPS·할당량 측정.
- 기존 다른 UI 화면 전체의 시각적 회귀.

Simulator와 Editor 결과를 실제 iOS 기기의 통과 결과로 간주하지 않는다.
