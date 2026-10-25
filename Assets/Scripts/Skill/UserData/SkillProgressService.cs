using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public class SkillProgressService
{
    readonly ISkillProgressDataStore dataStore;
    UserSkillCollectionData cachedData;
    bool hasUnsavedChanges;

    public bool HasUnsavedChanges => hasUnsavedChanges;
    public UserSkillCollectionData CurrentData => cachedData;

    public SkillProgressService(ISkillProgressDataStore dataStore)
    {
        this.dataStore = dataStore;
    }

    public UserSkillCollectionData LoadAndInitialize(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (BackendSession.UsesServerOnlyStorage)
        {
            return cachedData;
        }

        UserSkillCollectionData data = GetOrLoadData();
        if (EnsureSkillProgressEntries(data, skillDefinitions))
        {
            MarkDirty();
        }

        return data;
    }

    public UserSkillCollectionData Load(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        return LoadAsync(skillDefinitions).GetAwaiter().GetResult();
    }

    public async Task<UserSkillCollectionData> LoadAsync(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        CancellationToken cancellationToken = default)
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (BackendSession.UsesServerOnlyStorage)
        {
            return cachedData;
        }

        cachedData = dataStore != null
            ? await dataStore.LoadAsync(cancellationToken)
            : new UserSkillCollectionData();

        hasUnsavedChanges = EnsureSkillProgressEntries(cachedData, skillDefinitions);
        return cachedData;
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (cachedData == null)
        {
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        if (dataStore != null)
        {
            await dataStore.SaveAsync(cachedData, cancellationToken);
        }

        hasUnsavedChanges = false;
    }

    /// <summary>
    /// Replaces the live skill projection only with a response already
    /// accepted by the server. It is intentionally separate from ordinary
    /// mutation APIs so callers cannot accidentally promote a local reward
    /// grant into server authority.
    /// </summary>
    public void ApplyAuthoritative(
        UserSkillCollectionData authoritativeData,
        IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        cachedData = authoritativeData ?? new UserSkillCollectionData();
        if (!BackendSession.UsesServerOnlyStorage)
        {
            EnsureSkillProgressEntries(cachedData, skillDefinitions);
        }

        hasUnsavedChanges = !BackendSession.UsesServerOnlyStorage;
    }

    public UserSkillCollectionData ResetToInitialState(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        cachedData = CreateInitialData(skillDefinitions);
        MarkDirty();
        return cachedData;
    }

    public SkillProgressData GetProgress(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId)
    {
        UserSkillCollectionData data = LoadAndInitialize(skillDefinitions);
        return FindSkillProgress(data, skillId);
    }

    public bool TryAddExp(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, int amount)
    {
        if (amount <= 0)
        {
            return false;
        }

        SkillProgressData progressData = GetProgress(skillDefinitions, skillId);
        if (progressData == null)
        {
            return false;
        }

        progressData.exp = (int)System.Math.Min(int.MaxValue, (long)Mathf.Max(0, progressData.exp) + amount);
        MarkDirty();
        return true;
    }

    public int[] ApplyPlayerLevelUnlocks(IEnumerable<SkillDefinitionSO> skillDefinitions, int playerLevel)
    {
        UserSkillCollectionData data = LoadAndInitialize(skillDefinitions);
        List<int> unlocked = new();
        if (skillDefinitions == null || data?.skills == null) return unlocked.ToArray();
        foreach (SkillDefinitionSO definition in skillDefinitions)
        {
            if (definition == null || !definition.IsReleased || playerLevel < definition.RequiredPlayerLevel) continue;
            SkillProgressData progress = FindSkillProgress(data, definition.SkillId);
            if (progress == null || progress.isOwned) continue;
            progress.isOwned = true;
            progress.level = Mathf.Max(NewPlayerBaselineV2.MinimumSkillLevel, progress.level);
            unlocked.Add(definition.SkillId);
        }
        if (unlocked.Count > 0) MarkDirty();
        return unlocked.ToArray();
    }

    public bool TrySetOwned(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, bool isOwned)
    {
        SkillProgressData progressData = GetProgress(skillDefinitions, skillId);
        if (progressData == null)
        {
            return false;
        }

        progressData.isOwned = isOwned;
        MarkDirty();
        return true;
    }

    public bool TrySetProgress(
        IEnumerable<SkillDefinitionSO> skillDefinitions,
        int skillId,
        bool isOwned,
        int level,
        int exp)
    {
        SkillProgressData progressData = GetProgress(skillDefinitions, skillId);
        if (progressData == null)
        {
            return false;
        }

        progressData.isOwned = isOwned;
        progressData.level = Mathf.Max(NewPlayerBaselineV2.MinimumSkillLevel, level);
        progressData.exp = Mathf.Max(0, exp);
        MarkDirty();
        return true;
    }

    public int UnlockAllSkills(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        UserSkillCollectionData data = LoadAndInitialize(skillDefinitions);
        if (data?.skills == null)
        {
            return 0;
        }

        int changedCount = 0;
        foreach (SkillProgressData progressData in data.skills)
        {
            if (progressData == null || progressData.isOwned)
            {
                continue;
            }

            progressData.isOwned = true;
            changedCount++;
        }

        if (changedCount > 0)
        {
            MarkDirty();
        }

        return changedCount;
    }

    public bool TryUpgrade(IEnumerable<SkillDefinitionSO> skillDefinitions, int skillId, int requiredExp, int maxLevel)
    {
        SkillProgressData progressData = GetProgress(skillDefinitions, skillId);
        if (progressData == null)
        {
            return false;
        }

        int safeMaxLevel = Mathf.Max(NewPlayerBaselineV2.MinimumSkillLevel, maxLevel);
        int safeRequiredExp = Mathf.Max(1, requiredExp);
        if (!progressData.isOwned || progressData.level >= safeMaxLevel || progressData.exp < safeRequiredExp)
        {
            return false;
        }

        progressData.level = Mathf.Min(progressData.level + 1, safeMaxLevel);
        progressData.exp = Mathf.Max(0, progressData.exp - safeRequiredExp);
        MarkDirty();
        return true;
    }

    UserSkillCollectionData GetOrLoadData()
    {
        ThrowIfServerOnlySnapshotWasNotApplied();
        if (cachedData == null)
        {
            cachedData = dataStore != null
                ? dataStore.LoadBlocking()
                : new UserSkillCollectionData();
        }

        return cachedData;
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
    }

    void ThrowIfServerOnlySnapshotWasNotApplied()
    {
        if (BackendSession.UsesServerOnlyStorage && cachedData == null)
        {
            throw new System.InvalidOperationException(
                "SERVER_ONLY_V1 skill progress must be initialized from the startup economy snapshot.");
        }
    }

    static bool EnsureSkillProgressEntries(UserSkillCollectionData data, IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        if (data == null || skillDefinitions == null)
        {
            return false;
        }

        data.skills ??= new();

        Dictionary<int, SkillProgressData> progressBySkillId = new();
        foreach (SkillProgressData skillProgressData in data.skills)
        {
            if (skillProgressData == null)
            {
                continue;
            }

            progressBySkillId[skillProgressData.skillId] = skillProgressData;
        }

        bool hasChanged = false;
        foreach (SkillDefinitionSO skillDefinition in skillDefinitions)
        {
            if (skillDefinition == null)
            {
                continue;
            }

            if (progressBySkillId.TryGetValue(skillDefinition.SkillId, out SkillProgressData existingProgressData))
            {
                continue;
            }

            SkillProgressData newProgressData = CreateDefaultProgressData(skillDefinition);
            data.skills.Add(newProgressData);
            progressBySkillId.Add(newProgressData.skillId, newProgressData);
            hasChanged = true;
        }

        return hasChanged;
    }

    static SkillProgressData FindSkillProgress(UserSkillCollectionData data, int skillId)
    {
        if (data == null || data.skills == null)
        {
            return null;
        }

        foreach (SkillProgressData skillProgressData in data.skills)
        {
            if (skillProgressData != null && skillProgressData.skillId == skillId)
            {
                return skillProgressData;
            }
        }

        return null;
    }

    static SkillProgressData CreateDefaultProgressData(SkillDefinitionSO skillDefinition)
    {
        int skillId = skillDefinition != null ? skillDefinition.SkillId : 0;
        return new SkillProgressData
        {
            skillId = Mathf.Max(0, skillId),
            isOwned = skillDefinition != null && skillDefinition.OwnedOnFirstLaunch,
            level = NewPlayerBaselineV2.MinimumSkillLevel,
            exp = 0
        };
    }

    static UserSkillCollectionData CreateInitialData(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        UserSkillCollectionData data = new();
        EnsureSkillProgressEntries(data, skillDefinitions);
        return data;
    }
}
