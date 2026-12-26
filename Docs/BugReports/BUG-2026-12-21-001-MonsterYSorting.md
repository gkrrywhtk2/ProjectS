# 하강 중 순위가 유지되는 몬스터 목록의 반복 정렬

2026-12-21 · Unity Editor 수정 전후 측정 및 표시 순서 검증 완료

## 재현과 원인

Unity 6000.3.13f1, macOS 26.6.2, Apple M5에서 [정렬 벤치마크](../../Assets/Tests/Editor/MonsterDepthBenchmarkTests.cs)를 실행했다. 흔한 알, 달팽이 알, 워터 알, 엔젤 에그를 25마리씩 배치하고 세 가지 기본 속도로 하강시켰다. 일반 하강 측정 2,520회 중 1,924회는 직전 순위가 유지됐다.

기존 [MonsterSortingOrderManager](../../Assets/Scripts/Monster/MonsterSortingOrderManager.cs)의 `LateUpdate()` → `SortAndApply()`는 대상이 있으면 [개체별 화면 높이](../../Assets/Scripts/Monster/MonsterSortingOrder.cs)를 구한 뒤 매번 `List.Sort()`와 전체 순번 계산을 실행했다. 같은 값의 렌더러 쓰기는 이미 생략하고 있었다.

## 수정과 회귀 결과

공통 직교 카메라의 Y 변환 계수를 공유하고 인접 순위가 뒤집힌 부분만 복구했다. 대규모 역전에는 전체 정렬을 사용한다. 200마리 테스트 도중 발견한 근접 좌표의 반올림 오차는 Unity 좌표 변환으로 재비교해 수정했다.

일반 하강 100마리에서 매니저 1회 실행 시간은 29.87 → 13.29µs였다. 전체 정렬은 0회, 순번 계산은 596회였다. 최종 Edit Mode 18개, Play Mode 2개가 통과했다. 실제 PlayerLoop에서 120프레임 동안 12,000건의 본체 순번과 별도 테스트의 풀 재사용·이펙트 추적을 확인했다.

[측정 방법과 원본 기록](../Performance/MonsterYSorting-2026-12-21/Report.md)에 재현 절차와 조건별 결과를 남겼다. 전체 전투의 끊김이나 실기기 프레임 시간에 미치는 영향은 측정하지 않았다.
