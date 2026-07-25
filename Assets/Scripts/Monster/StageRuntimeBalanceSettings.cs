using UnityEngine;

[CreateAssetMenu(
    fileName = "StageRuntimeBalanceSettings",
    menuName = "ProjectS/Stage/Stage Runtime Balance Settings")]
public class StageRuntimeBalanceSettings : ScriptableObject
{
    [Header("Spawn Area")]
    [SerializeField, Range(0f, 0.5f)] private float horizontalViewportPadding = 0.1f;
    [SerializeField, Min(0f)] private float topOffsetMin = 0.8f;
    [SerializeField, Min(0f)] private float topOffsetMax = 2.5f;
    [SerializeField] private float spawnZ = 0f;

    [Header("Wave Table Spawn")]
    [SerializeField, Min(1)] private int waveSpawnSegmentCount = 4;

    [Header("Spawn Timing")]
    [SerializeField, Min(0f)] private float minimumProfileSpawnInterval = 0.05f;

    [Header("Clear")]
    [SerializeField, Min(0f)] private float clearDelayAfterLastMonsterDeath = 1f;

    public float HorizontalViewportPadding => Mathf.Clamp(horizontalViewportPadding, 0f, 0.5f);
    public float TopOffsetMin => Mathf.Max(0f, Mathf.Min(topOffsetMin, topOffsetMax));
    public float TopOffsetMax => Mathf.Max(TopOffsetMin, topOffsetMax);
    public float SpawnZ => spawnZ;
    public int WaveSpawnSegmentCount => Mathf.Max(1, waveSpawnSegmentCount);
    public float MinimumProfileSpawnInterval => Mathf.Max(0f, minimumProfileSpawnInterval);
    public float ClearDelayAfterLastMonsterDeath => Mathf.Max(0f, clearDelayAfterLastMonsterDeath);

    private void OnValidate()
    {
        horizontalViewportPadding = Mathf.Clamp(horizontalViewportPadding, 0f, 0.5f);
        topOffsetMin = Mathf.Max(0f, topOffsetMin);
        topOffsetMax = Mathf.Max(topOffsetMin, topOffsetMax);
        waveSpawnSegmentCount = Mathf.Max(1, waveSpawnSegmentCount);
        minimumProfileSpawnInterval = Mathf.Max(0f, minimumProfileSpawnInterval);
        clearDelayAfterLastMonsterDeath = Mathf.Max(0f, clearDelayAfterLastMonsterDeath);
    }
}
