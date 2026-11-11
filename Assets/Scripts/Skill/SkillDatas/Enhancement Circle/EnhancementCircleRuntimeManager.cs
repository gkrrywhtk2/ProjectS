using System.Collections.Generic;
using UnityEngine;

public class EnhancementCircleRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    const string BuffModifierSourceName = "Skill.EnhancementCircle";

    [Header("Skill")]
    [SerializeField] private int skillId = 10;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private EnhancementCircleTraitDatabase traitDatabase = new();

    [Header("References")]
    [SerializeField] private EnhancementCircle enhancementCirclePrefab;
    [SerializeField] private EnhancementCircle sceneCircle;
    [SerializeField] private Transform circleParent;
    [SerializeField] private HeroStatController heroStatController;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField, Min(0.05f)] private float baseCooldown = 15f;
    [SerializeField, Min(0.1f)] private float duration = 5f;
    [SerializeField, Min(0.1f)] private float visualScaleMultiplier = 1f;
    [SerializeField] private Vector3 circleSpawnPosition = new(0f, 0.5f, 0f);
    [SerializeField, Min(0f)] private float endVisualShrinkDuration = 0.25f;

    [Header("Buff Stats")]
    [SerializeField, Min(0f)] private float attackPowerBonusPercent = 15f;
    [SerializeField, Min(0f)] private float attackSpeedBonusPercent = 10f;
    [SerializeField, Min(0f)] private float criticalChanceBonusPercent = 5f;
    [SerializeField, Min(0f)] private float criticalDamageBonusPercent = 20f;

    [Header("Runtime Bonuses")]
    [SerializeField] private float traitAttackPowerBonusPercent;
    [SerializeField] private float traitDurationBonus;
    [SerializeField] private float traitCriticalDamageBonusPercent;
    [SerializeField] private float traitCriticalChanceBonusPercent;
    [SerializeField] private float permanentAttackPowerBonusPercent;
    [SerializeField] private float permanentAttackSpeedBonusPercent;
    [SerializeField] private float permanentCriticalChanceBonusPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;
    [SerializeField] private float permanentDurationBonus;
    [SerializeField] private float permanentCooldownReductionPercent;

    float cooldownTimer;
    float activeTimer;
    EnhancementCircle activeCircle;
    bool isBuffActive;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => isBuffActive;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

    public float FinalCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f) / GetAttackSpeedMultiplier());

    public float FinalDuration =>
        Mathf.Max(0.1f, duration + traitDurationBonus + permanentDurationBonus);

    public float FinalAttackPowerBonusPercent =>
        Mathf.Max(0f, attackPowerBonusPercent + traitAttackPowerBonusPercent + permanentAttackPowerBonusPercent);

    public float FinalAttackSpeedBonusPercent =>
        Mathf.Max(0f, attackSpeedBonusPercent + permanentAttackSpeedBonusPercent);

    public float FinalCriticalChanceBonusPercent =>
        Mathf.Max(0f, criticalChanceBonusPercent + traitCriticalChanceBonusPercent + permanentCriticalChanceBonusPercent);

    public float FinalCriticalDamageBonusPercent =>
        Mathf.Max(0f, criticalDamageBonusPercent + traitCriticalDamageBonusPercent + permanentCriticalDamageBonusPercent);

    void Awake()
    {
        CacheReferences();
        CacheCircle();
    }

    void Update()
    {
        if (!isActive)
        {
            EndBuff(false);
            return;
        }

        if (gameStateManager != null && !gameStateManager.IsPlaying)
        {
            return;
        }

        if (isBuffActive)
        {
            UpdateBuffTimer(Time.deltaTime);
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f)
        {
            return;
        }

        ActivateBuff();
    }

    public void SetActive(bool value)
    {
        isActive = value;
        if (!isActive)
        {
            cooldownTimer = 0f;
            EndBuff(false);
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[EnhancementCircleRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[EnhancementCircleRuntimeManager] Trait database is missing.", this);
            return false;
        }

        EnhancementCircleTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[EnhancementCircleRuntimeManager] Trait database is missing.", this);
            return;
        }

        EnhancementCircleTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[EnhancementCircleRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        traitAttackPowerBonusPercent += effect.AttackPowerBonusPercent;
        traitDurationBonus += effect.DurationBonus;
        traitCriticalDamageBonusPercent += effect.CriticalDamageBonusPercent;
        traitCriticalChanceBonusPercent += effect.CriticalChanceBonusPercent;

        if (isBuffActive)
        {
            activeTimer += effect.DurationBonus;
            ApplyBuffModifier();
        }
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.AttackPowerEnhance:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, FinalAttackPowerBonusPercent);
                return true;
            case SkillStatType.AttackSpeedEnhance:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, FinalAttackSpeedBonusPercent);
                return true;
            case SkillStatType.CriticalChanceEnhance:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, FinalCriticalChanceBonusPercent);
                return true;
            case SkillStatType.CriticalDamageEnhance:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, FinalCriticalDamageBonusPercent);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, FinalDuration, 1);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, FinalCooldown, 1);
                return true;
            default:
                valueData = default;
                return false;
        }
    }

    public void AddPermanentAttackPowerBonusPercent(float percent)
    {
        permanentAttackPowerBonusPercent += percent;
        RefreshActiveBuffModifier();
    }

    public void AddPermanentAttackSpeedBonusPercent(float percent)
    {
        permanentAttackSpeedBonusPercent += percent;
        RefreshActiveBuffModifier();
    }

    public void AddPermanentCriticalChanceBonusPercent(float percent)
    {
        permanentCriticalChanceBonusPercent += percent;
        RefreshActiveBuffModifier();
    }

    public void AddPermanentCriticalDamageBonusPercent(float percent)
    {
        permanentCriticalDamageBonusPercent += percent;
        RefreshActiveBuffModifier();
    }

    public void AddPermanentDurationBonus(float seconds)
    {
        permanentDurationBonus += seconds;
    }

    public void AddPermanentCooldownReductionPercent(float percent)
    {
        permanentCooldownReductionPercent += percent;
    }

    public void ResetPermanentEffects()
    {
        permanentAttackPowerBonusPercent = 0f;
        permanentAttackSpeedBonusPercent = 0f;
        permanentCriticalChanceBonusPercent = 0f;
        permanentCriticalDamageBonusPercent = 0f;
        permanentDurationBonus = 0f;
        permanentCooldownReductionPercent = 0f;
        RefreshActiveBuffModifier();
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
    }

    public void AddPermanentPenetrationBonus(int amount)
    {
    }

    void ActivateBuff()
    {
        activeTimer = FinalDuration;
        isBuffActive = true;
        ApplyInstantEffect();
        ApplyBuffModifier();
        EnsureCircle();
    }

    void ApplyInstantEffect()
    {
    }

    void UpdateBuffTimer(float deltaTime)
    {
        if (!isBuffActive)
        {
            return;
        }

        activeTimer -= deltaTime;
        if (activeTimer <= 0f)
        {
            EndBuff(true);
        }
    }

    void ApplyBuffModifier()
    {
        CacheReferences();

        if (heroStatController == null)
        {
            Debug.LogWarning("[EnhancementCircleRuntimeManager] HeroStatController is missing. Buff modifier was not applied.", this);
            return;
        }

        heroStatController.AddOrUpdateRuntimeModifier(
            BuffModifierSourceName,
            attackPowerPercent: FinalAttackPowerBonusPercent,
            attackSpeedPercent: FinalAttackSpeedBonusPercent,
            criticalChanceFlat: FinalCriticalChanceBonusPercent,
            criticalDamageFlat: FinalCriticalDamageBonusPercent);
    }

    void RefreshActiveBuffModifier()
    {
        if (isBuffActive)
        {
            ApplyBuffModifier();
        }
    }

    void EndBuff(bool startCooldown)
    {
        if (!isBuffActive)
        {
            return;
        }

        isBuffActive = false;
        activeTimer = 0f;

        CacheReferences();

        if (heroStatController != null)
        {
            heroStatController.RemoveRuntimeModifier(BuffModifierSourceName);
        }

        if (activeCircle != null)
        {
            activeCircle.ShrinkAndDeactivate(endVisualShrinkDuration);
        }

        if (startCooldown)
        {
            SkillAudioFeedback.ReportEnd(skillId);
            cooldownTimer = FinalCooldown;
        }
    }

    void EnsureCircle()
    {
        if (activeCircle == null)
        {
            CacheCircle();
        }

        if (activeCircle == null)
        {
            return;
        }

        Quaternion spawnRotation = enhancementCirclePrefab != null
            ? enhancementCirclePrefab.transform.rotation
            : activeCircle.transform.rotation;
        activeCircle.InitializeAt(circleSpawnPosition, spawnRotation, transform, visualScaleMultiplier);
        SkillAudioFeedback.ReportCast(skillId);
    }

    void CacheCircle()
    {
        if (activeCircle != null)
        {
            return;
        }

        if (sceneCircle == null)
        {
            sceneCircle = FindSceneCircle();
        }

        if (sceneCircle != null)
        {
            activeCircle = sceneCircle;
            activeCircle.StopAndDeactivate();
            return;
        }

        if (enhancementCirclePrefab == null)
        {
            return;
        }

        activeCircle = Instantiate(enhancementCirclePrefab, transform);
        activeCircle.StopAndDeactivate();
    }

    EnhancementCircle FindSceneCircle()
    {
        EnhancementCircle[] circles = FindObjectsByType<EnhancementCircle>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        foreach (EnhancementCircle circle in circles)
        {
            if (circle == null || circle == enhancementCirclePrefab)
            {
                continue;
            }

            if (circle.transform.IsChildOf(transform))
            {
                return circle;
            }
        }

        foreach (EnhancementCircle circle in circles)
        {
            if (circle != null && circle != enhancementCirclePrefab)
            {
                return circle;
            }
        }

        return null;
    }

    float GetAttackSpeedMultiplier()
    {
        return heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
    }

    void CacheReferences()
    {
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }

        if (circleParent == null)
        {
            HeroFinalStatus foundHeroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
            if (foundHeroFinalStatus != null)
            {
                circleParent = foundHeroFinalStatus.transform;
            }
        }

        if (heroFinalStatus == null)
        {
            if (circleParent != null)
            {
                heroFinalStatus = circleParent.GetComponent<HeroFinalStatus>();
            }

            if (heroFinalStatus == null)
            {
                heroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
            }
        }

        if (heroStatController == null)
        {
            if (circleParent != null)
            {
                heroStatController = circleParent.GetComponent<HeroStatController>();
            }

            if (heroStatController == null)
            {
                heroStatController = FindFirstObjectByType<HeroStatController>();
            }
        }
    }

    void OnDisable()
    {
        EndBuff(false);
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        duration = Mathf.Max(0.1f, duration);
        visualScaleMultiplier = Mathf.Max(0.1f, visualScaleMultiplier);
        endVisualShrinkDuration = Mathf.Max(0f, endVisualShrinkDuration);
        attackPowerBonusPercent = Mathf.Max(0f, attackPowerBonusPercent);
        attackSpeedBonusPercent = Mathf.Max(0f, attackSpeedBonusPercent);
        criticalChanceBonusPercent = Mathf.Max(0f, criticalChanceBonusPercent);
        criticalDamageBonusPercent = Mathf.Max(0f, criticalDamageBonusPercent);
    }
}
