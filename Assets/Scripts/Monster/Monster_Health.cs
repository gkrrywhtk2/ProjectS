using System;
using UnityEngine;

public class Monster_Health : MonoBehaviour, IDamageable
{
    [Header("Monster Data")]
    [SerializeField] private MonsterData monsterData;

    [Header("Health")]
    [SerializeField] private float maxHealth = 10f;
    [SerializeField] private float nowHealth;
    [SerializeField] private bool resetHealthOnEnable = true;
    [SerializeField] private bool deactivateOnDeath = true;
    [SerializeField] private GameObject deadEffect;
    [SerializeField] private Vector3 deadEffectScale = Vector3.one;
    [SerializeField] private Transform rootObject;

    [Header("Exp Reward")]
    [SerializeField, Min(0f)] private float expRewardDelay = 1f;

    private static Transform cachedEffectRootObject;
    private static MonsterSpawner cachedMonsterSpawner;
    private static MonsterManager cachedMonsterManager;

    [Header("Burn")]
    [SerializeField] private bool canReceiveBurn = true;
    [SerializeField] private bool canBeExecuted = true;

    [Header("Poison")]
    [SerializeField] private bool canReceivePoison = true;
    [SerializeField, Range(0f, 100f)] private float poisonMoveSpeedReductionPercent = 10f;

    [Header("Status Effects")]
    [SerializeField] private MonsterStatusEffectController statusEffectController;

    [Header("Damage Text")]
    [SerializeField] private Transform damageTextPivot;
    [SerializeField] private int damageTextPoolIndex;

    private Coroutine burnCoroutine;
    private Coroutine poisonCoroutine;
    private MonsterVisual monsterVisual;
    private MonsterMovement monsterMovement;
    private bool isDead;
    private DailyQuestObjectiveType dailyQuestKillObjectiveType = DailyQuestObjectiveType.NormalMonsterKills;
    private bool isBurning;
    private bool canTakeDamage = true;
    private bool isFixedBoss;
    private int splitDepth;

    internal MonsterSpawner PoolOwner { get; set; }
    internal GameObject PoolInstance { get; set; }
    internal int PoolReturnId { get; set; }

    public MonsterData MonsterData => monsterData;
    public float MaxHealth => Mathf.Max(0f, maxHealth);
    public float CurrentHealth => nowHealth;
    public float HealthNormalized => MaxHealth > 0f ? nowHealth / MaxHealth : 0f;
    public bool IsDead => isDead;
    public DailyQuestObjectiveType DailyQuestKillObjectiveType => dailyQuestKillObjectiveType;
    public int SplitDepth => splitDepth;
    public bool IsBurning => statusEffectController != null
        ? statusEffectController.HasStatus(MonsterStatusEffectType.Burn)
        : isBurning;
    public bool IsPoisoned => statusEffectController != null
        ? statusEffectController.HasStatus(MonsterStatusEffectType.Poison)
        : poisonCoroutine != null;
    public bool CanBeExecuted => canBeExecuted && !isDead && !isFixedBoss;
    public bool CanTakeDamage => canTakeDamage && !isDead;
    public bool IsFixedBoss => isFixedBoss;
    public System.Collections.Generic.IReadOnlyList<MonsterStatusEffectSnapshot> ActiveStatusEffects =>
        CacheStatusEffectController()?.ActiveStatusEffects ?? System.Array.Empty<MonsterStatusEffectSnapshot>();
    internal bool CanReceiveBurnStatus => canReceiveBurn && !isDead;
    internal bool CanReceivePoisonStatus => canReceivePoison && !isDead;
    internal bool IsActiveForStatusEffects => !isDead && isActiveAndEnabled;
    internal float LegacyPoisonStatusSpeedMultiplier => Mathf.Clamp01(1f - (poisonMoveSpeedReductionPercent / 100f));
    public event System.Action<Monster_Health> HealthChanged;
    public event System.Action<Monster_Health> Died;
    public event System.Action<Monster_Health, float> DamageApplied;

    private void Awake()
    {
        CacheDamageTextPivot();
        CacheMonsterVisual();
        CacheMonsterMovement();
        CacheStatusEffectController();

        if (!resetHealthOnEnable)
        {
            nowHealth = Mathf.Clamp(nowHealth, 0f, MaxHealth);
        }
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(0f, maxHealth);
        expRewardDelay = Mathf.Max(0f, expRewardDelay);
        CacheDamageTextPivot();
        CacheMonsterVisual();
        CacheMonsterMovement();
        CacheStatusEffectController(false);
    }

