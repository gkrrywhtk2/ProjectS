# 수리검 SFX 제작·게임 연결

2026-11-09 / Unity 6000.3.13f1 / macOS Editor 검증

사용자 지시에 따라 **수리검 발사·명중 SFX를 Agent Audio로 생성하고 실제 게임에 연결했다.** Combat 뱅크의 `ShurikenCast`(60), `ShurikenHit`(61)를 사용한다. 두 ID에 각각 두 클립을 배정했다. 기존 ID 값, 공통 UI·보상·경고음, Normal·Epic 상자의 원본 개봉 영상 오디오는 유지했다.

**Edit Mode 14/14, Play Mode 61/61 통과**다. 실제 생성 PCM 로딩과 변형 교대 재생까지 확인했다. 이 환경에서는 직접 청취를 수행할 수 없어 음색 적합성·최종 믹스 승인을 기술 검사와 구분한다. 전체 온라인 스테이지·iOS 청음·기기 성능은 미검증이다.

## 제작 결과

Agent Audio의 설치된 STDIO MCP에 직접 연결해 `audio_status`로 MLX 준비 상태를 확인하고 `generate_audio`를 한 번에 하나씩 호출했다. Stable Audio 3 Medium을 사용했으며 다른 생성 서비스나 합성 비프음으로 대체하지 않았다. 모델·실행 코드 리비전과 각 프롬프트, 원본 WAV 경로·SHA-256·생성 시간은 [생성 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/generation.json)에 보관한다.

원본은 각 3초다. 가벼운 강철 수리검의 짧고 건조한 바람·금속 스침과, 작고 둔탁한 명중 질감을 프롬프트로 요청했다. 생성 파일에서 측정한 주요 사건을 추출했다. 두 번째 발사 원본은 여러 구간에 에너지가 있어 그중 한 구간만 사용한다. 프롬프트만으로 정확한 시간에 단 한 번의 사건이 생성된다고 가정하지 않았다.

| 파일 | 최종 길이 | 역할 | 카탈로그 Gain |
| --- | ---: | --- | ---: |
| Shuriken_Cast_01.wav | 0.099초 | 짧은 발사 변형 1 | 0.32 |
| Shuriken_Cast_02.wav | 0.253초 | 짧은 발사 변형 2 | 0.32 |
| Shuriken_Hit_01.wav | 0.087초 | 명중 변형 1 | 0.24 |
| Shuriken_Hit_02.wav | 0.109초 | 명중 변형 2 | 0.24 |

최종 파일 위치는 `/Users/kimseungki/Unity/ProjectS/Assets/Sounds/Generated/Shuriken`이다. 원본 스테레오를 모노로 합치고 DC 제거, 90Hz 하이패스·9kHz 로우패스의 완만한 주파수 정리, 시작 1ms·끝 8ms 페이드와 오프라인 게인 조정을 적용했다. 원본 피치를 가공하지 않았다. 최종 4개는 모두 **44.1kHz·모노·PCM16**, 피크 약 −4dBFS, 풀 스케일 표본 0개이며 무음·비유한 표본은 없다. 원본의 부동소수점 읽기와 처리 배열의 유한성도 검사했다. 세부 추출 구간·측정값·처리 설정·해시는 [음원 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/audio-manifest.json)에 있다.

WAV 합계는 48,432바이트다. 샘플을 float32로 환산한 합계는 96,512바이트(약 94.25KiB)이며, 실제 Unity/iOS 전체 메모리 프로파일 값은 아니다. 최종 클립만 런타임 뱅크에서 참조하고 원본 생성 파일과 모델은 게임 에셋에 포함하지 않았다.

[미리 듣기](/Users/kimseungki/Unity/ProjectS/Docs/AudioPreviews/2026-11-09-shuriken/shuriken-preview.wav)는 발사 1·2 → 명중 1·2 → 12회 반복 예시 순서다. 카탈로그 게인을 적용한 오프라인 조합이며 **실제 게임 녹음이 아니다.** 반복 예시는 0.38초 간격의 발사와 그 0.12초 뒤 명중을 가정한다. 실제 변형 피치·재생 제한·게임 이펙트와의 동기화 결과를 녹음한 자료로 해석하지 않는다. [미리 듣기 순서](/Users/kimseungki/Unity/ProjectS/Docs/AudioPreviews/2026-11-09-shuriken/manifest.json).

## 실제 게임 연결

