using UnityEngine;

public readonly struct DamageContext
{
    public Transform AttackerRoot { get; }
    public float AttackerAttackPower { get; }
    public float BaseDamage { get; }
    public int FinalDamage { get; }
    public bool CanCritical { get; }
    public bool IsCritical { get; }
    public float CriticalChance { get; }
    public float CriticalDamageMultiplier { get; }

    public DamageContext(
        Transform attackerRoot,
        float attackerAttackPower,
        float baseDamage,
        int finalDamage,
        bool canCritical,
        bool isCritical,
        float criticalChance,
        float criticalDamageMultiplier)
    {
        AttackerRoot = attackerRoot;
        AttackerAttackPower = Mathf.Max(0f, attackerAttackPower);
        BaseDamage = baseDamage;
        FinalDamage = finalDamage;
        CanCritical = canCritical;
        IsCritical = isCritical;
        CriticalChance = criticalChance;
        CriticalDamageMultiplier = criticalDamageMultiplier;
    }
}
