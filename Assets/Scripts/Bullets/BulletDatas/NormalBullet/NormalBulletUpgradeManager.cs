using System;
using System.Collections.Generic;
using UnityEngine;

public enum NormalBulletTraitType
{
    AttackPower = 0,
    AttackSpeed = 1,
    ProjectileCount = 2
}

[Serializable]
public struct NormalBulletTraitLevelEffect
{
    [SerializeField, Range(0, 5)] int level;
    [SerializeField] TraitPresentationData presentation;
    [SerializeField] float attackPowerBonusPercent;
    [SerializeField] float attackSpeedBonusPercent;
    [SerializeField] float projectileSpeedFlat;
    [SerializeField] float projectileLifeTimeFlat;
    [SerializeField] int penetrationBonus;
    [SerializeField] int projectileCountBonus;
    [SerializeField] bool enableShockwave;
    [SerializeField] float shockwaveRadius;
    [SerializeField] int shockwaveDamage;

    public int Level => level;
    public TraitPresentationData Presentation => presentation;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float AttackSpeedBonusPercent => attackSpeedBonusPercent;
    public float ProjectileSpeedFlat => projectileSpeedFlat;
    public float ProjectileLifeTimeFlat => projectileLifeTimeFlat;
    public int PenetrationBonus => penetrationBonus;
    public int ProjectileCountBonus => projectileCountBonus;
    public bool EnableShockwave => enableShockwave;
    public float ShockwaveRadius => shockwaveRadius;
    public int ShockwaveDamage => shockwaveDamage;

    public static NormalBulletTraitLevelEffect CreateStatBonus(int level, NormalBulletTraitType traitType, float bonusPercent)
    {
        NormalBulletTraitLevelEffect effect = new()
        {
            level = Mathf.Clamp(level, 0, 5)
        };

        if (traitType == NormalBulletTraitType.AttackPower)
        {
            effect.attackPowerBonusPercent = bonusPercent;
        }
        else if (traitType == NormalBulletTraitType.AttackSpeed)
        {
            effect.attackSpeedBonusPercent = bonusPercent;
        }

        return effect;
    }

    public static NormalBulletTraitLevelEffect CreateProjectileCountBonus(int level, int projectileCountBonus)
    {
        return new NormalBulletTraitLevelEffect
        {
            level = Mathf.Clamp(level, 0, 5),
            projectileCountBonus = Mathf.Max(0, projectileCountBonus)
        };
    }
}

public class NormalBulletUpgradeManager : MonoBehaviour
{
    const string SkillKey = "NormalBullet";
    const int MaxTraitLevel = 5;

    [Serializable]
    struct TraitDefinition
    {
        [SerializeField] public NormalBulletTraitType traitType;
        [SerializeField, Range(0, MaxTraitLevel)] public int startLevel;
        [SerializeField] public List<NormalBulletTraitLevelEffect> levelEffects;

        public NormalBulletTraitType TraitType => traitType;
        public int StartLevel => Mathf.Clamp(startLevel, 0, MaxTraitLevel);
        public List<NormalBulletTraitLevelEffect> LevelEffects => levelEffects;
    }

    [SerializeField] SkillTraitManager skillTraitManager;
    [SerializeField] BulletData targetBulletData;
    [SerializeField] NormalBulletSkillController targetSkillController;
    [SerializeField] NormalBulletRuntimeStats currentRuntimeStats;
    [SerializeField] List<TraitDefinition> traitDefinitions = new()
    {
        new TraitDefinition
        {
            traitType = NormalBulletTraitType.AttackPower,
            startLevel = 0,
            levelEffects = BuildAttackPowerTable()
        },
        new TraitDefinition
        {
            traitType = NormalBulletTraitType.AttackSpeed,
            startLevel = 0,
            levelEffects = BuildAttackSpeedTable()
        },
        new TraitDefinition
        {
            traitType = NormalBulletTraitType.ProjectileCount,
            startLevel = 0,
            levelEffects = BuildProjectileCountTable()
        }
    };

    readonly List<int> upgradeableTraitIds = new();

    void Awake()
    {
        CacheReferences();
        EnsureTraitTables();
        InitializeRuntimeTraits();
        RebuildRuntimeStats();
    }

    void OnValidate()
    {
        CacheReferences();
        EnsureTraitTables();
        RebuildRuntimeStats();
    }

