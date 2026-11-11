# 타이틀·로비 BGM 경쾌한 버전 — 2026-11-10

사용자 후속 요청에 따라 타이틀과 로비가 함께 사용하는 LobbyMusic(20)을 신나고 경쾌한 방향으로 새로 제작해 연결했다. 밝은 장조, 통통 튀는 피아노·마림바, 피치카토 현악과 가벼운 팝 드럼, 반복되는 명료한 멜로디를 생성 프롬프트에 지정했다. 128 BPM은 생성 지시이며 실제 템포를 별도로 측정하지 않았다.

- 새 음원: `Assets/Sounds/Generated/Music/LobbyUpbeat_120s_Loop.wav`
- 관리 위치: `Assets/Audio/Catalogs/LobbyMusic.asset`, LobbyMusic(20)
- 허용 상태: Title·Lobby. Gain 0.4, Pitch 1, Loop ON.
- 로딩: Streaming/Vorbis, Preload OFF, Background ON.

125초 생성 원본에 5초 원형 겹침을 적용해 정확히 120초 스테레오 루프로 만들었다. 비정상 표본·클리핑이 없고, 경계의 표본 점프가 일반 연속 표본 차이의 99백분위보다 작음을 확인했다. 파형 검사는 음악적 박자·화성 연결이나 원하는 분위기에 대한 직접 청음 평가를 대신하지 않는다.

카탈로그의 클립 참조와 표시명만 바꿨다. 기존 음량·음소거·화면 전환·리스너·재생 풀 코드는 그대로 사용한다. 이전 버전 음원도 보존했다. Unity에서 이미 Play 중이었다면 Play를 다시 시작하면 적용된다.

- [전체 음원](../../Assets/Sounds/Generated/Music/LobbyUpbeat_120s_Loop.wav)
- [루프 경계 청음용 20초](LobbyUpbeat-2026-11-10/loop-boundary.wav): 끝 10초 다음 시작 10초.
- [생성 프롬프트·기록](LobbyUpbeat-2026-11-10/generation.json)
- [파형·해시·연결 확인](LobbyUpbeat-2026-11-10/verification.json)

Unity 6000.3.13f1 복제 프로젝트에서 로비 곡의 120초 루프·Title/Lobby 허용 상태·Streaming·Preload OFF·뱅크 설정과 카탈로그 상주 음원 예산 검사 **2/2 통과**. [결과](LobbyUpbeat-2026-11-10/EditMode.xml). 교체한 WAV·메타·뱅크가 검사한 복제본과 같은지 확인했다. 이번 변경은 음원 참조 교체이므로 기존 런타임 전환 테스트는 재실행하지 않았다. 직접 청음 및 iOS 실기기 최종 믹스는 미검증이다.
