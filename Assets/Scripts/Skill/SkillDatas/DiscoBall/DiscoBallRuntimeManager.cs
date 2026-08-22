using System.Collections.Generic;
using UnityEngine;

public class DiscoBallRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 1;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private DiscoBallTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject discoBallPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private GameObject[] impactEffectPrefabs;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 4;
    [SerializeField] private float attackCoefficient = 80f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 5f;
    [SerializeField] private int baseFireCount = 1;
    [SerializeField] private float spreadAngleStep = 18f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 8f;
    [SerializeField] private float projectileLifeTime = 6f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private float lifeTimeBonus;
    [SerializeField] private float damageBonusPerBouncePercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private int permanentFireCountBonus;
    [SerializeField] private float permanentLifeTimeBonus;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public DiscoBallTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier => 1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);
    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));
    public float FinalCooldown => Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());
    public int FinalFireCount => Mathf.Max(1, baseFireCount + fireCountBonus + permanentFireCountBonus);
    public float FinalLifeTime => Mathf.Max(0.1f, projectileLifeTime + lifeTimeBonus + permanentLifeTimeBonus);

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

    void Update()
    {
        if (!CanRun())
        {
            return;
        }

        if (discoBallPrefab == null || bulletsPolling == null)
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

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[DiscoBallRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[DiscoBallRuntimeManager] Trait database is missing.", this);
            return false;
        }

        DiscoBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[DiscoBallRuntimeManager] Trait database is missing.", this);
            return;
        }

        DiscoBallTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[DiscoBallRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        fireCountBonus += effect.FireCountBonus;
        lifeTimeBonus += effect.LifeTimeBonus;
        damageBonusPerBouncePercent += effect.DamageBonusPerBouncePercent;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        fireCountBonus = 0;
        lifeTimeBonus = 0f;
        damageBonusPerBouncePercent = 0f;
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
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, FinalLifeTime, 1);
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
        permanentFireCountBonus = 0;
        permanentLifeTimeBonus = 0f;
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

    public void AddPermanentFireCountBonus(int amount)
    {
        permanentFireCountBonus += amount;
    }

    public void AddPermanentLifeTimeBonus(float seconds)
    {
        permanentLifeTimeBonus += seconds;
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

        DiscoBallRuntimeData runtimeData = new(
            projectileSpeed,
            FinalLifeTime,
            targetLayers,
            damageBonusPerBouncePercent);

        for (int projectileIndex = 0; projectileIndex < fireCount; projectileIndex++)
        {
            Vector2 spreadDirection = GetSpreadDirection(baseDirection, projectileIndex, fireCount);
            DiscoBallSpawnContext spawnContext = new(
                discoBallPrefab,
                damageContext,
                runtimeData,
                fireTransform.position,
                spreadDirection,
                bulletOwnerRoot);

            DiscoBall discoBall = bulletsPolling.SpawnDiscoBall(initialPoolSize, spawnContext);
            if (discoBall != null)
            {
                discoBall.SetImpactEffectPrefabs(impactEffectPrefabs);
            }
        }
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
        SetDefaultTargetLayers();
        CacheReferences();
    }

    void OnValidate()
    {
        skillId = Mathf.Max(0, skillId);
        initialPoolSize = Mathf.Max(0, initialPoolSize);
        attackCoefficient = Mathf.Max(0f, attackCoefficient);
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        baseFireCount = Mathf.Max(1, baseFireCount);
        spreadAngleStep = Mathf.Max(0f, spreadAngleStep);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0.1f, projectileLifeTime);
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
