using TMPro;
using System;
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

    private bool isDead;
    private GameStateManager gameStateManager;

    public float MaxHealth => maxHealth;
    public float CurrentHealth => nowHealth;
    public float HealthNormalized => maxHealth > 0f ? nowHealth / maxHealth : 0f;
    public bool IsDead => isDead;

    public event Action<float, float> HealthChanged;
    public event Action<Box_Health> Died;

    private void Awake()
    {
        gameStateManager = FindFirstObjectByType<GameStateManager>();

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
        SetHealth(maxHealth);
    }

    public void SetMaxHealth(float value, bool fillHealth)
    {
        float previousMaxHealth = maxHealth;
        maxHealth = Mathf.Max(0f, value);

        if (fillHealth)
        {
            isDead = false;
            SetHealth(maxHealth);
            if (Mathf.Approximately(previousMaxHealth, maxHealth))
            {
                NotifyHealthChanged();
            }

            return;
        }

        nowHealth = Mathf.Clamp(nowHealth, 0f, maxHealth);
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

        SetHealth(nowHealth - damage);
        if (nowHealth <= 0f)
        {
            Die();
        }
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

        if (!Mathf.Approximately(previousHealth, nowHealth))
        {
            NotifyHealthChanged();
        }
    }

    private void NotifyHealthChanged()
    {
        HealthChanged?.Invoke(nowHealth, maxHealth);
    }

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

    private void Die()
    {
        if (isDead)
        {
            return;
        }

        isDead = true;
        Died?.Invoke(this);
        gameStateManager?.GameOver();

        if (deactivateOnDeath)
        {
            gameObject.SetActive(false);
        }
    }
}
