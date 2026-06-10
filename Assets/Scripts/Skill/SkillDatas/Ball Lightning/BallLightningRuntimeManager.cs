using UnityEngine;

public class BallLightningRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 5;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private BallLightningTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject ballLightningPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 4;
    [SerializeField] private float attackCoefficient = 90f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 4.5f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 6f;
    [SerializeField] private float projectileLifeTime = 4f;
    [SerializeField] private int basePenetration = 0;
    [SerializeField, Range(0f, 100f)] private float baseParalysisChancePercent = 20f;
    [SerializeField] private float paralysisDuration = 1.5f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int penetrationBonus;
    [SerializeField] private float paralysisChanceBonusPercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private int permanentPenetrationBonus;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public BallLightningTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());

    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));

    public int FinalPenetration =>
        Mathf.Max(0, basePenetration + penetrationBonus + permanentPenetrationBonus);

    public float FinalParalysisChance =>
        Mathf.Clamp01((baseParalysisChancePercent + paralysisChanceBonusPercent) / 100f);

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

        if (ballLightningPrefab == null || bulletsPolling == null)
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
            Debug.LogWarning("[BallLightningRuntimeManager] Trait database is missing.", this);
            return false;
        }

        return traitDatabase.CanUpgradeTrait(skillTraitState, traitId, nextLevel);
    }

    public bool TryGetTraitPresentation(int traitId, int level, out TraitPresentationData presentation)
    {
        presentation = default;

        if (traitDatabase == null)
        {
            Debug.LogWarning("[BallLightningRuntimeManager] Trait database is missing.", this);
            return false;
        }

        BallLightningTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[BallLightningRuntimeManager] Trait database is missing.", this);
            return;
        }

        BallLightningTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[BallLightningRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        penetrationBonus += effect.PenetrationBonus;
        paralysisChanceBonusPercent += effect.ParalysisChanceBonusPercent;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        penetrationBonus = 0;
        paralysisChanceBonusPercent = 0f;
        cooldownTimer = 0f;
    }

    public bool TryGetSkillStatValue(SkillStatType statType, out SkillStatValueData valueData)
    {
        switch (statType)
        {
            case SkillStatType.Custom:
                valueData = new SkillStatValueData(SkillStatValueFormat.Percent, FinalParalysisChance * 100f);
                return true;
            case SkillStatType.AttackPower:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, attackCoefficient * AttackPowerMultiplier);
                return true;
            case SkillStatType.Penetration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalPenetration);
                return true;
            case SkillStatType.Cooldown:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, SkillCooldown, 1);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, projectileLifeTime, 1);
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

    void Fire()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        BallLightningRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            FinalPenetration,
            FinalParalysisChance,
            paralysisDuration,
            targetLayers);

        BallLightningSpawnContext spawnContext = new(
            ballLightningPrefab,
            damageContext,
            runtimeData,
            fireTransform.position,
            fireTransform.up,
            bulletOwnerRoot);

        bulletsPolling.SpawnBallLightning(initialPoolSize, spawnContext);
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
        baseCooldown = Mathf.Max(0.05f, baseCooldown);
        projectileSpeed = Mathf.Max(0f, projectileSpeed);
        projectileLifeTime = Mathf.Max(0.01f, projectileLifeTime);
        basePenetration = Mathf.Max(0, basePenetration);
        baseParalysisChancePercent = Mathf.Clamp(baseParalysisChancePercent, 0f, 100f);
        paralysisDuration = Mathf.Max(0.01f, paralysisDuration);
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
            heroFinalStatus = FindFirstObjectByType<HeroFinalStatus>();
        }
    }

    void SetDefaultTargetLayers()
    {
        if (targetLayers.value == 0)
        {
            targetLayers = LayerMask.GetMask("Monster");
        }
    }
}
