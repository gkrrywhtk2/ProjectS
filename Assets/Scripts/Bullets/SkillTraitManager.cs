using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class RuntimeSkillTraitLevel
{
    [SerializeField] int traitId;
    [SerializeField, Min(0)] int currentLevel;
    [SerializeField, Min(0)] int maxLevel = 5;

    public int TraitId => traitId;
    public int CurrentLevel => currentLevel;
    public int MaxLevel => Mathf.Max(0, maxLevel);
    public bool CanUpgrade => CurrentLevel < MaxLevel;

    public void Configure(int newTraitId, int startLevel, int newMaxLevel)
    {
        traitId = newTraitId;
        maxLevel = Mathf.Max(0, newMaxLevel);
        currentLevel = Mathf.Clamp(startLevel, 0, MaxLevel);
    }

    public void SetLevel(int level)
    {
        currentLevel = Mathf.Clamp(level, 0, MaxLevel);
    }

    public void SetMaxLevel(int newMaxLevel)
    {
        maxLevel = Mathf.Max(0, newMaxLevel);
        currentLevel = Mathf.Clamp(currentLevel, 0, MaxLevel);
    }
}

[Serializable]
public class RuntimeSkillTraitSet
{
    [SerializeField] string skillId = "Skill";
    [SerializeField] List<RuntimeSkillTraitLevel> traitLevels = new();

    public string SkillId => skillId;
    public List<RuntimeSkillTraitLevel> TraitLevels => traitLevels;

    public void SetSkillId(string newSkillId)
    {
        skillId = newSkillId;
    }

    public RuntimeSkillTraitLevel FindTraitLevel(int traitId)
    {
        foreach (RuntimeSkillTraitLevel traitLevel in traitLevels)
        {
            if (traitLevel != null && traitLevel.TraitId == traitId)
            {
                return traitLevel;
            }
        }

        return null;
    }
}

public class SkillTraitManager : MonoBehaviour
{
    [SerializeField] List<RuntimeSkillTraitSet> runtimeSkillTraits = new();

    public event Action<string, int, int> TraitLevelChanged;
    public int GetLevel(string skillId, int traitId)
    {
        RuntimeSkillTraitLevel traitLevel = FindTraitLevel(skillId, traitId);
        return traitLevel != null ? traitLevel.CurrentLevel : 0;
    }

    public int GetMaxLevel(string skillId, int traitId)
    {
        RuntimeSkillTraitLevel traitLevel = FindTraitLevel(skillId, traitId);
        return traitLevel != null ? traitLevel.MaxLevel : 0;
    }

    public bool CanUpgrade(string skillId, int traitId)
    {
        RuntimeSkillTraitLevel traitLevel = FindTraitLevel(skillId, traitId);
        return traitLevel != null && traitLevel.CanUpgrade;
    }

    public bool TryUpgrade(string skillId, int traitId)
    {
        RuntimeSkillTraitLevel traitLevel = FindTraitLevel(skillId, traitId);
        if (traitLevel == null || !traitLevel.CanUpgrade)
        {
            return false;
        }

        int newLevel = traitLevel.CurrentLevel + 1;
        traitLevel.SetLevel(newLevel);
        TraitLevelChanged?.Invoke(skillId, traitId, traitLevel.CurrentLevel);
        return true;
    }

    public bool SetLevel(string skillId, int traitId, int level)
    {
        RuntimeSkillTraitLevel traitLevel = FindTraitLevel(skillId, traitId);
        if (traitLevel == null)
        {
            return false;
        }

        int previousLevel = traitLevel.CurrentLevel;
        traitLevel.SetLevel(level);

        if (previousLevel == traitLevel.CurrentLevel)
        {
            return false;
        }

        TraitLevelChanged?.Invoke(skillId, traitId, traitLevel.CurrentLevel);
        return true;
    }

    public void EnsureTrait(string skillId, int traitId, int startLevel, int maxLevel)
    {
        if (string.IsNullOrWhiteSpace(skillId))
        {
            return;
        }

        RuntimeSkillTraitSet skillTraitSet = FindSkillTraitSet(skillId);
        if (skillTraitSet == null)
        {
            skillTraitSet = new RuntimeSkillTraitSet();
            skillTraitSet.SetSkillId(skillId);
            runtimeSkillTraits.Add(skillTraitSet);
        }

        RuntimeSkillTraitLevel traitLevel = skillTraitSet.FindTraitLevel(traitId);
        if (traitLevel != null)
        {
            traitLevel.SetMaxLevel(maxLevel);
            return;
        }

        RuntimeSkillTraitLevel newTraitLevel = new();
        newTraitLevel.Configure(traitId, startLevel, maxLevel);
        skillTraitSet.TraitLevels.Add(newTraitLevel);
    }

    public void ResetSkill(string skillId)
    {
        RuntimeSkillTraitSet skillTraitSet = FindSkillTraitSet(skillId);
        if (skillTraitSet == null)
        {
            return;
        }

        foreach (RuntimeSkillTraitLevel traitLevel in skillTraitSet.TraitLevels)
        {
            if (traitLevel == null)
            {
                continue;
            }

            traitLevel.SetLevel(0);
            TraitLevelChanged?.Invoke(skillId, traitLevel.TraitId, traitLevel.CurrentLevel);
        }
    }

    public void GetUpgradeableTraitIds(string skillId, List<int> results)
    {
        if (results == null)
        {
            return;
        }

        results.Clear();

        RuntimeSkillTraitSet skillTraitSet = FindSkillTraitSet(skillId);
        if (skillTraitSet == null)
        {
            return;
        }

        foreach (RuntimeSkillTraitLevel traitLevel in skillTraitSet.TraitLevels)
        {
            if (traitLevel != null && traitLevel.CanUpgrade)
            {
                results.Add(traitLevel.TraitId);
            }
        }
    }

    void OnValidate()
    {
        foreach (RuntimeSkillTraitSet skillTraitSet in runtimeSkillTraits)
        {
            if (skillTraitSet == null)
            {
                continue;
            }

            foreach (RuntimeSkillTraitLevel traitLevel in skillTraitSet.TraitLevels)
            {
                if (traitLevel == null)
                {
                    continue;
                }

                traitLevel.SetMaxLevel(traitLevel.MaxLevel);
                traitLevel.SetLevel(traitLevel.CurrentLevel);
            }
        }
    }

    RuntimeSkillTraitSet FindSkillTraitSet(string skillId)
    {
        foreach (RuntimeSkillTraitSet skillTraitSet in runtimeSkillTraits)
        {
            if (skillTraitSet != null &&
                string.Equals(skillTraitSet.SkillId, skillId, StringComparison.Ordinal))
            {
                return skillTraitSet;
            }
        }

        return null;
    }

    RuntimeSkillTraitLevel FindTraitLevel(string skillId, int traitId)
    {
        RuntimeSkillTraitSet skillTraitSet = FindSkillTraitSet(skillId);
        return skillTraitSet != null ? skillTraitSet.FindTraitLevel(traitId) : null;
    }
}
