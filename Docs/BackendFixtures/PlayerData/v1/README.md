# PlayerData fixture v1

`samples/`는 2026-09-26에 `Docs/`의 런타임 저장 JSON 8개를 그대로 복제한 불변 회귀 fixture다. 에디터 플레이 중 원본 `Docs/*.json`이 바뀌어도 이 fixture는 자동으로 바뀌지 않는다.

`defaults/`는 새 게스트 플레이어가 가질 최소 초기 상태다. 배열 크기 같은 런타임 초기화 규칙은 테스트에서 DTO 기본 생성값도 함께 검증한다.

`manifest.json`의 SHA-256은 sample 파일의 스냅샷 무결성 확인용이다. 게임 규칙을 의도적으로 바꿔 fixture를 갱신할 때는 다음을 한 변경으로 처리한다.

1. 관련 명령 계약과 테스트 기대값을 먼저 수정한다.
2. 새 샘플을 `samples/`로 복사하고 manifest 해시를 갱신한다.
3. backend content export의 contentVersion 변경을 리뷰한다.
4. 왜 기존 계정 데이터를 마이그레이션해야 하는지 PR 설명에 기록한다.
