using UnityEngine;

public readonly struct MonsterSpawnContext
{
    public MonsterSpawnContext(
        GameObject rootObject,
        MonsterData monsterData,
        Monster_Health monsterHealth,
        MonsterMovement monsterMovement,
        MonsterAttack monsterAttack,
        MonsterSpawnRuntimeStats runtimeStats)
    {
        RootObject = rootObject;
        MonsterData = monsterData;
        MonsterHealth = monsterHealth;
        MonsterMovement = monsterMovement;
        MonsterAttack = monsterAttack;
        RuntimeStats = runtimeStats;
    }

    public GameObject RootObject { get; }
    public MonsterData MonsterData { get; }
    public Monster_Health MonsterHealth { get; }
    public MonsterMovement MonsterMovement { get; }
    public MonsterAttack MonsterAttack { get; }
    public MonsterSpawnRuntimeStats RuntimeStats { get; }
}