    public int GetLevel(NormalBulletTraitType traitType)
    {
        return skillTraitManager != null ? skillTraitManager.GetLevel(SkillKey, (int)traitType) : 0;
    }

    public bool CanUpgrade(NormalBulletTraitType traitType)
    {
        return skillTraitManager != null && skillTraitManager.CanUpgrade(SkillKey, (int)traitType);
    }

    public bool TryUpgrade(NormalBulletTraitType traitType)
    {
        if (skillTraitManager == null)
        {
            return false;
        }

        bool hasUpgraded = skillTraitManager.TryUpgrade(SkillKey, (int)traitType);
        if (hasUpgraded)
        {
            RebuildRuntimeStats();
        }

        return hasUpgraded;
    }

    public bool TryGetRandomUpgradeableTrait(out NormalBulletTraitType traitType)
    {
        traitType = default;
        if (skillTraitManager == null)
        {
            return false;
        }

        skillTraitManager.GetUpgradeableTraitIds(SkillKey, upgradeableTraitIds);
        if (upgradeableTraitIds.Count == 0)
        {
            return false;
        }

        int randomIndex = UnityEngine.Random.Range(0, upgradeableTraitIds.Count);
        traitType = (NormalBulletTraitType)upgradeableTraitIds[randomIndex];
        return true;
    }

    public bool TryUpgradeRandomTrait(out NormalBulletTraitType upgradedTrait)
    {
        upgradedTrait = default;
        if (!TryGetRandomUpgradeableTrait(out NormalBulletTraitType selectedTrait))
        {
            return false;
        }

        if (!TryUpgrade(selectedTrait))
        {
            return false;
        }

        upgradedTrait = selectedTrait;
        return true;
    }

    public void ResetTraitsForWave()
    {
        skillTraitManager?.ResetSkill(SkillKey);
        RebuildRuntimeStats();
    }

    public bool AppliesTo(BulletData bulletData)
    {
        return bulletData != null && targetBulletData == bulletData;
    }

    public float GetAttackPowerBonusPercent()
    {
        return GetRuntimeStats().AttackPowerBonusPercent;
    }

    public float GetAttackSpeedBonusPercent()
    {
        return GetRuntimeStats().AttackSpeedBonusPercent;
    }

    public float GetAttackPowerMultiplier()
    {
        return GetRuntimeStats().AttackPowerMultiplier;
    }

    public float GetAttackSpeedMultiplier()
    {
        return GetRuntimeStats().AttackSpeedMultiplier;
    }

    public NormalBulletRuntimeStats GetRuntimeStats()
    {
        currentRuntimeStats = BuildRuntimeStats();
        return currentRuntimeStats;
    }

    void InitializeRuntimeTraits()
    {
        if (skillTraitManager == null)
        {
            return;
        }

        foreach (TraitDefinition traitDefinition in traitDefinitions)
        {
            skillTraitManager.EnsureTrait(
                SkillKey,
                (int)traitDefinition.TraitType,
                traitDefinition.StartLevel,
                MaxTraitLevel);
        }
    }

    void EnsureTraitTables()
    {
        if (traitDefinitions == null || traitDefinitions.Count == 0)
        {
            traitDefinitions = new List<TraitDefinition>
            {
                new()
                {
                    traitType = NormalBulletTraitType.AttackPower,
                    startLevel = 0,
                    levelEffects = BuildAttackPowerTable()
                },
                new()
                {
                    traitType = NormalBulletTraitType.AttackSpeed,
                    startLevel = 0,
                    levelEffects = BuildAttackSpeedTable()
                },
                new()
                {
                    traitType = NormalBulletTraitType.ProjectileCount,
                    startLevel = 0,
                    levelEffects = BuildProjectileCountTable()
                }
            };
            return;
        }

        for (int index = 0; index < traitDefinitions.Count; index++)
        {
            TraitDefinition traitDefinition = traitDefinitions[index];
            if (traitDefinition.levelEffects == null || traitDefinition.levelEffects.Count == 0)
            {
                traitDefinition.levelEffects = BuildDefaultLevelEffects(traitDefinition.TraitType);
                traitDefinitions[index] = traitDefinition;
            }
        }

        EnsureMissingTraitDefinition(NormalBulletTraitType.AttackPower);
        EnsureMissingTraitDefinition(NormalBulletTraitType.AttackSpeed);
        EnsureMissingTraitDefinition(NormalBulletTraitType.ProjectileCount);
    }

