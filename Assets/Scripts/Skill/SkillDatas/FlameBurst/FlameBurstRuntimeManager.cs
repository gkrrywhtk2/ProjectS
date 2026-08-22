using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class FlameBurstRuntimeManager : MonoBehaviour, ISkillRuntimeManager, ISkillPermanentEffectReceiver, ISkillStatDisplayProvider
{
    [Header("Skill")]
    [SerializeField] private int skillId = 7;
    [SerializeField] private bool isActive;
    [SerializeField] private GameStateManager gameStateManager;
    [SerializeField] private FlameBurstTraitDatabase traitDatabase = new();

    [Header("Fire References")]
    [SerializeField] private GameObject flameBurstPrefab;
    [SerializeField] private GameObject[] impactEffectPrefabs;
    [SerializeField] private BulletsPolling bulletsPolling;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform ownerRoot;
    [SerializeField] private HeroFinalStatus heroFinalStatus;

    [Header("Base Stats")]
    [SerializeField] private int initialPoolSize = 6;
    [SerializeField] private float attackCoefficient = 80f;
    [SerializeField] private bool canCritical = true;
    [SerializeField] private float baseCooldown = 4f;
    [SerializeField, Min(1)] private int baseAttackCount = 4;
    [SerializeField] private float burstInterval = 0.15f;
    [SerializeField] private float activeDuration = 0.45f;
    [SerializeField, Min(1)] private int maxDamageTargets = 10;
    [SerializeField] private LayerMask targetLayers;

    [Header("Effect Placement")]
    [SerializeField] private Vector3 localSpawnPosition = new(0.07f, 3.46f, 0f);
    [SerializeField] private Vector3 localSpawnEulerAngles;
    [SerializeField] private Vector3 localSpawnScale = new(0.7f, 0.7f, 0.7f);
    [SerializeField] private float localSpawnYAtMaxRangeBonus = 8f;
    [SerializeField] private float maxRangeBonusForSpawnY = 80f;

    [Header("Runtime Stats")]
    [SerializeField] private int attackCountBonus;
    [SerializeField] private float attackPowerBonusPercent;
    [SerializeField] private float rangeBonusPercent;
    [SerializeField] private bool incinerationEnabled;
    [SerializeField] private float incinerationChancePercent;
    [SerializeField] private float permanentFinalDamageBonusPercent;
    [SerializeField] private int permanentAttackCountBonus;
    [SerializeField] private float permanentRangeBonusPercent;
    [SerializeField] private float permanentCooldownReductionPercent;
    [SerializeField] private float permanentCriticalDamageBonusPercent;

    Coroutine burstRoutine;
    float cooldownTimer;

    public int SkillId => skillId;
    public bool IsActive => isActive;
    public bool IsSkillRunning => burstRoutine != null;
    public float CooldownDuration => FinalCooldown;
    public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);
    public FlameBurstTraitDatabase TraitDatabase => traitDatabase;

    public float AttackPowerMultiplier =>
        1f + ((attackPowerBonusPercent + permanentFinalDamageBonusPercent) / 100f);

    public float TotalRangeBonusPercent => rangeBonusPercent + permanentRangeBonusPercent;
    public float RangeMultiplier => 1f + (TotalRangeBonusPercent / 100f);
    public float SkillCooldown =>
        Mathf.Max(0.05f, baseCooldown * (1f - permanentCooldownReductionPercent / 100f));
    public float FinalCooldown => Mathf.Max(0.05f, SkillCooldown / GetAttackSpeedMultiplier());
    public int FinalAttackCount => Mathf.Max(1, baseAttackCount + attackCountBonus + permanentAttackCountBonus);

    void Awake()
    {
        CacheReferences();
        DeactivatePreplacedFlameBurstInstances();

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

        if (flameBurstPrefab == null || bulletsPolling == null)
        {
            return;
        }

        cooldownTimer -= Time.deltaTime;
        if (cooldownTimer > 0f || burstRoutine != null)
        {
            return;
        }

        burstRoutine = StartCoroutine(FireBurstRoutine());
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
            Debug.LogWarning("[FlameBurstRuntimeManager] Trait database is missing.", this);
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
            Debug.LogWarning("[FlameBurstRuntimeManager] Trait database is missing.", this);
            return false;
        }

        FlameBurstTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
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
            Debug.LogWarning("[FlameBurstRuntimeManager] Trait database is missing.", this);
            return;
        }

        FlameBurstTraitLevelEffectSO effect = traitDatabase.FindEffect(traitId, level);
        if (effect == null)
        {
            Debug.LogWarning(
                $"[FlameBurstRuntimeManager] Missing trait effect. traitId: {traitId}, level: {level}",
                this);
            return;
        }

        attackCountBonus += effect.AttackCountBonus;
        attackPowerBonusPercent += effect.AttackPowerBonusPercent;
        rangeBonusPercent += effect.RangeBonusPercent;
        incinerationEnabled |= effect.EnableIncineration;
        incinerationChancePercent += effect.IncinerationChanceBonusPercent;
    }

    public void ResetRuntimeValues()
    {
        attackCountBonus = 0;
        attackPowerBonusPercent = 0f;
        rangeBonusPercent = 0f;
        incinerationEnabled = false;
        incinerationChancePercent = 0f;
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
                valueData = new SkillStatValueData(SkillStatValueFormat.Count, FinalAttackCount);
                return true;
            case SkillStatType.Duration:
                valueData = new SkillStatValueData(SkillStatValueFormat.Seconds, activeDuration, 1);
                return true;
            case SkillStatType.Range:
                valueData = new SkillStatValueData(SkillStatValueFormat.Number, RangeMultiplier, 1);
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
        permanentAttackCountBonus = 0;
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

    public void AddPermanentAttackCountBonus(int amount)
    {
        permanentAttackCountBonus += amount;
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

    IEnumerator FireBurstRoutine()
    {
        int attackCount = FinalAttackCount;
        for (int index = 0; index < attackCount; index++)
        {
            FireOnce();
            if (index < attackCount - 1)
            {
                yield return new WaitForSeconds(burstInterval);
            }
        }

        yield return new WaitForSeconds(activeDuration);
        cooldownTimer = FinalCooldown;
        burstRoutine = null;
    }

    void FireOnce()
    {
        Transform effectOwnerRoot = ownerRoot != null ? ownerRoot : transform.root;

        DamageContext damageContext = DamageCalculator.Build(
            skillId,
            heroFinalStatus,
            effectOwnerRoot,
            attackCoefficient,
            canCritical,
            AttackPowerMultiplier,
            permanentCriticalDamageBonusPercent);

        FlameBurstRuntimeData runtimeData = new(
            activeDuration,
            RangeMultiplier,
            maxDamageTargets,
            targetLayers,
            incinerationEnabled,
            incinerationChancePercent,
            impactEffectPrefabs);

        FlameBurstSpawnContext spawnContext = new(
            flameBurstPrefab,
            damageContext,
            runtimeData,
            GetSpawnWorldPosition(),
            GetSpawnWorldRotation(),
            localSpawnScale,
            effectOwnerRoot);

        bulletsPolling.SpawnFlameBurst(initialPoolSize, spawnContext);
    }

    Vector3 GetSpawnWorldPosition()
    {
        Transform spawnReference = muzzle != null ? muzzle : transform;
        return spawnReference.TransformPoint(GetScaledLocalSpawnPosition());
    }

    Vector3 GetScaledLocalSpawnPosition()
    {
        Vector3 scaledLocalSpawnPosition = localSpawnPosition;
        float rangeBonusRatio = Mathf.Clamp01(TotalRangeBonusPercent / maxRangeBonusForSpawnY);
        scaledLocalSpawnPosition.y = Mathf.Lerp(
            localSpawnPosition.y,
            localSpawnYAtMaxRangeBonus,
            rangeBonusRatio);

        return scaledLocalSpawnPosition;
    }

    Quaternion GetSpawnWorldRotation()
    {
        Transform spawnReference = muzzle != null ? muzzle : transform;
        return spawnReference.rotation * Quaternion.Euler(localSpawnEulerAngles);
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
        baseAttackCount = Mathf.Max(1, baseAttackCount);
        burstInterval = Mathf.Max(0.01f, burstInterval);
        activeDuration = Mathf.Max(0.01f, activeDuration);
        maxDamageTargets = Mathf.Max(1, maxDamageTargets);
        localSpawnScale.x = Mathf.Max(0.01f, localSpawnScale.x);
        localSpawnScale.y = Mathf.Max(0.01f, localSpawnScale.y);
        localSpawnScale.z = Mathf.Max(0.01f, localSpawnScale.z);
        maxRangeBonusForSpawnY = Mathf.Max(0.01f, maxRangeBonusForSpawnY);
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

    void DeactivatePreplacedFlameBurstInstances()
    {
        Transform effectParent = muzzle != null ? muzzle : transform;
        FlameBurst[] preplacedFlameBursts = effectParent.GetComponentsInChildren<FlameBurst>(true);
        foreach (FlameBurst preplacedFlameBurst in preplacedFlameBursts)
        {
            preplacedFlameBurst.gameObject.SetActive(false);
        }
    }
}
