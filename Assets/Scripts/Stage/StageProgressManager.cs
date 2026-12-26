using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class StageProgressManager : MonoBehaviour
{
    public const int RewardBoxCount = 3;

    public StageLevelProgressData PeekProgress(int stageNumber, int stageLevel) =>
        FindStage(cachedData, stageNumber, stageLevel);

    // A failed grant leaves the claim intact for retry. Nothing is saved before success.
    public bool TryGrantAndClaimRewardBox(int stageNumber, int stageLevel, int boxIndex,
        System.Func<bool> grant, out StageRewardBoxProgressData result)
    {
        StageLevelProgressData stage = GetProgress(stageNumber, stageLevel);
        result = FindRewardBox(stage, boxIndex);
        if (result == null || !result.unlocked || result.claimed || grant == null) return false;
        if (!CanClaimRewardBox()) return false;
        result.claimed = true; // Guard synchronous callbacks against re-entry.
        bool granted = false;
        try { granted = grant(); }
        finally { if (!granted) result.claimed = false; }
        if (!granted) return false;
        RewardBoxClaimed(stage, boxIndex);
        return true;
    }

    static bool CanClaimRewardBox() => !RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled
        || (PlayerProgressionClient.CanClaimStageRewards
            && RemoteEconomyCoordinator.GetOrCreate().CanClaimStageRewards());

    void RewardBoxClaimed(StageLevelProgressData stage, int boxIndex)
    {
        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
            RemoteEconomyCoordinator.GetOrCreate().RequestStageRewardSave(stage, boxIndex);
        else
            RequestSave();
        RewardNotificationService.Invalidate();
    }

    IStageProgressDataStore dataStore;
    UserStageProgressData cachedData;

    public UserStageProgressData EnsureLoaded()
    {
        return EnsureLoadedAsync().GetAwaiter().GetResult();
    }

    public async Task<UserStageProgressData> EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (cachedData != null)
        {
            return cachedData;
        }

        if (BackendSession.UsesServerOnlyStorage)
        {
            RemoteStageState stages = BackendSession.GetServerOnlyEconomySnapshotOrThrow().stages;
            if (stages == null)
            {
                throw new System.InvalidOperationException(
                    "The server-only startup snapshot is missing its stage aggregate.");
            }

            ApplyAuthoritativeStageSnapshot(stages);
            return cachedData;
        }

        dataStore ??= new LocalStageProgressDataStore();
        bool shouldCreateFile = !await dataStore.ExistsAsync(cancellationToken);
        cachedData = await dataStore.LoadAsync(cancellationToken);

        if (shouldCreateFile)
        {
            await dataStore.SaveAsync(cachedData, cancellationToken);
        }

        return cachedData;
    }

    public void SetDataStore(IStageProgressDataStore nextDataStore)
    {
        dataStore = nextDataStore;
        if (dataStore == null && !BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalStageProgressDataStore();
        }

        cachedData = null;
    }

    /// <summary>
    /// Uses a server-confirmed stage projection as the live manager state.
    /// Connected sessions keep subsequent changes in runtime memory until the
    /// configured full-snapshot save event.
    /// </summary>
    public void ApplyAuthoritativeStageSnapshot(RemoteStageState remoteStages)
    {
        if (remoteStages == null)
        {
            throw new System.ArgumentNullException(nameof(remoteStages));
        }

        cachedData = RemoteEconomyProjection.CreateAuthoritativeStageCollection(remoteStages);
        RewardNotificationService.Invalidate();
    }

    public StageLevelProgressData GetProgress(int stageNumber, int stageLevel)
    {
        UserStageProgressData data = EnsureLoaded();
        return FindStage(data, stageNumber, stageLevel);
    }

    public StageLevelProgressData GetOrCreateProgress(int stageNumber, int stageLevel)
    {
        StageLevelProgressData stageProgress = GetOrCreateStage(stageNumber, stageLevel);
        RewardNotificationService.Invalidate();
        RequestSave();
        return stageProgress;
    }

    /// <summary>
    /// Highest cleared stage number below <paramref name="exclusiveUpperStageNumber"/>
    /// (daily dungeons use 101 and above, so they never decide the story theme).
    /// </summary>
    public bool TryGetLatestClearedStageNumber(int exclusiveUpperStageNumber, out int stageNumber)
    {
        stageNumber = 0;
        UserStageProgressData data = EnsureLoaded();
        if (data?.stages == null)
        {
            return false;
        }

        foreach (StageLevelProgressData stage in data.stages)
        {
            if (stage != null && stage.cleared
                && stage.stageNumber < exclusiveUpperStageNumber
                && stage.stageNumber > stageNumber)
            {
                stageNumber = stage.stageNumber;
            }
        }

        return stageNumber > 0;
    }

    public bool IsStageCleared(int stageNumber, int stageLevel)
    {
        StageLevelProgressData stageProgress = GetProgress(stageNumber, stageLevel);
        return stageProgress != null && stageProgress.cleared;
    }

    public bool IsStageUnlocked(StageSpawnProfile profile)
    {
        if (profile == null || !PlayerContentGate.CanAccess(profile))
        {
            return false;
        }

        IReadOnlyList<StageUnlockRequirement> requirements = profile.UnlockRequirements;
        if (requirements == null || requirements.Count == 0)
        {
            return true;
        }

        for (int index = 0; index < requirements.Count; index++)
        {
            StageUnlockRequirement requirement = requirements[index];
            if (requirement == null)
            {
                continue;
            }

            if (!IsStageCleared(requirement.RequiredStageNumber, requirement.RequiredStageLevel))
            {
                return false;
            }
        }

        return true;
    }

    public bool TryGetFirstMissingUnlockRequirement(StageSpawnProfile profile, out StageUnlockRequirement missingRequirement)
    {
        missingRequirement = null;
        if (profile == null)
        {
            return false;
        }

        IReadOnlyList<StageUnlockRequirement> requirements = profile.UnlockRequirements;
        if (requirements == null || requirements.Count == 0)
        {
            return false;
        }

        for (int index = 0; index < requirements.Count; index++)
        {
            StageUnlockRequirement requirement = requirements[index];
            if (requirement == null)
            {
                continue;
            }

            if (!IsStageCleared(requirement.RequiredStageNumber, requirement.RequiredStageLevel))
            {
                missingRequirement = requirement;
                return true;
            }
        }

        return false;
    }

    public void RecordStageClear(StageSpawnProfile profile, float currentHealth, float maxHealth)
    {
        if (profile == null)
        {
            Debug.LogWarning("[StageProgressManager] Cannot record clear because stage profile is missing.", this);
            return;
        }

        DailyQuest_Root.ReportProgress(DailyQuestObjectiveType.StageClears);
        RecordStageClear(profile.StageNumber, profile.StageLevel, currentHealth, maxHealth);
    }

    public void RecordStageClear(int stageNumber, int stageLevel, float currentHealth, float maxHealth)
    {
        StageLevelProgressData stageProgress = GetOrCreateStage(stageNumber, stageLevel);
        bool wasCleared = stageProgress.cleared;
        stageProgress.cleared = true;

        float healthRate = maxHealth > 0f ? currentHealth / maxHealth : 0f;
        UnlockRewardBox(stageProgress, 1, true);
        UnlockRewardBox(stageProgress, 2, maxHealth > 0f && healthRate >= 0.5f);
        UnlockRewardBox(stageProgress, 3, maxHealth > 0f && currentHealth == maxHealth);

        RewardNotificationService.Invalidate();
        RequestSave();
        if (!wasCleared)
        {
            ProfileIconUnlockProgressNotifier.Notify(ProfileIconUnlockType.HighestStage);
        }

        Debug.Log($"[StageProgressManager] Recorded clear {stageNumber}-{stageLevel}. HP {currentHealth:0.##}/{maxHealth:0.##}. Box1:{IsRewardBoxUnlocked(stageProgress, 1)}, Box2:{IsRewardBoxUnlocked(stageProgress, 2)}, Box3:{IsRewardBoxUnlocked(stageProgress, 3)}", this);
    }

    public bool HasReachedStage(int requiredStageNumber, int requiredStageLevel)
    {
        UserStageProgressData data = EnsureLoaded();
        if (data?.stages == null)
        {
            return false;
        }

        int safeStageNumber = Mathf.Max(1, requiredStageNumber);
        int safeStageLevel = Mathf.Max(1, requiredStageLevel);
        foreach (StageLevelProgressData stage in data.stages)
        {
            if (stage == null || !stage.cleared)
            {
                continue;
            }

            if (stage.stageNumber > safeStageNumber
                || stage.stageNumber == safeStageNumber && stage.stageLevel >= safeStageLevel)
            {
                return true;
            }
        }

        return false;
    }

    public bool TryClaimRewardBox(int stageNumber, int stageLevel, int boxIndex, out StageRewardBoxProgressData boxProgress)
    {
        StageLevelProgressData stageProgress = GetProgress(stageNumber, stageLevel);
        boxProgress = FindRewardBox(stageProgress, boxIndex);
        if (boxProgress == null)
        {
            Debug.LogWarning($"[StageProgressManager] Reward box progress is missing. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return false;
        }

        if (!boxProgress.unlocked)
        {
            Debug.Log($"[StageProgressManager] Reward box is locked. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return false;
        }

        if (boxProgress.claimed)
        {
            Debug.Log($"[StageProgressManager] Reward box is already claimed. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
            return false;
        }

        if (!CanClaimRewardBox()) return false;
        boxProgress.claimed = true;
        RewardBoxClaimed(stageProgress, boxIndex);
        Debug.Log($"[StageProgressManager] Reward box claimed. Stage {stageNumber}-{stageLevel} Box {boxIndex}", this);
        return true;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            await EnsureLoadedAsync(cancellationToken);
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        dataStore ??= new LocalStageProgressDataStore();
        UserStageProgressData data = await EnsureLoadedAsync(cancellationToken);
        await dataStore.SaveAsync(data, cancellationToken);
    }

    void RequestSave()
    {
        if (!PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Stages))
        {
            Save();
        }
    }

    StageLevelProgressData GetOrCreateStage(int stageNumber, int stageLevel)
    {
        UserStageProgressData data = EnsureLoaded();
        StageLevelProgressData stageProgress = FindStage(data, stageNumber, stageLevel);
        if (stageProgress != null)
        {
            EnsureRewardBoxes(stageProgress);
            return stageProgress;
        }

        stageProgress = new StageLevelProgressData
        {
            stageNumber = Mathf.Max(1, stageNumber),
            stageLevel = Mathf.Max(1, stageLevel)
        };
        EnsureRewardBoxes(stageProgress);
        data.stages.Add(stageProgress);
        return stageProgress;
    }

    static StageLevelProgressData FindStage(UserStageProgressData data, int stageNumber, int stageLevel)
    {
        if (data?.stages == null)
        {
            return null;
        }

        for (int index = 0; index < data.stages.Count; index++)
        {
            StageLevelProgressData stage = data.stages[index];
            if (stage != null && stage.stageNumber == stageNumber && stage.stageLevel == stageLevel)
            {
                EnsureRewardBoxes(stage);
                return stage;
            }
        }

        return null;
    }

    static void EnsureRewardBoxes(StageLevelProgressData stage)
    {
        stage.rewardBoxes ??= new();
        for (int boxIndex = 1; boxIndex <= RewardBoxCount; boxIndex++)
        {
            if (FindRewardBox(stage, boxIndex) == null)
            {
                stage.rewardBoxes.Add(new StageRewardBoxProgressData
                {
                    boxIndex = boxIndex
                });
            }
        }
    }

    static void UnlockRewardBox(StageLevelProgressData stage, int boxIndex, bool shouldUnlock)
    {
        if (!shouldUnlock)
        {
            return;
        }

        StageRewardBoxProgressData box = FindRewardBox(stage, boxIndex);
        if (box != null)
        {
            box.unlocked = true;
        }
    }

    public static StageRewardBoxProgressData FindRewardBox(StageLevelProgressData stage, int boxIndex)
    {
        if (stage?.rewardBoxes == null)
        {
            return null;
        }

        for (int index = 0; index < stage.rewardBoxes.Count; index++)
        {
            StageRewardBoxProgressData box = stage.rewardBoxes[index];
            if (box != null && box.boxIndex == boxIndex)
            {
                return box;
            }
        }

        return null;
    }

    public static bool IsRewardBoxUnlocked(StageLevelProgressData stage, int boxIndex)
    {
        StageRewardBoxProgressData box = FindRewardBox(stage, boxIndex);
        return box != null && box.unlocked;
    }
}
