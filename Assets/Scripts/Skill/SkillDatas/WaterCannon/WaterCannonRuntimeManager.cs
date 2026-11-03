using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WaterCannonRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 6;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private WaterCannonTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject waterCannonPrefab;
    [SerializeField] private GameObject waterArrowPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;
    [SerializeField] private GameObject[] impactEffectPrefabs;
    [SerializeField] private float spawnForwardOffset = 0.4f;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 6;
    [SerializeField] private float attackCoefficient = 180f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 5f;

    [Header("Projectile Stats")]
    [SerializeField] private float projectileSpeed = 12f;
    [SerializeField] private float projectileLifeTime = 3f;
    [SerializeField, Min(1)] private int baseFireCount = 1;
    [SerializeField] private float burstInterval = 0.08f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Water Arrow")]
    [SerializeField, Min(1)] private int waterArrowAttackFrequency = 10;
    [SerializeField] private float waterArrowDamageMultiplier = 10f;
    [SerializeField] private int waterArrowPenetration = 99;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float cooldownReductionPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;
    [SerializeField] private int permanentFireCountBonus;
    [SerializeField] private float permanentWaterArrowDamageBonusPercent;
    [SerializeField] private bool waterArrowEnabled;

    Coroutine burstRoutine;
    int waterArrowAttackCounter;
    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => burstRoutine != null;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public WaterCannonTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float FinalCooldown =>
        Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());

    float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - (cooldownReductionPercent + permanentCooldownReductionPercent) / 100f));

    public int FinalFireCount =>
        Mathf.Max(1, baseFireCount + fireCountBonus + permanentFireCountBonus);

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

        if (waterCannonPrefab == null || bulletsPolling == null)
        {
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f || burstRoutine != null)
        {
            return;
        }

        burstRoutine = StartCoroutine(FireBurstRoutine());
        cooldownTimer = FinalCooldown;
    }

    public void SetActive(bool value)
    {
        isActive = value;
        if (!isActive)
        {
            cooldownTimer = 0f;
            StopBurstRoutine();
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[WaterCannonRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[WaterCannonRuntimeManager] Trait database is missing.", this);
            return false;
        }

        WaterCannonTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[WaterCannonRuntimeManager] Trait database is missing.", this);
            return;
        }

        WaterCannonTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[WaterCannonRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        cooldownReductionPercent += effect.CooldownReductionPercent;
        fireCountBonus += effect.FireCountBonus;
        waterArrowEnabled |= effect.EnableWaterArrow;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        cooldownReductionPercent = 0f;
        fireCountBonus = 0;
        waterArrowEnabled = false;
        waterArrowAttackCounter = 0;
        cooldownTimer = 0f;
        StopBurstRoutine();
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
            case SkillStatType.FireCount:
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalFireCount);
                return true;
            case SkillStatType.ProjectileSpeed:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, projectileSpeed, 1);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, projectileLifeTime, 1);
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
        permanentFireCountBonus = 0;
        permanentWaterArrowDamageBonusPercent = 0f;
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

    public void AddPermanentFireCountBonus(int amount)
    {
        permanentFireCountBonus += amount;
    }

    public void AddPermanentWaterArrowDamageBonusPercent(float percent)
    {
        permanentWaterArrowDamageBonusPercent += percent;
    }

    IEnumerator FireBurstRoutine()
    {
        int fireCount = FinalFireCount;
        for (int index = 0; index < fireCount; index++)
        {
            FireOnce();
            if (index < fireCount - 1)
            {
                yield return new WaitForSeconds(burstInterval);
            }
        }

        burstRoutine = null;
    }

    void FireOnce()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform bulletOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;
        Vector2 fireDirection = GetFireDirection(fireTransform);
        Vector3 spawnPosition = fireTransform.position + (Vector3)(fireDirection * spawnForwardOffset);
        bool shouldFireWaterArrow = ShouldFireWaterArrow();
        GameObject selectedPrefab = shouldFireWaterArrow ? waterArrowPrefab : waterCannonPrefab;
        float selectedAttackCoefficient = shouldFireWaterArrow
            ? attackCoefficient * waterArrowDamageMultiplier * (1f + permanentWaterArrowDamageBonusPercent / 100f)
            : attackCoefficient;
        int selectedPenetration = shouldFireWaterArrow ? waterArrowPenetration : 0;

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            bulletOwnerRoot,
            selectedAttackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        WaterCannonRuntimeData runtimeData = new(
            projectileSpeed,
            projectileLifeTime,
            targetLayers,
            selectedPenetration);

        WaterCannonSpawnContext spawnContext = new(
            selectedPrefab,
            damageContext,
            runtimeData,
            spawnPosition,
            fireDirection,
            bulletOwnerRoot);

        WaterCannon waterCannon = bulletsPolling.SpawnWaterCannon(initialPoolSize, spawnContext);
        if (waterCannon != null)
        {
            waterCannon.SetImpactEffectPrefabs(impactEffectPrefabs);
            TutorialAttackEvents.Report(skillId);
        }
    }

    bool ShouldFireWaterArrow()
    {
        if (!waterArrowEnabled)
        {
            return false;
        }

        waterArrowAttackCounter++;
        if (waterArrowAttackCounter < waterArrowAttackFrequency)
        {
            return false;
        }

        waterArrowAttackCounter = 0;
        return waterArrowPrefab != null;
    }

    Vector2 GetFireDirection(Transform fireTransform)
    {
        Vector2 direction = fireTransform != null ? fireTransform.up : transform.up;
        return direction.sqrMagnitude > Mathf.Epsilon ? direction.normalized : Vector2.up;
    }

    bool CanRun()
    {
        return isActive && (gameStateManager == null || gameStateManager.IsPlaying);
    }

    float GetAttackSpeedMultiplier()
    {
        return heroFinalStatus != null ? heroFinalStatus.AttackSpeedMultiplier : 1f;
    }

    void StopBurstRoutine()
    {
        if (burstRoutine == null)
        {
            return;
        }

        StopCoroutine(burstRoutine);
        burstRoutine = null;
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
        baseFireCount = Mathf.Max(1, baseFireCount);
        burstInterval = Mathf.Max(0.01f, burstInterval);
        spawnForwardOffset = Mathf.Max(0f, spawnForwardOffset);
        waterArrowAttackFrequency = Mathf.Max(1, waterArrowAttackFrequency);
        waterArrowDamageMultiplier = Mathf.Max(0f, waterArrowDamageMultiplier);
        waterArrowPenetration = Mathf.Max(0, waterArrowPenetration);
        permanentFireCountBonus = Mathf.Max(0, permanentFireCountBonus);
        permanentWaterArrowDamageBonusPercent = Mathf.Max(0f, permanentWaterArrowDamageBonusPercent);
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
