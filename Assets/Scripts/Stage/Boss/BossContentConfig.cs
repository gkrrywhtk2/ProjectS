using UnityEngine;

[CreateAssetMenu(fileName = "BossContentConfig", menuName = "ProjectS/Boss/Content Config")]
public sealed class BossContentConfig : ScriptableObject
{
    [SerializeField] private string contentId = "season-01-3min-v1";
    [SerializeField] private string seasonLabel = "SEASON 01";
    // Retained for old scene data. Runtime schedules come from the game API.
    [SerializeField, HideInInspector] private string seasonEndsAt;
    [SerializeField] private MonsterData bossData;
    [SerializeField] private StageSpawnProfile combatProfile;
    [SerializeField] private BossRankRewardTable rankRewards;
    [SerializeField, Min(1f)] private float durationSeconds = 180f;
    [SerializeField, Range(0, 20)] private int startingLevelUps = 3;
    [Tooltip("In-game EXP per point of damage applied to the season boss.")]
    [SerializeField, Min(0f)] private float experiencePerDamage = 0.01f;
    [SerializeField, Range(0.55f, 0.9f)] private float bossViewportY = 0.75f;
    [SerializeField, Min(1f)] private float bossScaleMultiplier = 2.25f;

    [Header("Boss Collider")]
    [Tooltip("Override only the spawned season boss's Capsule Collider 2D.")]
    [SerializeField] private bool overrideCollider;
    [Tooltip("Capsule size in local units. Monster scale and Boss Scale Multiplier also affect its world size.")]
    [SerializeField] private Vector2 colliderSize = new(1f, 1.1f);
    [Tooltip("Capsule offset in local units. This does not move the boss artwork or its aiming point.")]
    [SerializeField] private Vector2 colliderOffset;

    public string ContentId => string.IsNullOrWhiteSpace(contentId) ? name : contentId;
    public string SeasonLabel => seasonLabel;
    public string SeasonEndsAt => seasonEndsAt;
    public MonsterData BossData => bossData;
    public StageSpawnProfile CombatProfile => combatProfile;
    public BossRankRewardTable RankRewards => rankRewards;
    public float DurationSeconds => Mathf.Max(1f, durationSeconds);
    public int StartingLevelUps => Mathf.Clamp(startingLevelUps, 0, 20);
    public float ExperiencePerDamage => float.IsNaN(experiencePerDamage) || float.IsInfinity(experiencePerDamage)
        ? 0f : Mathf.Max(0f, experiencePerDamage);
    public float BossViewportY => Mathf.Clamp(bossViewportY, 0.55f, 0.9f);
    public float BossScaleMultiplier => Mathf.Max(1f, bossScaleMultiplier);
    public bool OverrideCollider => overrideCollider;
    public Vector2 ColliderSize => new(ValidColliderSize(colliderSize.x, 1f), ValidColliderSize(colliderSize.y, 1.1f));
    public Vector2 ColliderOffset => new(FiniteOrZero(colliderOffset.x), FiniteOrZero(colliderOffset.y));

    private void OnValidate()
    {
        durationSeconds = Mathf.Max(1f, durationSeconds);
        startingLevelUps = Mathf.Clamp(startingLevelUps, 0, 20);
        experiencePerDamage = ExperiencePerDamage;
        bossScaleMultiplier = Mathf.Max(1f, bossScaleMultiplier);
        colliderSize = ColliderSize;
        colliderOffset = ColliderOffset;
    }

    private static float ValidColliderSize(float value, float fallback) =>
        float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Max(0.01f, value);

    private static float FiniteOrZero(float value) =>
        float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
}