    void RebuildRuntimeStats()
    {
        currentRuntimeStats = BuildRuntimeStats();
        targetSkillController?.RefreshRuntimeValues();
    }

    NormalBulletRuntimeStats BuildRuntimeStats()
    {
        NormalBulletRuntimeStats runtimeStats = NormalBulletRuntimeStats.CreateFromBulletData(targetBulletData);

        foreach (TraitDefinition traitDefinition in traitDefinitions)
        {
            if (traitDefinition.LevelEffects == null || traitDefinition.LevelEffects.Count == 0)
            {
                continue;
            }

            int currentLevel = GetLevel(traitDefinition.TraitType);
            if (!TryGetLevelEffect(traitDefinition, currentLevel, out NormalBulletTraitLevelEffect effect))
            {
                continue;
            }

            runtimeStats.ApplyEffect(effect);
        }

        return runtimeStats;
    }

    static bool TryGetLevelEffect(
        TraitDefinition traitDefinition,
        int level,
        out NormalBulletTraitLevelEffect effect)
    {
        foreach (NormalBulletTraitLevelEffect levelEffect in traitDefinition.LevelEffects)
        {
            if (levelEffect.Level != level)
            {
                continue;
            }

            effect = levelEffect;
            return true;
        }

        effect = default;
        return false;
    }

    static List<NormalBulletTraitLevelEffect> BuildAttackPowerTable()
    {
        List<NormalBulletTraitLevelEffect> levelEffects = new(MaxTraitLevel + 1);
        for (int level = 0; level <= MaxTraitLevel; level++)
        {
            levelEffects.Add(NormalBulletTraitLevelEffect.CreateStatBonus(
                level,
                NormalBulletTraitType.AttackPower,
                40f * level));
        }

        return levelEffects;
    }

    static List<NormalBulletTraitLevelEffect> BuildAttackSpeedTable()
    {
        List<NormalBulletTraitLevelEffect> levelEffects = new(MaxTraitLevel + 1);
        for (int level = 0; level <= MaxTraitLevel; level++)
        {
            levelEffects.Add(NormalBulletTraitLevelEffect.CreateStatBonus(
                level,
                NormalBulletTraitType.AttackSpeed,
                30f * level));
        }

        return levelEffects;
    }

    static List<NormalBulletTraitLevelEffect> BuildProjectileCountTable()
    {
        List<NormalBulletTraitLevelEffect> levelEffects = new(MaxTraitLevel + 1);
        for (int level = 0; level <= MaxTraitLevel; level++)
        {
            levelEffects.Add(NormalBulletTraitLevelEffect.CreateProjectileCountBonus(level, level));
        }

        return levelEffects;
    }

    static List<NormalBulletTraitLevelEffect> BuildDefaultLevelEffects(
        NormalBulletTraitType traitType)
    {
        return traitType switch
        {
            NormalBulletTraitType.AttackPower => BuildAttackPowerTable(),
            NormalBulletTraitType.AttackSpeed => BuildAttackSpeedTable(),
            NormalBulletTraitType.ProjectileCount => BuildProjectileCountTable(),
            _ => new List<NormalBulletTraitLevelEffect>()
        };
    }

    void EnsureMissingTraitDefinition(NormalBulletTraitType traitType)
    {
        foreach (TraitDefinition traitDefinition in traitDefinitions)
        {
            if (traitDefinition.TraitType == traitType)
            {
                return;
            }
        }

        traitDefinitions.Add(new TraitDefinition
        {
            traitType = traitType,
            startLevel = 0,
            levelEffects = BuildDefaultLevelEffects(traitType)
        });
    }

    void CacheReferences()
    {
        if (skillTraitManager == null)
        {
            skillTraitManager = GetComponentInParent<SkillTraitManager>();
        }

        if (skillTraitManager == null)
        {
            skillTraitManager = FindFirstObjectByType<SkillTraitManager>();
        }

        if (targetSkillController == null)
        {
            targetSkillController = GetComponentInParent<NormalBulletSkillController>();
        }

        if (targetSkillController == null)
        {
            targetSkillController = FindFirstObjectByType<NormalBulletSkillController>();
        }
    }
}
