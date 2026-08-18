using UnityEngine;

public readonly struct MonsterDeathContext
{
    public MonsterDeathContext(
        Monster_Health monster,
        MonsterData monsterData,
        MonsterSpawner monsterSpawner,
        Vector3 position,
        Quaternion rotation,
        int splitDepth)
    {
        Monster = monster;
        MonsterData = monsterData;
        MonsterSpawner = monsterSpawner;
        Position = position;
        Rotation = rotation;
        SplitDepth = Mathf.Max(0, splitDepth);
    }

    public Monster_Health Monster { get; }
    public MonsterData MonsterData { get; }
    public MonsterSpawner MonsterSpawner { get; }
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public int SplitDepth { get; }
}
