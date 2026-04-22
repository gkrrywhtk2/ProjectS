using System;
using UnityEngine;

public class BaseHeroStatus : MonoBehaviour
{
    [Header("Base Stats")]
    [SerializeField] private int baseAttackPower = 1;
    [SerializeField] private float attackSpeed = 100f;
    [SerializeField, Range(0f, 100f)] private float criticalChance = 0f;
    [SerializeField] private float criticalDamage = 150f;

    public event Action StatusChanged;

    public int BaseAttackPower => Mathf.Max(0, baseAttackPower);
    public float AttackSpeed => Mathf.Max(0.01f, attackSpeed);
    public float CriticalChance => Mathf.Clamp(criticalChance, 0f, 100f);
    public float CriticalDamage => Mathf.Max(0f, criticalDamage);

    public void ApplyHeroData(HeroData heroData)
    {
        if (heroData == null)
        {
            return;
        }

        baseAttackPower = heroData.BaseAttackPower;
        attackSpeed = heroData.AttackSpeed;
        criticalChance = heroData.CriticalChance;
        criticalDamage = heroData.CriticalDamage;
        NotifyStatusChanged();
    }

    public void SetBaseStats(int attackPower, float speed, float critChance, float critDamage)
    {
        baseAttackPower = Mathf.Max(0, attackPower);
        attackSpeed = Mathf.Max(0.01f, speed);
        criticalChance = Mathf.Clamp(critChance, 0f, 100f);
        criticalDamage = Mathf.Max(0f, critDamage);
        NotifyStatusChanged();
    }

    private void OnValidate()
    {
        NotifyStatusChanged();
    }

    private void NotifyStatusChanged()
    {
        StatusChanged?.Invoke();
    }
}