    private void OnEnable()
    {
        if (resetHealthOnEnable)
        {
            ResetHealth();
        }
    }

    private void OnDisable()
    {
        StopBurn();
        StopPoison();
        if (PoolOwner != null)
            PoolOwner.OnMonsterDisabled(this);
    }

    public void ResetHealth()
    {
        isDead = false;
        StopBurn();
        StopPoison();
        nowHealth = MaxHealth;
        NotifyHealthChanged();
    }

    public void Initialize(
        MonsterData data,
        float resolvedMaxHealth,
        bool resetHealth = true,
        int runtimeSplitDepth = 0,
        TutorialMonsterContext trainingContext = null)
    {
        TrainingContext = trainingContext;
        monsterData = data;
        isFixedBoss = false;
        dailyQuestKillObjectiveType = DailyQuestObjectiveType.NormalMonsterKills;
        maxHealth = Mathf.Max(0f, resolvedMaxHealth);
        splitDepth = Mathf.Max(0, runtimeSplitDepth);

        if (resetHealth)
        {
            ResetHealth();
            return;
        }

        nowHealth = Mathf.Clamp(nowHealth, 0f, MaxHealth);
        NotifyHealthChanged();
    }

    public void SetMonsterData(MonsterData data, bool resetHealth = true)
    {
        Initialize(data, data != null ? data.BaseHealth : maxHealth, resetHealth, 0);
    }

    public void SetDailyQuestKillObjectiveType(DailyQuestObjectiveType objectiveType)
    {
        dailyQuestKillObjectiveType = objectiveType switch
        {
            DailyQuestObjectiveType.BossKills => DailyQuestObjectiveType.BossKills,
            DailyQuestObjectiveType.EliteKills => DailyQuestObjectiveType.EliteKills,
            _ => DailyQuestObjectiveType.NormalMonsterKills
        };
    }

    public void SetDamageable(bool value)
    {
        canTakeDamage = value;
    }

    public void SetFixedBoss(bool value)
    {
        isFixedBoss = value;
    }

    public void TakeDamage(DamageContext damageContext)
    {
        if (!CanTakeDamage)
        {
            return;
        }

        DamageContext resolvedDamageContext = DamageCalculator.ResolveForHit(damageContext);
        AttackBlockCountMonsterTraitRuntime blockRuntime = GetComponent<AttackBlockCountMonsterTraitRuntime>();
        blockRuntime?.ClearBlockedIncomingDamage();

        int finalDamage = ApplyIncomingDamageTraits(resolvedDamageContext);
        float appliedDamage = ApplyDamage(finalDamage, resolvedDamageContext.IsCritical, resolvedDamageContext.SkillId);
        if (finalDamage <= 0 && blockRuntime != null && blockRuntime.ConsumeBlockedIncomingDamage())
        {
            ShowDamageText(0f, resolvedDamageContext.IsCritical);
        }

        SkillDamageRuntimeCache.RecordDamage(resolvedDamageContext, appliedDamage);
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f)
        {
            return;
        }

