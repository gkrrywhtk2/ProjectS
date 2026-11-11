# Agent Audio 설치·사용 보고서

작성일: 2026-11-09 / 대상: ProjectS 개발용 Mac, Codex

Agent Audio를 Unity 프로젝트 밖의 전용 Python 환경에 설치하고 Codex MCP와 `audio-production` 스킬을 등록했다. **실제 MCP를 통한 3초 WAV 생성까지 성공했다.** 생성기는 **Stable Audio 3 Medium + MLX**를 사용한다. 게임에는 완성한 WAV만 가져오는 방식이다.

설치 검증 결과와 실제 테스트 음원 정보는 아래 검증 절에 기록했다. 이번 작업은 개발 도구 설치와 사용 문서 작성이다. 중지한 스킬 SFX 제작, 보류한 몬스터·박스 타격/파괴음, 로비·테마 BGM의 제작·게임 연결은 진행하지 않았다.

## 설치 위치와 버전

| 구성 | 설치 정보 |
| --- | --- |
| Agent Audio | 0.1.0, 커밋 `5da25480d5699250bbe4519d732b794790a4b0b5` |
| 앱 소스 | `/Users/kimseungki/.local/share/agent-audio` |
| MCP 실행 Python | `/Users/kimseungki/.local/share/agent-audio/.venv/bin/python` |
| Python | 3.12.16, 시스템 Python과 분리 |
| uv / uvx | 0.13.7, `/Users/kimseungki/.local/bin` |
| Codex 설정 | `/Users/kimseungki/.codex/config.toml`의 `mcp_servers.agent-audio` |
| 사용 스킬 | `/Users/kimseungki/.agents/skills/audio-production/SKILL.md` |
| 모델·런타임·캐시 | `/Users/kimseungki/.agent-audio` |
| Stable Audio 실행 코드 | `/Users/kimseungki/.agent-audio/runtime/stable-audio-3` |
| 실행 코드 커밋 | `779434a908193105335fd8d833418603625b2859` |
| 모델 저장소 | `stabilityai/stable-audio-3-optimized` |
| 모델 리비전 | `da6edc54ddba10bfd79a077102ded687f80e882b` |
| 기본 생성 폴더 | `/Users/kimseungki/.agent-audio/output` |
| 실패·시간 초과 로그 | `/Users/kimseungki/.agent-audio/logs` — 성공한 생성의 임시 로그는 삭제됨 |
| 설치·MCP 검증 기록 | `/Users/kimseungki/.agent-audio/tests` |

모델 4개는 `/Users/kimseungki/.agent-audio/runtime/stable-audio-3/optimized/mlx/models/mlx` 아래에 있다. `dit_medium_f16.npz`, `same_l_decoder_f32.npz`, `same_l_encoder_f32.npz`, `t5gemma_f16.npz`를 사용한다. 합계 **6,883,369,494바이트, 약 6.41GiB**다. 이번 설치에서 캐시와 모델 경로는 같은 실제 파일을 하드 링크로 공유함을 확인했다. 두 폴더의 논리 용량을 단순 합산하지 않는다. 모델·Python 환경을 `Assets`, Git, iOS 빌드에 포함하지 않는다.

설치 시 기존 Codex 설정을 비공개 백업한 뒤 `agent-audio` 항목만 추가했다. 백업은 `/Users/kimseungki/.codex/config.toml.agent-audio-20261109-201027.bak`이다. 다른 MCP 설정과 Claude 설정은 보존했다. 전역 Python 패키지와 셸 시작 파일은 수정하지 않았다. uv는 절대 경로로 실행할 수 있다.

