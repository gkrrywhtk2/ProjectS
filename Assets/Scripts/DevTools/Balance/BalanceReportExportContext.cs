#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;

public sealed class BalanceReportExportContext
{
    const string ReportDirectoryName = "BalanceReports";

    public BalanceReportExportContext(
        StageSpawnProfile stageProfile,
        int waveSpawnSegmentCount,
        int reachedWave,
        bool spawnCompleted)
    {
        StageProfile = stageProfile;
        WaveSpawnSegmentCount = Mathf.Max(1, waveSpawnSegmentCount);
        ReachedWave = Mathf.Max(0, reachedWave);
        SpawnCompleted = spawnCompleted;
        Timestamp = DateTime.Now;
        ReportName = stageProfile != null
            ? $"stage_balance_{stageProfile.StageNumber}_{stageProfile.StageLevel}_{Timestamp:yyyyMMdd_HHmmss}"
            : $"stage_balance_unknown_{Timestamp:yyyyMMdd_HHmmss}";
        ReportDirectory = Path.Combine(Application.persistentDataPath, ReportDirectoryName, ReportName);

        SkillManager = UnityEngine.Object.FindFirstObjectByType<SkillManager>();
        SkillTraitUpgradeManager = UnityEngine.Object.FindFirstObjectByType<SkillTraitUpgradeManager>();
        DamageRuntimeCache = SkillDamageRuntimeCache.Instance;
        CPManager = UnityEngine.Object.FindFirstObjectByType<CPManager>();
        GlobalStat = UnityEngine.Object.FindFirstObjectByType<GlobalStat>();
        GameStateManager = UnityEngine.Object.FindFirstObjectByType<GameStateManager>();
        MonsterSpawner = UnityEngine.Object.FindFirstObjectByType<MonsterSpawner>();
        BoxHealth = UnityEngine.Object.FindFirstObjectByType<Box_Health>(UnityEngine.FindObjectsInactive.Include);
    }

    public StageSpawnProfile StageProfile { get; }
    public int WaveSpawnSegmentCount { get; }
    public int ReachedWave { get; }
    public bool SpawnCompleted { get; }
    public DateTime Timestamp { get; }
    public string ReportName { get; }
    public string ReportDirectory { get; }
    public SkillManager SkillManager { get; }
    public SkillTraitUpgradeManager SkillTraitUpgradeManager { get; }
    public SkillDamageRuntimeCache DamageRuntimeCache { get; }
    public CPManager CPManager { get; }
    public GlobalStat GlobalStat { get; }
    public GameStateManager GameStateManager { get; }
    public MonsterSpawner MonsterSpawner { get; }
    public Box_Health BoxHealth { get; }

    public string GetPath(string suffix)
    {
        return Path.Combine(ReportDirectory, $"{suffix}.csv");
    }
}
#endif