        float previousHealth = nowHealth;
        nowHealth = Mathf.Min(nowHealth + amount, MaxHealth);
        if (!Mathf.Approximately(previousHealth, nowHealth))
        {
            NotifyHealthChanged();
        }
    }

    public void ApplyBurn(int damagePerTick, float duration, float tickInterval)
    {
        if (TryApplyBurnWithStatusController(damagePerTick, duration, tickInterval))
        {
            return;
        }

        if (!canReceiveBurn || isDead || damagePerTick <= 0 || duration <= 0f)
        {
            return;
        }

        StopBurn();
        isBurning = true;
        SetBurnVisualActive(true);
        burnCoroutine = StartCoroutine(BurnRoutine(damagePerTick, duration, tickInterval));
    }

    public void ApplyPersistentBurn(DamageContext damageContext, float tickInterval)
    {
        if (TryApplyPersistentBurnWithStatusController(damageContext, tickInterval))
        {
            return;
        }

        if (!canReceiveBurn || isDead || damageContext.FinalDamage <= 0 || isBurning)
        {
            return;
        }

        isBurning = true;
        SetBurnVisualActive(true);
        burnCoroutine = StartCoroutine(PersistentBurnRoutine(damageContext, tickInterval));
    }

    public void ApplyPoison(DamageContext damageContext, float duration, float tickInterval)
    {
        if (TryApplyPoisonWithStatusController(damageContext, duration, tickInterval))
        {
            return;
        }

        if (!canReceivePoison || isDead || damageContext.FinalDamage <= 0 || duration <= 0f)
        {
            return;
        }

        StopPoison();
        SetPoisonVisualActive(true);
        poisonCoroutine = StartCoroutine(PoisonRoutine(damageContext, duration, tickInterval));
    }

    public void CollectStatusEffectSnapshots(System.Collections.Generic.List<MonsterStatusEffectSnapshot> results)
    {
        CacheStatusEffectController()?.CollectStatusEffectSnapshots(results);
    }

    internal void ApplyStatusDamage(float damage)
    {
        ApplyDamage(damage);
    }

    internal void ApplyStatusDamage(DamageContext damageContext)
    {
        TakeDamage(damageContext);
    }

    internal void SetBurnStatusVisual(bool active)
    {
        SetBurnVisualActive(active);
    }

    internal void SetPoisonStatusVisual(bool active)
    {
        SetPoisonVisualActive(active);
    }

    public TutorialMonsterContext TrainingContext { get; private set; }
    public event Action<Monster_Health, int, float> DamageResolved;
    public event Action<Monster_Health> DeathResolved;

    private float ApplyDamage(float damage, bool isCritical = false, int skillId = -1)
    {
        if (!CanTakeDamage || damage <= 0f)
        {
            return 0f;
        }

        if (isFixedBoss)
        {
            // A score boss has no finite health pool. Keep normal hit feedback and
            // damage modifiers, but allow every hit to count throughout the run.
            PlayHitFlash();
            ShowDamageText(damage, isCritical);
            DamageApplied?.Invoke(this, damage);
            SkillAudioFeedback.ReportAppliedDamage(skillId, damage);
            DamageResolved?.Invoke(this, skillId, damage);
            return damage;
        }

        float previousHealth = nowHealth;
        nowHealth = Mathf.Max(0f, nowHealth - damage);
        float appliedDamage = Mathf.Max(0f, previousHealth - nowHealth);
        NotifyHealthChanged();

        PlayHitFlash();
        ShowDamageText(damage, isCritical);
        if (appliedDamage > 0f)
        {
            // Notify before Die, including lethal hits. Death may return this object to its pool.
            SkillAudioFeedback.ReportAppliedDamage(skillId, appliedDamage);
            DamageResolved?.Invoke(this, skillId, appliedDamage);
            TrainingContext?.Sink.OnTrainingDamage(TrainingContext, skillId, appliedDamage);
        }
        if (nowHealth <= 0f)
        {
            Die();
        }

        if (appliedDamage > 0f)
            DamageApplied?.Invoke(this, appliedDamage);

        return appliedDamage;
    }

    private int ApplyIncomingDamageTraits(DamageContext damageContext)
    {
        int finalDamage = damageContext.FinalDamage;
        if (monsterData == null || TrainingContext != null)
        {
            return finalDamage;
        }

        foreach (MonsterTraitSO trait in monsterData.Traits)
        {
            if (trait == null)
            {
                continue;
            }

            finalDamage = trait.ModifyIncomingDamage(this, damageContext, finalDamage);
        }

        return finalDamage;
    }

    private void ShowDamageText(float damage, bool isCritical)
    {
        if (DamageTextPooling.instance == null)
        {
            return;
        }

        Transform pivot = damageTextPivot != null ? damageTextPivot : transform;
        DamageTextPooling.instance.Spawn(damageTextPoolIndex, pivot.position, damage, isCritical);
    }

    private System.Collections.IEnumerator BurnRoutine(int damagePerTick, float duration, float tickInterval)
    {
        float safeTickInterval = Mathf.Max(0.01f, tickInterval);
        float elapsedTime = 0f;

        while (!isDead && elapsedTime < duration)
        {
            yield return new WaitForSeconds(safeTickInterval);
            elapsedTime += safeTickInterval;

            if (!isDead && isActiveAndEnabled)
            {
                ApplyDamage(damagePerTick);
            }
        }

        burnCoroutine = null;
        isBurning = false;
        SetBurnVisualActive(false);
    }

    private System.Collections.IEnumerator PersistentBurnRoutine(DamageContext damageContext, float tickInterval)
    {
        WaitForSeconds wait = new(Mathf.Max(0.01f, tickInterval));

        while (!isDead && isActiveAndEnabled)
        {
            yield return wait;

            if (!isDead && isActiveAndEnabled)
            {
                TakeDamage(damageContext);
            }
        }

        burnCoroutine = null;
    }

    private System.Collections.IEnumerator PoisonRoutine(DamageContext damageContext, float duration, float tickInterval)
    {
        float safeTickInterval = Mathf.Max(0.01f, tickInterval);
        float elapsedTime = 0f;

        while (!isDead && elapsedTime < duration)
        {
            yield return new WaitForSeconds(safeTickInterval);
            elapsedTime += safeTickInterval;

            if (!isDead && isActiveAndEnabled)
            {
                TakeDamage(damageContext);
            }
        }

        poisonCoroutine = null;
        SetPoisonVisualActive(false);
    }

    private void StopBurn()
    {
        if (statusEffectController != null)
        {
            statusEffectController.RemoveStatus(MonsterStatusEffectType.Burn);
            return;
        }

        if (burnCoroutine != null)
        {
            StopCoroutine(burnCoroutine);
            burnCoroutine = null;
        }

        isBurning = false;
        SetBurnVisualActive(false);
    }

    private void StopPoison()
    {
        if (statusEffectController != null)
        {
            statusEffectController.RemoveStatus(MonsterStatusEffectType.Poison);
            return;
        }

        if (poisonCoroutine != null)
        {
            StopCoroutine(poisonCoroutine);
            poisonCoroutine = null;
        }

        SetPoisonVisualActive(false);
    }

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        if (TrainingContext == null && cachedMonsterManager == null)
            cachedMonsterManager = FindFirstObjectByType<MonsterManager>();
        if (TrainingContext == null && (cachedMonsterManager == null
            || cachedMonsterManager.CurrentSpawnProfile == null
            || !cachedMonsterManager.CurrentSpawnProfile.LocalOnlyResult))
            DailyQuest_Root.ReportProgress(dailyQuestKillObjectiveType);
        ApplyDeathTraits();
        Died?.Invoke(this);
        StopBurn();
        StopPoison();
        GiveExpReward();
        TrainingContext?.Sink.OnTrainingDeath(TrainingContext);
        DeathResolved?.Invoke(this);
        SpawnDeathEffect();

        if (deactivateOnDeath)
        {
            gameObject.SetActive(false);
        }
    }

    private bool TryApplyBurnWithStatusController(int damagePerTick, float duration, float tickInterval)
    {
        MonsterStatusEffectController controller = CacheStatusEffectController();
        if (controller == null)
        {
            return false;
        }

        controller.Apply(MonsterStatusEffectRequest.RawDamage(
            MonsterStatusEffectType.Burn,
            damagePerTick,
            duration,
            tickInterval));
        return true;
    }

    private bool TryApplyPersistentBurnWithStatusController(DamageContext damageContext, float tickInterval)
    {
        MonsterStatusEffectController controller = CacheStatusEffectController();
        if (controller == null)
        {
            return false;
        }

        controller.Apply(MonsterStatusEffectRequest.DamageContextTick(
            MonsterStatusEffectType.Burn,
            damageContext,
            0f,
            tickInterval,
            true,
            false));
        return true;
    }

    private bool TryApplyPoisonWithStatusController(DamageContext damageContext, float duration, float tickInterval)
    {
        MonsterStatusEffectController controller = CacheStatusEffectController();
        if (controller == null)
        {
            return false;
        }

        controller.Apply(MonsterStatusEffectRequest.DamageContextTick(
            MonsterStatusEffectType.Poison,
            damageContext,
            duration,
            tickInterval));
        return true;
    }

    private void ApplyDeathTraits()
    {
        if (monsterData == null || monsterData.Traits == null || TrainingContext != null)
        {
            return;
        }

        MonsterDeathContext deathContext = new(
            this,
            monsterData,
            GetMonsterSpawner(),
            transform.position,
            transform.rotation,
            splitDepth);

        foreach (MonsterTraitSO trait in monsterData.Traits)
        {
            if (trait == null)
            {
                continue;
            }

            trait.OnDeath(deathContext);
        }
    }

    private MonsterSpawner GetMonsterSpawner()
    {
        MonsterSpawner parentSpawner = GetComponentInParent<MonsterSpawner>();
        if (parentSpawner != null)
        {
            cachedMonsterSpawner = parentSpawner;
            return parentSpawner;
        }

        if (cachedMonsterSpawner != null)
        {
            return cachedMonsterSpawner;
        }

        cachedMonsterSpawner = FindFirstObjectByType<MonsterSpawner>();
        return cachedMonsterSpawner;
    }

    private void GiveExpReward()
    {
        if (TrainingContext != null || monsterData == null || monsterData.ExpReward <= 0f)
        {
            return;
        }

        HeroInGameLevel.AddExpToCurrentHero(monsterData.ExpReward, expRewardDelay);
    }

    private void SpawnDeathEffect()
    {
        GameObject effectPrefab = GetDeathEffectPrefab();
        if (effectPrefab == null)
        {
            return;
        }

        GameObject spawnedEffect = Instantiate(
            effectPrefab,
            transform.position,
            effectPrefab.transform.rotation,
            GetEffectRootObject());
        spawnedEffect.transform.localScale = GetDeathEffectScale();
    }

    private Transform GetEffectRootObject()
    {
        if (rootObject != null)
        {
            return rootObject;
        }

        if (cachedEffectRootObject != null)
        {
            return cachedEffectRootObject;
        }

        BulletEffectPooling effectPooling = FindFirstObjectByType<BulletEffectPooling>();
        if (effectPooling == null)
        {
            return null;
        }

        cachedEffectRootObject = effectPooling.RootObject;
        return cachedEffectRootObject;
    }

    private GameObject GetDeathEffectPrefab()
    {
        if (monsterData != null && monsterData.DeadEffectPrefab != null)
        {
            return monsterData.DeadEffectPrefab;
        }

        return deadEffect;
    }

    private Vector3 GetDeathEffectScale()
    {
        if (monsterData != null)
        {
            return monsterData.DeadEffectScale;
        }

        return deadEffectScale;
    }

    private void CacheDamageTextPivot()
    {
        if (damageTextPivot != null)
        {
            return;
        }

        Transform pivot = transform.Find("DamageTextPivot");
        damageTextPivot = pivot != null ? pivot : transform;
    }

    private void CacheMonsterVisual()
    {
        if (monsterVisual != null)
        {
            return;
        }

        monsterVisual = GetComponentInChildren<MonsterVisual>(true);
    }

    private void CacheMonsterMovement()
    {
        if (monsterMovement != null)
        {
            return;
        }

        monsterMovement = GetComponent<MonsterMovement>();
        if (monsterMovement == null)
        {
            monsterMovement = GetComponentInParent<MonsterMovement>();
        }
    }

    private MonsterStatusEffectController CacheStatusEffectController(bool allowAddComponent = true)
    {
        if (statusEffectController == null)
        {
            statusEffectController = GetComponent<MonsterStatusEffectController>();
        }

        if (statusEffectController == null && allowAddComponent)
        {
            statusEffectController = gameObject.AddComponent<MonsterStatusEffectController>();
        }

        if (statusEffectController != null)
        {
            statusEffectController.Initialize(this, monsterMovement);
        }

        return statusEffectController;
    }

    private void SetBurnVisualActive(bool active)
    {
        CacheMonsterVisual();
        if (monsterVisual == null || monsterVisual.flame == null)
        {
            return;
        }

        monsterVisual.flame.SetActive(active);
    }

    private void PlayHitFlash()
    {
        CacheMonsterVisual();
        monsterVisual?.PlayHitFlash();
    }

    private void SetPoisonVisualActive(bool active)
    {
        CacheMonsterVisual();
        if (monsterVisual == null || monsterVisual.poision == null)
        {
            return;
        }

        monsterVisual.poision.SetActive(active);
    }

    private void NotifyHealthChanged()
    {
        HealthChanged?.Invoke(this);
    }
}
