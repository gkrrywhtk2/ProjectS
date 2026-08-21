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

    [Header("Burn")]
    [SerializeField] private bool canReceiveBurn = true;
    [SerializeField] private bool canBeExecuted = true;

    [Header("Poison")]
    [SerializeField] private bool canReceivePoison = true;
    [SerializeField, Range(0f, 100f)] private float poisonMoveSpeedReductionPercent = 10f;

    [Header("Damage Text")]
    [SerializeField] private Transform damageTextPivot;
    [SerializeField] private int damageTextPoolIndex;

    private Coroutine burnCoroutine;
    private Coroutine poisonCoroutine;
    private MonsterVisual monsterVisual;
    private MonsterMovement monsterMovement;
    private bool isDead;
    private bool isBurning;
    private bool canTakeDamage = true;
    private int splitDepth;

    public MonsterData MonsterData => monsterData;
    public float MaxHealth => Mathf.Max(0f, maxHealth);
    public float CurrentHealth => nowHealth;
    public float HealthNormalized => MaxHealth > 0f ? nowHealth / MaxHealth : 0f;
    public bool IsDead => isDead;
    public int SplitDepth => splitDepth;
    public bool IsBurning => isBurning;
    public bool IsPoisoned => poisonCoroutine != null;
    public bool CanBeExecuted => canBeExecuted && !isDead;
    public bool CanTakeDamage => canTakeDamage && !isDead;
    public event System.Action<Monster_Health> HealthChanged;
    public event System.Action<Monster_Health> Died;

    private void Awake()
    {
        CacheDamageTextPivot();
        CacheMonsterVisual();
        CacheMonsterMovement();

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
        int runtimeSplitDepth = 0)
    {
        monsterData = data;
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

    public void SetDamageable(bool value)
    {
        canTakeDamage = value;
    }

    public void TakeDamage(DamageContext damageContext)
    {
        if (!CanTakeDamage)
        {
            return;
        }

        DamageContext resolvedDamageContext = DamageCalculator.ResolveForHit(damageContext);
        int finalDamage = ApplyIncomingDamageTraits(resolvedDamageContext);
        float appliedDamage = ApplyDamage(finalDamage, resolvedDamageContext.IsCritical);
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
        if (!canReceivePoison || isDead || damageContext.FinalDamage <= 0 || duration <= 0f)
        {
            return;
        }

        StopPoison();
        SetPoisonVisualActive(true);
        ApplyPoisonSlow(duration);
        poisonCoroutine = StartCoroutine(PoisonRoutine(damageContext, duration, tickInterval));
    }

    private float ApplyDamage(float damage, bool isCritical = false)
    {
        if (!CanTakeDamage || damage <= 0f)
        {
            return 0f;
        }

        float previousHealth = nowHealth;
        nowHealth = Mathf.Max(0f, nowHealth - damage);
        float appliedDamage = Mathf.Max(0f, previousHealth - nowHealth);
        NotifyHealthChanged();

        PlayHitFlash();
        ShowDamageText(damage, isCritical);
        if (nowHealth <= 0f)
        {
            Die();
        }

        return appliedDamage;
    }

    private int ApplyIncomingDamageTraits(DamageContext damageContext)
    {
        int finalDamage = damageContext.FinalDamage;
        if (monsterData == null)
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

        GameObject damageTextObject = DamageTextPooling.instance.Get(damageTextPoolIndex);
        if (damageTextObject == null)
        {
            return;
        }

        Transform pivot = damageTextPivot != null ? damageTextPivot : transform;
        damageTextObject.transform.position = pivot.position;

        DamageText damageText = damageTextObject.GetComponentInChildren<DamageText>(true);
        if (damageText == null)
        {
            return;
        }

        damageText.InitText(damage, isCritical);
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
        RemovePoisonSlow();
    }

    private void StopBurn()
    {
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
        if (poisonCoroutine != null)
        {
            StopCoroutine(poisonCoroutine);
            poisonCoroutine = null;
        }

        SetPoisonVisualActive(false);
        RemovePoisonSlow();
    }

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        ApplyDeathTraits();
        Died?.Invoke(this);
        StopBurn();
        StopPoison();
        GiveExpReward();
        SpawnDeathEffect();

        if (deactivateOnDeath)
        {
            gameObject.SetActive(false);
        }
    }

    private void ApplyDeathTraits()
    {
        if (monsterData == null || monsterData.Traits == null)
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
        if (monsterData == null || monsterData.ExpReward <= 0f)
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

    private void ApplyPoisonSlow(float duration)
    {
        CacheMonsterMovement();
        if (monsterMovement == null || poisonMoveSpeedReductionPercent <= 0f)
        {
            return;
        }

        float speedMultiplier = 1f - (poisonMoveSpeedReductionPercent / 100f);
        monsterMovement.ApplyPoisonSlow(speedMultiplier, duration);
    }

    private void RemovePoisonSlow()
    {
        CacheMonsterMovement();
        monsterMovement?.RemovePoisonSlow();
    }

    private void NotifyHealthChanged()
    {
        HealthChanged?.Invoke(this);
    }
}
