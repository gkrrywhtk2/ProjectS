#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Text;

public static class SkillDamageReportSection
{
    public const string Suffix = "skill_damage";

    public static string BuildCsv(BalanceReportExportContext context)
    {
        StringBuilder builder = new();
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "SkillId",
            "SkillName",
            "DMGOverall",
            "DamagePercent",
            "HitCount",
            "CriticalHitCount",
            "TraitChoiceCount");

        if (context == null || context.SkillManager == null || context.DamageRuntimeCache == null)
        {
            return builder.ToString();
        }

        List<SkillDamageRuntimeCache.SkillDamageSnapshot> snapshots = context.DamageRuntimeCache.GetSnapshots();
        snapshots.Sort(CompareByDamageDescending);
        HashSet<int> writtenSkillIds = new();

        foreach (SkillManager.RuntimeSkillSlot slot in context.SkillManager.RuntimeSkillSlots)
        {
            if (slot == null || !slot.IsUnlocked || !slot.IsActive)
            {
                continue;
            }

            AppendRow(
                builder,
                context,
                new SkillDamageRuntimeCache.SkillDamageSnapshot(
                    slot.SkillId,
                    context.DamageRuntimeCache.GetDamage(slot.SkillId),
                    context.DamageRuntimeCache.GetHitCount(slot.SkillId),
                    context.DamageRuntimeCache.GetCriticalHitCount(slot.SkillId),
                    context.DamageRuntimeCache.GetChoiceCount(slot.SkillId)));
            writtenSkillIds.Add(slot.SkillId);
        }

        foreach (SkillDamageRuntimeCache.SkillDamageSnapshot snapshot in snapshots)
        {
            if (writtenSkillIds.Contains(snapshot.SkillId))
            {
                continue;
            }

            AppendRow(builder, context, snapshot);
        }

        return builder.ToString();
    }

    static void AppendRow(
        StringBuilder builder,
        BalanceReportExportContext context,
        SkillDamageRuntimeCache.SkillDamageSnapshot snapshot)
    {
        SkillDefinitionSO skillDefinition = context.SkillManager.FindSkillDefinition(snapshot.SkillId);
        float percent = context.DamageRuntimeCache.TotalDamage > 0f
            ? snapshot.TotalDamage / context.DamageRuntimeCache.TotalDamage
            : 0f;

        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            snapshot.SkillId,
            BalanceReportNameUtility.GetSkillName(skillDefinition),
            snapshot.TotalDamage,
            percent * 100f,
            snapshot.HitCount,
            snapshot.CriticalHitCount,
            snapshot.ChoiceCount);
    }

    static int CompareByDamageDescending(
        SkillDamageRuntimeCache.SkillDamageSnapshot left,
        SkillDamageRuntimeCache.SkillDamageSnapshot right)
    {
        int damageCompare = right.TotalDamage.CompareTo(left.TotalDamage);
        return damageCompare != 0 ? damageCompare : left.SkillId.CompareTo(right.SkillId);
    }
}
#endif
