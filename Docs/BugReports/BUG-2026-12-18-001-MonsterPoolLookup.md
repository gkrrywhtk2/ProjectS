# 몬스터를 재사용할 때 순차 탐색 위치에 따라 스폰 시간이 늘어나는 현상

2026-12-18 · Unity Editor 격리 실험 · V1 적용 및 회귀 확인

## 재현

Unity 6000.3.13f1, macOS 26.6.2, Apple M5, Metal 배치 모드에서 [V0 실행 절차](../Performance/EditorBaseline-2026-12-18/README.md#다시-측정하는-방법)로 5회 측정했다. `Spawn`은 몬스터 프리팹 100개를 배치하고 매 프레임 순서대로 10개씩 비활성화 직후 재사용한다. 600프레임 예열 뒤 3,600프레임을 기록했다.

## 원인과 변경

[MonsterFixture.Step](../../Assets/Editor/ShootShootBenchmark/MonsterFixture.cs) → `Place` → `Spawn` → [MonsterSpawner.Spawn](../../Assets/Scripts/Monster/MonsterSpawner.cs) → `GetOrCreateMonsterInstance` 경로에서 V0는 매번 첫 번째 자식부터 비활성 오브젝트를 찾았다. 재사용할 오브젝트가 뒤에 있으면 더 많은 자식을 조회했다.

V1은 [Monster_Health.OnDisable](../../Assets/Scripts/Monster/Monster_Health.cs)에서 비활성화된 인스턴스를 소유 스포너의 큐에 반환한다. 대여 시 소유자와 반환 번호를 확인하고, 파괴됐거나 다른 부모로 이동했거나 다시 활성화된 항목은 건너뛴다. 부모가 꺼져 반환 알림이 누락될 수 있으면 큐 소진 시 재등록한다. 비활성 부모 아래에서 대여한 몬스터는 활성화될 때 화면 진입 판정 코루틴을 시작한다.

## 확인 결과

스폰 1회당 평균은 44.98µs에서 41.31µs로 8.2% 단축됐다. 앞 10마리와 뒤 10마리의 차이는 7.03µs에서 0.35µs로 줄었다. 비활성화와 재사용을 포함한 루프 평균은 3.1% 단축됐다. 스폰당 할당량은 약 1,786B로 유지됐다.

초기 구현은 115마리를 한 번에 반환한 첫 프레임에서 V0보다 4,224B를 더 할당했다. 일반 스테이지 45개의 웨이브별 최대 등장 수가 115마리인 점을 근거로 큐의 초기 용량을 128칸으로 지정했다. 최종 5회 모두 해당 프레임의 할당량이 V0와 같았다.

PlayMode의 풀링 테스트 8개가 통과했다. 기존 EditMode 40개 중 V0와 V1에서 같은 39개가 통과했다. 두 버전 모두 `ImmediateStageClearTests.PauseButtonDoesNothingOutsidePause(Playing)`에서 예상 상태인 Playing이 Clear로 바뀌었다. 이 테스트와 일시정지 동작은 변경하지 않았다.

[측정 표와 근거 데이터](../Performance/EditorV1-Queue-2026-12-18/README.md) · [풀링 테스트](../../Assets/Tests/PlayMode/Frames/MonsterSpawnerPoolPlayModeTests.cs)

이번 측정은 예열된 풀의 반복 재사용을 다룬다. 최초 생성 비용, 메인 씬 전체 전투, 모바일 실기기 성능과 프레임 끊김은 검증 범위에 포함되지 않는다.
