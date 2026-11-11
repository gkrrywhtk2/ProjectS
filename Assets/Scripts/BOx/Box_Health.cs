using TMPro;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class Box_Health : MonoBehaviour
{
    [Header("Health")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float nowHealth;
    [SerializeField] private bool resetHealthOnEnable = true;
    [SerializeField] private bool deactivateOnDeath;
    public TMP_Text healthText;
    public Slider healthSlider;
    public GameObject boxDamageTextPrefab;

    private readonly List<HpDamageText> boxDamageTextPool = new();
    private bool isDead;
    private bool lowHealthWarningIssued;
    private GameStateManager gameStateManager;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private MonsterManager monsterManager;
#endif

    public float MaxHealth => maxHealth;
    public float CurrentHealth => nowHealth;
    public float HealthNormalized => maxHealth > 0f ? nowHealth / maxHealth : 0f;
    public bool IsDead => isDead;

    public event Action<float, float> HealthChanged;
    public event Action<Box_Health> Died;

    private void Awake()
    {
        gameStateManager = FindFirstObjectByType<GameStateManager>();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        monsterManager = FindFirstObjectByType<MonsterManager>();
#endif

        if (!resetHealthOnEnable)
        {
            nowHealth = Mathf.Clamp(nowHealth, 0f, maxHealth);
        }

        HealthChanged += UpdateHealthText;
        NotifyHealthChanged();
    }

    private void OnEnable()
    {
        if (resetHealthOnEnable)
        {
            ResetHealth();
        }
        else
        {
            NotifyHealthChanged();
        }
    }

    private void Update()
    {
        UpdateHealthSlider();
    }

    private void OnDestroy()
    {
        HealthChanged -= UpdateHealthText;
    }

    private void OnValidate()
    {
        maxHealth = Mathf.Max(0f, maxHealth);
        nowHealth = Mathf.Clamp(nowHealth, 0f, maxHealth);
    }

    public void ResetHealth()
    {
        isDead = false;
        lowHealthWarningIssued = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        BoxBalanceReportRuntimeCache.ResetRuntimeData();
#endif
        SetHealth(maxHealth);
    }

    public void SetMaxHealth(float value, bool fillHealth)
    {
        float previousMaxHealth = maxHealth;
        maxHealth = Mathf.Max(0f, value);

        if (fillHealth)
        {
            isDead = false;
            lowHealthWarningIssued = false;
            SetHealth(maxHealth);
            if (Mathf.Approximately(previousMaxHealth, maxHealth))
            {
                NotifyHealthChanged();
            }

            return;
        }

        nowHealth = Mathf.Clamp(nowHealth, 0f, maxHealth);
        if (HealthNormalized >= .35f) lowHealthWarningIssued = false;
        if (!Mathf.Approximately(previousMaxHealth, maxHealth))
        {
            NotifyHealthChanged();
        }
    }

    public void TakeDamage(float damage)
    {
        if (isDead || damage <= 0f)
        {
            return;
        }

        float previousHealth = nowHealth;
        SetHealth(nowHealth - damage);
        float appliedDamage = previousHealth - nowHealth;
        if (appliedDamage > 0f && nowHealth > 0f && HealthNormalized <= .25f && !lowHealthWarningIssued)
        {
            lowHealthWarningIssued = true;
            UiAudioFeedback.Present(ProjectS.Audio.SoundId.BoxDanger, UiAudioFeedback.Begin());
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        RecordBoxDamageForBalanceReport(appliedDamage);
#endif
        ShowBoxDamageText(appliedDamage);
        if (nowHealth <= 0f)
        {
            Die();
        }
    }

    public void NotifyMonsterReachedBox()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        BoxBalanceReportRuntimeCache.RecordMonsterReachBox();
#endif
    }

    public void Heal(float amount)
    {
        if (isDead || amount <= 0f)
        {
            return;
        }

        SetHealth(nowHealth + amount);
    }

    [ContextMenu("Kill For Test")]
    public void KillForTest()
    {
        if (isDead)
        {
            return;
        }

        SetHealth(0f);
        Die();
    }

    private void SetHealth(float value)
    {
        float previousHealth = nowHealth;
        nowHealth = Mathf.Clamp(value, 0f, maxHealth);
        if (HealthNormalized >= .35f) lowHealthWarningIssued = false;

        if (!Mathf.Approximately(previousHealth, nowHealth))
        {
            NotifyHealthChanged();
        }
    }

    private void NotifyHealthChanged()
    {
        HealthChanged?.Invoke(nowHealth, maxHealth);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    private void RecordBoxDamageForBalanceReport(float appliedDamage)
    {
        if (appliedDamage <= 0f)
        {
            return;
        }

        BoxBalanceReportRuntimeCache.RecordBoxDamage(appliedDamage, GetCurrentWave());
    }

    private int GetCurrentWave()
    {
        if (monsterManager == null)
        {
            monsterManager = FindFirstObjectByType<MonsterManager>();
        }

        return monsterManager != null ? monsterManager.CurrentStartedWave : 0;
    }
#endif

    private void UpdateHealthText(float currentHealth, float currentMaxHealth)
    {
        if (healthText == null)
        {
            return;
        }

        healthText.text = $"{Mathf.CeilToInt(currentHealth)}";
    }

    private void UpdateHealthSlider()
    {
        if (healthSlider == null)
        {
            return;
        }

        healthSlider.value = HealthNormalized;
    }

    private void ShowBoxDamageText(float damage)
    {
        if (damage <= 0f || boxDamageTextPrefab == null || healthText == null)
        {
            return;
        }

        HpDamageText damageText = GetBoxDamageText();
        if (damageText == null)
        {
            return;
        }

        RectTransform healthTextRectTransform = healthText.rectTransform;
        damageText.Play(damage, healthTextRectTransform.anchoredPosition);
    }

    private HpDamageText GetBoxDamageText()
    {
        for (int index = 0; index < boxDamageTextPool.Count; index++)
        {
            HpDamageText pooledText = boxDamageTextPool[index];
            if (pooledText != null && !pooledText.gameObject.activeSelf)
            {
                pooledText.gameObject.SetActive(true);
                return pooledText;
            }
        }

        Transform parent = GetBoxDamageTextParent();
        GameObject damageTextObject = Instantiate(boxDamageTextPrefab, parent, false);
        HpDamageText damageText = damageTextObject.GetComponent<HpDamageText>();
        if (damageText == null)
        {
            damageText = damageTextObject.AddComponent<HpDamageText>();
        }

        damageTextObject.SetActive(true);
        boxDamageTextPool.Add(damageText);
        return damageText;
    }

    private Transform GetBoxDamageTextParent()
    {
        if (healthText != null && healthText.transform.parent != null)
        {
            return healthText.transform.parent;
        }

        if (healthSlider != null)
        {
            return healthSlider.transform;
        }

        return transform;
    }

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        Died?.Invoke(this);
        if (!CombatSessionContext.IsTutorial) gameStateManager?.GameOver();

        if (deactivateOnDeath)
        {
            gameObject.SetActive(false);
        }
    }
}
