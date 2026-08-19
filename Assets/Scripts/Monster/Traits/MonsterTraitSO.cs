using UnityEngine;

public abstract class MonsterTraitSO : ScriptableObject
{
    [TextArea]
    [SerializeField] private string description;

    public string Description => description;

    public virtual int ModifyIncomingDamage(
        Monster_Health monster,
        DamageContext damageContext,
        int currentDamage)
    {
        return currentDamage;
    }

    public virtual float ModifyMaxHealth(MonsterData monsterData, float currentMaxHealth)
    {
        return currentMaxHealth;
    }

    public virtual void OnSpawn(MonsterSpawnContext context)
    {
    }

    public virtual void OnDeath(MonsterDeathContext context)
    {
    }
}
