using UnityEngine;

[CreateAssetMenu(fileName = "HeroData", menuName = "ProjectS/Hero/Hero Data")]
public class HeroData : ScriptableObject
{
    [Header("Core Stats")]
    [SerializeField] private int baseAttackPower = 1;
    [SerializeField] private float attackSpeed = 100f;
    [SerializeField, Range(0f, 100f)] private float criticalChance = 0f;
    [SerializeField] private float criticalDamage = 150f;
    
    [Header("Visual")]
    [SerializeField] private RuntimeAnimatorController RAC;

    public int BaseAttackPower => Mathf.Max(0, baseAttackPower);

    // 100 means normal speed, 110 means 10% faster cooldowns.
    public float AttackSpeed => Mathf.Max(0f, attackSpeed);

    // 0~100 percent.
    public float CriticalChance => Mathf.Clamp(criticalChance, 0f, 100f);

    // 150 means 1.5x damage.
    public float CriticalDamage => Mathf.Max(0f, criticalDamage);
    public RuntimeAnimatorController AnimatorController => RAC;
}
