#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;

public static class RunSummaryReportSection
{
    public const string Suffix = "run_summary";

    public static string BuildCsv(BalanceReportExportContext context)
    {
        StringBuilder builder = new();
        BalanceReportCsvWriter.AppendCsvLine(builder, "Name", "Value");

        if (context == null)
        {
            return builder.ToString();
        }

        float totalDamage = context.DamageRuntimeCache != null ? context.DamageRuntimeCache.TotalDamage : 0f;
        float totalWaveHealth = CalculateTotalWaveHealth(context);
        float boxMaxHealth = context.BoxHealth != null ? context.BoxHealth.MaxHealth : 0f;
        float boxCurrentHealth = context.BoxHealth != null ? context.BoxHealth.CurrentHealth : 0f;
        float boxHealthPercent = boxMaxHealth > 0f ? boxCurrentHealth / boxMaxHealth * 100f : 0f;
        int aliveMonsterCount = context.MonsterSpawner != null
            ? context.MonsterSpawner.CountAliveSpawnedMonsters()
            : 0;
        float aliveMonsterHealth = context.MonsterSpawner != null
            ? context.MonsterSpawner.SumAliveSpawnedMonsterHealth()
            : 0f;
        BoxBalanceReportRuntimeCache.Snapshot boxReportSnapshot =
            BoxBalanceReportRuntimeCache.GetSnapshot();

        BalanceReportCsvWriter.AppendCsvLine(builder, "FinalResult", GetFinalResult(context));
        BalanceReportCsvWriter.AppendCsvLine(builder, "ReachedWave", context.ReachedWave);
        BalanceReportCsvWriter.AppendCsvLine(builder, "SpawnCompleted", context.SpawnCompleted);
        BalanceReportCsvWriter.AppendCsvLine(builder, "AliveMonsterCountAtGameEnd", aliveMonsterCount);
        BalanceReportCsvWriter.AppendCsvLine(builder, "AliveMonsterHPAtGameEnd", aliveMonsterHealth);
        BalanceReportCsvWriter.AppendCsvLine(builder, "BoxRemainingHP", boxCurrentHealth);
        BalanceReportCsvWriter.AppendCsvLine(builder, "BoxRemainingHPPercent", boxHealthPercent);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "BoxDamageTaken",
            boxReportSnapshot.BoxDamageTaken);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "FirstBoxDamageWave",
            boxReportSnapshot.FirstBoxDamageWave);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "FirstBoxDamageTime",
            boxReportSnapshot.FirstBoxDamageTime);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "MonsterReachBoxCount",
            boxReportSnapshot.MonsterReachBoxCount);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "BoxHitCount",
            boxReportSnapshot.BoxHitCount);
        BalanceReportCsvWriter.AppendCsvLine(builder, "TotalDamage", totalDamage);
        BalanceReportCsvWriter.AppendCsvLine(builder, "TotalWaveHP", totalWaveHealth);
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "DamageCoveragePercent",
            totalWaveHealth > 0f ? totalDamage / totalWaveHealth * 100f : 0f);

        return builder.ToString();
    }

    static string GetFinalResult(BalanceReportExportContext context)
    {
        return context.GameStateManager != null
            ? context.GameStateManager.CurrentState.ToString()
            : "Unknown";
    }

    static float CalculateTotalWaveHealth(BalanceReportExportContext context)
    {
        StageSpawnProfile stageProfile = context.StageProfile;
        if (stageProfile == null)
        {
            return 0f;
        }

        float totalHealth = 0f;
        if (stageProfile.WaveSpawns != null)
        {
            for (int waveIndex = 0; waveIndex < stageProfile.WaveSpawns.Count; waveIndex++)
            {
                StageWaveSpawnEntry waveSpawn = stageProfile.GetWaveSpawn(waveIndex);
                if (waveSpawn?.MonsterGroups == null)
                {
                    continue;
                }

                foreach (StageMonsterSpawnGroup group in waveSpawn.MonsterGroups)
                {
                    if (group == null || !group.IsValid)
                    {
                        continue;
                    }

                    totalHealth += MonsterHealthResolver.ResolveMaxHealth(
                            group.MonsterData,
                            stageProfile,
                            waveIndex,
                            group.AdditionalHealthPlus)
                        * group.SpawnCount;
                }
            }
        }

        if (stageProfile.WaveEvents != null)
        {
            foreach (StageWaveSpawnEvent waveEvent in stageProfile.WaveEvents)
            {
                if (waveEvent == null || !waveEvent.IsValid)
                {
                    continue;
                }

                totalHealth += MonsterHealthResolver.ResolveMaxHealth(
                        waveEvent.MonsterData,
                        stageProfile,
                        Mathf.Max(0, waveEvent.TriggerWave - 1),
                        waveEvent.HealthPlus,
                        false)
                    * Mathf.Max(0, waveEvent.SpawnCount);
            }
        }

        return Mathf.Max(0f, totalHealth);
    }
}
#endif
