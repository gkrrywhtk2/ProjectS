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

    [Header("Monster Health")]
    [SerializeField, Min(0f)] private float baseMonsterHealthPlus;
    [SerializeField, Min(0f)] private float monsterHealthIncreasePercentPerWave = 5f;

    [Header("Events")]
    [SerializeField] private StageSpawnEvent[] events;

    [Header("Wave Table Spawn")]
    [SerializeField] private TextAsset waveSpawnsCsv;
    [SerializeField] private StageWaveSpawnEntry[] waveSpawns;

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
    public float BaseMonsterHealthPlus => baseMonsterHealthPlus;
    public float MonsterHealthIncreasePercentPerWave => monsterHealthIncreasePercentPerWave;
    public IReadOnlyList<StageSpawnEvent> Events => events;
    public TextAsset WaveSpawnsCsv => waveSpawnsCsv;
    public IReadOnlyList<StageWaveSpawnEntry> WaveSpawns => waveSpawns;

    public bool HasWaveTableSpawns => waveSpawns != null && waveSpawns.Length > 0;

    public float GetMonsterHealthPlus(MonsterData monsterData, float elapsedSeconds)
    {
        if (monsterData == null)
        {
            return baseMonsterHealthPlus;
        }

        int waveIndex = GetWaveIndex(elapsedSeconds);
        float waveHealthPlus = monsterData.MaxHealth
            * (monsterHealthIncreasePercentPerWave / 100f)
            * waveIndex;

        return baseMonsterHealthPlus + waveHealthPlus;
    }

    public StageWaveSpawnEntry GetWaveSpawn(int waveIndex)
    {
        if (waveSpawns == null || waveIndex < 0 || waveIndex >= waveSpawns.Length)
        {
            return null;
        }

        return waveSpawns[waveIndex];
    }

    private int GetWaveIndex(float elapsedSeconds)
    {
        float clampedWaveDurationSeconds = Mathf.Max(1f, waveDurationSeconds);
        return Mathf.Max(0, Mathf.FloorToInt(Mathf.Max(0f, elapsedSeconds) / clampedWaveDurationSeconds));
    }

    private void OnValidate()
    {
        stageNumber = Mathf.Max(1, stageNumber);
        stageLevel = Mathf.Clamp(stageLevel, 1, 10);
        targetWaveCount = Mathf.Max(1, targetWaveCount);
        waveDurationSeconds = Mathf.Max(1f, waveDurationSeconds);
        skillChoiceRerollCount = Mathf.Max(0, skillChoiceRerollCount);
        baseMonsterHealthPlus = Mathf.Max(0f, baseMonsterHealthPlus);
        monsterHealthIncreasePercentPerWave = Mathf.Max(0f, monsterHealthIncreasePercentPerWave);
    }
}

[System.Serializable]
public class StageWaveSpawnEntry
{
    [SerializeField] private StageMonsterSpawnGroup[] monsterGroups;

    public IReadOnlyList<StageMonsterSpawnGroup> MonsterGroups => monsterGroups;
    public bool HasSpawns => monsterGroups != null && monsterGroups.Length > 0;
}

[System.Serializable]
public class StageMonsterSpawnGroup
{
    [SerializeField] private MonsterData monsterData;
    [SerializeField, Min(0)] private int spawnCount;
    [SerializeField, Min(0f)] private float additionalHealthPlus;

    public MonsterData MonsterData => monsterData;
    public int SpawnCount => Mathf.Max(0, spawnCount);
    public float AdditionalHealthPlus => Mathf.Max(0f, additionalHealthPlus);
    public bool IsValid => monsterData != null && SpawnCount > 0;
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
