using System.Collections.Generic;
using UnityEngine;

public enum StagePlayMode
{
    Infinite,
    WaveSurvival
}

[System.Serializable]
public class StageUnlockRequirement
{
    [SerializeField, Min(1)] private int requiredStageNumber = 1;
    [SerializeField, Range(1, 10)] private int requiredStageLevel = 1;

    public int RequiredStageNumber => requiredStageNumber;
    public int RequiredStageLevel => requiredStageLevel;
}

[CreateAssetMenu(
    fileName = "StageSpawnProfile",
    menuName = "ProjectS/Stage/Stage Spawn Profile")]
public class StageSpawnProfile : ScriptableObject
{
    [Header("Localization")]
    [SerializeField] private TraitLocalizationEntry stageName;

    [Header("Stage Identity")]
    [SerializeField, Min(1)] private int stageNumber = 1;
    [SerializeField, Range(1, 10)] private int stageLevel = 1;
    [SerializeField] private StageUnlockRequirement[] unlockRequirements;

    [Header("Mode")]
    [SerializeField] private StagePlayMode playMode = StagePlayMode.Infinite;
    [SerializeField, Min(1)] private int targetWaveCount = 20;
    [SerializeField, Min(1f)] private float waveDurationSeconds = 30f;
    [SerializeField, Min(0)] private int skillChoiceRerollCount = 1;

    [Header("Spawn Settings")]
    [SerializeField, Min(0.1f)] private float spawnWindowSeconds = 2f;
    [SerializeField, Min(0)] private int minSpawnCount = 1;
    [SerializeField, Min(0)] private int maxSpawnCount = 1;
    [SerializeField] private AnimationCurve spawnCountBonusCurve = AnimationCurve.Constant(0f, 600f, 0f);
    [SerializeField, Min(0)] private int maxSpawnCountBonus;
    [SerializeField, Min(0f)] private float baseMonsterHealthPlus;
    [SerializeField, Min(0.1f)] private float healthIncreaseIntervalSeconds = 30f;
    [SerializeField, Min(0f)] private float baseHealthIncreasePercentPerInterval = 5f;
    [SerializeField] private StageMonsterEntry[] monsters;
    [SerializeField] private StageSpawnEvent[] events;

    public TraitLocalizationEntry StageName => stageName;
    public int StageNumber => stageNumber;
    public int StageLevel => stageLevel;
    public IReadOnlyList<StageUnlockRequirement> UnlockRequirements => unlockRequirements;
    public StagePlayMode PlayMode => playMode;
    public int TargetWaveCount => targetWaveCount;
    public float WaveDurationSeconds => waveDurationSeconds;
    public int SkillChoiceRerollCount => skillChoiceRerollCount;
    public bool HasClearCondition => playMode == StagePlayMode.WaveSurvival;
    public float TargetDurationSeconds => HasClearCondition ? targetWaveCount * waveDurationSeconds : 0f;
    public float SpawnWindowSeconds => spawnWindowSeconds;
    public int MinSpawnCount => minSpawnCount;
    public int MaxSpawnCount => maxSpawnCount;
    public AnimationCurve SpawnCountBonusCurve => spawnCountBonusCurve;
    public int MaxSpawnCountBonus => maxSpawnCountBonus;
    public float BaseMonsterHealthPlus => baseMonsterHealthPlus;
    public float HealthIncreaseIntervalSeconds => healthIncreaseIntervalSeconds;
    public float BaseHealthIncreasePercentPerInterval => baseHealthIncreasePercentPerInterval;
    public IReadOnlyList<StageMonsterEntry> Monsters => monsters;
    public IReadOnlyList<StageSpawnEvent> Events => events;

    public int GetRandomSpawnCount(float elapsedSeconds)
    {
        int spawnCountBonus = GetSpawnCountBonus(elapsedSeconds);
        int minCount = Mathf.Min(minSpawnCount, maxSpawnCount) + spawnCountBonus;
        int maxCount = Mathf.Max(minSpawnCount, maxSpawnCount) + spawnCountBonus;
        return Random.Range(minCount, maxCount + 1);
    }

    public MonsterData GetRandomMonsterData(float elapsedSeconds)
    {
        if (monsters == null || monsters.Length == 0)
        {
            return null;
        }

        int totalWeight = 0;
        for (int index = 0; index < monsters.Length; index++)
        {
            StageMonsterEntry entry = monsters[index];
            if (entry != null && entry.CanSpawn(elapsedSeconds))
            {
                totalWeight += entry.Weight;
            }
        }

        if (totalWeight <= 0)
        {
            return null;
        }

        int roll = Random.Range(0, totalWeight);
        for (int index = 0; index < monsters.Length; index++)
        {
            StageMonsterEntry entry = monsters[index];
            if (entry == null || !entry.CanSpawn(elapsedSeconds))
            {
                continue;
            }

            roll -= entry.Weight;
            if (roll < 0)
            {
                return entry.MonsterData;
            }
        }

        return null;
    }

