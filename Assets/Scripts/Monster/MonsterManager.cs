using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    [SerializeField] private MonsterData[] monsterDatas;
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private int defaultSpawnMonsterIndex;
    [SerializeField] private float autoSpawnInterval = 5f;
    [SerializeField, Min(0f)] private float minimumProfileSpawnInterval = 0.05f;

    private Coroutine autoSpawnCoroutine;
    private StageSpawnProfile currentSpawnProfile;
    private float currentProfileElapsedSeconds;
    private int[] stageEventTriggerCounts;

    public MonsterData[] MonsterDatas => monsterDatas;

    private void Awake()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    private void OnEnable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
        }
    }

    public void SpawnMonster(int index, Transform spawnPoint)
    {
        MonsterData monsterData = GetMonsterData(index);
        if (monsterData == null || monsterSpawner == null)
        {
            return;
        }

        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        monsterSpawner.Spawn(monsterData, spawnPosition);
    }

    public GameObject SpawnMonster(MonsterData monsterData, Transform spawnPoint)
    {
        if (monsterData == null || monsterSpawner == null)
        {
            return null;
        }

        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        return monsterSpawner.Spawn(monsterData, spawnPosition);
    }

    public void ApplyStageSpawnProfile(StageSpawnProfile profile)
    {
        currentSpawnProfile = profile;
        currentProfileElapsedSeconds = 0f;
        InitializeStageEventState(profile);
    }

    public void StartSpawnFromButton()
    {
        ApplyStageSpawnProfile(null);

        if (gameStateManager != null && !gameStateManager.IsPlaying)
        {
            gameStateManager.StartGame();
        }

        StartAutoSpawn();
    }

    private void StartAutoSpawn()
    {
        if (autoSpawnCoroutine != null || (gameStateManager != null && !gameStateManager.IsPlaying))
        {
            return;
        }

        autoSpawnCoroutine = StartCoroutine(AutoSpawnRoutine());
    }

    private IEnumerator AutoSpawnRoutine()
    {
        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            if (HasUsableSpawnProfile())
            {
                StageSpawnProfile spawnProfile = currentSpawnProfile;
                float windowSeconds = spawnProfile.SpawnWindowSeconds;
                yield return SpawnProfileWindow(spawnProfile, windowSeconds, currentProfileElapsedSeconds);
                currentProfileElapsedSeconds += windowSeconds;
            }
            else
            {
                SpawnDefaultMonster();
                yield return new WaitForSeconds(autoSpawnInterval);
            }
        }

        autoSpawnCoroutine = null;
    }

    private IEnumerator SpawnProfileWindow(
        StageSpawnProfile spawnProfile,
        float windowSeconds,
        float windowStartElapsedSeconds)
    {
        List<SpawnScheduleItem> schedule = BuildSpawnSchedule(spawnProfile, windowSeconds, windowStartElapsedSeconds);
        if (schedule.Count <= 0)
        {
            yield return new WaitForSeconds(windowSeconds);
            yield break;
        }

        float previousDelay = 0f;
        for (int index = 0; index < schedule.Count; index++)
        {
            SpawnScheduleItem scheduleItem = schedule[index];
            float waitSeconds = Mathf.Max(0f, scheduleItem.DelaySeconds - previousDelay);
            if (waitSeconds > 0f)
            {
                yield return new WaitForSeconds(waitSeconds);
            }

            float spawnElapsedSeconds = windowStartElapsedSeconds + scheduleItem.DelaySeconds;
            if (scheduleItem.EventIndex >= 0)
            {
                TriggerStageEvent(spawnProfile, scheduleItem.EventIndex, spawnElapsedSeconds);
            }
            else
            {
                SpawnProfileMonster(spawnProfile, spawnElapsedSeconds);
            }

            previousDelay = scheduleItem.DelaySeconds;
        }

        float remainingWindowSeconds = Mathf.Max(0f, windowSeconds - previousDelay);
        if (remainingWindowSeconds > 0f)
        {
            yield return new WaitForSeconds(remainingWindowSeconds);
        }
    }

    private List<SpawnScheduleItem> BuildSpawnSchedule(
        StageSpawnProfile spawnProfile,
        float windowSeconds,
        float windowStartElapsedSeconds)
    {
        List<SpawnScheduleItem> schedule = new();
        int spawnCount = HasRegularSpawns(spawnProfile)
            ? spawnProfile.GetRandomSpawnCount(windowStartElapsedSeconds)
            : 0;
        List<float> spawnDelays = CreateSortedSpawnDelays(spawnCount, windowSeconds);
        for (int index = 0; index < spawnDelays.Count; index++)
        {
            schedule.Add(new SpawnScheduleItem(spawnDelays[index], -1));
        }

        AddDueStageEventsToSchedule(schedule, spawnProfile, windowSeconds, windowStartElapsedSeconds);
        schedule.Sort((left, right) => left.DelaySeconds.CompareTo(right.DelaySeconds));
        return schedule;
    }

    private void AddDueStageEventsToSchedule(
        List<SpawnScheduleItem> schedule,
        StageSpawnProfile spawnProfile,
        float windowSeconds,
        float windowStartElapsedSeconds)
    {
        if (spawnProfile?.Events == null || stageEventTriggerCounts == null)
        {
            return;
        }

        float windowEndElapsedSeconds = windowStartElapsedSeconds + windowSeconds;
        int eventCount = Mathf.Min(spawnProfile.Events.Count, stageEventTriggerCounts.Length);
        for (int index = 0; index < eventCount; index++)
        {
            StageSpawnEvent spawnEvent = spawnProfile.Events[index];
            if (spawnEvent == null || !spawnEvent.TryGetTriggerTime(
                    stageEventTriggerCounts[index],
                    windowStartElapsedSeconds,
                    windowEndElapsedSeconds,
                    out float triggerTimeSeconds))
            {
                continue;
            }

            schedule.Add(new SpawnScheduleItem(triggerTimeSeconds - windowStartElapsedSeconds, index));
        }
    }

    private List<float> CreateSortedSpawnDelays(int spawnCount, float windowSeconds)
    {
        List<float> spawnDelays = new(spawnCount);
        if (spawnCount <= 0)
        {
            return spawnDelays;
        }

        float clampedWindowSeconds = Mathf.Max(0f, windowSeconds);
        float minInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
        if (spawnCount == 1)
        {
            spawnDelays.Add(Random.Range(0f, clampedWindowSeconds));
            return spawnDelays;
        }

        if (minInterval > 0f && minInterval * (spawnCount - 1) <= clampedWindowSeconds)
        {
            float randomWindowSeconds = clampedWindowSeconds - minInterval * (spawnCount - 1);
            for (int index = 0; index < spawnCount; index++)
            {
                spawnDelays.Add(Random.Range(0f, randomWindowSeconds));
            }

            spawnDelays.Sort();
            for (int index = 0; index < spawnDelays.Count; index++)
            {
                spawnDelays[index] += minInterval * index;
            }

            return spawnDelays;
        }

        for (int index = 0; index < spawnCount; index++)
        {
            spawnDelays.Add(clampedWindowSeconds * index / spawnCount);
        }

        return spawnDelays;
    }

    private void SpawnProfileMonster(StageSpawnProfile spawnProfile, float elapsedSeconds)
    {
        if (!HasRegularSpawns(spawnProfile))
        {
            return;
        }

        MonsterData monsterData = spawnProfile.GetRandomMonsterData(elapsedSeconds);
        if (monsterData == null || monsterSpawner == null)
        {
            return;
        }

        monsterSpawner.SpawnAtRandomScreenWidthPosition(
            monsterData,
            spawnProfile.GetMonsterHealthPlus(monsterData, elapsedSeconds));
    }

    private void TriggerStageEvent(StageSpawnProfile spawnProfile, int eventIndex, float elapsedSeconds)
    {
        if (spawnProfile?.Events == null ||
            stageEventTriggerCounts == null ||
            eventIndex < 0 ||
            eventIndex >= spawnProfile.Events.Count ||
            eventIndex >= stageEventTriggerCounts.Length)
        {
            return;
        }

        StageSpawnEvent spawnEvent = spawnProfile.Events[eventIndex];
        if (spawnEvent == null || !spawnEvent.IsValid)
        {
            return;
        }

        stageEventTriggerCounts[eventIndex]++;
        Debug.Log($"[MonsterManager] Stage spawn event triggered: {spawnEvent.EventType} at {elapsedSeconds:0.##}s");
        StartCoroutine(SpawnStageEventRoutine(spawnProfile, spawnEvent, elapsedSeconds));
    }

    private IEnumerator SpawnStageEventRoutine(
        StageSpawnProfile spawnProfile,
        StageSpawnEvent spawnEvent,
        float eventElapsedSeconds)
    {
        List<float> spawnDelays = CreateSortedSpawnDelays(spawnEvent.SpawnCount, spawnEvent.SpawnDurationSeconds);
        float previousDelay = 0f;
        for (int index = 0; index < spawnDelays.Count; index++)
        {
            float delay = spawnDelays[index];
            float waitSeconds = Mathf.Max(0f, delay - previousDelay);
            if (waitSeconds > 0f)
            {
                yield return new WaitForSeconds(waitSeconds);
            }

            SpawnStageEventMonster(spawnProfile, spawnEvent, eventElapsedSeconds + delay);
            previousDelay = delay;
        }
    }

    private void SpawnStageEventMonster(
        StageSpawnProfile spawnProfile,
        StageSpawnEvent spawnEvent,
        float elapsedSeconds)
    {
        if (monsterSpawner == null || spawnEvent.MonsterData == null)
        {
            return;
        }

        float healthPlus = spawnProfile.GetMonsterHealthPlus(spawnEvent.MonsterData, elapsedSeconds) + spawnEvent.HealthPlus;
        monsterSpawner.SpawnAtRandomScreenWidthPosition(spawnEvent.MonsterData, healthPlus);
    }

    private bool HasUsableSpawnProfile()
    {
        return currentSpawnProfile != null && (HasUsableRegularSpawns() || HasUsableStageEvents());
    }

    private bool HasUsableRegularSpawns()
    {
        return HasRegularSpawns(currentSpawnProfile);
    }

    private bool HasUsableStageEvents()
    {
        return currentSpawnProfile.Events != null && currentSpawnProfile.Events.Count > 0;
    }

    private static bool HasRegularSpawns(StageSpawnProfile profile)
    {
        return profile?.Monsters != null && profile.Monsters.Count > 0;
    }

    private void InitializeStageEventState(StageSpawnProfile profile)
    {
        int eventCount = profile?.Events != null ? profile.Events.Count : 0;
        stageEventTriggerCounts = eventCount > 0 ? new int[eventCount] : null;
    }

    private void SpawnDefaultMonster()
    {
        MonsterData monsterData = GetMonsterData(defaultSpawnMonsterIndex);
        if (monsterData == null || monsterSpawner == null)
        {
            return;
        }

        monsterSpawner.SpawnAtRandomScreenWidthPosition(monsterData);
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }

        StopAutoSpawn();
    }

    private void OnValidate()
    {
        autoSpawnInterval = Mathf.Max(0f, autoSpawnInterval);
        minimumProfileSpawnInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
    }

    private void OnDestroy()
    {
        StopAutoSpawn();
    }

    private void StopAutoSpawn()
    {
        if (autoSpawnCoroutine == null)
        {
            return;
        }

        StopCoroutine(autoSpawnCoroutine);
        autoSpawnCoroutine = null;
    }

    private void HandleGameStateChanged(GameState state)
    {
        if (state == GameState.Playing)
        {
            StartAutoSpawn();
            return;
        }

        StopAutoSpawn();
    }

    public MonsterData GetMonsterData(int index)
    {
        if (monsterDatas == null || index < 0 || index >= monsterDatas.Length)
        {
            Debug.LogWarning($"[MonsterManager] MonsterData index out of range: {index}");
            return null;
        }

        return monsterDatas[index];
    }

    public MonsterData GetRandomMonsterData()
    {
        if (monsterDatas == null || monsterDatas.Length == 0)
        {
            Debug.LogWarning("[MonsterManager] No MonsterData configured.");
            return null;
        }

        int randomIndex = Random.Range(0, monsterDatas.Length);
        return monsterDatas[randomIndex];
    }

    private readonly struct SpawnScheduleItem
    {
        public readonly float DelaySeconds;
        public readonly int EventIndex;

        public SpawnScheduleItem(float delaySeconds, int eventIndex)
        {
            DelaySeconds = Mathf.Max(0f, delaySeconds);
            EventIndex = eventIndex;
        }
    }
}
