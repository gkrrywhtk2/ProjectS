#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;

public static class PlayerGrowthReportSection
{
    public const string Suffix = "player_growth";

    public static string BuildCsv(BalanceReportExportContext context)
    {
        StringBuilder builder = new();
        BalanceReportCsvWriter.AppendCsvLine(builder, "Category", "Name", "Value");

        if (context == null)
        {
            return builder.ToString();
        }

        AppendCombatPowerRows(builder, context);
        AppendGlobalPermanentRows(builder, context.GlobalStat);

        return builder.ToString();
    }

    static void AppendCombatPowerRows(StringBuilder builder, BalanceReportExportContext context)
    {
        if (context.CPManager == null)
        {
            return;
        }

        HeroCombatPowerBreakdown breakdown = context.CPManager.GetSelectedHeroCombatPower();
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "TotalPower", breakdown.TotalPower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "StatPower", breakdown.StatPower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "RunePower", breakdown.RunePower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "SkillPower", breakdown.SkillPower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "BoxPower", breakdown.BoxPower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "SharedSkillLevelTotal", breakdown.SharedSkillLevelTotal);
        BalanceReportCsvWriter.AppendCsvLine(builder, "CP", "SharedSkillMilestoneCount", breakdown.SharedSkillMilestoneCount);
        BalanceReportCsvWriter.AppendCsvLine(builder, "FinalStat", "AttackPower", breakdown.FinalStats.AttackPower);
        BalanceReportCsvWriter.AppendCsvLine(builder, "FinalStat", "AttackSpeed", breakdown.FinalStats.AttackSpeed);
        BalanceReportCsvWriter.AppendCsvLine(builder, "FinalStat", "CriticalChance", breakdown.FinalStats.CriticalChance);
        BalanceReportCsvWriter.AppendCsvLine(builder, "FinalStat", "CriticalDamage", breakdown.FinalStats.CriticalDamage);
    }

    static void AppendGlobalPermanentRows(StringBuilder builder, GlobalStat globalStat)
    {
        if (globalStat == null)
        {
            return;
        }

        BalanceReportCsvWriter.AppendCsvLine(builder, "GlobalPermanent", "AttackPowerBonus", globalStat.PermanentAttackPowerBonus);
        BalanceReportCsvWriter.AppendCsvLine(builder, "GlobalPermanent", "AttackSpeedBonus", globalStat.PermanentAttackSpeedBonus);
        BalanceReportCsvWriter.AppendCsvLine(builder, "GlobalPermanent", "CriticalChanceBonus", globalStat.PermanentCriticalChanceBonus);
        BalanceReportCsvWriter.AppendCsvLine(builder, "GlobalPermanent", "CriticalDamageBonus", globalStat.PermanentCriticalDamageBonus);
    }
}
#endif
