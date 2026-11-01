# BUG-2026-11-01-001 — PLAY 이후 숨겨진 로비 보상 알림의 주기적 끊김

| 항목 | 내용 |
| --- | --- |
| 기록일 | 2026-11-01 |
| 상태 | 원인 확인·수정 반영·자동 회귀 검사 통과. 동일 전투의 수정 후 체감/FPS 및 iOS 실기기 검증 대기 |
| 사용자 증상 | 스테이지 PLAY를 누른 직후 팁 화면부터 전투까지 주기적으로 뚝뚝 끊김 |
| 보고 환경 | Unity Editor Play 모드, iOS |
| 실행 근거 확보 환경 | 원본 ProjectS Unity Editor, Unity 6000.3.13f1, macOS |
| 관련 상세 조사 | [실행 기록·수정·검증 보고서](../Performance/StageEntryStutterInvestigation/Report-2026-11-01.md) |

## 재현 동선

1. Main 씬에서 로비의 스테이지 선택 화면을 연다.
2. 스테이지 PLAY를 눌러 팁 화면을 거쳐 전투에 진입한다.
3. 전투를 유지하며 주기적 끊김과 메인 스레드 호출 경로를 확인한다.

사용자는 이 동선으로 실제 전투를 재현했다. 수정 전 실행 기록을 2026-11-01 13:36:38 KST부터 3초간 수집했다. iOS는 사용자 증상 보고이며 기기 프로파일을 확보한 것은 아니다.

## 실제 병목과 발생 구조

**화면에 보이지 않는 로비 보상 알림 서비스가 전투 중에도 매초 전체 스테이지의 보상을 다시 계산하고, 그 안에서 플레이어 정보를 찾는 씬 전체 검색을 반복했다.**

```text
RewardNotificationService.Update: 1초마다 dirty = true
  → LateUpdate → Recalculate
    → 모든 지역·스테이지 프로필 순회
      → PlayerContentGate.CanAccess(profile)
        → FindFirstObjectByType<UserProfileManager>(Include)
      → StageProgressManager.IsStageUnlocked(profile)
        → PlayerContentGate.CanAccess(profile)
          → 같은 씬 전체 검색 반복
```

Main의 5개 지역·45개 스테이지 프로필에서, 접근 검사와 해금 검사가 같은 소유자를 각각 검색해 **재계산 한 번에 최대 90회**의 전체 검색으로 증폭됐다. 조건의 단락 평가에 따라 실제 횟수는 달라질 수 있다.

수정 전 전투 상태 검사는 Update 뒤쪽의 일부 로비 요청만 차단했다. 별도 LateUpdate의 재계산에는 같은 차단이 없어 주기적 작업이 계속 실행됐다. 팁 표시 중에는 게임 상태가 아직 Ready일 수 있어 전투 상태만 검사해도 입장 구간을 놓친다. 따라서 몬스터가 많이 쌓이기 전 PLAY 직후부터 비용이 발생할 수 있었다.

근본적인 설계 문제는 **UI가 숨겨진 상태와 서비스의 계산 수명주기가 분리된 것**, 그리고 **반복 호출되는 접근 검사 안에 소유자 탐색이 숨겨진 것**이다. 매 프레임 호출 여부만 조사하면 1초 주기의 긴 작업을 놓칠 수 있다.

## 확인 근거와 해석 범위

