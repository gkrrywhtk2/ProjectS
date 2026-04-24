using UnityEngine;

public readonly struct DamageContext
{
    public BulletData SourceBulletData { get; }
    public Transform AttackerRoot { get; }
    public float AttackerAttackPower { get; }
    public float BaseDamage { get; }
    public int FinalDamage { get; }
    public bool CanCritical { get; }
    public bool IsCritical { get; }
    public float CriticalChance { get; }
    public float CriticalDamageMultiplier { get; }

    public DamageContext(
        BulletData sourceBulletData,
        Transform attackerRoot,
        float attackerAttackPower,
        float baseDamage,
        int finalDamage,
        bool canCritical,
        bool isCritical,
        float criticalChance,
        float criticalDamageMultiplier)
    {
        SourceBulletData = sourceBulletData;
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
