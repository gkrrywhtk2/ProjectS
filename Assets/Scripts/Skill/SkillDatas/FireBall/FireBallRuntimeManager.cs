using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

public class FireBallRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 3;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private FireBallTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject fireBallPrefab;
    [SerializeField] private GameObject explosionPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 6;
    [SerializeField] private int explosionInitialPoolSize = 6;
    [SerializeField] private float attackCoefficient = 110f;
    [SerializeField] private float explosionAttackCoefficient = 80f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 3f;
    [SerializeField] private int baseFireCount = 1;
    [SerializeField] private float fireInterval = 0.08f;

    [Header("Burn Stats")]
    [SerializeField, Range(0f, 1f)] private float burnApplyChance = 0.5f;
    [SerializeField] private float burnAttackCoefficient = 100f;
    [SerializeField] private float burnTickInterval = 1f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 10f;
    [SerializeField] private float projectileLifeTime = 3f;
    [SerializeField] private int penetration = 0;
    [SerializeField] private float explosionRadius = 1.5f;
    [SerializeField] private float explosionForwardOffset = 0.4f;
    [SerializeField] private float explosionLifeTime = 0.6f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int fireCountBonus;
    [FormerlySerializedAs("explosionRadiusBonus")]
    [SerializeField] private float explosionRadiusBonusPercent;
    [SerializeField] private bool canApplyBurn;
    [SerializeField] private float burnDamageBonusPercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private float permanentProjectileDamageBonusPercent;
    [SerializeField] private float permanentExplosionDamageBonusPercent;
    [SerializeField] private float permanentExplosionRadiusBonusPercent;
    [SerializeField] private int permanentPenetrationBonus;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;
    Coroutine fireRoutine;
    readonly List<string> appliedTraitFlagKeys = new();

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => fireRoutine != null;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public FireBallTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float ProjectileAttackPowerMultiplier =>
        AttackPowerMultiplier * (1f + permanentProjectileDamageBonusPercent / 100f);

    public float ExplosionAttackPowerMultiplier =>
        AttackPowerMultiplier * (1f + permanentExplosionDamageBonusPercent / 100f);

    public float BurnAttackPowerMultiplier =>
        AttackPowerMultiplier * (1f + burnDamageBonusPercent / 100f);

    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));

    public float FinalCooldown => Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());
    public int FinalFireCount => Mathf.Max(1, baseFireCount + fireCountBonus);
    public int FinalPenetration => Mathf.Max(0, penetration + permanentPenetrationBonus);
    public float FinalExplosionRadius =>
        Mathf.Max(0.01f, explosionRadius * (1f + (explosionRadiusBonusPercent + permanentExplosionRadiusBonusPercent) / 100f));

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

        if (fireBallPrefab == null || explosionPrefab == null || bulletsPolling == null)
        {
            return;
        }

        if (fireRoutine != null)
        {
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f)
        {
            return;
        }

        fireRoutine = StartCoroutine(FireBurst());
        cooldownTimer = FinalCooldown;
    }

    public void SetActive(bool value)
    {
        isActive = value;
        if (!isActive)
        {
            cooldownTimer = 0f;
            if (fireRoutine != null)
            {
                StopCoroutine(fireRoutine);
                fireRoutine = null;
            }
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[FireBallRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[FireBallRuntimeManager] Trait database is missing.", this);
            return false;
        }

        FireBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[FireBallRuntimeManager] Trait database is missing.", this);
            return;
        }

        FireBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[FireBallRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        fireCountBonus += effect.FireCountBonus;
        explosionRadiusBonusPercent += effect.ExplosionRadiusBonusPercent;
        canApplyBurn |= effect.CanApplyBurn;
        burnDamageBonusPercent += effect.BurnDamageBonusPercent;
        ApplyTraitPermanentFlag(effect.AppliedPermanentFlagKey);
    }

    public void ResetRuntimeValues()
    {
        ClearAppliedTraitPermanentFlags();
        attackPowerBonusPercent = 0f;
        fireCountBonus = 0;
        explosionRadiusBonusPercent = 0f;
        canApplyBurn = false;
        burnDamageBonusPercent = 0f;
        cooldownTimer = 0f;

        if (fireRoutine != null)
        {
            StopCoroutine(fireRoutine);
            fireRoutine = null;
        }
    }

    void ApplyTraitPermanentFlag(string flagKey)
    {
        if (string.IsNullOrWhiteSpace(flagKey))
        {
            return;
        }

        PermanentFlagRegistry.SetUnlocked(flagKey);
        if (!appliedTraitFlagKeys.Contains(flagKey))
        {
            appliedTraitFlagKeys.Add(flagKey);
        }
    }

    void ClearAppliedTraitPermanentFlags()
    {
        for (int index = 0; index < appliedTraitFlagKeys.Count; index++)
        {
            PermanentFlagRegistry.SetUnlocked(appliedTraitFlagKeys[index], false);
        }

        appliedTraitFlagKeys.Clear();
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.AttackPower:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, attackCoefficient * ProjectileAttackPowerMultiplier);
                return true;
            case SkillStatType.ExplosionDamage:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, explosionAttackCoefficient * ExplosionAttackPowerMultiplier);
                return true;
            case SkillStatType.Penetration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalPenetration);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, SkillCooldown, 1);
                return true;
            case SkillStatType.FireCount:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalFireCount);
                return true;
            case SkillStatType.ProjectileSpeed:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, projectileSpeed, 1);
                return true;
            case SkillStatType.Range:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, FinalExplosionRadius, 1);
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
        permanentProjectileDamageBonusPercent = 0f;
        permanentExplosionDamageBonusPercent = 0f;
        permanentExplosionRadiusBonusPercent = 0f;
        permanentPenetrationBonus = 0;
        permanentCooldownReductionPercent = 0f;
        permanentCriticalDamageBonusPercent = 0f;
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
        permanentFinalDamageBonusPercent += percent;
    }

    public void AddPermanentProjectileDamageBonusPercent(float percent)
    {
        permanentProjectileDamageBonusPercent += percent;
    }

    public void AddPermanentExplosionDamageBonusPercent(float percent)
    {
        permanentExplosionDamageBonusPercent += percent;
    }

    public void AddPermanentExplosionRadiusBonusPercent(float percent)
    {
        permanentExplosionRadiusBonusPercent += percent;
    }

    public void AddPermanentPenetrationBonus(int amount)
    {
        permanentPenetrationBonus += amount;
    }

    public void AddPermanentCooldownReductionPercent(float percent)
    {
        permanentCooldownReductionPercent += percent;
    }

    public void AddPermanentCriticalDamageBonusPercent(float percent)
    {
        permanentCriticalDamageBonusPercent += percent;
    }

    IEnumerator FireBurst()
    {
        int fireCount = FinalFireCount;
        for (int index = 0; index < fireCount; index++)
        {
            if (!CanRun())
            {
                break;
            }

            FireOne();

            if (index < fireCount - 1)
            {
                yield return new WaitForSeconds(Mathf.Max(0.01f, fireInterval));
            }
        }

        fireRoutine = null;
    }

    void FireOne()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform fireOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        Vector2 direction = fireTransform.up;

        DamageContext directDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            fireOwnerRoot,
            attackCoefficient,
            canCritical,
            ProjectileAttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        DamageContext explosionDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            fireOwnerRoot,
            explosionAttackCoefficient,
            canCritical,
            ExplosionAttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        DamageContext burnDamageContext = canApplyBurn
            ? DamageCalculator.Build(
                skillId,
                heroFinalStatus,
                fireOwnerRoot,
                burnAttackCoefficient,
                false,
                BurnAttackPowerMultiplier,
                0f)
            : default;
        MonsterStatusEffectRequest burnRequest = canApplyBurn
            ? MonsterStatusEffectRequest.DamageContextTick(
                MonsterStatusEffectType.Burn,
                burnDamageContext,
                0f,
                burnTickInterval,
                true,
                false)
            : default;

        FireBallRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            FinalPenetration,
            FinalExplosionRadius,
            explosionForwardOffset,
            explosionLifeTime,
            explosionInitialPoolSize,
            targetLayers,
            burnRequest,
            canApplyBurn ? burnApplyChance : 0f);

        FireBallSpawnContext spawnContext = new(
            fireBallPrefab,
            explosionPrefab,
            directDamageContext,
            explosionDamageContext,
            runtimeData,
            fireTransform.position,
            direction,
            fireOwnerRoot);

        bulletsPolling.SpawnFireBall(initialPoolSize, spawnContext);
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
        attackCoefficient = Mathf.Max(0f, attackCoefficient);
        explosionAttackCoefficient = Mathf.Max(0f, explosionAttackCoefficient);
        burnAttackCoefficient = Mathf.Max(0f, burnAttackCoefficient);
        burnTickInterval = Mathf.Max(0.01f, burnTickInterval);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        baseFireCount = Mathf.Max(1, baseFireCount);
        fireInterval = Mathf.Max(0.01f, fireInterval);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0.01f, projectileLifeTime);
        penetration = Mathf.Max(0, penetration);
        explosionRadius = Mathf.Max(0.01f, explosionRadius);
        explosionForwardOffset = Mathf.Max(0f, explosionForwardOffset);
        explosionRadiusBonusPercent = Mathf.Max(0f, explosionRadiusBonusPercent);
        explosionLifeTime = Mathf.Max(0.01f, explosionLifeTime);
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
