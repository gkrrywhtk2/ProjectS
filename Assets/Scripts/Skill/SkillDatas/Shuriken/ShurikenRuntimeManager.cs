using System.Collections.Generic;
using UnityEngine;

public class ShurikenRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 0;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private ShurikenTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private GameObject[] impactEffectPrefabs;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 8;
    [SerializeField] private float attackCoefficient = 100f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 1f;
    [SerializeField] private int baseFireCount = 1;
    [SerializeField] private float spreadAngleStep = 12f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 12f;
    [SerializeField] private float projectileLifeTime = 3f;
    [SerializeField] private int penetration = 0;
    [SerializeField] private float projectileRotationSpeed = 720f;
    [SerializeField] private LayerMask targetLayers = ~0;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private int penetrationBonus;
    [SerializeField] private float damageBonusPerPenetrationPercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private int permanentPenetrationBonus;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;


    private float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public ShurikenTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, GetTraitAdjustedCooldown() / GetAttackSpeedMultiplier());

    public int FinalFireCount =>
        Mathf.Max(1, baseFireCount + fireCountBonus);
    
    public int FinalPenetration =>
    Mathf.Max(0, penetration + penetrationBonus + permanentPenetrationBonus);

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
        if (gameStateManager == null)
        {
            gameStateManager = FindFirstObjectByType<GameStateManager>();
        }
    }

    private void Update()
    {
        if (!CanRun())
        {
            return;
        }

        if (bulletPrefab == null || bulletsPolling == null)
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
        }
    }

    public void ApplyTraitEffect(int traitId, int level)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[ShurikenRuntimeManager] Trait database is missing.", this);
            return;
        }

        ShurikenTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);

        if (effect == null)
        {
            Debug.LogWarning(
                $"[ShurikenRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        cooldownReductionPercent += effect.CooldownReductionPercent;
        fireCountBonus += effect.FireCountBonus;
        penetrationBonus += effect.PenetrationPlus;
        damageBonusPerPenetrationPercent += effect.DamageBonusPerPenetrationPercent;
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[ShurikenRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[ShurikenRuntimeManager] Trait database is missing.", this);
            return false;
        }

        ShurikenTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            return false;
        }

        presentation = effect.Presentation;
        return true;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        cooldownReductionPercent = 0f;
        fireCountBonus = 0;
        penetrationBonus = 0;
        damageBonusPerPenetrationPercent = 0f;
        cooldownTimer = 0f;
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.AttackPower:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, attackCoefficient * AttackPowerMultiplier);
                return true;
            case SkillStatType.Penetration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalPenetration);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, GetTraitAdjustedCooldown(), 1);
                return true;
            case SkillStatType.FireCount:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalFireCount);
                return true;
            case SkillStatType.ProjectileSpeed:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, projectileSpeed, 1);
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
        permanentPenetrationBonus = 0;
        permanentCooldownReductionPercent = 0f;
        permanentCriticalDamageBonusPercent = 0f;
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
        permanentFinalDamageBonusPercent += percent;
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

    private void Fire()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        Vector2 baseDirection = fireTransform.up;
        int fireCount = FinalFireCount;

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        ShurikenRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            FinalPenetration,
            damageBonusPerPenetrationPercent,
            targetLayers);

        bool spawned = false;
        for (int projectileIndex = 0; projectileIndex < fireCount; projectileIndex++)
        {
            Vector2 spreadDirection = GetSpreadDirection(baseDirection, projectileIndex, fireCount);
            ShurikenSpawnContext spawnContext = new(
                bulletPrefab,
                damageContext,
                runtimeData,
                fireTransform.position,
                spreadDirection,
                bulletOwnerRoot);

            Shuriken shuriken = bulletsPolling.SpawnShuriken(
                initialPoolSize,
                spawnContext);

            if (shuriken != null)
            {
                spawned = true;
                shuriken.SetImpactEffectPrefabs(impactEffectPrefabs);
                shuriken.SetRotationSpeed(projectileRotationSpeed);
            }
        }

        // One request for the successful volley, independent of projectile count.
        if (spawned) SkillAudioFeedback.ReportCast(skillId);
    }

    Vector2 GetSpreadDirection(Vector2 baseDirection, int projectileIndex, int totalProjectileCount)
    {
        if (totalProjectileCount <= 1)
        {
            return baseDirection.normalized;
        }

        float centerOffset = (totalProjectileCount - 1) * 0.5f;
        float angleOffset = (projectileIndex - centerOffset) * spreadAngleStep;
        return Rotate(baseDirection.normalized, angleOffset);
    }

    static Vector2 Rotate(Vector2 direction, float angleDegrees)
    {
        Quaternion rotation = Quaternion.Euler(0f, 0f, angleDegrees);
        return rotation * direction;
    }

    void Reset()
    {
        CacheReferences();
    }

    void OnValidate()
    {
        initialPoolSize = Mathf.Max(0, initialPoolSize);
        attackCoefficient = Mathf.Max(0f, attackCoefficient);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        baseFireCount = Mathf.Max(1, baseFireCount);
        spreadAngleStep = Mathf.Max(0f, spreadAngleStep);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0f, projectileLifeTime);
        penetration = Mathf.Max(0, penetration);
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
    }
}
