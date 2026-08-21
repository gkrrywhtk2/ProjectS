#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public static class BalanceReportExporter
{
    static readonly List<string> exportedPaths = new();

    public static IReadOnlyList<string> Export(StageSpawnProfile stageProfile, int waveSpawnSegmentCount)
    {
        return Export(stageProfile, waveSpawnSegmentCount, 0, false);
    }

    public static IReadOnlyList<string> Export(
        StageSpawnProfile stageProfile,
        int waveSpawnSegmentCount,
        int reachedWave,
        bool spawnCompleted)
    {
        exportedPaths.Clear();
        if (stageProfile == null)
        {
            return exportedPaths;
        }

        BalanceReportExportContext context = new(stageProfile, waveSpawnSegmentCount, reachedWave, spawnCompleted);
        Directory.CreateDirectory(context.ReportDirectory);

        ExportSection(RunSummaryReportSection.Suffix, RunSummaryReportSection.BuildCsv(context), context);
        ExportSection(StageWaveBalanceReportSection.Suffix, StageWaveBalanceReportSection.BuildCsv(context), context);
        ExportSection(SkillDamageReportSection.Suffix, SkillDamageReportSection.BuildCsv(context), context);
        ExportSection(SkillTraitReportSection.Suffix, SkillTraitReportSection.BuildCsv(context), context);
        ExportSection(PlayerGrowthReportSection.Suffix, PlayerGrowthReportSection.BuildCsv(context), context);

        Debug.Log($"[BalanceReportExporter] Exported {exportedPaths.Count} balance report files: {context.ReportDirectory}");
        return exportedPaths;
    }

    static void ExportSection(string suffix, string csv, BalanceReportExportContext context)
    {
        string path = context.GetPath(suffix);
        BalanceReportCsvWriter.WriteAllText(path, csv);
        exportedPaths.Add(path);
    }
}
#endif
