using System.Collections.Generic;
using UnityEngine;

public class TornadoRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 9;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private TornadoTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject tornadoPrefab;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private float spawnYOffset;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 3;
    [SerializeField] private float attackCoefficient = 35f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 6f;
    [SerializeField] private int baseFireCount = 1;
    [SerializeField] private float spreadAngleStep = 22f;

    [Header("Tornado Stats")]
    [SerializeField] private float moveSpeed = 2.4f;
    [SerializeField] private float lifeTime = 5f;
    [SerializeField] private float damageTickInterval = 0.5f;
    [SerializeField] private float pullForce = 1.2f;
    [SerializeField] private float pullDuration = 0.06f;
    [SerializeField] private LayerMask targetLayers;

    [Header("Runtime Stats")]
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private int fireCountBonus;
    [SerializeField] private float lifeTimeBonus;
    [SerializeField] private float rangeBonusPercent;
    [SerializeField] private bool fireTornadoEnabled;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private int permanentFireCountBonus;
    [SerializeField] private float permanentLifeTimeBonus;
    [SerializeField] private float permanentRangeBonusPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    float cooldownTimer;
    float activeTimer;
    bool isSkillRunning;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => isSkillRunning;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public TornadoTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));

    public float FinalCooldown =>
        Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());

    public int FinalFireCount =>
        Mathf.Max(1, baseFireCount + fireCountBonus + permanentFireCountBonus);

    public float FinalLifeTime =>
        Mathf.Max(0.1f, lifeTime + lifeTimeBonus + permanentLifeTimeBonus);

    public float RangeMultiplier =>
        1f + ((rangeBonusPercent + permanentRangeBonusPercent) / 100f);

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

        if (tornadoPrefab == null || bulletsPolling == null)
        {
            return;
        }

        if (isSkillRunning)
        {
            UpdateActiveTimer(Time.deltaTime);
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f)
        {
            return;
        }

        StartActiveDuration(Fire());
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
            activeTimer = 0f;
            isSkillRunning = false;
        }
    }

    public bool CanUpgradeTrait(SkillTraitState skillTraitState, int traitId, int nextLevel)
    {
        if (traitDatabase == null)
        {
            Debug.LogWarning("[TornadoRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[TornadoRuntimeManager] Trait database is missing.", this);
            return false;
        }

        TornadoTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[TornadoRuntimeManager] Trait database is missing.", this);
            return;
        }

        TornadoTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[TornadoRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        fireCountBonus += effect.FireCountBonus;
        lifeTimeBonus += effect.LifeTimeBonus;
        rangeBonusPercent += effect.RangeBonusPercent;
        fireTornadoEnabled |= effect.EnableFireTornado;
    }

    public void ResetRuntimeValues()
    {
        attackPowerBonusPercent = 0f;
        fireCountBonus = 0;
        lifeTimeBonus = 0f;
        rangeBonusPercent = 0f;
        fireTornadoEnabled = false;
        cooldownTimer = 0f;
        activeTimer = 0f;
        isSkillRunning = false;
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
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, moveSpeed, 1);
                return true;
            case SkillStatType.Range:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, RangeMultiplier, 2);
                return true;
            case SkillStatType.DamageInterval:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, damageTickInterval, 2);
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
        permanentRangeBonusPercent = 0f;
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

    public void AddPermanentRangeBonusPercent(float percent)
    {
        permanentRangeBonusPercent += percent;
    }

    public void AddPermanentCooldownReductionPercent(float percent)
    {
        permanentCooldownReductionPercent += percent;
    }

    public void AddPermanentCriticalDamageBonusPercent(float percent)
    {
        permanentCriticalDamageBonusPercent += percent;
    }

    float Fire()
    {
        Transform fireTransform = muzzle != null ? muzzle : transform;
        Transform tornadoOwnerRoot = ownerRoot != null ? ownerRoot : fireTransform.root;
        Vector2 baseDirection = fireTransform.up;
        Vector3 spawnPosition = fireTransform.position + Vector3.up * spawnYOffset;
        int fireCount = FinalFireCount;
        float activeDuration = FinalLifeTime;

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            tornadoOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);
        MonsterStatusEffectRequest burnRequest = fireTornadoEnabled
            ? MonsterStatusEffectDefinitions.CreateBurnRequest(
                skillId,
                heroFinalStatus,
                tornadoOwnerRoot)
            : default;

        TornadoRuntimeData runtimeData = new(
            moveSpeed,
            FinalLifeTime,
            damageTickInterval,
            pullForce,
            pullDuration,
            RangeMultiplier,
            targetLayers,
            fireTornadoEnabled,
            burnRequest);

        for (int projectileIndex = 0; projectileIndex < fireCount; projectileIndex++)
        {
            Vector2 spreadDirection = GetSpreadDirection(baseDirection, projectileIndex, fireCount);
            TornadoSpawnContext spawnContext = new(
                tornadoPrefab,
                damageContext,
                runtimeData,
                spawnPosition,
                spreadDirection,
                tornadoOwnerRoot);

            Tornado tornado = bulletsPolling.SpawnTornado(initialPoolSize, spawnContext);
            if (tornado != null)
            {
                activeDuration = Mathf.Max(activeDuration, tornado.ExpectedTotalDuration);
            }
        }

        return activeDuration;
    }

    void StartActiveDuration(float duration)
    {
        activeTimer = Mathf.Max(0.1f, duration);
        isSkillRunning = true;
    }

    void UpdateActiveTimer(float deltaTime)
    {
        activeTimer -= deltaTime;
        if (activeTimer > 0f)
        {
            return;
        }

        activeTimer = 0f;
        isSkillRunning = false;
        cooldownTimer = FinalCooldown;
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
        baseFireCount = Mathf.Max(1, baseFireCount);
        spreadAngleStep = Mathf.Max(0f, spreadAngleStep);
        moveSpeed = Mathf.Max(0f, moveSpeed);
        lifeTime = Mathf.Max(0.1f, lifeTime);
        damageTickInterval = Mathf.Max(0.05f, damageTickInterval);
        pullForce = Mathf.Max(0f, pullForce);
        pullDuration = Mathf.Max(0f, pullDuration);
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
