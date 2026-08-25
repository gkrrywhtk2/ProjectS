#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;

public static class StageWaveBalanceReportSection
{
    public const string Suffix = "waves";

    public static string BuildCsv(BalanceReportExportContext context)
    {
        StringBuilder builder = new();
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "Stage",
            "Wave",
            "Monster",
            "Count",
            "FinalHP",
            "WaveHP",
            "RequiredDPS",
            "BurstSize",
            "ExpBudget",
            "ThreatDPS");

        if (context?.StageProfile == null)
        {
            return builder.ToString();
        }

        AppendWaveTableRows(builder, context);
        AppendWaveEventRows(builder, context);

        return builder.ToString();
    }

    static void AppendWaveTableRows(StringBuilder builder, BalanceReportExportContext context)
    {
        StageSpawnProfile stageProfile = context.StageProfile;
        if (stageProfile.WaveSpawns == null)
        {
            return;
        }

        for (int waveIndex = 0; waveIndex < stageProfile.WaveSpawns.Count; waveIndex++)
        {
            StageWaveSpawnEntry waveSpawn = stageProfile.GetWaveSpawn(waveIndex);
            if (waveSpawn?.MonsterGroups == null)
            {
                continue;
            }

            for (int groupIndex = 0; groupIndex < waveSpawn.MonsterGroups.Count; groupIndex++)
            {
                StageMonsterSpawnGroup group = waveSpawn.MonsterGroups[groupIndex];
                if (group == null || !group.IsValid)
                {
                    continue;
                }

                AppendRow(
                    builder,
                    context,
                    waveIndex + 1,
                    group.MonsterData,
                    group.SpawnCount,
                    MonsterHealthResolver.ResolveMaxHealth(
                        group.MonsterData,
                        stageProfile,
                        waveIndex,
                        group.AdditionalHealthPlus),
                    stageProfile.WaveDurationSeconds);
            }
        }
    }

    static void AppendWaveEventRows(StringBuilder builder, BalanceReportExportContext context)
    {
        StageSpawnProfile stageProfile = context.StageProfile;
        if (stageProfile.WaveEvents == null)
        {
            return;
        }

        for (int index = 0; index < stageProfile.WaveEvents.Count; index++)
        {
            StageWaveSpawnEvent waveEvent = stageProfile.WaveEvents[index];
            if (waveEvent == null || !waveEvent.IsValid)
            {
                continue;
            }

            int waveNumber = waveEvent.TriggerWave;
            AppendRow(
                builder,
                context,
                waveNumber,
                waveEvent.MonsterData,
                waveEvent.SpawnCount,
                MonsterHealthResolver.ResolveMaxHealth(
                    waveEvent.MonsterData,
                    stageProfile,
                    waveNumber - 1,
                    waveEvent.HealthPlus,
                    false),
                GetEventDurationSeconds(stageProfile, waveEvent));
        }
    }

    static float GetEventDurationSeconds(StageSpawnProfile stageProfile, StageWaveSpawnEvent waveEvent)
    {
        return waveEvent.SpawnDurationSeconds > 0f
            ? waveEvent.SpawnDurationSeconds
            : stageProfile.WaveDurationSeconds;
    }

    static void AppendRow(
        StringBuilder builder,
        BalanceReportExportContext context,
        int waveNumber,
        MonsterData monsterData,
        int count,
        float finalHealth,
        float durationSeconds)
    {
        int safeCount = Mathf.Max(0, count);
        float safeDurationSeconds = Mathf.Max(0.01f, durationSeconds);
        float waveHealth = finalHealth * safeCount;
        float requiredDps = waveHealth / safeDurationSeconds;
        int burstSize = Mathf.CeilToInt((float)safeCount / context.WaveSpawnSegmentCount);
        float expBudget = monsterData != null ? monsterData.ExpReward * safeCount : 0f;
        float threatDps = monsterData != null
            ? (monsterData.AttackPowerValue / Mathf.Max(0.01f, monsterData.AttackIntervalSeconds)) * safeCount
            : 0f;

        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            $"{context.StageProfile.StageNumber}-{context.StageProfile.StageLevel}",
            waveNumber,
            GetMonsterLabel(monsterData),
            safeCount,
            finalHealth,
            waveHealth,
            requiredDps,
            burstSize,
            expBudget,
            threatDps);
    }

    static string GetMonsterLabel(MonsterData monsterData)
    {
        if (monsterData == null)
        {
            return string.Empty;
        }

        return !string.IsNullOrWhiteSpace(monsterData.MonsterId)
            ? monsterData.MonsterId
            : monsterData.name;
    }
}
#endif
