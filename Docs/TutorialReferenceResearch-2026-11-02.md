# 캐주얼 게임 튜토리얼 사례와 ProjectS 적용

조사일: 2026-11-02

ProjectS의 5웨이브를 실제 조작 중심으로 다듬고, 초회와 메뉴 재연습이 같은 모듈을 사용하도록 설계한다. 아래 사례의 관찰과 ProjectS의 제작 결정을 구분한다. 발표 사례는 해당 발표 당시 버전이며 현재 앱의 모든 화면 흐름을 뜻하지 않는다.

## 확인한 사례

| 사례 | 자료에서 확인한 내용 | ProjectS에 적용할 결정 |
| --- | --- | --- |
| Plants vs. Zombies | 제작자 George Fan은 안전한 실습, 단계별 학습, 짧은 문구와 상황별 안내를 설명한다. | 새 개념을 웨이브별로 나누고 성공한 조작 안내는 바로 걷는다. 첫 단계의 적은 학습 여유를 준다. [GDC 2012 원본 슬라이드](https://media.gdcvault.com/gdc2012/slides/Design%20Track/Fan_George_How%20I%20Got.pdf) |
| INKS | Apple의 발표는 적은 화면 전환으로 플레이에 들어가는 사례로 소개한다. | 시작 탭 이후 별도 환영 대화 확인을 추가하지 않고 조준 가능한 전장을 공개한다. [WWDC 2017 발표 원문](https://developer.apple.com/videos/play/wwdc2017/811/) |
| Splitter Critters | 같은 발표는 시작 화면에서 핵심 스와이프를 익히는 사례를 소개한다. | 모형 버튼을 누르는 대신 실제 AimDragPad와 실제 카드를 조작하게 한다. [WWDC 2017 발표 원문](https://developer.apple.com/videos/play/wwdc2017/811/) |
| Reigns | 발표 당시 손가락 안내를 줄이는 개선안을 소개하며 안내가 실제 UI를 가리는 문제를 지적한다. | Tutorial_2의 손은 무조작·막힘·도움 요청 때만 짧게 표시한다. [WWDC 2017 발표 원문](https://developer.apple.com/videos/play/wwdc2017/811/) |
| Zombie Gunship | 발표는 튜토리얼 스킵과 이후 다시 학습할 수 있는 접근을 함께 설명한다. | 최초 5웨이브 요구는 유지하고, 재연습에서는 언제든 메뉴로 나갈 수 있게 한다. [WWDC 2017 발표 원문](https://developer.apple.com/videos/play/wwdc2017/811/) |
| Clash Royale Training Camp | 공식 지원은 메뉴의 반복 연습과 자원 획득·손실이 없는 연습을 안내한다. | 메뉴 어댑터가 공통 TutorialModule을 실행하고 재화·기존 완료값을 바꾸지 않게 한다. 경쟁 게임의 연습 모드 사례로만 참고한다. [Supercell 공식 안내](https://support.clashroyale.com/hc/en-us/articles/49484905512219-Training-Camp-Practice-Mode) |

## 설계 지침과 효과의 해석

Apple의 현행 Onboarding 지침은 상호작용, 문맥별 짧은 도움, 필요한 경우 간결한 필수 과정, 다시 찾을 수 있는 튜토리얼을 설명한다. 이는 재진입 동선을 유지하면서 초회 설명을 줄이는 근거로 사용한다. [Apple Human Interface Guidelines](https://developer.apple.com/design/human-interface-guidelines/onboarding)

Andersen 등의 CHI 2012 연구는 세 게임의 튜토리얼을 비교했으며, 복잡한 게임과 단순한 두 게임에서 효과가 달랐다. 이 연구를 모바일 방어 게임의 유지율 향상 보장이나 ‘안내가 적을수록 항상 좋다’는 결론으로 확장하지 않는다. [저자 기관 공개 논문](https://grail.cs.washington.edu/wp-content/uploads/2015/08/andersen2012tio.pdf)

## ProjectS 설계 변경

| 변경점 | 실제 설계 기준 |
| --- | --- |
| 시작 절차 | 시작 화면 탭 → 입력 보호 해제 → 전장 조작. 환영 안내만을 위한 Continue 단계 제거 |
| 안내 양 | 한 번에 행동 한 개, 짧은 문장 한 개를 기본으로 하고 실제 번역으로 최대 2줄 검사 |
| 손가락·화살표 | 매 단계 자동 반복을 없애고, 무조작 4초·결과 없는 조작 8초를 초기 재안내 기준으로 사용 |
| 안내 종료 | 실제 학습 성공 시 즉시 중단. 재안내와 성공 체크를 서로 다른 이벤트로 기록 |
| 선택 | 첫 강화 1장 → 신규 스킬 3장 → 자유 강화 3장. 사용자가 이미 이해한 카드에는 손 안내 생략 |
| 복습 | 5웨이브에는 새 규칙을 추가하지 않고 조준·강화·방어를 도움 없이 적용하는지 확인 |
| 모듈 | FirstRunAdapter와 향후 MenuReplayAdapter가 같은 TutorialModule·Sequence·Director를 호출 |
| 연습 상태 | 계정 성장과 분리한 표준 훈련 장비로 실행해 복귀 유저도 같은 학습 난이도를 경험 |
| 복귀 | 초회는 완료 후 로비 안내, 재연습은 실행을 요청한 메뉴·설정 위치로 복귀 |
| 계측 | 초회와 재연습을 분리하고 첫 입력·첫 명중·힌트 노출·막힘·5웨이브 도움 의존도를 측정 |

4초·8초, 2줄, 첫 조작 가능까지의 시간 목표는 ProjectS의 초기 조정값이다. 위 사례에서 검증된 수치로 인용하지 않는다. 현재 완료율 95%와 총 150~210초 목표도 자체 플레이 테스트 목표를 유지한다.

## 이번 버전에서 채택하지 않는 범위

- 신규 유저의 최초 5웨이브 전체 스킵은 넣지 않는다. 메뉴 재연습 종료와 힌트 닫기는 별개로 제공한다.
- 현재 장비로 자유 전투하는 연습장은 추가하지 않는다. 재연습도 같은 표준 5웨이브를 사용한다.
- 별도 챕터 선택 화면은 만들지 않는다. Sequence와 Step ID를 분리해 향후 데이터 확장은 가능하게 한다.
- 외부 게임의 UI·캐릭터·화면 이미지는 복제하지 않는다. Tutorial_1·Tutorial_2와 다운로드된 현재 테마를 계속 사용한다.

## 적용 문서

- [구현 설계서](FirstEntryTutorialImplementationDesign.md): 모듈 경계·진입 계약·힌트 정책·복귀·검증.
- [플레이 기획안](FirstEntryTutorialPlan.md): 첫 조작 흐름·웨이브별 안내·메뉴 재연습·측정 기준.
