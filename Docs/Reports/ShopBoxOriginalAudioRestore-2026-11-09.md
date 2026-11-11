# Normal·Epic 상자 개봉음 복구

2026-11-09 사용자 후속 요청: Normal·Epic 상자는 이전 개봉음을 선호한다.

Main에 기존 배정된 영상은 Normal `Assets/OriginMp4/normalfull.mp4`, Epic `Assets/OriginMp4/epicfull.mp4`다. 두 영상 모두 원래 AAC 48kHz 스테레오 오디오 트랙을 포함한다. 공통 사운드 연결 때 적용했던 VideoAudioOutputMode.None을 Direct로 되돌리고, 첫 프레임에서 추가로 요청하던 RewardCrateOpen은 제거했다. 영상과 소리는 기존 VideoPlayer에서 함께 진행하며 영상 원본·GUID·씬 배정은 변경하지 않았다. 이후 보상 카드의 묶음 수령음은 유지한다.

원래 영상 소리에도 공통 SFX 음량·음소거, 광고/앱 중단, 현재 연출 ticket의 세션 유효성을 적용한다. 재생 시작 전에 설정을 반영하고, 개봉 연출 중에는 기존 LateUpdate에서 상태 값만 확인한다. 실제 영상 볼륨·음소거 변경은 값이 바뀔 때만 수행한다. 씬 검색이나 별도 AudioSource·코루틴·배열 생성은 추가하지 않았다. 기존 스킵·완료·Disable 시 Pause/Stop 경로를 유지한다. 영상의 Direct 오디오는 공통 AudioSource 16개 풀과 구분되는 기존 재생 경로다.

Unity 6000.3.13f1 / macOS 임시 복제 프로젝트에서 **Play Mode 39/39 통과**했다. 추가 검사는 두 영상의 원래 오디오 출력, SFX/BGM 설정 분리, SFX 음소거, 중단 후 복귀, 이전 세션의 영상 음소거, 별도 AudioSource 미생성, Normal·Epic 첫 프레임에서 공통 개봉음이 중복 요청되지 않는지를 확인한다. 기존 UI·보상·전투 오디오 회귀도 함께 통과했다. [테스트 결과](ShopBoxOriginalAudioRestore-2026-11-09/PlayModeTests.xml), [검증 소스 및 원본 해시](ShopBoxOriginalAudioRestore-2026-11-09/verification.json).

원본 Main 씬과 두 영상의 SHA-256이 작업 전과 동일한지 확인했다. 원본 편집기 씬은 저장하거나 테스트 씬으로 전환하지 않았다. 실제 구매·광고 거래와 스피커/iOS 실기기 청음·프로파일링은 수행하지 않았다.
