using System;
using System.Collections.Generic;
using UnityEngine;

public enum FireBulletTraitType
{
    Damage = 0,
    Cooldown = 1,
    BurnEffect = 2,
    ShockWave = 3
}

[Serializable]
public struct FireBulletTraitLevelEffect
{
    [SerializeField, Range(0, 5)] int level;
    [SerializeField] TraitPresentationData presentation;
    [SerializeField] float attackPowerBonusPercent;
    [SerializeField] float cooldownReductionPercent;
    [SerializeField] float projectileSpeedFlat;
    [SerializeField] float projectileLifeTimeFlat;
    [SerializeField] int penetrationBonus;
    [SerializeField] bool enableBurnEffect;
    [SerializeField] float burnDamageBonusPercent;
    [SerializeField] float burnDurationFlat;
    [SerializeField] float burnTickIntervalFlat;
    [SerializeField] bool enableShockWave;
    [SerializeField] float shockWaveRadius;
    [SerializeField] float shockWaveDamageCoefficientPercent;

    public int Level => level;
    public TraitPresentationData Presentation => presentation;
    public float AttackPowerBonusPercent => attackPowerBonusPercent;
    public float CooldownReductionPercent => cooldownReductionPercent;
    public float ProjectileSpeedFlat => projectileSpeedFlat;
    public float ProjectileLifeTimeFlat => projectileLifeTimeFlat;
    public int PenetrationBonus => penetrationBonus;
    public bool EnableBurnEffect => enableBurnEffect;
    public float BurnDamageBonusPercent => burnDamageBonusPercent;
    public float BurnDurationFlat => burnDurationFlat;
    public float BurnTickIntervalFlat => burnTickIntervalFlat;
    public bool EnableShockWave => enableShockWave;
    public float ShockWaveRadius => shockWaveRadius;
    public float ShockWaveDamageCoefficientPercent => shockWaveDamageCoefficientPercent;

    public static FireBulletTraitLevelEffect CreateDamageBonus(int level, float bonusPercent)
    {
        return new FireBulletTraitLevelEffect
        {
            level = Mathf.Clamp(level, 0, 5),
            attackPowerBonusPercent = bonusPercent
        };
    }

    public static FireBulletTraitLevelEffect CreateCooldownBonus(int level, float reductionPercent)
    {
        return new FireBulletTraitLevelEffect
        {
            level = Mathf.Clamp(level, 0, 5),
            cooldownReductionPercent = reductionPercent
        };
    }

    public static FireBulletTraitLevelEffect CreateBurnEffectUnlock(int level, bool enableBurnEffect, float burnDamageBonusPercent)
    {
        return new FireBulletTraitLevelEffect
        {
            level = Mathf.Clamp(level, 0, 5),
            enableBurnEffect = enableBurnEffect,
            burnDamageBonusPercent = Mathf.Max(0f, burnDamageBonusPercent)
        };
    }

    public static FireBulletTraitLevelEffect CreateShockWaveUnlock(
        int level,
        bool enableShockWave,
        float shockWaveRadius,
        float shockWaveDamageCoefficientPercent)
    {
        return new FireBulletTraitLevelEffect
        {
            level = Mathf.Clamp(level, 0, 5),
            enableShockWave = enableShockWave,
            shockWaveRadius = Mathf.Max(0f, shockWaveRadius),
            shockWaveDamageCoefficientPercent = Mathf.Max(0f, shockWaveDamageCoefficientPercent)
        };
    }
}

public class FireBulletUpgradeManager : MonoBehaviour
{
    const string SkillKey = "FireBullet";
    const int MaxTraitLevel = 5;

    [Serializable]
    struct TraitDefinition
    {
        [SerializeField] public FireBulletTraitType traitType;
        [SerializeField, Range(0, MaxTraitLevel)] public int startLevel;
        [SerializeField] public List<FireBulletTraitLevelEffect> levelEffects;

        public FireBulletTraitType TraitType => traitType;
        public int StartLevel => Mathf.Clamp(startLevel, 0, MaxTraitLevel);
        public List<FireBulletTraitLevelEffect> LevelEffects => levelEffects;
    }

