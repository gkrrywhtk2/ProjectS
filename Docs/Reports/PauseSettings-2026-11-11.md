# 전투 일시정지 설정 연결 — 2026-11-11

## 범위

Main의 기존 SettingFrame 세 개를 순서대로 효과음, 배경음, 자동 조준에 연결했다. 배경음 행의 기존 `settings.sfx` 번역 참조를 `settings.music`으로 수정했다. `common.on`·`common.off`와 세 항목의 기존 번역 및 폰트 설정을 재사용한다. 별도의 폰트·머티리얼·레이아웃은 만들지 않았다.

오디오는 기존 AudioSettingsModel의 기기별 켜짐 상태와 음량을 공유한다. 자동 조준 사용자 설정은 기기에 저장한다. 튜토리얼의 강제 수동 조준은 사용자 설정과 분리하고, 튜토리얼 중 설정을 변경하면 종료 후 최신 설정을 적용한다. 오디오 서비스가 없으면 해당 버튼을 비활성화한다.

## 검증

- Unity 6000.3.13f1, 원본 프로젝트를 복사한 격리 프로젝트: 실제 Main 씬을 열어 각 SettingToggle과 PlayerAimController 참조, 배경음 번역 키, 이전 자동 조준 이벤트 제거를 확인했다. 오디오의 독립 음소거와 음량 보존, 설정 변경 후 패널 재진입 상태를 검사했다. `/private/tmp/projects-pause-check.log`의 `PAUSE_CHECK_SUCCESS`.
- 같은 Unity의 격리 Play Mode: 실제 SettingFrame 프리팹과 테스트용 오디오 서비스로 timeScale 0에서 세 버튼 클릭, 패널 재진입, 튜토리얼 임시 수동 조준과 사용자 설정을 검사했다. `/private/tmp/projects-pause-runtime.log`의 `PAUSE_RUNTIME_SUCCESS`. 실제 튜토리얼 전체 동선의 종료 처리는 실행하지 않았다.
- 한국어·영어·일본어는 기존 번역 키와 기존 스타일을 사용한다. 세 언어 모두 실제 화면 캡처, 언어 왕복, 글리프·잘림 검증은 미실행이다. 한국어 완료본의 화면 회귀도 미실행이다.
- 실제 온라인 전투·상점 영상·앱 재실행 및 iOS 실기기 청음은 미실행이다. 위 격리 검사는 이를 대체하지 않는다.
- 작업 전 Main 씬과 SettingFrame 프리팹에 기존 변경이 있었으며 이를 유지했다. 열린 원본 Unity 씬은 외부 파일 수정 후 다시 열지 않았으므로 실제 확인 전에 열린 씬의 변경 사항을 보존하고 디스크 버전을 다시 불러와야 한다.

검증 시 파일 SHA-256: Main `1557916043db0eabffcb0ccc472ba502749e11b9f6b840f4cdc1452993acbd7a`, PauseSettingsBinder `c92e81e4628826aff274f4577a2f8c4158380f7aa45892e9fe0d3a8e51cda985`, PlayerAimController `8bc7858f530738390bfe53774b260ab1457321c57a01da4bb19515c3a7f3200f`, MainTutorialHost `4af1e30112c84ae1f6dee48656f3797a8c19541817d846856f554004e84e56ad`.
