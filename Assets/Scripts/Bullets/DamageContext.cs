using UnityEngine;

public readonly struct DamageContext
{
    public int SkillId { get; }
    public Transform AttackerRoot { get; }
    public float AttackerAttackPower { get; }
    public float BaseDamage { get; }
    public int FinalDamage { get; }
    public bool CanCritical { get; }
    public bool IsCritical { get; }
    public float CriticalChance { get; }
    public float CriticalDamageMultiplier { get; }
    public bool IsResolved { get; }

    public DamageContext(
        int skillId,
        Transform attackerRoot,
        float attackerAttackPower,
        float baseDamage,
        int finalDamage,
        bool canCritical,
        bool isCritical,
        float criticalChance,
        float criticalDamageMultiplier,
        bool isResolved = false)
    {
        SkillId = Mathf.Max(0, skillId);
        AttackerRoot = attackerRoot;
        AttackerAttackPower = Mathf.Max(0f, attackerAttackPower);
        BaseDamage = Mathf.Max(0f, baseDamage);
        FinalDamage = Mathf.Max(0, finalDamage);
        CanCritical = canCritical;
        IsCritical = isCritical;
        CriticalChance = Mathf.Clamp(criticalChance, 0f, 100f);
        CriticalDamageMultiplier = Mathf.Max(0f, criticalDamageMultiplier);
        IsResolved = isResolved;
    }
}
