using UnityEngine;

public readonly struct MonsterSpawnRuntimeStats
{
    public MonsterSpawnRuntimeStats(MonsterData monsterData, float maxHealth, int splitDepth = 0,
        TutorialMonsterContext training = null)
    {
        MonsterData = monsterData;
        MaxHealth = Mathf.Max(0f, maxHealth);
        SplitDepth = Mathf.Max(0, splitDepth);
        Training = training;
    }

    public MonsterData MonsterData { get; }
    public float MaxHealth { get; }
    public int SplitDepth { get; }
    public TutorialMonsterContext Training { get; }
    public bool IsValid => MonsterData != null;

    public static MonsterSpawnRuntimeStats FromMonsterData(MonsterData monsterData)
    {
        return new MonsterSpawnRuntimeStats(
            monsterData,
            MonsterHealthResolver.ResolveMaxHealth(monsterData, null, 0, 0f));
    }
}
