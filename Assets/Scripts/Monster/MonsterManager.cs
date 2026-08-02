using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    [SerializeField] private MonsterData[] monsterDatas;
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private StageProgressManager stageProgressManager;
    [SerializeField] private Box_Health heroHealth;
    [SerializeField] private InGameTopSlider inGameTopSlider;
    [SerializeField] private StageRuntimeBalanceSettings runtimeBalanceSettings;
    [SerializeField] private int defaultSpawnMonsterIndex;
    [SerializeField] private float autoSpawnInterval = 5f;
    [SerializeField, Min(0f)] private float defaultBossTimeLimitSeconds = 20f;
    [SerializeField, HideInInspector, Min(0f)] private float minimumProfileSpawnInterval = 0.05f;
    [SerializeField, HideInInspector, Min(0f)] private float clearDelayAfterLastMonsterDeath = 1f;

    private Coroutine autoSpawnCoroutine;
    private StageSpawnProfile currentSpawnProfile;
    private float currentProfileElapsedSeconds;
    private int currentStartedWave;
    private int[] stageWaveEventTriggerCounts;
    private bool currentProfileClearHandled;
    private int lastWaveTableSpawnKey;
    private readonly HashSet<Monster_Health> trackedBossHealths = new();
    private Coroutine bossTimeLimitCoroutine;
    private int activeBossTimerMonsterCount;
    private float activeBossTimeLimitSeconds;
    private float activeBossRemainingSeconds;

    public MonsterData[] MonsterDatas => monsterDatas;
    public StageSpawnProfile CurrentSpawnProfile => currentSpawnProfile;
    public int CurrentStartedWave => currentStartedWave;
    public int TargetWaveCount => currentSpawnProfile != null && currentSpawnProfile.HasClearCondition
        ? currentSpawnProfile.TargetWaveCount
        : 0;
    public float WaveProgress01 => TargetWaveCount > 0 ? Mathf.Clamp01((float)currentStartedWave / TargetWaveCount) : 0f;
    public event System.Action<int, int, float> WaveProgressChanged;
    public BossWarningRoot bossWarningRoot;

    private void Awake()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        }

        EnsureStageProgressManager();
        EnsureHeroHealth();
        EnsureInGameTopSlider();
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
        currentStartedWave = 0;
        currentProfileClearHandled = false;
        lastWaveTableSpawnKey = -1;
        StopBossTimeLimit();
        InitializeStageWaveEventState(profile);
        NotifyWaveProgressChanged();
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
                yield return SpawnWaveTableRoutine(currentSpawnProfile);
                yield break;
            }
            else
            {
                SpawnDefaultMonster();
                yield return new WaitForSeconds(autoSpawnInterval);
            }
        }

        autoSpawnCoroutine = null;
    }

    private IEnumerator SpawnWaveTableRoutine(StageSpawnProfile spawnProfile)
    {
        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            if (spawnProfile == null)
            {
                yield break;
            }

            if (ShouldClearCurrentProfile(spawnProfile))
            {
                yield return WaitForProfileClearRoutine(spawnProfile);
                yield break;
            }

            float waveDurationSeconds = Mathf.Max(0.1f, spawnProfile.WaveDurationSeconds);
            int targetWaveCount = Mathf.Max(1, spawnProfile.TargetWaveCount);
            int waveIndex = Mathf.Clamp(
                Mathf.FloorToInt(currentProfileElapsedSeconds / waveDurationSeconds),
                0,
                targetWaveCount - 1);
            float waveStartSeconds = waveIndex * waveDurationSeconds;
            float waveEndSeconds = waveStartSeconds + waveDurationSeconds;
            if (spawnProfile.HasClearCondition)
            {
                waveEndSeconds = Mathf.Min(waveEndSeconds, spawnProfile.TargetDurationSeconds);
            }

            NotifyWaveStartedIfNeeded(spawnProfile, currentProfileElapsedSeconds);
            int segmentCount = EffectiveWaveSpawnSegmentCount;
            for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                float segmentTimeSeconds = waveStartSeconds
                    + (waveEndSeconds - waveStartSeconds) * segmentIndex / segmentCount;
                if (currentProfileElapsedSeconds < segmentTimeSeconds)
                {
                    yield return WaitForWaveTableSegment(
                        segmentTimeSeconds - currentProfileElapsedSeconds);
                    currentProfileElapsedSeconds = segmentTimeSeconds;
                }

                SpawnWaveTableSegmentIfNeeded(spawnProfile, waveIndex, segmentIndex, segmentTimeSeconds);
            }

            if (currentProfileElapsedSeconds < waveEndSeconds)
            {
                yield return WaitForWaveTableSegment(
                    waveEndSeconds - currentProfileElapsedSeconds);
                currentProfileElapsedSeconds = waveEndSeconds;
                continue;
            }

            yield return null;
        }

        autoSpawnCoroutine = null;
    }

    private IEnumerator WaitForWaveTableSegment(float segmentSeconds)
    {
        if (segmentSeconds > 0f)
        {
            yield return new WaitForSeconds(segmentSeconds);
        }
    }

    private void SpawnWaveTableSegmentIfNeeded(
        StageSpawnProfile spawnProfile,
        int waveIndex,
        int segmentIndex,
        float elapsedSeconds)
    {
        int spawnKey = waveIndex * EffectiveWaveSpawnSegmentCount + segmentIndex;
        if (spawnKey <= lastWaveTableSpawnKey)
        {
            return;
        }

        lastWaveTableSpawnKey = spawnKey;
        SpawnWaveTableSegment(spawnProfile, waveIndex, segmentIndex, elapsedSeconds);
    }

    private void SpawnWaveTableSegment(
        StageSpawnProfile spawnProfile,
        int waveIndex,
        int segmentIndex,
        float elapsedSeconds)
    {
        StageWaveSpawnEntry waveSpawn = spawnProfile.GetWaveSpawn(waveIndex);
        if (waveSpawn == null || !waveSpawn.HasSpawns || waveSpawn.MonsterGroups == null)
        {
            return;
        }

        for (int groupIndex = 0; groupIndex < waveSpawn.MonsterGroups.Count; groupIndex++)
        {
            StageMonsterSpawnGroup group = waveSpawn.MonsterGroups[groupIndex];
            if (group == null || !group.IsValid)
            {
                continue;
            }

            int spawnCount = GetWaveTableSegmentSpawnCount(
                group.SpawnCount,
                EffectiveWaveSpawnSegmentCount,
                segmentIndex);
            for (int spawnIndex = 0; spawnIndex < spawnCount; spawnIndex++)
            {
                SpawnWaveTableMonster(spawnProfile, group, elapsedSeconds);
            }
        }
    }

    private static int GetWaveTableSegmentSpawnCount(int totalCount, int segmentCount, int segmentIndex)
    {
        int clampedTotalCount = Mathf.Max(0, totalCount);
        int clampedSegmentCount = Mathf.Max(1, segmentCount);
        int baseCount = clampedTotalCount / clampedSegmentCount;
        int remainder = clampedTotalCount % clampedSegmentCount;
        return baseCount + (segmentIndex < remainder ? 1 : 0);
    }

    private void SpawnWaveTableMonster(
        StageSpawnProfile spawnProfile,
        StageMonsterSpawnGroup spawnGroup,
        float elapsedSeconds)
    {
        if (monsterSpawner == null || spawnGroup?.MonsterData == null)
        {
            return;
        }

        MonsterData monsterData = spawnGroup.MonsterData;
        float healthPlus = spawnProfile.GetMonsterHealthPlus(monsterData, elapsedSeconds)
            + spawnGroup.AdditionalHealthPlus;
        monsterSpawner.SpawnAtRandomTopOffscreenPosition(monsterData, healthPlus);
    }

    private List<float> CreateSortedSpawnDelays(int spawnCount, float windowSeconds)
    {
        List<float> spawnDelays = new(spawnCount);
        if (spawnCount <= 0)
        {
            return spawnDelays;
        }

        float clampedWindowSeconds = Mathf.Max(0f, windowSeconds);
        float minInterval = EffectiveMinimumProfileSpawnInterval;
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

    private IEnumerator SpawnMonsterEventRoutine(
        StageSpawnProfile spawnProfile,
        IStageMonsterSpawnEvent spawnEvent,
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

            GameObject spawnedMonster = SpawnMonsterEventMonster(spawnProfile, spawnEvent, eventElapsedSeconds + delay);
            RegisterBossMonsterForTimerIfNeeded(spawnEvent, spawnedMonster);
            previousDelay = delay;
        }
    }

    private GameObject SpawnMonsterEventMonster(
        StageSpawnProfile spawnProfile,
        IStageMonsterSpawnEvent spawnEvent,
        float elapsedSeconds)
    {
        if (monsterSpawner == null || spawnEvent.MonsterData == null)
        {
            return null;
        }

        float healthPlus = spawnProfile.GetMonsterHealthPlus(spawnEvent.MonsterData, elapsedSeconds) + spawnEvent.HealthPlus;
        return monsterSpawner.SpawnAtRandomScreenWidthPosition(spawnEvent.MonsterData, healthPlus);
    }

    private void TriggerStageWaveEvents(StageSpawnProfile spawnProfile, int waveNumber, float elapsedSeconds)
    {
        if (spawnProfile?.WaveEvents == null || stageWaveEventTriggerCounts == null)
        {
            return;
        }

        int eventCount = Mathf.Min(spawnProfile.WaveEvents.Count, stageWaveEventTriggerCounts.Length);
        for (int index = 0; index < eventCount; index++)
        {
            StageWaveSpawnEvent waveEvent = spawnProfile.WaveEvents[index];
            if (waveEvent == null || !waveEvent.ShouldTrigger(waveNumber, stageWaveEventTriggerCounts[index]))
            {
                continue;
            }

            stageWaveEventTriggerCounts[index]++;
            Debug.Log($"[MonsterManager] Stage wave event triggered: {waveEvent.EventType} at wave {waveNumber}");
            ShowMonsterWarningIfNeeded(waveEvent.EventType);
            StartCoroutine(SpawnMonsterEventRoutine(spawnProfile, waveEvent, elapsedSeconds));
        }
    }

    private void ShowMonsterWarningIfNeeded(StageSpawnEventType eventType)
    {
        if (bossWarningRoot == null)
        {
            return;
        }

        if (eventType != StageSpawnEventType.SpecialMonster && eventType != StageSpawnEventType.BossMonster)
        {
            return;
        }

        bossWarningRoot.Show(eventType);
    }

    private void RegisterBossMonsterForTimerIfNeeded(IStageMonsterSpawnEvent spawnEvent, GameObject spawnedMonster)
    {
        if (spawnEvent == null || spawnEvent.EventType != StageSpawnEventType.BossMonster || spawnedMonster == null)
        {
            return;
        }

        float timeLimitSeconds = GetBossTimeLimitSeconds(spawnEvent);
        if (timeLimitSeconds <= 0f)
        {
            return;
        }

        Monster_Health bossHealth = spawnedMonster.GetComponentInChildren<Monster_Health>(true);
        if (bossHealth != null && trackedBossHealths.Add(bossHealth))
        {
            bossHealth.Died -= HandleTrackedBossDied;
            bossHealth.Died += HandleTrackedBossDied;
            activeBossTimerMonsterCount++;
        }
        else if (bossHealth == null)
        {
            activeBossTimerMonsterCount = Mathf.Max(1, activeBossTimerMonsterCount);
        }

        if (bossTimeLimitCoroutine == null)
        {
            StartBossTimeLimit(timeLimitSeconds);
        }
    }

    private float GetBossTimeLimitSeconds(IStageMonsterSpawnEvent spawnEvent)
    {
        float eventTimeLimitSeconds = spawnEvent != null ? spawnEvent.BossTimeLimitSeconds : 0f;
        return eventTimeLimitSeconds > 0f
            ? eventTimeLimitSeconds
            : Mathf.Max(0f, defaultBossTimeLimitSeconds);
    }

    private void StartBossTimeLimit(float timeLimitSeconds)
    {
        EnsureInGameTopSlider();

        activeBossTimeLimitSeconds = Mathf.Max(0.01f, timeLimitSeconds);
        activeBossRemainingSeconds = activeBossTimeLimitSeconds;
        inGameTopSlider?.ShowBossTimer(activeBossTimeLimitSeconds);

        if (bossTimeLimitCoroutine != null)
        {
            StopCoroutine(bossTimeLimitCoroutine);
        }

        bossTimeLimitCoroutine = StartCoroutine(BossTimeLimitRoutine());
    }

    private IEnumerator BossTimeLimitRoutine()
    {
        while (activeBossRemainingSeconds > 0f)
        {
            if (gameStateManager != null && !gameStateManager.IsPlaying)
            {
                yield return null;
                continue;
            }

            activeBossRemainingSeconds = Mathf.Max(0f, activeBossRemainingSeconds - Time.deltaTime);
            inGameTopSlider?.UpdateBossTimer(activeBossRemainingSeconds, activeBossTimeLimitSeconds);

            if (activeBossRemainingSeconds <= 0f)
            {
                bossTimeLimitCoroutine = null;
                FailStageByBossTimeLimit();
                yield break;
            }

            yield return null;
        }

        bossTimeLimitCoroutine = null;
    }

    private void FailStageByBossTimeLimit()
    {
        ClearBossTimeLimitState();
        gameStateManager?.GameOver();
    }

    private void HandleTrackedBossDied(Monster_Health bossHealth)
    {
        if (bossHealth != null)
        {
            bossHealth.Died -= HandleTrackedBossDied;
            trackedBossHealths.Remove(bossHealth);
        }

        activeBossTimerMonsterCount = Mathf.Max(0, activeBossTimerMonsterCount - 1);
        if (activeBossTimerMonsterCount <= 0)
        {
            StopBossTimeLimit();
        }
    }

    private void StopBossTimeLimit()
    {
        if (bossTimeLimitCoroutine != null)
        {
            StopCoroutine(bossTimeLimitCoroutine);
            bossTimeLimitCoroutine = null;
        }

        ClearBossTimeLimitState();
    }

    private void ClearBossTimeLimitState()
    {
        foreach (Monster_Health bossHealth in trackedBossHealths)
        {
            if (bossHealth != null)
            {
                bossHealth.Died -= HandleTrackedBossDied;
            }
        }

        trackedBossHealths.Clear();
        activeBossTimerMonsterCount = 0;
        activeBossTimeLimitSeconds = 0f;
        activeBossRemainingSeconds = 0f;
        inGameTopSlider?.HideBossTimer();
    }

    private bool HasUsableSpawnProfile()
    {
        return currentSpawnProfile != null
            && (currentSpawnProfile.HasWaveTableSpawns || HasUsableStageWaveEvents());
    }

    private bool ShouldClearCurrentProfile(StageSpawnProfile spawnProfile)
    {
        return spawnProfile != null
            && spawnProfile.HasClearCondition
            && currentProfileElapsedSeconds >= spawnProfile.TargetDurationSeconds;
    }

    private void NotifyWaveStartedIfNeeded(StageSpawnProfile spawnProfile, float elapsedSeconds)
    {
        if (spawnProfile == null)
        {
            return;
        }

        float waveDurationSeconds = Mathf.Max(0.1f, spawnProfile.WaveDurationSeconds);
        int waveNumber = Mathf.Clamp(
            Mathf.FloorToInt(elapsedSeconds / waveDurationSeconds) + 1,
            1,
            spawnProfile.TargetWaveCount);
        if (waveNumber <= currentStartedWave)
        {
            return;
        }

        currentStartedWave = waveNumber;
        NotifyWaveProgressChanged();
        TriggerStageWaveEvents(spawnProfile, currentStartedWave, elapsedSeconds);
    }

    private void NotifyWaveProgressChanged()
    {
        WaveProgressChanged?.Invoke(currentStartedWave, TargetWaveCount, WaveProgress01);
    }

    private void CompleteCurrentProfileClear(StageSpawnProfile spawnProfile)
    {
        if (currentProfileClearHandled || spawnProfile == null || !spawnProfile.HasClearCondition)
        {
            return;
        }

        currentProfileClearHandled = true;
        autoSpawnCoroutine = null;
        RecordStageClearProgress(spawnProfile);
        gameStateManager?.ClearGame();
        ShowClearResult();
    }

    private void RecordStageClearProgress(StageSpawnProfile spawnProfile)
    {
        EnsureStageProgressManager();
        EnsureHeroHealth();

        if (stageProgressManager == null || heroHealth == null)
        {
            Debug.LogWarning("[MonsterManager] Stage clear progress could not be recorded because StageProgressManager or hero health is missing.", this);
            return;
        }

        stageProgressManager.RecordStageClear(spawnProfile, heroHealth.CurrentHealth, heroHealth.MaxHealth);
    }

    private IEnumerator WaitForProfileClearRoutine(StageSpawnProfile spawnProfile)
    {
        if (currentProfileClearHandled || spawnProfile == null || !spawnProfile.HasClearCondition)
        {
            yield break;
        }

        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            if (GetAliveSpawnedMonsterCount() > 0)
            {
                yield return null;
                continue;
            }

            if (EffectiveClearDelayAfterLastMonsterDeath > 0f)
            {
                yield return new WaitForSeconds(EffectiveClearDelayAfterLastMonsterDeath);
            }

            if ((gameStateManager == null || gameStateManager.IsPlaying)
                && GetAliveSpawnedMonsterCount() <= 0)
            {
                CompleteCurrentProfileClear(spawnProfile);
                yield break;
            }

            yield return null;
        }
    }

    private int GetAliveSpawnedMonsterCount()
    {
        return monsterSpawner != null ? monsterSpawner.CountAliveSpawnedMonsters() : 0;
    }

    private void ShowClearResult()
    {
        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        }

        if (resultManager == null)
        {
            return;
        }

        resultManager.gameObject.SetActive(true);
        resultManager.ShowResult(true);
    }

    private bool HasUsableStageWaveEvents()
    {
        return currentSpawnProfile.WaveEvents != null && currentSpawnProfile.WaveEvents.Count > 0;
    }

    private void InitializeStageWaveEventState(StageSpawnProfile profile)
    {
        int eventCount = profile?.WaveEvents != null ? profile.WaveEvents.Count : 0;
        stageWaveEventTriggerCounts = eventCount > 0 ? new int[eventCount] : null;
    }

    private void EnsureStageProgressManager()
    {
        if (stageProgressManager != null)
        {
            return;
        }

        stageProgressManager = FindFirstObjectByType<StageProgressManager>();
        if (stageProgressManager == null)
        {
            GameObject managerObject = new(nameof(StageProgressManager));
            stageProgressManager = managerObject.AddComponent<StageProgressManager>();
        }
    }

    private void EnsureHeroHealth()
    {
        if (heroHealth != null)
        {
            return;
        }

        heroHealth = FindFirstObjectByType<Box_Health>();
    }

    private void EnsureInGameTopSlider()
    {
        if (inGameTopSlider != null)
        {
            return;
        }

        inGameTopSlider = FindFirstObjectByType<InGameTopSlider>(FindObjectsInactive.Include);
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
        StopBossTimeLimit();
    }

    private void OnValidate()
    {
        autoSpawnInterval = Mathf.Max(0f, autoSpawnInterval);
        defaultBossTimeLimitSeconds = Mathf.Max(0f, defaultBossTimeLimitSeconds);
        minimumProfileSpawnInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
        clearDelayAfterLastMonsterDeath = Mathf.Max(0f, clearDelayAfterLastMonsterDeath);
    }

    private int EffectiveWaveSpawnSegmentCount => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.WaveSpawnSegmentCount
        : 4;

    private float EffectiveMinimumProfileSpawnInterval => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.MinimumProfileSpawnInterval
        : Mathf.Max(0f, minimumProfileSpawnInterval);

    private float EffectiveClearDelayAfterLastMonsterDeath => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.ClearDelayAfterLastMonsterDeath
        : Mathf.Max(0f, clearDelayAfterLastMonsterDeath);

    private void OnDestroy()
    {
        StopAutoSpawn();
        StopBossTimeLimit();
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
        if (state == GameState.Ready || state == GameState.GameOver || state == GameState.Clear)
        {
            StopBossTimeLimit();
        }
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
}
