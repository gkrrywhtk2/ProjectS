# 속삭이는 숲 — 120초 루프 BGM

2026-11-09. 1번 스테이지 ‘속삭이는 숲’을 위한 연주곡을 Agent Audio / Stable Audio 3 Medium / MLX로 생성했다. 목관·하프·피치카토, 가벼운 프레임 드럼, 잎사귀와 바람의 질감을 요청했다. 96 BPM·4/4, 안정적인 화성과 단순 반복 모티프, 보컬·웅장한 드럼·극적인 피날레 없이 전투 SFX를 위한 공간을 남기는 것이 프롬프트상의 목표다. 실제 악기·템포·음악적 적합성을 청취로 확인한 결과는 아니다.

125초 원본을 한 번 생성하고 5초 원형 겹침 편집으로 정확히 120초를 만들었다. source[5:125]를 사용하며 마지막 5초는 source[120:125]에서 source[0:5]로 선형 전환한다. 다음 반복은 source[5]에서 이어져 샘플 경계가 인접한 원본 샘플로 연결된다. 단순한 시작·끝 페이드아웃 반복이 아니다. 실제 박자·화성의 연속성은 청음 확인이 필요하다.

결과: 120.000초 / 44,100Hz / 스테레오 / PCM16. 피크 −3.00dBFS, RMS −21.25dBFS, 풀 스케일·비유한 표본 0개다. 실제 저장된 WAV의 마지막→첫 샘플 차이는 L 0.0000916, R 0.0003967이며 일반 연속 샘플 변화량의 99백분위보다 작다. 이는 샘플 경계 검사이며 음악적 무봉제 반복을 청음 승인한 결과는 아니다.

[전체 2분 WAV](/Users/kimseungki/Unity/ProjectS/Assets/Sounds/Generated/Music/WhisperingForest_120s_Loop.wav)

[루프 경계 20초 미리 듣기](/Users/kimseungki/Unity/ProjectS/Docs/Reports/WhisperingForestBGM-2026-11-09/loop-boundary-preview.wav): 끝 10초 → 시작 10초, 가운데 10초 지점이 실제 반복 경계다.

[프롬프트·모델·원본 기록](WhisperingForestBGM-2026-11-09/generation.json), [원본 해시·최종 해시·측정값](WhisperingForestBGM-2026-11-09/verification.json).

원본과 최종 WAV를 보존했다. Unity 임포트는 Streaming / Vorbis quality 0.75 / Preload OFF / Load In Background ON을 지정했다. 실제 게임에서는 재생 소유자의 Loop를 켜서 사용해야 한다. 이번 작업은 음원 제작이며 런타임 카탈로그·스테이지 음악 전환 코드는 추가하지 않았다. 게임 연결, Unity 압축 후 반복 경계, iOS 재생·믹스와 최종 청음은 미검증이다.