- 실제 재현 중 메인 스레드 표본 1,742개 중 202개가 `RewardNotificationService.LateUpdate` 경로였으며 두 전체 검색 분기에서 각각 105개·95개 표본을 확인했다. 동일 프로세스의 Mono `mono_pmip`로 JIT 주소를 해석해 위 C# 경로를 확인했다. **표본 수는 프레임 수나 실행 시간(ms)이 아니다.** [원본 샘플](../Performance/StageEntryStutterInvestigation/live-combat-native-sample.txt.gz), [메서드 해석 정보](../Performance/StageEntryStutterInvestigation/native-evidence.json).
- 별도 Editor 실험에서 같은 검색 API 90회는 5회 중앙값 **74.2815ms**(67.0161–79.7120ms), 캐시된 소유자 참조 90회 읽기는 **0.0010ms**였다. 당시 로드된 MonoBehaviour는 비활성 포함 11,099개였다. **검색만 비교한 격리 실험이며 실제 전투 프레임 시간·FPS 개선율이 아니다.** [원시 측정값](../Performance/StageEntryStutterInvestigation/owner-lookup-benchmark.json).
- Unity Profiler 자동 수집의 CPU 프레임 목록은 비어 있었다. 이를 성능 개선 근거로 사용하지 않았다.
- 이전의 처치 퀘스트 저장·데미지 텍스트·피격 정렬 최적화와 별개로 확인한 병목이다. 그 변경만으로 이번 주기적 끊김이 해결됐다고 판단하지 않는다.

## 반영한 해결

- [RewardNotificationService](../../Assets/Scripts/UI/RewardNotifications/RewardNotificationService.cs): Update와 LateUpdate 모두에서 전투·일시정지·결과 상태 및 입장 팁 표시 중 로비 작업을 미룬다. dirty를 유지하고 로비 복귀 시 현재 데이터로 한 번 재계산한다. 알림 강조·차폐 검사도 입장 중 억제한다. `ProjectS.RewardNotifications.Recalculate` Profiler 마커를 추가했다.
- [PlayerContentGate](../../Assets/Scripts/UI/PlayerContentGate.cs): `UserProfileManager` 소유 컴포넌트 참조를 재사용한다. Play 시작 시 정적 캐시를 초기화하고 파괴된 소유자는 다시 찾는다. 계정 레벨·권한 판정 값은 저장하지 않고 현재 계정 데이터에서 읽는다.
- [StageEntryLoading](../../Assets/Scripts/UI/StageEntryLoading.cs): 고정 팁 UI와 에너지 라벨을 [프리팹](../../Assets/Prefabs/UI/StageEntryLoading.prefab)으로 Main에 미리 배치하고 활성화·비활성화로 재사용한다. 이전 입장의 비동기 완료가 새 입장을 닫지 않도록 세대를 검사한다. 이는 입장 생성 비용을 줄이는 별도 조치이며 매초 반복 병목의 직접 원인은 위 보상 알림 경로다.

## 검증 결과와 남은 확인

기존 수정 검증 결과는 Edit Mode **106/106**, Play Mode **23/23** 통과다. 실제 PlayerLoop 120프레임의 전투 상태에서 로비 재계산 **0회**, Ready 복귀 시 **1회**를 확인했다. Ready 상태의 팁 표시, Playing/Paused/Clear/GameOver의 지연, 계정 데이터 교체와 소유자 파괴, 반복 입장 및 ko/en/ja 팁 UI 재사용도 검사했다. TMP의 최초 내부 SubMesh 생성까지 무할당이라고 주장하지 않는다.

[검증 요약·소스 해시](../Performance/StageEntryStutterInvestigation/verification.json), [Edit Mode 결과](../Performance/StageEntryStutterInvestigation/EditModeTests.xml), [Play Mode 결과](../Performance/StageEntryStutterInvestigation/PlayModeTests.xml), [프레임 검증](../Performance/StageEntryStutterInvestigation/frame-validation.txt).

수정 후 동일 온라인 전투의 전체 FPS·프레임 시간 비교와 iOS 실기기 측정은 아직 수행하지 않았다. 해당 경로 제거와 자동 회귀 통과를 모든 끊김의 해결로 확대하지 않는다. 최종 확인 시 같은 스테이지·부하·동선으로 PLAY부터 전투까지 측정하고, 주기적 재계산이 사라졌는지와 다른 긴 프레임이 남는지를 별도로 기록한다.

재발 방지 작업 규칙은 [AGENTS.md의 전투 성능·주기적 끊김 예방 지침](../../AGENTS.md#전투-성능주기적-끊김-예방)을 따른다.
