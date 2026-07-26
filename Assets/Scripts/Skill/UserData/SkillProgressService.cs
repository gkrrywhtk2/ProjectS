using System.Collections.Generic;
using UnityEngine;

public class SkillProgressService
{
    readonly ISkillProgressDataStore dataStore;
    UserSkillCollectionData cachedData;
    bool hasUnsavedChanges;

    public bool HasUnsavedChanges => hasUnsavedChanges;

    public SkillProgressService(ISkillProgressDataStore dataStore)
    {
        this.dataStore = dataStore;
    }

    public UserSkillCollectionData LoadAndInitialize(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        UserSkillCollectionData data = GetOrLoadData();
        if (EnsureSkillProgressEntries(data, skillDefinitions))
        {
            MarkDirty();
        }

        return data;
    }

    public UserSkillCollectionData Load(IEnumerable<SkillDefinitionSO> skillDefinitions)
    {
        cachedData = dataStore != null
            ? dataStore.Load()
            : new UserSkillCollectionData();

        hasUnsavedChanges = EnsureSkillProgressEntries(cachedData, skillDefinitions);
        return cachedData;
    }

    public void Save()
    {
        if (cachedData == null)
        {
            return;
        }

        dataStore?.Save(cachedData);
        hasUnsavedChanges = false;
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

        progressData.exp = Mathf.Max(0, progressData.exp + amount);
        progressData.isOwned = true;
        MarkDirty();
        return true;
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

        int safeMaxLevel = Mathf.Max(1, maxLevel);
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
        if (cachedData == null)
        {
            cachedData = dataStore != null
                ? dataStore.Load()
                : new UserSkillCollectionData();
        }

        return cachedData;
    }

    void MarkDirty()
    {
        hasUnsavedChanges = true;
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
                if (!existingProgressData.isOwned)
                {
                    existingProgressData.isOwned = true;
                    hasChanged = true;
                }

                continue;
            }

            SkillProgressData newProgressData = CreateDefaultProgressData(skillDefinition.SkillId);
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

    static SkillProgressData CreateDefaultProgressData(int skillId)
    {
        return new SkillProgressData
        {
            skillId = Mathf.Max(0, skillId),
            isOwned = true,
            level = 0,
            exp = 0
        };
    }
}
