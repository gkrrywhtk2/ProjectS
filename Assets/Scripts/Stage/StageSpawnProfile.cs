using System.Collections.Generic;
using UnityEngine;

public enum StagePlayMode
{
    Infinite,
    WaveSurvival,
    TimedSurvival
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

    [Header("Stage Music")]
    [SerializeField] private ProjectS.Audio.SoundId backgroundMusic;
    public ProjectS.Audio.SoundId BackgroundMusic => backgroundMusic;

    [Header("Stage Identity")]
    [SerializeField, Min(1)] private int stageNumber = 1;
    [SerializeField, Range(1, 10)] private int stageLevel = 1;
    [SerializeField, Min(0), Tooltip("Shown on the stage list. Dungeon levels use DailyDungeonLevelEntry instead.")]
    private int recommendedCombatPower;
    [SerializeField] private StageUnlockRequirement[] unlockRequirements;
    [SerializeField] private bool recordStageClearProgress = true;
    [SerializeField] private bool localOnlyResult;

    [Header("Stage Image")]
    [SerializeField] private Sprite stageSprite;
    [SerializeField] private float stageImageTop;
    [SerializeField] private float stageImageBottom;
    [SerializeField] private Vector3 stageImageScale = Vector3.one;

    [Header("Mode")]
    [SerializeField] private StagePlayMode playMode = StagePlayMode.Infinite;
    [SerializeField, Min(1)] private int targetWaveCount = 20;
    [SerializeField, Min(1f)] private float waveDurationSeconds = 30f;
    [SerializeField, Min(1f)] private float targetDurationSeconds = 300f;
    [SerializeField] private bool endImmediatelyAtDuration;
    [SerializeField, Min(0)] private int skillChoiceRerollCount = 1;

    [Header("Monster Health")]
    [SerializeField, Min(0.01f)] private float stageDifficultyMultiplier = 1f;
    [SerializeField, Min(0.01f)] private float baseMonsterHealthMultiplier = 1f;
    [SerializeField, Min(0f)] private float baseMonsterHealthPlus;
    [SerializeField, Min(0f)] private float monsterHealthIncreasePercentPerWave = 5f;
    [SerializeField, Min(0f)] private float timedMonsterHealthIncreasePercentPerMinute = 36f;

    [Header("Result Reward")]
    [SerializeField] private StageResultReward resultReward = new StageResultReward();

    [Header("Wave Events")]
    [SerializeField] private StageWaveSpawnEvent[] waveEvents;

    [Header("Wave Table Spawn")]
    [SerializeField] private TextAsset waveSpawnsCsv;
    [SerializeField, Min(0)] private int waveSpawnSegmentCountOverride;
    [SerializeField] private StageWaveSpawnEntry[] waveSpawns;

    [Header("Timed Spawn Schedule")]
    [SerializeField] private TextAsset timedSpawnsCsv;
    [SerializeField] private StageTimedSpawnEntry[] timedSpawns;

    public TraitLocalizationEntry StageName => stageName;
    public int StageNumber => stageNumber;
    public int StageLevel => stageLevel;
    public int RecommendedCombatPower => Mathf.Max(0, recommendedCombatPower);
    public IReadOnlyList<StageUnlockRequirement> UnlockRequirements => unlockRequirements;
    public bool RecordStageClearProgress => recordStageClearProgress;
    public bool LocalOnlyResult => localOnlyResult;
    public Sprite StageSprite => stageSprite;
    public float StageImageTop => stageImageTop;
    public float StageImageBottom => stageImageBottom;
    public Vector3 StageImageScale => stageImageScale == Vector3.zero ? Vector3.one : stageImageScale;
    public StagePlayMode PlayMode => playMode;
    public int TargetWaveCount => targetWaveCount;
    public float WaveDurationSeconds => waveDurationSeconds;
    public bool EndImmediatelyAtDuration => endImmediatelyAtDuration;
    public int SkillChoiceRerollCount => skillChoiceRerollCount;
    public bool HasClearCondition => playMode == StagePlayMode.WaveSurvival || playMode == StagePlayMode.TimedSurvival;
    public float TargetDurationSeconds => playMode == StagePlayMode.TimedSurvival
        ? Mathf.Max(1f, targetDurationSeconds)
        : playMode == StagePlayMode.WaveSurvival ? targetWaveCount * waveDurationSeconds : 0f;
    public float StageDifficultyMultiplier => stageDifficultyMultiplier > 0f ? stageDifficultyMultiplier : 1f;
    public float BaseMonsterHealthMultiplier => baseMonsterHealthMultiplier > 0f ? baseMonsterHealthMultiplier : 1f;
    public float BaseMonsterHealthPlus => baseMonsterHealthPlus;
    public float MonsterHealthIncreasePercentPerWave => monsterHealthIncreasePercentPerWave;
    public float TimedMonsterHealthIncreasePercentPerMinute => timedMonsterHealthIncreasePercentPerMinute;
    public StageResultReward ResultReward => resultReward;
    public IReadOnlyList<StageWaveSpawnEvent> WaveEvents => waveEvents;
    public TextAsset WaveSpawnsCsv => waveSpawnsCsv;
    public int WaveSpawnSegmentCountOverride => Mathf.Max(0, waveSpawnSegmentCountOverride);
    public IReadOnlyList<StageWaveSpawnEntry> WaveSpawns => waveSpawns;
    public IReadOnlyList<StageTimedSpawnEntry> TimedSpawns => timedSpawns;
    public TextAsset TimedSpawnsCsv => timedSpawnsCsv;

