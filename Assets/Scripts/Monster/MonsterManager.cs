using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public class MonsterManager : MonoBehaviour
{
    [SerializeField] private MonsterSpawner monsterSpawner;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private ResultManager resultManager;
    [SerializeField] private StageProgressManager stageProgressManager;
    [SerializeField] private Box_Health heroHealth;
    [SerializeField] private InGameTopSlider inGameTopSlider;
    [SerializeField] private GameTimeManager gameTimeManager;
    [SerializeField] private StageRuntimeBalanceSettings runtimeBalanceSettings;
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
    private bool[] triggeredTimedSpawnEntries;
    private readonly HashSet<Monster_Health> trackedBossHealths = new();
    private Coroutine bossTimeLimitCoroutine;
    private int activeBossTimerMonsterCount;
    private float activeBossTimeLimitSeconds;
    private float activeBossRemainingSeconds;
    private GameObject fixedScoreBossObject;
    private BossRunSession bossRunSession;

    public StageSpawnProfile CurrentSpawnProfile => currentSpawnProfile;
    public int CurrentStartedWave => currentStartedWave;
    public int TargetWaveCount => currentSpawnProfile != null
        && currentSpawnProfile.PlayMode == StagePlayMode.WaveSurvival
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
        EnsureGameTimeManager();
    }

    private void OnEnable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged += HandleGameStateChanged;
        }
    }

    public GameObject SpawnMonster(MonsterData monsterData, Transform spawnPoint)
    {
        if (monsterData == null || monsterSpawner == null || GetActiveSeasonBossSession() != null)
        {
            return null;
        }

        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        return monsterSpawner.Spawn(monsterData, spawnPosition);
    }

    public void ApplyStageSpawnProfile(StageSpawnProfile profile)
    {
        ClearFixedScoreBoss();
        currentSpawnProfile = profile;
        StageMusicRouting.Select(profile);
        BattleWaveProgress.Reset(profile);
        currentProfileElapsedSeconds = 0f;
        currentStartedWave = 0;
        currentProfileClearHandled = false;
        lastWaveTableSpawnKey = -1;
        triggeredTimedSpawnEntries = profile != null && profile.HasTimedSpawns
            ? new bool[profile.TimedSpawns.Count]
            : null;
        StopBossTimeLimit();
        InitializeStageWaveEventState(profile);
        NotifyWaveProgressChanged();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public void ExportBalanceReport()
    {
        if (currentSpawnProfile == null)
        {
            Debug.LogWarning("[MonsterManager] Cannot export balance report because currentSpawnProfile is missing.", this);
            return;
        }

        BalanceReportExporter.Export(
            currentSpawnProfile,
            GetWaveSpawnSegmentCount(currentSpawnProfile),
            currentStartedWave,
            IsCurrentProfileSpawnCompleted());
    }
#endif

    private bool IsCurrentProfileSpawnCompleted()
    {
        if (currentSpawnProfile == null)
        {
            return false;
        }

        if (!currentSpawnProfile.HasClearCondition)
        {
            return currentStartedWave > 0;
        }

        if (currentSpawnProfile.PlayMode == StagePlayMode.TimedSurvival)
            return currentProfileElapsedSeconds >= currentSpawnProfile.TargetDurationSeconds;

        if (currentProfileElapsedSeconds >= currentSpawnProfile.TargetDurationSeconds)
        {
            return true;
        }

        int finalSpawnKey = Mathf.Max(0,
            currentSpawnProfile.TargetWaveCount * GetWaveSpawnSegmentCount(currentSpawnProfile) - 1);
        return currentStartedWave >= currentSpawnProfile.TargetWaveCount
            && lastWaveTableSpawnKey >= finalSpawnKey;
    }

    private void StartAutoSpawn()
    {
        if (CombatSessionContext.IsTutorial) return;
        if (autoSpawnCoroutine != null
            || (gameStateManager != null && !gameStateManager.IsPlaying)
            || !HasUsableSpawnProfile())
        {
            return;
        }

        autoSpawnCoroutine = StartCoroutine(AutoSpawnRoutine());
    }

    private IEnumerator AutoSpawnRoutine()
    {
        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            if (!HasUsableSpawnProfile())
            {
                autoSpawnCoroutine = null;
                yield break;
            }

            if (currentSpawnProfile.PlayMode == StagePlayMode.TimedSurvival)
                yield return SpawnTimedLocalBossMonsters(currentSpawnProfile);
            else
                yield return SpawnWaveTableRoutine(currentSpawnProfile);
            yield break;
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
                if (spawnProfile.EndImmediatelyAtDuration)
                    CompleteCurrentProfileClear(spawnProfile);
                else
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
            int segmentCount = GetWaveSpawnSegmentCount(spawnProfile);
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

                SpawnWaveTableSegmentIfNeeded(spawnProfile, waveIndex, segmentIndex, segmentCount);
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

    private IEnumerator SpawnTimedLocalBossMonsters(StageSpawnProfile spawnProfile)
    {
        EnsureGameTimeManager();

        while (gameStateManager == null || gameStateManager.IsPlaying)
        {
            currentProfileElapsedSeconds = gameTimeManager != null
                ? gameTimeManager.ElapsedSeconds
                : currentProfileElapsedSeconds + Time.deltaTime;

            if (currentProfileElapsedSeconds >= spawnProfile.TargetDurationSeconds)
            {
                CompleteCurrentProfileClear(spawnProfile);
                yield break;
            }

            SpawnDueTimedEntries(spawnProfile, currentProfileElapsedSeconds);

            yield return null;
        }

        autoSpawnCoroutine = null;
    }

    private int SpawnDueTimedEntries(StageSpawnProfile spawnProfile, float elapsedSeconds)
    {
        if (GetActiveSeasonBossSession() != null
            || spawnProfile?.TimedSpawns == null || triggeredTimedSpawnEntries == null
            || elapsedSeconds >= spawnProfile.TargetDurationSeconds)
            return 0;

        int triggeredCount = 0;
        for (int index = 0; index < spawnProfile.TimedSpawns.Count
            && index < triggeredTimedSpawnEntries.Length; index++)
        {
            StageTimedSpawnEntry entry = spawnProfile.TimedSpawns[index];
            if (triggeredTimedSpawnEntries[index]
                || entry == null
                || entry.TriggerTimeSeconds > elapsedSeconds
                || entry.TriggerTimeSeconds >= spawnProfile.TargetDurationSeconds)
                continue;

            triggeredTimedSpawnEntries[index] = true;
            triggeredCount++;
            SpawnTimedEntry(spawnProfile, entry);
        }

        return triggeredCount;
    }

    private void SpawnTimedEntry(StageSpawnProfile spawnProfile, StageTimedSpawnEntry entry)
    {
        if (GetActiveSeasonBossSession() != null || entry == null
            || !entry.HasSpawns || entry.MonsterGroups == null || monsterSpawner == null)
            return;

        foreach (StageMonsterSpawnGroup group in entry.MonsterGroups)
        {
            if (group == null || !group.IsValid)
                continue;

            MonsterSpawnRuntimeStats stats = MonsterHealthResolver.ResolveTimed(
                group.MonsterData, spawnProfile, entry.TriggerTimeSeconds,
                group.AdditionalHealthPlus);
            for (int index = 0; index < group.SpawnCount; index++)
                monsterSpawner.SpawnAtRandomTopOffscreenPosition(stats);
        }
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
        int segmentCount)
    {
        int spawnKey = waveIndex * segmentCount + segmentIndex;
        if (spawnKey <= lastWaveTableSpawnKey)
        {
            return;
        }

        lastWaveTableSpawnKey = spawnKey;
        SpawnWaveTableSegment(spawnProfile, waveIndex, segmentIndex, segmentCount);
        if (segmentIndex == segmentCount - 1) BattleWaveProgress.CompleteSpawningWave(waveIndex + 1);
    }

    private void SpawnWaveTableSegment(
        StageSpawnProfile spawnProfile,
        int waveIndex,
        int segmentIndex,
        int segmentCount)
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
                segmentCount,
                segmentIndex);
            for (int spawnIndex = 0; spawnIndex < spawnCount; spawnIndex++)
            {
                SpawnWaveTableMonster(spawnProfile, group, waveIndex);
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
        int waveIndex)
    {
        if (monsterSpawner == null || spawnGroup?.MonsterData == null
            || GetActiveSeasonBossSession() != null)
        {
            return;
        }

        MonsterData monsterData = spawnGroup.MonsterData;
        MonsterSpawnRuntimeStats runtimeStats = MonsterHealthResolver.Resolve(
            monsterData,
            spawnProfile,
            waveIndex,
            spawnGroup.AdditionalHealthPlus);
        monsterSpawner.SpawnAtRandomTopOffscreenPosition(runtimeStats);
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
        int waveIndex)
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

            GameObject spawnedMonster = SpawnMonsterEventMonster(spawnProfile, spawnEvent, waveIndex);
            RegisterBossMonsterForTimerIfNeeded(spawnEvent, spawnedMonster);
            previousDelay = delay;
        }
    }

    private GameObject SpawnMonsterEventMonster(
        StageSpawnProfile spawnProfile,
        IStageMonsterSpawnEvent spawnEvent,
        int waveIndex)
    {
        if (monsterSpawner == null || spawnEvent?.MonsterData == null
            || GetActiveSeasonBossSession() != null)
        {
            return null;
        }

        MonsterSpawnRuntimeStats runtimeStats = MonsterHealthResolver.Resolve(
            spawnEvent.MonsterData,
            spawnProfile,
            waveIndex,
            spawnEvent.HealthPlus,
            false);
        GameObject spawnedMonster = monsterSpawner.SpawnAtRandomScreenWidthPosition(runtimeStats);
        Monster_Health monsterHealth = spawnedMonster != null
            ? spawnedMonster.GetComponentInChildren<Monster_Health>(true)
            : null;
        if (monsterHealth != null)
        {
            DailyQuestObjectiveType killObjectiveType = spawnEvent.EventType switch
            {
                StageSpawnEventType.BossMonster => DailyQuestObjectiveType.BossKills,
                StageSpawnEventType.SpecialMonster => DailyQuestObjectiveType.EliteKills,
                _ => DailyQuestObjectiveType.NormalMonsterKills
            };
            monsterHealth.SetDailyQuestKillObjectiveType(killObjectiveType);
        }

        return spawnedMonster;
    }

    private void TriggerStageWaveEvents(StageSpawnProfile spawnProfile, int waveNumber)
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
            StartCoroutine(SpawnMonsterEventRoutine(spawnProfile, waveEvent, waveNumber - 1));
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
        if (inGameTopSlider != null)
        {
            inGameTopSlider.ShowBossTimer(activeBossTimeLimitSeconds);
        }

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
            if (inGameTopSlider != null)
            {
                inGameTopSlider.UpdateBossTimer(activeBossRemainingSeconds, activeBossTimeLimitSeconds);
            }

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
        // Scene teardown can destroy the HUD before this manager.
        if (inGameTopSlider != null)
        {
            inGameTopSlider.HideBossTimer();
        }
    }

    private bool HasUsableSpawnProfile()
    {
        return currentSpawnProfile != null
            && (currentSpawnProfile.PlayMode == StagePlayMode.TimedSurvival
                ? currentSpawnProfile.HasTimedSpawns || GetActiveSeasonBossSession() != null
                : currentSpawnProfile.HasWaveTableSpawns || HasUsableStageWaveEvents());
    }

    private BossRunSession GetActiveSeasonBossSession()
    {
        if (currentSpawnProfile == null)
            return null;

        if (bossRunSession == null)
            bossRunSession = FindFirstObjectByType<BossRunSession>(FindObjectsInactive.Include);

        return bossRunSession != null && bossRunSession.Phase == BossRunPhase.Running
            && bossRunSession.Content != null
            && bossRunSession.Content.CombatProfile == currentSpawnProfile
            ? bossRunSession
            : null;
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
        BattleWaveProgress.BeginWave(waveNumber);
        NotifyWaveProgressChanged();
        TriggerStageWaveEvents(spawnProfile, currentStartedWave);
    }

    private void NotifyWaveProgressChanged()
    {
        WaveProgressChanged?.Invoke(currentStartedWave, TargetWaveCount, WaveProgress01);
    }

    /// <summary>Skips the remaining combat, preserving the normal clear and server settlement path.</summary>
    public bool TryClearCurrentStageImmediately()
    {
        if (CombatSessionContext.IsTutorial) return false;
        StageSpawnProfile profile = currentSpawnProfile;
        if (currentProfileClearHandled || profile == null || !profile.HasClearCondition
            || gameStateManager == null || (!gameStateManager.IsPlaying && !gameStateManager.IsPaused))
        {
            return false;
        }

        EnsureHeroHealth();
        if (resultManager == null)
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        if (heroHealth == null || heroHealth.IsDead || heroHealth.CurrentHealth <= 0f || resultManager == null)
            return false;

        if (PlayerProgressionClient.UsesServerProgression)
        {
            RemoteBattleRun run = PlayerProgressionClient.Existing?.ActiveRun;
            if (run == null || run.status != "RUNNING"
                || run.contentId != PlayerContentGate.GetContentId(profile)
                || (profile.LocalOnlyResult
                    ? run.stageNumber != 0 || run.stageLevel != 0
                    : run.stageNumber != profile.StageNumber || run.stageLevel != profile.StageLevel))
            {
                Debug.LogWarning("[MonsterManager] Immediate clear requires the current stage's running server battle.", this);
                return false;
            }
        }

        StopAutoSpawn();
        StopBossTimeLimit();
        currentProfileElapsedSeconds = Mathf.Max(currentProfileElapsedSeconds, profile.TargetDurationSeconds);
        currentStartedWave = TargetWaveCount;
        BattleWaveProgress.CompleteAllWavesForImmediateClear(profile);
        monsterSpawner?.DespawnAllSpawnedMonsters();
        NotifyWaveProgressChanged();
        CompleteCurrentProfileClear(profile);
        return true;
    }

    private void CompleteCurrentProfileClear(StageSpawnProfile spawnProfile)
    {
        if (currentProfileClearHandled || spawnProfile == null || !spawnProfile.HasClearCondition)
        {
            return;
        }

        currentProfileClearHandled = true;
        autoSpawnCoroutine = null;

        if (UsesRemoteStageCompletion(spawnProfile))
        {
            _ = CompleteCurrentProfileClearRemotelyAsync(spawnProfile);
            return;
        }

        FinalizeCurrentProfileClear(spawnProfile, serverConfirmed: false);
    }

    async Task CompleteCurrentProfileClearRemotelyAsync(StageSpawnProfile spawnProfile)
    {
        EnsureHeroHealth();
        RemoteEconomyCoordinator coordinator = RemoteEconomyCoordinator.GetOrCreate();
        RemoteStageRun activeRun = coordinator.ActiveStageRun;
        if (heroHealth == null
            || activeRun == null
            || activeRun.stageNumber != spawnProfile.StageNumber
            || activeRun.stageLevel != spawnProfile.StageLevel)
        {
            RejectRemoteStageClear(
                spawnProfile,
                "The local stage does not have a matching active server run.");
            return;
        }

        gameStateManager?.PauseGame();
        int healthPermille = CalculateHealthPermille(heroHealth.CurrentHealth, heroHealth.MaxHealth);
        Debug.Log($"[MonsterManager] Sending stage clear {spawnProfile.StageNumber}-{spawnProfile.StageLevel}. HP {heroHealth.CurrentHealth:0.####}/{heroHealth.MaxHealth:0.####}, healthPermille={healthPermille}", this);
        try
        {
            RemoteEconomyCommandResult result = await coordinator.CompleteStageAsync(
                activeRun.runId,
                healthPermille);
            if (!result.IsSuccess)
            {
                RejectRemoteStageClear(
                    spawnProfile,
                    $"The server rejected the clear ({result.ErrorCode ?? "unknown_error"}).");
                return;
            }

            FinalizeCurrentProfileClear(spawnProfile, serverConfirmed: true);
        }
        catch (System.Exception exception)
        {
            RejectRemoteStageClear(
                spawnProfile,
                $"The server clear request failed ({exception.Message}).");
        }
    }

    static int CalculateHealthPermille(float currentHealth, float maxHealth)
    {
        if (maxHealth <= 0f || currentHealth <= 0f)
        {
            return 0;
        }

        if (currentHealth >= maxHealth)
        {
            return 1000;
        }

        return Mathf.Clamp(Mathf.FloorToInt(currentHealth / maxHealth * 1000f), 0, 999);
    }

    void FinalizeCurrentProfileClear(StageSpawnProfile spawnProfile, bool serverConfirmed)
    {
        if (!serverConfirmed && !PlayerProgressionClient.UsesServerProgression)
        {
            RecordStageClearProgress(spawnProfile);
        }

        gameStateManager?.ClearGame();
        ShowClearResult(spawnProfile, serverConfirmed);
    }

    void RejectRemoteStageClear(StageSpawnProfile spawnProfile, string reason)
    {
        Debug.LogWarning(
            $"[MonsterManager] Stage {spawnProfile.StageNumber}-{spawnProfile.StageLevel} clear was not confirmed: {reason}",
            this);
        gameStateManager?.GameOver();
    }

    private void RecordStageClearProgress(StageSpawnProfile spawnProfile)
    {
        if (spawnProfile != null && !spawnProfile.RecordStageClearProgress)
        {
            return;
        }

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

    private void ShowClearResult(StageSpawnProfile spawnProfile, bool serverConfirmed)
    {
        if (resultManager == null)
        {
            resultManager = FindFirstObjectByType<ResultManager>(FindObjectsInactive.Include);
        }

        if (resultManager == null)
        {
            return;
        }

        EnsureHeroHealth();

        if (spawnProfile != null && heroHealth != null)
        {
            if (serverConfirmed)
            {
                resultManager.gameObject.SetActive(true);
                resultManager.ShowServerConfirmedClearResult(
                    spawnProfile,
                    heroHealth.CurrentHealth,
                    heroHealth.MaxHealth);
                return;
            }

            resultManager.ShowClearResult(spawnProfile, heroHealth.CurrentHealth, heroHealth.MaxHealth);
            return;
        }

        resultManager.ShowResult(true);
    }

    static bool UsesRemoteStageCompletion(StageSpawnProfile spawnProfile)
    {
        return !PlayerProgressionClient.UsesServerProgression
            && RemoteEconomyCoordinator.IsStageProgressEnabledForCurrentBuild
            && spawnProfile != null
            && spawnProfile.RecordStageClearProgress;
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

    private void EnsureGameTimeManager()
    {
        // Completion and the HUD must observe the same clock. Hidden legacy
        // timer objects may exist in the scene without ever advancing.
        EnsureInGameTopSlider();
        GameTimeManager hudClock = inGameTopSlider != null ? inGameTopSlider.GameClock : null;
        if (hudClock != null)
            gameTimeManager = hudClock;
        else if (gameTimeManager == null)
            gameTimeManager = FindFirstObjectByType<GameTimeManager>();
    }

    private void SpawnFixedScoreBossIfNeeded()
    {
        if (fixedScoreBossObject != null || currentSpawnProfile == null
            || !currentSpawnProfile.LocalOnlyResult || monsterSpawner == null)
            return;

        BossRunSession session = GetActiveSeasonBossSession();
        BossContentConfig content = session != null ? session.Content : null;
        if (content == null || content.BossData == null)
            return;

        Vector3 position = monsterSpawner.GetViewportWorldPosition(0.5f, content.BossViewportY);
        GameObject bossObject = monsterSpawner.Spawn(content.BossData, position);
        Monster_Health bossHealth = bossObject != null
            ? bossObject.GetComponentInChildren<Monster_Health>(true)
            : null;
        if (bossHealth == null)
        {
            Debug.LogError("[MonsterManager] Fixed score boss could not spawn.", this);
            return;
        }

        bossObject.name = "Boss_Season01";
        bossObject.transform.localScale = Vector3.Scale(
            content.BossData.MonsterScale,
            Vector3.one * content.BossScaleMultiplier);
        if (content.OverrideCollider && !MonsterColliderOverride.TryApply(
            bossObject, content.ColliderSize, content.ColliderOffset))
            Debug.LogWarning("[MonsterManager] Season boss Capsule Collider 2D is missing.", bossObject);
        bossHealth.SetFixedBoss(true);
        bossHealth.SetDamageable(true);
        MonsterMovement movement = bossObject.GetComponentInChildren<MonsterMovement>(true);
        movement?.SetFixedPosition(true);
        MonsterHealthBarPresenter healthBar = bossObject.GetComponentInChildren<MonsterHealthBarPresenter>(true);
        healthBar?.HideForScoreBoss();
        fixedScoreBossObject = bossObject;
        if (!session.TryBindBoss(bossHealth))
            Debug.LogError("[MonsterManager] Fixed score boss could not bind to its run.", this);
    }

    private void ClearFixedScoreBoss()
    {
        if (fixedScoreBossObject == null)
            return;

        fixedScoreBossObject.SetActive(false);
        fixedScoreBossObject = null;
    }

    private void OnDisable()
    {
        if (gameStateManager != null)
        {
            gameStateManager.StateChanged -= HandleGameStateChanged;
        }

        StopAutoSpawn();
        StopBossTimeLimit();
        ClearFixedScoreBoss();
    }

    private void OnValidate()
    {
        defaultBossTimeLimitSeconds = Mathf.Max(0f, defaultBossTimeLimitSeconds);
        minimumProfileSpawnInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
        clearDelayAfterLastMonsterDeath = Mathf.Max(0f, clearDelayAfterLastMonsterDeath);
    }

    private int EffectiveWaveSpawnSegmentCount => runtimeBalanceSettings != null
        ? runtimeBalanceSettings.WaveSpawnSegmentCount
        : 4;

    private int GetWaveSpawnSegmentCount(StageSpawnProfile profile)
    {
        return profile != null && profile.LocalOnlyResult
            && profile.WaveSpawnSegmentCountOverride > 0
            ? profile.WaveSpawnSegmentCountOverride
            : EffectiveWaveSpawnSegmentCount;
    }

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
        ClearFixedScoreBoss();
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
        if (CombatSessionContext.IsTutorial) { StopAutoSpawn(); StopBossTimeLimit(); return; }
        if (state == GameState.Playing)
        {
            SpawnFixedScoreBossIfNeeded();
            StartAutoSpawn();
            return;
        }

        StopAutoSpawn();
        if (state == GameState.Ready || state == GameState.GameOver || state == GameState.Clear)
        {
            StopBossTimeLimit();
            if (state == GameState.Ready)
                ClearFixedScoreBoss();
        }
    }

}
