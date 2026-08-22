using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class BarrelRollRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 8;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private BarrelRollTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject barrelRollPrefab;
    [SerializeField] private GameObject barrelExplosionPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private float spawnForwardOffset = 1.8f;
    [SerializeField] private bool compensateSpawnOffsetByDirection = true;
    [SerializeField] private Transform spawnForwardReference;
    [SerializeField, Range(0.1f, 1f)] private float minSpawnForwardDot = 0.35f;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 4;
    [SerializeField] private int explosionInitialPoolSize = 4;
    [SerializeField] private float contactAttackCoefficient = 25f;
    [SerializeField] private float explosionAttackCoefficient = 120f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private bool explosionCanCritical = true;
    [SerializeField] private float baseCooldown = 7f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 2.5f;
    [SerializeField] private float projectileLifeTime = 5.5f;
    [SerializeField] private float baseScaleMultiplier = 1f;
    [SerializeField] private float damageTickInterval = 0.25f;
    [SerializeField] private float minExplosionDelay = 1f;
    [SerializeField] private float maxExplosionDelay = 5f;
    [SerializeField] private float explosionRadius = 1.8f;
    [SerializeField] private float explosionLifeTime = 0.6f;
    [SerializeField] private float contactKnockbackForce = 2.5f;
    [SerializeField] private float contactKnockbackDuration = 0.12f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Sticky Status")]
    [SerializeField, FormerlySerializedAs("slowDuration")] private float stickyDuration = 2f;
    [SerializeField, FormerlySerializedAs("slowSpeedReductionPercent")] private float stickySpeedReductionPercent;
    [SerializeField, Range(0f, 100f)] private float stickyApplyChancePercent = 100f;

    [Header("Runtime Stats")]
    [SerializeField] private float contactDamageBonusPercent;
    [SerializeField] private float explosionDamageBonusPercent;
    [SerializeField] private float stickyDurationBonus;
    [SerializeField] private float stickySpeedReductionBonusPercent;
    [SerializeField] private bool manualDetonationEnabled;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private float permanentContactDamageBonusPercent;
    [SerializeField] private float permanentExplosionDamageBonusPercent;
    [SerializeField] private float permanentExplosionRadiusBonusPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public BarrelRollTraitDatabase TraitDatabase => traitDatabase;

    public float ContactAttackPowerMultiplier =>
        1f + ((contactDamageBonusPercent + permanentContactDamageBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float ExplosionAttackPowerMultiplier =>
        1f + ((explosionDamageBonusPercent + permanentExplosionDamageBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalExplosionRadius =>
        explosionRadius * (1f + permanentExplosionRadiusBonusPercent / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());

    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));

    public bool StickyEnabled => FinalStickySpeedReductionPercent > 0f;

    public float FinalStickyDuration =>
        Mathf.Max(0.01f, stickyDuration + stickyDurationBonus);

    public float FinalStickySpeedReductionPercent =>
        Mathf.Max(0f, stickySpeedReductionPercent + stickySpeedReductionBonusPercent);

    public float FinalStickySpeedMultiplier =>
        Mathf.Clamp(1f - FinalStickySpeedReductionPercent / 100f, 0.01f, 1f);

    public float StickyApplyChance =>
        Mathf.Clamp01(stickyApplyChancePercent / 100f);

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

        if (barrelRollPrefab == null || barrelExplosionPrefab == null || bulletsPolling == null)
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
            Debug.LogWarning("[BarrelRollRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[BarrelRollRuntimeManager] Trait database is missing.", this);
            return false;
        }

        BarrelRollTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[BarrelRollRuntimeManager] Trait database is missing.", this);
            return;
        }

        BarrelRollTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[BarrelRollRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        contactDamageBonusPercent += effect.ContactDamageBonusPercent;
        explosionDamageBonusPercent += effect.ExplosionDamageBonusPercent;
        stickyDurationBonus += effect.StickyDurationBonus;
        stickySpeedReductionBonusPercent += effect.StickySpeedReductionBonusPercent;
        manualDetonationEnabled |= effect.EnableManualDetonation;
    }

    public void ResetRuntimeValues()
    {
        contactDamageBonusPercent = 0f;
        explosionDamageBonusPercent = 0f;
        stickyDurationBonus = 0f;
        stickySpeedReductionBonusPercent = 0f;
        manualDetonationEnabled = false;
        cooldownTimer = 0f;
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.AttackPower:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, contactAttackCoefficient * ContactAttackPowerMultiplier);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, SkillCooldown, 1);
                return true;
            case SkillStatType.Range:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, FinalExplosionRadius, 1);
                return true;
            case SkillStatType.ExplosionDamage:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, explosionAttackCoefficient * ExplosionAttackPowerMultiplier);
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
        permanentContactDamageBonusPercent = 0f;
        permanentExplosionDamageBonusPercent = 0f;
        permanentExplosionRadiusBonusPercent = 0f;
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

    public void AddPermanentContactDamageBonusPercent(float percent)
    {
        permanentContactDamageBonusPercent += percent;
    }

    public void AddPermanentExplosionDamageBonusPercent(float percent)
    {
        permanentExplosionDamageBonusPercent += percent;
    }

    public void AddPermanentExplosionRadiusBonusPercent(float percent)
    {
        permanentExplosionRadiusBonusPercent += percent;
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

        DamageContext contactDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            contactAttackCoefficient,
            canCritical,
            ContactAttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        DamageContext explosionDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            explosionAttackCoefficient,
            explosionCanCritical,
            ExplosionAttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        MonsterStatusEffectRequest stickyRequest = MonsterStatusEffectRequest.Timed(
            MonsterStatusEffectType.Sticky,
            FinalStickyDuration,
            value: FinalStickySpeedMultiplier);

        BarrelRollRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            baseScaleMultiplier,
            damageTickInterval,
            minExplosionDelay,
            maxExplosionDelay,
            FinalExplosionRadius,
            explosionLifeTime,
            explosionInitialPoolSize,
            contactKnockbackForce,
            contactKnockbackDuration,
            StickyEnabled,
            StickyApplyChance,
            stickyRequest,
            manualDetonationEnabled,
            targetLayers);

        BarrelRollSpawnContext spawnContext = new(
            barrelRollPrefab,
            barrelExplosionPrefab,
            contactDamageContext,
            explosionDamageContext,
            runtimeData,
            spawnPosition,
            fireDirection,
            bulletOwnerRoot);

        bulletsPolling.SpawnBarrelRoll(initialPoolSize, spawnContext);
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
        explosionInitialPoolSize = Mathf.Max(0, explosionInitialPoolSize);
        contactAttackCoefficient = Mathf.Max(0f, contactAttackCoefficient);
        explosionAttackCoefficient = Mathf.Max(0f, explosionAttackCoefficient);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0.01f, projectileLifeTime);
        baseScaleMultiplier = Mathf.Max(0.01f, baseScaleMultiplier);
        damageTickInterval = Mathf.Max(0.01f, damageTickInterval);
        minExplosionDelay = Mathf.Max(0.01f, minExplosionDelay);
        maxExplosionDelay = Mathf.Max(minExplosionDelay, maxExplosionDelay);
        explosionRadius = Mathf.Max(0.01f, explosionRadius);
        explosionLifeTime = Mathf.Max(0.01f, explosionLifeTime);
        contactKnockbackForce = Mathf.Max(0f, contactKnockbackForce);
        contactKnockbackDuration = Mathf.Max(0f, contactKnockbackDuration);
        spawnForwardOffset = Mathf.Max(0f, spawnForwardOffset);
        minSpawnForwardDot = Mathf.Clamp(minSpawnForwardDot, 0.1f, 1f);
        stickyDuration = Mathf.Max(0.01f, stickyDuration);
        stickySpeedReductionPercent = Mathf.Max(0f, stickySpeedReductionPercent);
        stickyApplyChancePercent = Mathf.Clamp(stickyApplyChancePercent, 0f, 100f);
        stickyDurationBonus = Mathf.Max(0f, stickyDurationBonus);
        stickySpeedReductionBonusPercent = Mathf.Max(0f, stickySpeedReductionBonusPercent);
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
