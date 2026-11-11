using System.Collections.Generic;
using UnityEngine;

public class ElectroShockRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 2;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private ElectroShockTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private ElectroShock electroShock;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField] private float attackCoefficient = 120f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 5f;
    [SerializeField] private float baseActiveDuration = 3f;
    [SerializeField] private float baseDamageInterval = 1f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private float activeDurationBonus;
    [SerializeField] private float damageIntervalReductionPercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => electroShock != null && electroShock.IsRunning;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => IsSkillRunning ? 0f : Mathf.Max(0f, cooldownTimer);
    public ElectroShockTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier => 1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);
    public float FinalCooldown => Mathf.Max(0.05f, GetTraitAdjustedCooldown() / GetAttackSpeedMultiplier());
    public float FinalActiveDuration => Mathf.Max(0.05f, baseActiveDuration + activeDurationBonus);
    public float FinalDamageInterval =>
        Mathf.Max(0.05f, baseDamageInterval * (1f - damageIntervalReductionPercent / 100f));

    private float GetTraitAdjustedCooldown()
    {
        float totalCooldownReductionPercent = cooldownReductionPercent + permanentCooldownReductionPercent;
        return Mathf.Max(0.05f, baseCooldown * (1f - totalCooldownReductionPercent / 100f));
    }

    private float GetAttackSpeedMultiplier()
    {
        return heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
    }

    void Awake()
    {
        CacheReferences();

        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    void Update()
    {
        if (!CanRun())
        {
            return;
        }

        if (electroShock == null)
        {
            return;
        }

        if (electroShock.IsRunning)
        {
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f)
        {
            return;
        }

        Fire();
        cooldownTimer = FinalCooldown;
    }

    bool CanRun()
    {
        return isActive && (gameStateManager == null || gameStateManager.IsPlaying);
    }

    public void SetActive(bool value)
    {
        isActive = value;
        if (!isActive)
        {
            cooldownTimer = 0f;
            if (electroShock != null && electroShock.IsRunning)
            {
                electroShock.Stop();
            }
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[ElectroShockRuntimeManager] Trait database is missing.", this);
            return false;
        }

        return traitDatabase.CanUpgradeTrait(skillTraitState, traitId, nextLevel);
    }

    public void CollectTraitUpgradeCandidates(SkillTraitState skillTraitState, List<TraitUpgradeCandidate> results)
    {
        SkillTraitCandidateCollector.Collect(
            skillId,
            skillTraitState,
            traitDatabase?.Effects,
            results,
            CanUpgradeTrait);
    }

    public bool TryGetTraitPresentation(int traitId, int level, out TraitPresentationData presentation)
    {
        presentation = default;

        if (traitDatabase == null)
        {
            Debug.LogWarning("[ElectroShockRuntimeManager] Trait database is missing.", this);
            return false;
        }

        ElectroShockTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            return false;
        }

        presentation = effect.Presentation;
        return true;
    }

    public void ApplyTraitEffect(int traitId, int level)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[ElectroShockRuntimeManager] Trait database is missing.", this);
            return;
        }

        ElectroShockTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[ElectroShockRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        cooldownReductionPercent += effect.CooldownReductionPercent;
        activeDurationBonus += effect.ActiveDurationBonus;
        damageIntervalReductionPercent += effect.DamageIntervalReductionPercent;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        cooldownReductionPercent = 0f;
        activeDurationBonus = 0f;
        damageIntervalReductionPercent = 0f;
        cooldownTimer = 0f;
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.AttackPower:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, attackCoefficient * AttackPowerMultiplier);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, GetTraitAdjustedCooldown(), 1);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, FinalActiveDuration, 1);
                return true;
            case SkillStatType.DamageInterval:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, FinalDamageInterval, 2);
                return true;
            case SkillStatType.CriticalDamage:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, permanentCriticalDamageBonusPercent);
                return true;
            default:
                valueData = default;
                return false;
        }
    }

    public void ResetPermanentEffects()
    {
        permanentFinalDamageBonusPercent = 0f;
        permanentCooldownReductionPercent = 0f;
        permanentCriticalDamageBonusPercent = 0f;
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
        permanentFinalDamageBonusPercent += percent;
    }

    public void AddPermanentPenetrationBonus(int amount)
    {
    }

    public void AddPermanentCooldownReductionPercent(float percent)
    {
        permanentCooldownReductionPercent += percent;
    }

    public void AddPermanentCriticalDamageBonusPercent(float percent)
    {
        permanentCriticalDamageBonusPercent += percent;
    }

    void Fire()
    {
        Transform effectParent = muzzle != null ? muzzle : transform;
        Transform effectOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;

        if (electroShock.transform.parent != effectParent)
        {
            electroShock.transform.SetParent(effectParent, false);
        }

        electroShock.gameObject.SetActive(true);

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            effectOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        ElectroShockRuntimeData runtimeData = new(
            FinalActiveDuration,
            FinalDamageInterval,
            targetLayers);

        ElectroShockSpawnContext spawnContext = new(
            damageContext,
            runtimeData,
            effectOwnerRoot);

        electroShock.Initialize(spawnContext);
        SkillAudioFeedback.ReportCast(skillId);
    }

    void Reset()
    {
        CacheReferences();
        SetDefaultTargetLayers();
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
        attackCoefficient = Mathf.Max(0f, attackCoefficient);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        baseActiveDuration = Mathf.Max(0.05f, baseActiveDuration);
        baseDamageInterval = Mathf.Max(0.05f, baseDamageInterval);
        SetDefaultTargetLayers();
    }

    void CacheReferences()
    {
        if (muzzle == null)
        {
            muzzle = transform;
        }

        if (electroShock == null && muzzle != null)
        {
            electroShock = muzzle.GetComponentInChildren<ElectroShock>(true);
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = GetComponentInParent<HeroFinalStatus>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
        }
    }

    void SetDefaultTargetLayers()
    {
        if (targetLayers.value != 0 && targetLayers.value != -1)
        {
            return;
        }

        int monsterLayer = LayerMask.NameToLayer("Monster");
        if (monsterLayer < 0)
        {
            return;
        }

        targetLayers = 1 << monsterLayer;
    }
}