- `ShurikenRuntimeManager.Fire`에서 하나 이상의 투사체가 생성된 경우에만 **발사 묶음당 한 번** 보고한다. 발사 수 증가·풀 재사용·투사체 활성화 횟수만큼 소리를 추가하지 않는다. 비행 루프·빗나감 종료음은 사용하지 않는다.
- `Monster_Health.ApplyDamage`의 **실제로 적용된 양수 피해** 분기에서 스킬 ID 0만 명중음으로 보고한다. 일반 몬스터의 처치 타격은 사망·풀 반환 전에 보고하며, HP가 감소하지 않는 점수형 보스도 별도 양수 피해 분기에서 보고한다. 피해 0·피해 불가·이미 죽은 대상·다른 스킬은 수리검 명중음을 요청하지 않는다. 기존의 수리검 저항 특성이 최소 1 피해를 적용하면 이는 양수 피해이므로 명중 대상이다.
- `SkillAudioFeedback`은 스킬 ID를 공통 재생기의 의미별 ID로 연결한다. 피해 수치·처치·보상·저장 계산은 변경하지 않는다. 타격 위치마다 AudioSource나 컴포넌트를 생성하거나 몬스터를 전체 순회하지 않는다.
- 요청은 기존 `ReportImpact`의 프레임 집계와 재생 정책을 따른다. Cast/Impact 계열별 같은 프레임 요청을 합치며 생략된 요청은 나중에 재생하지 않는다.

| 정책 | ShurikenCast | ShurikenHit |
| --- | --- | --- |
| 뱅크·그룹·허용 문맥 | Combat / Combat / Playing | Combat / Combat / Playing |
| 계열 | Cast | Impact |
| 최소 실제 시간 간격 | 0.12초 | 0.10초 |
| 계열 포함 동시 수 상한 | 2 | 3 |
| 우선순위(작을수록 우선) | 160 | 176 |
| 피치 범위 | 0.98~1.02 | 0.97~1.03 |
| 반복 | OFF | OFF |

직전 클립 회피 선택은 공통 재생기의 기존 기능을 사용한다. Combat 8개·서비스 전체 16개 AudioSource, Combat 초당 시작 16회·순간/프레임당 최대 3회 예산은 그대로다. 일시정지·입장·결과·로비·광고/앱 중단·음소거·세션 교체의 공통 정책을 유지한다. 전투음은 기존 Combat 뱅크의 문맥 로딩을 사용한다. 임포트는 PCM·Decompress On Load·Load In Background ON·Preload Audio Data OFF다.

Main에 배치된 수리검 관리자의 스킬 ID 0, 투사체 프리팹·풀·발사 위치·플레이어 스탯 참조를 확인했다. 씬이나 프리팹의 재배치 없이 기존 소유자에서 호출한다.

## 관리·음원 교체

**Tools > ProjectS > Audio > Open Manager**에서 Combat → `ShurikenCast` 또는 `ShurikenHit`를 선택한다. Clips 두 변형과 Gain을 교체·조정하고 저장한 뒤 Play를 다시 시작한다. 새 WAV를 `Assets/Sounds` 아래에 넣으면 라이브러리에 자동 반영된다.

**Create Missing Shuriken SFX**는 빠진 ID만 추가한다. 기존 ID의 클립·게인·피치·재생 정책은 덮어쓰지 않는다. 이 보존 동작도 Edit Mode에서 검사했다. Editor의 원본 청음은 게임 게인을 적용하지 않으므로 게임 정책 재생과 구분한다. 상세 절차는 [오디오 가이드](/Users/kimseungki/Unity/ProjectS/Docs/AudioGuide.md)를 따른다.

## 검증·보존 범위

원본 작업 중 파일과 미저장 씬을 보호하기 위해 APFS 복제 프로젝트에서 Unity를 실행했다. 임시 계정 경로와 기존 backend 우회 플래그를 사용하고 원본 Main을 저장하거나 테스트 씬으로 전환하지 않았다. 검증된 Combat 카탈로그와 새 에셋의 임포트 설정만 원본으로 복사하고, 게임 코드·테스트·에셋의 바이트가 검증본과 일치함을 확인했다.

- **Edit Mode 14/14:** 실제 4개 클립의 채널·길이·임포트·정의 검증, 재설치 시 사용자 클립·게인·정책 보존, 기존 공통 UI·경고·프리팹 회귀. [결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/EditModeTests.xml)
- **Play Mode 61/61:** 실제 생성 PCM의 뱅크 로딩과 발사 변형 교대, 5발 묶음당 요청 1회·풀 재사용, 실제 관통 투사체의 3회 명중 집계, 30회 실제 피해의 재생 1회, 피해 0·무적·죽은 대상·다른 스킬 무음, 점수형 보스·처치 타격, Playing 외 상태·음소거·세션 교체, 실제 PlayerLoop 재생. 기존 공통 오디오·UI·경고·보상·상자 영상 경로 회귀를 포함한다. [결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/PlayModeTests.xml)
- 워밍업 후 **발사·명중 보고 + 기존 Tick 1,000회**의 해당 스레드 관리 메모리 할당은 0바이트다. 투사체 생성·피해 처리·시각 효과·전체 프레임 비용이나 iOS FPS 개선율을 측정한 결과는 아니다. [측정 범위와 값](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/shuriken-reporting-allocation.txt)

보존 확인과 최종 소스·에셋 해시는 [검증 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/ShurikenAudio-2026-11-09/verification.json)에 남겼다. 직접 청취에 따른 품질, 전체 스테이지 플레이, BGM과의 최종 믹스, iOS 압축·지연·성능은 별도 확인이 필요하다. 다른 스킬과 공통 몬스터·박스 타격/파괴음은 이번에 제작·연결하지 않았다.