    public bool HasWaveTableSpawns => waveSpawns != null && waveSpawns.Length > 0;
    public bool HasTimedSpawns => timedSpawns != null && timedSpawns.Length > 0;

    public StageWaveSpawnEntry GetWaveSpawn(int waveIndex)
    {
        if (waveSpawns == null || waveIndex < 0 || waveIndex >= waveSpawns.Length)
        {
            return null;
        }

        return waveSpawns[waveIndex];
    }

    private void OnValidate()
    {
        stageNumber = Mathf.Max(1, stageNumber);
        stageLevel = Mathf.Clamp(stageLevel, 1, 10);
        targetWaveCount = Mathf.Max(1, targetWaveCount);
        waveDurationSeconds = Mathf.Max(1f, waveDurationSeconds);
        targetDurationSeconds = Mathf.Max(1f, targetDurationSeconds);
        skillChoiceRerollCount = Mathf.Max(0, skillChoiceRerollCount);
        if (baseMonsterHealthMultiplier <= 0f)
        {
            baseMonsterHealthMultiplier = 1f;
        }
        if (stageDifficultyMultiplier <= 0f)
        {
            stageDifficultyMultiplier = 1f;
        }
        baseMonsterHealthPlus = Mathf.Max(0f, baseMonsterHealthPlus);
        monsterHealthIncreasePercentPerWave = Mathf.Max(0f, monsterHealthIncreasePercentPerWave);
        timedMonsterHealthIncreasePercentPerMinute = Mathf.Max(0f, timedMonsterHealthIncreasePercentPerMinute);
        if (resultReward == null)
        {
            resultReward = new StageResultReward();
        }
        if (stageImageScale == Vector3.zero)
        {
            stageImageScale = Vector3.one;
        }
    }
}

[System.Serializable]
public class StageTimedSpawnEntry
{
    [SerializeField, Min(0f)] private float triggerTimeSeconds;
    [SerializeField] private StageMonsterSpawnGroup[] monsterGroups;

    public float TriggerTimeSeconds => Mathf.Max(0f, triggerTimeSeconds);
    public IReadOnlyList<StageMonsterSpawnGroup> MonsterGroups => monsterGroups;
    public bool HasSpawns => monsterGroups != null && monsterGroups.Length > 0;
}

[System.Serializable]
public class StageResultReward
{
    [SerializeField] private RewardItemStack[] perfectClearRewards = new RewardItemStack[0];
    [SerializeField] private RewardItemStack[] clearRewards = new RewardItemStack[0];
    [SerializeField] private RewardItemStack[] giveUpRewards = new RewardItemStack[0];

    public IReadOnlyList<RewardItemStack> PerfectClearRewards => perfectClearRewards ?? System.Array.Empty<RewardItemStack>();
    public IReadOnlyList<RewardItemStack> ClearRewards => clearRewards ?? System.Array.Empty<RewardItemStack>();
    public IReadOnlyList<RewardItemStack> GiveUpRewards => giveUpRewards ?? System.Array.Empty<RewardItemStack>();

    public IReadOnlyList<RewardItemStack> GetRewards(ResultFinishReason finishReason, bool isPerfectClear)
    {
        if (finishReason == ResultFinishReason.GiveUp)
        {
            return GiveUpRewards;
        }

        if (finishReason == ResultFinishReason.Clear)
        {
            return isPerfectClear ? PerfectClearRewards : ClearRewards;
        }

        return System.Array.Empty<RewardItemStack>();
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
    SpecialMonster,
    BossMonster
}

public interface IStageMonsterSpawnEvent
{
    StageSpawnEventType EventType { get; }
    MonsterData MonsterData { get; }
    int SpawnCount { get; }
    float SpawnDurationSeconds { get; }
    float HealthPlus { get; }
    float BossTimeLimitSeconds { get; }
}

[System.Serializable]
public class StageWaveSpawnEvent : IStageMonsterSpawnEvent
{
    [SerializeField] private StageSpawnEventType eventType;
    [SerializeField] private MonsterData monsterData;
    [SerializeField, Min(1)] private int triggerWave = 1;
    [SerializeField, Min(1)] private int spawnCount = 1;
    [SerializeField, Min(0f)] private float spawnDurationSeconds;
    [SerializeField, Min(0f)] private float healthPlus;
    [SerializeField, Min(0f)] private float bossTimeLimitSeconds = 20f;

    public StageSpawnEventType EventType => eventType;
    public MonsterData MonsterData => monsterData;
    public int TriggerWave => Mathf.Max(1, triggerWave);
    public int SpawnCount => Mathf.Max(1, spawnCount);
    public float SpawnDurationSeconds => Mathf.Max(0f, spawnDurationSeconds);
    public float HealthPlus => Mathf.Max(0f, healthPlus);
    public float BossTimeLimitSeconds => Mathf.Max(0f, bossTimeLimitSeconds);
    public bool IsValid => monsterData != null;

    public bool ShouldTrigger(int currentWave, int triggeredCount)
    {
        return IsValid && triggeredCount <= 0 && currentWave == TriggerWave;
    }
}
