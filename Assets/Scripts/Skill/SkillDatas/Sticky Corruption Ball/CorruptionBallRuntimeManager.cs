using System.Collections.Generic;
using UnityEngine;

public class CorruptionBallRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 4;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private CorruptionBallTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject corruptionBallPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private float spawnForwardOffset = 2f;
    [SerializeField] private bool compensateSpawnOffsetByDirection = true;
    [SerializeField] private Transform spawnForwardReference;
    [SerializeField, Range(0.1f, 1f)] private float minSpawnForwardDot = 0.35f;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 4;
    [SerializeField] private float attackCoefficient = 20f;
    [SerializeField] private float poisonAttackCoefficient = 25f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 6f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 3f;
    [SerializeField] private float projectileLifeTime = 6f;
    [SerializeField] private float baseScaleMultiplier = 1f;
    [SerializeField] private float damageTickInterval = 0.2f;
    [SerializeField] private float initialKnockbackForce = 1.2f;
    [SerializeField] private float initialKnockbackDuration = 0.1f;
    [SerializeField, Range(0f, 1f)] private float slowSpeedMultiplier = 0.5f;
    [SerializeField] private float slowDuration = 2f;
    [SerializeField] private float poisonDuration = 4f;
    [SerializeField] private float poisonTickInterval = 1f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private float sizeBonusPercent;
    [SerializeField] private bool poisonEnabled;
    [SerializeField] private float poisonDamageBonusPercent;
    [SerializeField] private float poisonDurationBonus;
    [SerializeField] private float nerveToxinDamageBonusPercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private float permanentDamageBonusPercent;
    [SerializeField] private float permanentRangeBonusPercent;
    [SerializeField] private float permanentSpeedReductionPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public CorruptionBallTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((permanentFinalDamageBonusPercent + permanentDamageBonusPercent) / 100f);

    public float PoisonAttackPowerMultiplier =>
        1f + ((poisonDamageBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalProjectileSpeed =>
        Mathf.Max(0f, projectileSpeed * (1f - permanentSpeedReductionPercent / 100f));

    public float FinalCooldown =>
        Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());

    float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - (cooldownReductionPercent + permanentCooldownReductionPercent) / 100f));

    public float FinalScaleMultiplier =>
        Mathf.Max(0.01f, baseScaleMultiplier * (1f + sizeBonusPercent / 100f) * (1f + permanentRangeBonusPercent / 100f));

    public float FinalPoisonDuration =>
        Mathf.Max(0.01f, poisonDuration + poisonDurationBonus);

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

        if (corruptionBallPrefab == null || bulletsPolling == null)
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

    public void SetActive(bool value)
    {
        isActive = value;
        if (!isActive)
        {
            cooldownTimer = 0f;
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[CorruptionBallRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[CorruptionBallRuntimeManager] Trait database is missing.", this);
            return false;
        }

        CorruptionBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[CorruptionBallRuntimeManager] Trait database is missing.", this);
            return;
        }

        CorruptionBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[CorruptionBallRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        cooldownReductionPercent += effect.CooldownReductionPercent;
        sizeBonusPercent += effect.SizeBonusPercent;
        poisonEnabled |= effect.EnablePoison;
        poisonDamageBonusPercent += effect.PoisonDamageBonusPercent;
        poisonDurationBonus += effect.PoisonDurationBonus;
        nerveToxinDamageBonusPercent += effect.NerveToxinDamageBonusPercent;
    }

    public void ResetRuntimeValues()
    {
        cooldownReductionPercent = 0f;
        sizeBonusPercent = 0f;
        poisonEnabled = false;
        poisonDamageBonusPercent = 0f;
        poisonDurationBonus = 0f;
        nerveToxinDamageBonusPercent = 0f;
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
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, SkillCooldown, 1);
                return true;
            case SkillStatType.ProjectileSpeed:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, FinalProjectileSpeed, 1);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, projectileLifeTime, 1);
                return true;
            case SkillStatType.DamageInterval:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, damageTickInterval, 2);
                return true;
            case SkillStatType.Range:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, FinalScaleMultiplier, 1);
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
        permanentDamageBonusPercent = 0f;
        permanentRangeBonusPercent = 0f;
        permanentSpeedReductionPercent = 0f;
        permanentCooldownReductionPercent = 0f;
        permanentCriticalDamageBonusPercent = 0f;
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
        permanentFinalDamageBonusPercent += percent;
    }

    public void AddPermanentDamageBonusPercent(float percent)
    {
        permanentDamageBonusPercent += percent;
    }

    public void AddPermanentRangeBonusPercent(float percent)
    {
        permanentRangeBonusPercent += percent;
    }

    public void AddPermanentSpeedReductionPercent(float percent)
    {
        permanentSpeedReductionPercent += percent;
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
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        Vector2 fireDirection = GetFireDirection(fireTransform);
        Vector3 spawnPosition = GetSpawnPosition(fireTransform.position, fireDirection);

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        DamageContext poisonDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            poisonAttackCoefficient,
            false,
            PoisonAttackPowerMultiplier);

        CorruptionBallRuntimeData runtimeData = new(
            FinalProjectileSpeed,
            projectileLifeTime,
            FinalScaleMultiplier,
            damageTickInterval,
            initialKnockbackForce,
            initialKnockbackDuration,
            slowSpeedMultiplier,
            slowDuration,
            poisonEnabled,
            FinalPoisonDuration,
            poisonTickInterval,
            nerveToxinDamageBonusPercent,
            targetLayers);

        CorruptionBallSpawnContext spawnContext = new(
            corruptionBallPrefab,
            damageContext,
            poisonDamageContext,
            runtimeData,
            spawnPosition,
            fireDirection,
            bulletOwnerRoot);

        bulletsPolling.SpawnCorruptionBall(initialPoolSize, spawnContext);
    }

    Vector2 GetFireDirection(Transform fireTransform)
    {
        Vector2 direction = fireTransform != null ? fireTransform.up : transform.up;
        return direction.sqrMagnitude > Mathf.Epsilon ? direction.normalized : Vector2.up;
    }

    Vector3 GetSpawnPosition(Vector3 origin, Vector2 fireDirection)
    {
        float offsetDistance = spawnForwardOffset;
        if (compensateSpawnOffsetByDirection && spawnForwardOffset > 0f)
        {
            Vector2 referenceForward = GetSpawnReferenceForward();
            float forwardDot = Mathf.Abs(Vector2.Dot(fireDirection, referenceForward));
            offsetDistance = spawnForwardOffset / Mathf.Max(minSpawnForwardDot, forwardDot);
        }

        return origin + (Vector3)(fireDirection * offsetDistance);
    }

    Vector2 GetSpawnReferenceForward()
    {
        Vector2 referenceForward = spawnForwardReference != null ? spawnForwardReference.up : Vector2.up;
        return referenceForward.sqrMagnitude > Mathf.Epsilon ? referenceForward.normalized : Vector2.up;
    }

    bool CanRun()
    {
        return isActive && (gameStateManager == null || gameStateManager.IsPlaying);
    }

    float GetAttackSpeedMultiplier()
    {
        return heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
    }

    void Reset()
    {
        CacheReferences();
        SetDefaultTargetLayers();
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
        initialPoolSize = Mathf.Max(0, initialPoolSize);
        attackCoefficient = Mathf.Max(0f, attackCoefficient);
        poisonAttackCoefficient = Mathf.Max(0f, poisonAttackCoefficient);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0.01f, projectileLifeTime);
        baseScaleMultiplier = Mathf.Max(0.01f, baseScaleMultiplier);
        damageTickInterval = Mathf.Max(0.01f, damageTickInterval);
        initialKnockbackForce = Mathf.Max(0f, initialKnockbackForce);
        initialKnockbackDuration = Mathf.Max(0f, initialKnockbackDuration);
        spawnForwardOffset = Mathf.Max(0f, spawnForwardOffset);
        minSpawnForwardDot = Mathf.Clamp(minSpawnForwardDot, 0.1f, 1f);
        slowDuration = Mathf.Max(0.01f, slowDuration);
        poisonDuration = Mathf.Max(0.01f, poisonDuration);
        poisonTickInterval = Mathf.Max(0.01f, poisonTickInterval);
        SetDefaultTargetLayers();
    }

    void CacheReferences()
    {
        if (bulletsPolling == null)
        {
            bulletsPolling = FindFirstObjectByType<BulletsPolling>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = GetComponentInParent<HeroFinalStatus>();
        }

        if (heroFinalStatus == null)
        {
            heroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
        }

        if (muzzle == null)
        {
            muzzle = transform;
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
