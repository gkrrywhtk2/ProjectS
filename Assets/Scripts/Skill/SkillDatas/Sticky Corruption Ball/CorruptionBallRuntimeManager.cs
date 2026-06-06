using UnityEngine;

public class CorruptionBallRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver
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

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 4;
    [SerializeField] private float attackCoefficient = 70f;
    [SerializeField] private float poisonAttackCoefficient = 25f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 6f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 3f;
    [SerializeField] private float projectileLifeTime = 6f;
    [SerializeField] private float baseScaleMultiplier = 1f;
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
    [SerializeField] private float permanentFinalDamageBonusPercent;

    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => false;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public CorruptionBallTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((permanentFinalDamageBonusPercent) / 100f);

    public float PoisonAttackPowerMultiplier =>
        1f + ((poisonDamageBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - cooldownReductionPercent / 100f) / GetAttackSpeedMultiplier());

    public float FinalScaleMultiplier =>
        Mathf.Max(0.01f, baseScaleMultiplier * (1f + sizeBonusPercent / 100f));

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
    }

    public void ResetRuntimeValues()
    {
        cooldownReductionPercent = 0f;
        sizeBonusPercent = 0f;
        poisonEnabled = false;
        poisonDamageBonusPercent = 0f;
        poisonDurationBonus = 0f;
        cooldownTimer = 0f;
    }

    public void ResetPermanentEffects()
    {
        permanentFinalDamageBonusPercent = 0f;
    }

    public void AddPermanentFinalDamageBonusPercent(float percent)
    {
        permanentFinalDamageBonusPercent += percent;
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
            AttackPowerMultiplier);

        DamageContext poisonDamageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            poisonAttackCoefficient,
            false,
            PoisonAttackPowerMultiplier);

        CorruptionBallRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            FinalScaleMultiplier,
            slowSpeedMultiplier,
            slowDuration,
            poisonEnabled,
            FinalPoisonDuration,
            poisonTickInterval,
            targetLayers);

        CorruptionBallSpawnContext spawnContext = new(
            corruptionBallPrefab,
            damageContext,
            poisonDamageContext,
            runtimeData,
            fireTransform.position,
            fireTransform.up,
            bulletOwnerRoot);

        bulletsPolling.SpawnCorruptionBall(initialPoolSize, spawnContext);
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
