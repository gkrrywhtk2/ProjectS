using UnityEngine;

[CreateAssetMenu(fileName = "BossContentConfig", menuName = "ProjectS/Boss/Content Config")]
public sealed class BossContentConfig : ScriptableObject
{
    [SerializeField] private string contentId = "season-01";
    [SerializeField] private string seasonLabel = "SEASON 01";
    // Retained for old scene data. Runtime schedules come from the game API.
    [SerializeField, HideInInspector] private string seasonEndsAt;
    [SerializeField] private MonsterData bossData;
    [SerializeField] private StageSpawnProfile combatProfile;
    [SerializeField] private BossRankRewardTable rankRewards;
    [SerializeField, Min(1f)] private float durationSeconds = 300f;
    [SerializeField, Range(0.55f, 0.9f)] private float bossViewportY = 0.75f;
    [SerializeField, Min(1f)] private float bossScaleMultiplier = 2.25f;

    public string ContentId => string.IsNullOrWhiteSpace(contentId) ? name : contentId;
    public string SeasonLabel => seasonLabel;
    public string SeasonEndsAt => seasonEndsAt;
    public MonsterData BossData => bossData;
    public StageSpawnProfile CombatProfile => combatProfile;
    public BossRankRewardTable RankRewards => rankRewards;
    public float DurationSeconds => Mathf.Max(1f, durationSeconds);
    public float BossViewportY => Mathf.Clamp(bossViewportY, 0.55f, 0.9f);
    public float BossScaleMultiplier => Mathf.Max(1f, bossScaleMultiplier);

    private void OnValidate()
    {
        durationSeconds = Mathf.Max(1f, durationSeconds);
        bossScaleMultiplier = Mathf.Max(1f, bossScaleMultiplier);
    }
}
