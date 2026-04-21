using UnityEngine;

public class Monster_Health : MonoBehaviour, IDamageable, IFireStatusReceiver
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

    [Header("Burn")]
    [SerializeField] private bool canReceiveBurn = true;

    private Coroutine burnCoroutine;
    private bool isDead;

    public float MaxHealth => GetConfiguredMaxHealth();
    public float CurrentHealth => nowHealth;
    public float HealthNormalized => MaxHealth > 0f ? nowHealth / MaxHealth : 0f;
    public bool IsDead => isDead;

    private void Awake()
    {
        if (!resetHealthOnEnable)
        {
            nowHealth = Mathf.Clamp(nowHealth, 0f, GetConfiguredMaxHealth());
        }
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
    }

    public void ResetHealth()
    {
        isDead = false;
        StopBurn();
        nowHealth = GetConfiguredMaxHealth();
    }

    public void SetMonsterData(MonsterData data, bool resetHealth = true)
    {
        monsterData = data;

        if (resetHealth)
        {
            ResetHealth();
            return;
        }

        nowHealth = Mathf.Clamp(nowHealth, 0f, GetConfiguredMaxHealth());
    }

    public void TakeDamage(int damage)
    {
        ApplyDamage(damage);
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f)
        {
            return;
        }

        nowHealth = Mathf.Min(nowHealth + amount, MaxHealth);
    }

    public void ApplyBurn(int damagePerTick, float duration, float tickInterval)
    {
        if (!canReceiveBurn || isDead || damagePerTick <= 0 || duration <= 0f)
        {
            return;
        }

        StopBurn();
        burnCoroutine = StartCoroutine(BurnRoutine(damagePerTick, duration, tickInterval));
    }

    private void ApplyDamage(float damage)
    {
        if (isDead || damage <= 0f)
        {
            return;
        }

        nowHealth = Mathf.Max(0f, nowHealth - damage);
        if (nowHealth <= 0f)
        {
            Die();
        }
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
    }

    private void StopBurn()
    {
        if (burnCoroutine == null)
        {
            return;
        }

        StopCoroutine(burnCoroutine);
        burnCoroutine = null;
    }

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        StopBurn();
        SpawnDeathEffect();

        if (deactivateOnDeath)
        {
            gameObject.SetActive(false);
        }
    }

    private void SpawnDeathEffect()
    {
        GameObject effectPrefab = GetDeathEffectPrefab();
        if (effectPrefab == null)
        {
            return;
        }

        GameObject spawnedEffect = Instantiate(effectPrefab, transform.position, effectPrefab.transform.rotation);
        spawnedEffect.transform.localScale = GetDeathEffectScale();
    }

    private float GetConfiguredMaxHealth()
    {
        if (monsterData != null)
        {
            return Mathf.Max(0f, monsterData.MaxHealth);
        }

        return Mathf.Max(0f, maxHealth);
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
}
