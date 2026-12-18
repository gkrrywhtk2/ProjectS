# 몬스터 풀 재사용 시 스폰당 약 1,786B 할당

2026-12-18 · V2–V6 적용 · Unity Editor 재측정 및 회귀 검증 완료

## 재현과 원인

Unity 6000.3.13f1, Apple M5, Metal 배치 모드에서 [V0 벤치마크](../Performance/EditorBaseline-2026-12-18/README.md#다시-측정하는-방법)를 실행했다. `Spawn`은 예열한 몬스터 100마리 중 매 프레임 10마리를 반환한 직후 다시 꺼낸다. 5회 동안 총 18만 회 스폰했다.

[MonsterFixture.Step](../../Assets/Editor/ShootShootBenchmark/MonsterFixture.cs) → [MonsterSpawner.Spawn](../../Assets/Scripts/Monster/MonsterSpawner.cs) → `ApplyMonsterLayer` / `ApplyMonsterData` → [MonsterRuntime.Initialize](../../Assets/Scripts/Monster/MonsterRuntime.cs) → 활성화 및 [BattleWaveProgress.RecordSpawn](../../Assets/Scripts/PlayerProgression/BattleWaveProgress.cs) 경로를 확인했다. V1의 큐 대여 이후에도 선택적 컴포넌트 조회, 자식 배열 생성, 상태이상 규칙 복사, 이벤트 구독과 화면 진입 대기가 반복됐다. [V1의 별도 진단 표본](../Performance/EditorSpawn-V2-V6-2026-12-18/V2/v1-diagnostic.csv)은 원인 후보를 찾는 데 사용했다.

## 수정 및 영향

V2에서 선택적 조회와 중복 탐색을 정리했다. V3에서는 각 인스턴스의 규칙 객체를, V4에서는 정적 사망 핸들러를 재사용했다. V5에서 화면 진입을 기다리는 동안만 판정을 실행하도록 변경했다. V6에서는 이름과 시각 효과 검색 버퍼를 재사용했다.

V1 대비 V6의 스폰당 관리 할당량은 1,786.16 → 0.12B, 반환을 포함한 루프는 프레임당 21,444.88 → 2,384.56B였다. 스폰 호출을 합산한 18,000프레임 중 21프레임에서 할당이 남았다. [비교 보고서와 버전별 원본](../Performance/EditorSpawn-V2-V6-2026-12-18/README.md)

## 회귀 검사와 한계

[최종 테스트](../Performance/EditorSpawn-V2-V6-2026-12-18/V6/tests.json)에서 PlayMode 18개 통과, EditMode 43개 통과 및 1개 실패를 확인했다. 실패한 `PauseButtonDoesNothingOutsidePause(Playing)`은 V0에서도 동일했다. 화면 진입·피격 가능 전환과 일시정지는 검증했지만 전환되는 정확한 프레임이 이전 코루틴과 일치하는지는 확인하지 않았다. 실기기, 메인 씬 장시간 전투와 최초 생성 비용은 측정하지 않았다.