공식 소스와 설치 절차: [Agent Audio 저장소](https://github.com/AIEGOBOT/agent-audio), [설치 지침](https://github.com/AIEGOBOT/agent-audio/blob/5da25480d5699250bbe4519d732b794790a4b0b5/INSTALL_AGENT.md). Codex 등록은 [공식 MCP 설정 문서](https://learn.chatgpt.com/docs/extend/mcp?surface=cli)와 [스킬 문서](https://learn.chatgpt.com/docs/build-skills)의 사용자 설정 방식을 따른다.

## Codex에서 사용하기

새 턴에서 다음처럼 요청한다. 도구가 보이지 않으면 Codex의 새 세션에서 확인하고, 계속 보이지 않을 때 앱을 다시 실행한다. 새 세션의 자동 스킬 선택은 설치 검증과 별개의 확인 항목이다.

> Agent Audio로 금속이 짧게 부딪히는 효과음 한 개를 3초 길이로 만들어줘. 가까이서 들리는 건조한 타격음으로, 음악과 목소리는 제외해줘. 먼저 프로젝트 밖에 저장하고 미리 듣기만 제공해줘.

기존 음원을 먼저 살펴 적합한 파일이 있으면 재사용한다. 효과음 설명에는 **재질·동작·무게·질감·공간·잔향 길이**를 넣으면 방향을 전달하기 쉽다. 예를 들어 “금속 충돌음”보다 “가벼운 철판이 한 번 부딪히며 날카로운 시작음 뒤에 짧은 금속 잔향이 남는 소리”처럼 요청한다. 모델 카드의 언어는 영어이므로 실제 생성 프롬프트는 구체적인 영어 문장으로 정리하는 것을 시작점으로 삼는다. 한국어와 영어의 품질 비교는 수행하지 않았다. [모델 카드](https://huggingface.co/stabilityai/stable-audio-3-optimized)

로비 BGM을 요청할 때의 예시다. 이 예시의 생성과 루프 검증은 이번 설치 테스트에 포함하지 않았다.

> Agent Audio로 밝고 차분한 판타지 로비용 연주곡 초안을 30초로 만들어줘. 부드러운 피치카토와 따뜻한 건반, 약 90 BPM, 보컬과 과한 드럼은 제외해줘. 루프 후보로 저장하되 게임 연결 전에 끝과 시작이 자연스러운지 확인해줘.

“루프 가능”이라는 프롬프트만으로 실제 무봉제 반복이 보장되지는 않는다. 반복 경계 편집·페이드·길이 정리는 생성 이후 작업이다.

## 제공 도구와 제한

| 도구·인자 | 사용법 |
| --- | --- |
| `audio_status()` | 선택된 백엔드, 모델 파일, 준비 상태 확인. 파일 준비 완료만으로 실제 생성 성공이 입증되지는 않음 |
| `generate_audio(prompt, seconds, output_path)` | 텍스트에서 WAV 생성. 새 출력 파일명 사용 |
| `prompt` | 비어 있지 않은 구체적인 소리 설명 |
| `seconds` | 기본 10초, 최대 380초. 짧은 효과음은 약 3초부터 시작. 최대 길이는 이 Mac의 장시간 생성 통과를 뜻하지 않음 |
| `output_path` | 절대 경로의 새 `.wav` 파일. 생략하면 기본 생성 폴더에 고유 이름으로 저장 |
| `negative_prompt` | 현재 비어 있지 않은 값은 거부됨. “no music, no voice” 등은 `prompt` 본문에 작성 |

MCP 호출 예시:

```json
{
  "prompt": "A light steel plate struck once, sharp transient, dry close perspective, short metallic decay, no music, no voice.",
  "seconds": 3.0,
  "output_path": "/Users/kimseungki/.agent-audio/output/metal-impact-review-01.wav"
}
```

한 데이터 폴더에서는 **한 번에 한 개만 생성**한다. 동시 요청은 대기열에 쌓이지 않고 오류가 난다. 기존 파일이나 심볼릭 링크를 덮어쓰지 않으므로 다시 생성할 때는 `-02.wav` 같은 새 이름을 쓴다. MCP에는 시드·모델 선택·오디오 편집·인페인팅·이어 만들기·믹싱·루프 조립 기능이 노출되지 않는다. Small-SFX 모델은 이 MCP에서 선택하는 옵션이 아니다. [설치한 스킬의 실제 지원 범위](https://github.com/AIEGOBOT/agent-audio/blob/5da25480d5699250bbe4519d732b794790a4b0b5/skills/audio-production/SKILL.md)

모델 설치 이후 생성은 로컬에서 실행하며 Hugging Face를 오프라인 모드로 호출한다. 생성마다 별도의 오디오 서비스 API 키를 요구하는 구조는 아니다. Codex 이용 요금과 모델 라이선스 조건은 별개다. 생성 프로세스 제한은 540초, Codex의 해당 MCP 도구 제한은 600초다.

## 터미널에서 확인하기

전용 환경을 활성화하거나 PATH를 바꾸지 않아도 된다. 상태 확인:

```bash
AGENT_AUDIO_HOME=/Users/kimseungki/.agent-audio \
  /Users/kimseungki/.local/share/agent-audio/.venv/bin/agent-audio doctor
```

새 테스트 파일 생성 예시다. 이미 존재하는 파일명으로 재실행하면 오류가 나므로 출력 이름을 바꾼다.

```bash
AGENT_AUDIO_HOME=/Users/kimseungki/.agent-audio \
  /Users/kimseungki/.local/share/agent-audio/.venv/bin/agent-audio generate \
  'A light steel plate struck once, dry close sound, short decay, no music, no voice.' \
  --seconds 3 \
  --out /Users/kimseungki/.agent-audio/output/metal-impact-terminal-01.wav
```

실제 Codex 등록값으로 MCP 연결을 재검사하려면 다음 명령을 쓴다. 기본은 상태 확인만 수행한다. `--generate`를 붙이면 설치 확인용 3초 WAV 한 개를 추가로 생성하고 결과 JSON을 사용자 데이터 폴더에 저장한다.

```bash
/Users/kimseungki/.local/share/agent-audio/.venv/bin/python \
  /Users/kimseungki/Unity/ProjectS/Docs/Reports/AgentAudioInstallation-2026-11-09/verify_agent_audio.py
```

## ProjectS 음원 관리에 가져오기

1. 우선 `/Users/kimseungki/.agent-audio/output`에 생성하고 미리 듣기와 길이·음량을 확인한다. 설치 테스트 음원을 자동으로 게임에 배정하지 않는다.
2. 채택한 WAV만 `/Users/kimseungki/Unity/ProjectS/Assets/Sounds/Generated` 아래 용도별 폴더로 복사한다. 필요하면 실제 타격 순간을 기준으로 앞뒤 무음을 정리하고 BGM의 반복 경계를 편집한다.
3. Unity 임포트 후 **Tools > ProjectS > Audio > Open Manager**의 음원 라이브러리에 자동 반영된다. 파일을 추가할 때마다 Editor 코드를 바꿀 필요가 없다.
4. 기존 용도는 해당 뱅크·ID를 선택하고 **선택 항목의 첫 클립 교체**로 바꾼다. 여러 변형은 카탈로그의 Clips 목록에서 배정한다. 자동 라이브러리 반영이 게임 이벤트 자동 배정을 뜻하지는 않는다.
5. 짧은 SFX에는 해당 클립의 짧은 SFX 임포트 기능을 사용하고 iOS override를 확인한다. BGM에는 이 프리셋을 적용하지 않는다. 음악은 Music 그룹·Loop·실제 반복 경계·플랫폼 압축/로딩 설정을 별도로 검토한다.
6. 저장·검증 후 Play를 다시 시작해 게인, 음소거, 문맥, 중복 방지, 쿨다운과 풀 상한을 확인한다. 새 게임 이벤트의 ID·호출 추가는 후속 구현 범위다.

현재 공통 재생기·16개 AudioSource 풀·뱅크 구조를 계속 사용한다. Agent Audio 서버나 모델을 게임 실행 중 호출하지 않으므로 생성 비용이 전투 프레임에 추가되지 않는다. 실제 생성 음원의 iOS 메모리·압축 품질·재생 지연 검증은 별도로 필요하다. 상세 관리 절차: [기존 공통 오디오 가이드](/Users/kimseungki/Unity/ProjectS/Docs/AudioGuide.md).

## 라이선스와 관리

Agent Audio 코드의 MIT 라이선스와 모델 이용 조건은 별개다. 설치 모델에는 Stable Audio Community 조건과 T5Gemma의 Gemma 약관이 적용된다. Stability AI는 연 매출 미화 100만 달러 기준의 Community/Enterprise 구분을 안내한다. 상용 프로젝트의 실제 적용 조건은 개인·조직 기준을 포함해 원문에서 확인해야 한다. 이번 설치는 공개 다운로드를 사용했으며 약관 동의 버튼 조작이나 계정 가입을 수행하지 않았다. [공식 모델 카드](https://huggingface.co/stabilityai/stable-audio-3-optimized), [Stability AI 라이선스](https://stability.ai/license), [Gemma 약관](https://ai.google.dev/gemma/terms)

앱 소스와 실행 코드, 모델 리비전을 고정했다. 다만 Stable Audio MLX의 requirements는 완전한 lock 파일이 아니므로 같은 소스 커밋을 나중에 새로 설치해도 의존성 버전이 달라질 수 있다. 이번 설치의 실제 패키지 버전은 [환경 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/AgentAudioInstallation-2026-11-09/environment-manifest.json)에 남겼다. MLX 설치기 자체에는 독립된 SHA-256 허용 목록이 없다. 따라서 이번 작업에서는 별도로 고정 리비전의 공식 Hugging Face LFS 메타데이터를 조회하고, 모델 4개의 실제 SHA-256과 크기가 모두 일치함을 검증했다. 이는 별도의 서명 검증은 아니다. [해시 대조 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/AgentAudioInstallation-2026-11-09/model-checksums.json)

업데이트는 현재 실행 폴더에서 무조건 `git pull`하기보다 새 버전을 별도 경로에 설치·검증한 뒤 MCP 실행 경로와 설치 스킬을 함께 전환하는 방식으로 관리한다. 기존 결과 WAV는 보존한다. 제거할 때도 Codex의 해당 MCP 항목과 해당 스킬만 먼저 해제하고, 모델·캐시·출력은 보존 필요 여부를 확인한 뒤 정리한다. 전체 Codex 설정을 옛 백업으로 덮으면 이후 추가한 설정이 사라질 수 있으므로 백업은 차이 검토용으로 사용한다.

## 문제 해결

| 증상 | 확인·대응 |
| --- | --- |
| 도구가 안 보임 | 다음 턴/새 세션에서 `audio_status` 요청. Codex 등록 이름은 `agent-audio`. 필요하면 앱 재실행 |
| `runtime_ready: false` | doctor와 모델 4개 경로 확인. 임의로 다른 백엔드로 바꾸지 말고 누락·충돌 원인 확인 |
| 모델 접근 401/403 | 사용자가 공식 사이트에서 인증·필요 약관 처리를 완료. 에이전트가 대신 동의하지 않음 |
| generation lock 오류 | 앞선 생성 종료를 기다림. 실행 중인 프로세스를 확인하기 전에 잠금 파일을 삭제하지 않음 |
| Output already exists | 새 파일명으로 재시도. 기존 WAV 덮어쓰기 금지 |
| negative prompt 오류 | 해당 인자를 생략하고 본문에 원하는 특성과 제외 요소 작성 |
| 생성 시간 초과·메모리 부담 | 로그에서 원인 확인. 긴 BGM 대신 짧은 초안으로 범위 축소. 반복 실패 시 무작정 재시도하지 않음 |
| Runtime revision differs | 고정 실행 코드가 바뀌었는지 확인. 기존 폴더를 강제로 초기화하지 않음 |
| Unity에서 교체가 반영 안 됨 | 라이브러리 임포트, ID의 클립 배정, 뱅크 저장 후 Play 재시작 확인 |

## 이번 설치 검증

검증 환경은 **Apple M5, 메모리 32GiB, macOS 26.6.2, arm64**다. Agent Audio 0.1.0, Python 3.12.16, MLX 0.32.4를 사용했다. 초기 Xet 전송의 진행 표시가 오랫동안 갱신되지 않아 해당 다운로드를 종료했다. 첫 모델은 이미 완료되어 보존했고, 공식 HTTP 전송으로 나머지를 설치했다. 재시도 종료 코드는 0이며 공개 모델 접근에 로그인이나 동의 화면 처리가 요구되지 않았다. 설치 로그는 사용자 데이터 폴더에 보관한다.

| 확인 항목 | 결과 |
| --- | --- |
| Codex 등록값 조회 | `agent-audio` 활성, STDIO, 전용 Python, 도구 제한 600초 |
| 설치 스킬 복사본 | 고정 커밋 원본과 두 파일의 해시 일치 |
| 실행 코드 | 공식 origin·고정 HEAD 확인, 추적 파일 변경 없음 |
| 모델 파일 | 4/4개 공식 LFS SHA-256·크기 일치, 캐시와 하드 링크 공유 |
| MCP 초기화·도구 조회 | 성공. `audio_status`, `generate_audio` 확인 |
| MCP 상태 | `selected_backend: mlx`, `runtime_ready: true` |
| 실제 생성 | MCP `generate_audio` 1회 성공, 요청 후 WAV 수신 약 **9.23초** |
| WAV | **3.000초, 44,100Hz, 스테레오, PCM16, 529,244바이트** |
| 표본 검사 | RMS −18.68dBFS, 피크 −2.96dBFS, 무음 아님, 풀 스케일 표본 0개 |
| 정적 검사 | 재검증 스크립트의 Ruff E4/E7/E9/F/I 검사 통과 |

PCM16은 정수 형식이므로 기록된 비유한 표본 0개는 출력 형식의 검사다. 추론 내부의 부동소수점 텐서를 계측한 결과는 아니다. 생성 시간은 모델 파일 해시 검사 직후의 단 한 번의 측정이며, OS 파일 캐시 상태를 통제한 냉시작·반복 실행 평균이나 장시간 BGM 성능을 뜻하지 않는다.

테스트 프롬프트: `A clean cinematic metallic impact, isolated one-shot, no music, no voice.`

테스트 WAV: [설치 확인용 3초 효과음](/Users/kimseungki/.agent-audio/output/installation-smoke-20261109T112226Z-0e548a6a.wav). 게임 에셋으로 채택하거나 연결한 파일은 아니다. [MCP 응답과 실제 WAV 검사 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/AgentAudioInstallation-2026-11-09/verification.json), [재검증 스크립트](/Users/kimseungki/Unity/ProjectS/Docs/Reports/AgentAudioInstallation-2026-11-09/verify_agent_audio.py).

`audio_status`의 readiness는 계속 `files_and_headers`, `generation: not_checked`로 표시된다. 이 도구가 추론 이력을 저장하지 않기 때문이다. 실제 생성 성공과 별도 해시 검증은 위 증거 파일로 구분해 확인한다.

직접 청취에 따른 음색·프롬프트 적합성, 새 Codex 세션에서의 자동 스킬 선택, 장시간 BGM·무봉제 루프, 게임 연결·iOS 성능은 이번에 검증하지 않았다. 새 턴에서 스킬을 사용할 수 있으며 MCP가 나타나지 않으면 새 세션 또는 앱 재실행 후 확인한다.
