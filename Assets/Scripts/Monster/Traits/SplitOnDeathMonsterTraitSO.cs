using UnityEngine;

[CreateAssetMenu(
    fileName = "SplitOnDeathMonsterTrait",
    menuName = "ProjectS/Monster/Traits/Split On Death")]
public class SplitOnDeathMonsterTraitSO : MonsterTraitSO
{
    [SerializeField] private MonsterData childMonsterData;
    [SerializeField, Min(1)] private int splitCount = 2;
    [SerializeField, Min(0f)] private float childHealthMultiplier = 0.5f;
    [SerializeField, Min(0f)] private float spawnRadius = 0.35f;
    [SerializeField, Min(0)] private int maxSplitDepth = 1;
    [SerializeField] private bool useParentDataIfChildMissing;

    public MonsterData ChildMonsterData => childMonsterData;
    public int SplitCount => Mathf.Max(1, splitCount);
    public float ChildHealthMultiplier => Mathf.Max(0f, childHealthMultiplier);
    public float SpawnRadius => Mathf.Max(0f, spawnRadius);
    public int MaxSplitDepth => Mathf.Max(0, maxSplitDepth);
    public bool UseParentDataIfChildMissing => useParentDataIfChildMissing;

    public override void OnDeath(MonsterDeathContext context)
    {
        if (context.MonsterSpawner == null || context.SplitDepth >= MaxSplitDepth)
        {
            return;
        }

        MonsterData resolvedChildData = childMonsterData != null
            ? childMonsterData
            : (useParentDataIfChildMissing ? context.MonsterData : null);
        if (resolvedChildData == null)
        {
            return;
        }

        float childMaxHealth = Mathf.Max(1f, context.Monster.MaxHealth * ChildHealthMultiplier);
        int nextSplitDepth = context.SplitDepth + 1;
        using var wave = BattleWaveProgress.InheritWave(context.Monster);
        for (int index = 0; index < SplitCount; index++)
        {
            Vector2 offset = GetSplitOffset(index, SplitCount);
            Vector3 spawnPosition = context.Position + new Vector3(offset.x, offset.y, 0f);
            MonsterSpawnRuntimeStats runtimeStats = new(
                resolvedChildData,
                childMaxHealth,
                nextSplitDepth);
            context.MonsterSpawner.Spawn(runtimeStats, spawnPosition, context.Rotation);
        }
    }

    private Vector2 GetSplitOffset(int index, int count)
    {
        if (SpawnRadius <= 0f)
        {
            return Vector2.zero;
        }

        if (count <= 1)
        {
            return Vector2.zero;
        }

        float centerOffset = (count - 1) * 0.5f;
        float xOffset = (index - centerOffset) * SpawnRadius;
        return new Vector2(xOffset, 0f);
    }

    private void OnValidate()
    {
        splitCount = Mathf.Max(1, splitCount);
        childHealthMultiplier = Mathf.Max(0f, childHealthMultiplier);
        spawnRadius = Mathf.Max(0f, spawnRadius);
        maxSplitDepth = Mathf.Max(0, maxSplitDepth);
    }
}
