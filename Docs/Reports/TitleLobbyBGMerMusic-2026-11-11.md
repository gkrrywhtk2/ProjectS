# 타이틀·로비 BGMer 음악 연결 — 2026-11-11

사용자가 지정한 곡을 각 화면에 연결했다.

| 화면 | 음원 | 카탈로그 ID | 원본 길이 |
| --- | --- | --- | --- |
| 타이틀 | [BGMer 243 — 不合理スクランブル](https://bgmer.net/music/243/) LONG | TitleMusic (25) | 10:35 |
| 로비 | [BGMer 398 — みんな旅人](https://bgmer.net/music/398/) LONG | LobbyMusic (20) | 10:52 |

BGMer 페이지에는 상업적 이용 허용 및 크레딧 선택으로 표시되어 있다. 243은 타이틀 문맥에만, 398은 로비 문맥에만 허용한다. StageMusicRouting이 화면 간 기존 0.5초 크로스페이드와 명시적 뱅크 사용권을 적용한다.

두 원본 MP3는 Assets/Sounds/BGMer에 보관한다. 임포트는 Streaming, Vorbis 75%, Preload Audio Data OFF, Load In Background ON, 48 kHz, 스테레오로 설정했다. 각 카탈로그 Gain은 0.4, Loop ON이다. 짧은 구간이 자주 반복되는 것을 피하기 위해 10분대 LONG 원본을 선택했다.

검증: 원본 파일을 afinfo로 확인해 각각 48 kHz 스테레오 MP3와 635.016초·651.744초 길이를 확인했다. 에셋 GUID, 런타임 설정의 뱅크 등록, Title/Lobby 문맥 분리, 라우팅 ID를 정적으로 확인했다. Unity 임포트·Play Mode 청음·iOS 실기기 믹스 검증은 수행하지 않았다.
