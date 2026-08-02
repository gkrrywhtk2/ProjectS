using UnityEngine;

public readonly struct MonsterSpawnRuntimeStats
{
    public MonsterSpawnRuntimeStats(MonsterData monsterData, float maxHealth)
    {
        MonsterData = monsterData;
        MaxHealth = Mathf.Max(0f, maxHealth);
    }

    public MonsterData MonsterData { get; }
    public float MaxHealth { get; }
    public bool IsValid => MonsterData != null;

    public static MonsterSpawnRuntimeStats FromMonsterData(MonsterData monsterData)
    {
        return new MonsterSpawnRuntimeStats(
            monsterData,
            monsterData != null ? monsterData.MaxHealth : 0f);
    }
}