    [SerializeField] SkillTraitManager skillTraitManager;
    [SerializeField] BulletData targetBulletData;
    [SerializeField] FireBulletSkillController targetSkillController;
    [SerializeField] FireBulletRuntimeStats currentRuntimeStats;
    [SerializeField] List<TraitDefinition> traitDefinitions = new()
    {
        new TraitDefinition
        {
            traitType = FireBulletTraitType.Damage,
            startLevel = 0,
            levelEffects = BuildDamageTable()
        },
        new TraitDefinition
        {
            traitType = FireBulletTraitType.Cooldown,
            startLevel = 0,
            levelEffects = BuildCooldownTable()
        },
        new TraitDefinition
        {
            traitType = FireBulletTraitType.BurnEffect,
            startLevel = 0,
            levelEffects = BuildBurnEffectTable()
        },
        new TraitDefinition
        {
            traitType = FireBulletTraitType.ShockWave,
            startLevel = 0,
            levelEffects = BuildShockWaveTable()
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

    public int GetLevel(FireBulletTraitType traitType)
    {
        return skillTraitManager != null ? skillTraitManager.GetLevel(SkillKey, (int)traitType) : 0;
    }

    public bool CanUpgrade(FireBulletTraitType traitType)
    {
        return skillTraitManager != null && skillTraitManager.CanUpgrade(SkillKey, (int)traitType);
    }

    public bool TryUpgrade(FireBulletTraitType traitType)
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

    public bool TryGetRandomUpgradeableTrait(out FireBulletTraitType traitType)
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

        traitType = (FireBulletTraitType)upgradeableTraitIds[UnityEngine.Random.Range(0, upgradeableTraitIds.Count)];
        return true;
    }

    public void ResetTraitsForWave()
    {
        skillTraitManager?.ResetSkill(SkillKey);
        RebuildRuntimeStats();
    }

    public FireBulletRuntimeStats GetRuntimeStats()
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
                new() { traitType = FireBulletTraitType.Damage, startLevel = 0, levelEffects = BuildDamageTable() },
                new() { traitType = FireBulletTraitType.Cooldown, startLevel = 0, levelEffects = BuildCooldownTable() },
                new() { traitType = FireBulletTraitType.BurnEffect, startLevel = 0, levelEffects = BuildBurnEffectTable() },
                new() { traitType = FireBulletTraitType.ShockWave, startLevel = 0, levelEffects = BuildShockWaveTable() }
            };
            return;
        }

        for (int index = 0; index < traitDefinitions.Count; index++)
        {
            TraitDefinition traitDefinition = traitDefinitions[index];
            if (traitDefinition.LevelEffects == null || traitDefinition.LevelEffects.Count == 0)
            {
                traitDefinition.levelEffects = BuildDefaultLevelEffects(traitDefinition.TraitType);
                traitDefinitions[index] = traitDefinition;
            }
        }

        EnsureMissingTraitDefinition(FireBulletTraitType.Damage);
        EnsureMissingTraitDefinition(FireBulletTraitType.Cooldown);
        EnsureMissingTraitDefinition(FireBulletTraitType.BurnEffect);
        EnsureMissingTraitDefinition(FireBulletTraitType.ShockWave);
    }

    void RebuildRuntimeStats()
    {
        currentRuntimeStats = BuildRuntimeStats();
        targetSkillController?.RefreshRuntimeValues();
    }

    FireBulletRuntimeStats BuildRuntimeStats()
    {
        float baseBurnDamageCoefficientPercent = targetSkillController != null ? targetSkillController.BaseBurnDamageCoefficientPercent : 0f;
        float baseBurnDuration = targetSkillController != null ? targetSkillController.BaseBurnDuration : 0f;
        float baseBurnTickInterval = targetSkillController != null ? targetSkillController.BaseBurnTickInterval : 0.5f;

        FireBulletRuntimeStats runtimeStats = FireBulletRuntimeStats.CreateFromBulletData(
            targetBulletData,
            baseBurnDamageCoefficientPercent,
            baseBurnDuration,
            baseBurnTickInterval);

        foreach (TraitDefinition traitDefinition in traitDefinitions)
        {
            if (traitDefinition.LevelEffects == null || traitDefinition.LevelEffects.Count == 0)
            {
                continue;
            }

            int currentLevel = GetLevel(traitDefinition.TraitType);
            if (!TryGetLevelEffect(traitDefinition, currentLevel, out FireBulletTraitLevelEffect effect))
            {
                continue;
            }

            runtimeStats.ApplyEffect(effect);
        }

        return runtimeStats;
    }

    static bool TryGetLevelEffect(TraitDefinition traitDefinition, int level, out FireBulletTraitLevelEffect effect)
    {
        foreach (FireBulletTraitLevelEffect levelEffect in traitDefinition.LevelEffects)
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

    static List<FireBulletTraitLevelEffect> BuildDamageTable()
    {
        List<FireBulletTraitLevelEffect> levelEffects = new(MaxTraitLevel + 1);
        for (int level = 0; level <= MaxTraitLevel; level++)
        {
            levelEffects.Add(FireBulletTraitLevelEffect.CreateDamageBonus(level, 40f * level));
        }

        return levelEffects;
    }

    static List<FireBulletTraitLevelEffect> BuildCooldownTable()
    {
        List<FireBulletTraitLevelEffect> levelEffects = new(MaxTraitLevel + 1);
        for (int level = 0; level <= MaxTraitLevel; level++)
        {
            levelEffects.Add(FireBulletTraitLevelEffect.CreateCooldownBonus(level, 15f * level));
        }

        return levelEffects;
    }

    static List<FireBulletTraitLevelEffect> BuildBurnEffectTable()
    {
        return new List<FireBulletTraitLevelEffect>
        {
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(0, false, 0),
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(1, true, 0f),
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(2, true, 10f),
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(3, true, 20f),
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(4, true, 30f),
            FireBulletTraitLevelEffect.CreateBurnEffectUnlock(5, true, 40f)
        };
    }

    static List<FireBulletTraitLevelEffect> BuildShockWaveTable()
    {
        return new List<FireBulletTraitLevelEffect>
        {
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(0, false, 0f, 0f),
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(1, true, 1.2f, 40f),
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(2, true, 1.4f, 55f),
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(3, true, 1.6f, 70f),
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(4, true, 1.8f, 85f),
            FireBulletTraitLevelEffect.CreateShockWaveUnlock(5, true, 2.0f, 100f)
        };
    }

    static List<FireBulletTraitLevelEffect> BuildDefaultLevelEffects(FireBulletTraitType traitType)
    {
        return traitType switch
        {
            FireBulletTraitType.Damage => BuildDamageTable(),
            FireBulletTraitType.Cooldown => BuildCooldownTable(),
            FireBulletTraitType.BurnEffect => BuildBurnEffectTable(),
            FireBulletTraitType.ShockWave => BuildShockWaveTable(),
            _ => new List<FireBulletTraitLevelEffect>()
        };
    }

    void EnsureMissingTraitDefinition(FireBulletTraitType traitType)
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
            targetSkillController = GetComponentInParent<FireBulletSkillController>();
        }

        if (targetSkillController == null)
        {
            targetSkillController = FindFirstObjectByType<FireBulletSkillController>();
        }
    }
}