    public float GetMonsterHealthPlus(MonsterData monsterData, float elapsedSeconds)
    {
        if (monsterData == null)
        {
            return baseMonsterHealthPlus;
        }

        float intervalSeconds = Mathf.Max(0.1f, healthIncreaseIntervalSeconds);
        int elapsedIntervals = Mathf.Max(0, Mathf.FloorToInt(elapsedSeconds / intervalSeconds));
        float timedHealthPlus = monsterData.MaxHealth
            * (baseHealthIncreasePercentPerInterval / 100f)
            * elapsedIntervals;

        return baseMonsterHealthPlus + timedHealthPlus;
    }

    private int GetSpawnCountBonus(float elapsedSeconds)
    {
        if (spawnCountBonusCurve == null)
        {
            return 0;
        }

        int curveValue = Mathf.Max(0, Mathf.FloorToInt(spawnCountBonusCurve.Evaluate(elapsedSeconds)));
        return Mathf.Min(curveValue, maxSpawnCountBonus);
    }

    private void OnValidate()
    {
        stageNumber = Mathf.Max(1, stageNumber);
        stageLevel = Mathf.Clamp(stageLevel, 1, 10);
        targetWaveCount = Mathf.Max(1, targetWaveCount);
        waveDurationSeconds = Mathf.Max(1f, waveDurationSeconds);
        skillChoiceRerollCount = Mathf.Max(0, skillChoiceRerollCount);
        spawnWindowSeconds = Mathf.Max(0.1f, spawnWindowSeconds);
        minSpawnCount = Mathf.Max(0, minSpawnCount);
        maxSpawnCount = Mathf.Max(0, maxSpawnCount);
        maxSpawnCountBonus = Mathf.Max(0, maxSpawnCountBonus);
        baseMonsterHealthPlus = Mathf.Max(0f, baseMonsterHealthPlus);
        healthIncreaseIntervalSeconds = Mathf.Max(0.1f, healthIncreaseIntervalSeconds);
        baseHealthIncreasePercentPerInterval = Mathf.Max(0f, baseHealthIncreasePercentPerInterval);
    }
}

public enum StageSpawnEventType
{
    Burst,
    SpecialMonster
}

[System.Serializable]
public class StageSpawnEvent
{
    private const int InfiniteTriggerCount = -1;

    [SerializeField] private StageSpawnEventType eventType;
    [SerializeField] private MonsterData monsterData;
    [SerializeField, Min(0f)] private float startTimeSeconds;
    [SerializeField, Min(0f)] private float repeatIntervalSeconds;
    [SerializeField] private int maxTriggerCount = 1;
    [SerializeField, Min(1)] private int spawnCount = 1;
    [SerializeField, Min(0f)] private float spawnDurationSeconds;
    [SerializeField, Min(0f)] private float healthPlus;

    public StageSpawnEventType EventType => eventType;
    public MonsterData MonsterData => monsterData;
    public float StartTimeSeconds => startTimeSeconds;
    public float RepeatIntervalSeconds => repeatIntervalSeconds;
    public int MaxTriggerCount => maxTriggerCount == InfiniteTriggerCount ? InfiniteTriggerCount : Mathf.Max(1, maxTriggerCount);
    public int SpawnCount => Mathf.Max(1, spawnCount);
    public float SpawnDurationSeconds => Mathf.Max(0f, spawnDurationSeconds);
    public float HealthPlus => Mathf.Max(0f, healthPlus);

    public bool IsValid => monsterData != null;
    public bool HasTriggerLimit => MaxTriggerCount != InfiniteTriggerCount;

    public bool TryGetTriggerTime(int triggeredCount, float windowStartSeconds, float windowEndSeconds, out float triggerTimeSeconds)
    {
        triggerTimeSeconds = 0f;
        if (!IsValid || (HasTriggerLimit && triggeredCount >= MaxTriggerCount))
        {
            return false;
        }

        if (triggeredCount <= 0)
        {
            triggerTimeSeconds = startTimeSeconds;
        }
        else if (repeatIntervalSeconds > 0f)
        {
            triggerTimeSeconds = startTimeSeconds + repeatIntervalSeconds * triggeredCount;
        }
        else
        {
            return false;
        }

        return triggerTimeSeconds >= windowStartSeconds && triggerTimeSeconds < windowEndSeconds;
    }
}

[System.Serializable]
public class StageMonsterEntry
{
    [SerializeField] private MonsterData monsterData;
    [SerializeField, Min(0f)] private float unlockTimeSeconds;
    [SerializeField, Min(0)] private int weight = 1;

    public MonsterData MonsterData => monsterData;
    public float UnlockTimeSeconds => unlockTimeSeconds;
    public int Weight => Mathf.Max(0, weight);

    public bool CanSpawn(float elapsedSeconds)
    {
        return monsterData != null
            && Weight > 0
            && elapsedSeconds >= unlockTimeSeconds;
    }
}
