#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;

public static class SkillTraitReportSection
{
    public const string Suffix = "skill_traits";

    public static string BuildCsv(BalanceReportExportContext context)
    {
        StringBuilder builder = new();
        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            "SkillId",
            "SkillName",
            "TraitId",
            "TraitLevel",
            "TraitName",
            "Rank",
            "Type",
            "Highlight");

        if (context == null || context.SkillTraitUpgradeManager == null)
        {
            return builder.ToString();
        }

        foreach (SkillTraitState skillTraitState in context.SkillTraitUpgradeManager.SkillTraitStates)
        {
            if (skillTraitState == null)
            {
                continue;
            }

            SkillDefinitionSO skillDefinition = context.SkillTraitUpgradeManager.FindSkillDefinition(skillTraitState.SkillId);
            ISkillRuntimeManager runtimeManager = context.SkillManager != null
                ? context.SkillManager.FindRuntimeManager(skillTraitState.SkillId)
                : null;

            foreach (TraitLevel traitLevel in skillTraitState.AcquiredTraitNodes)
            {
                AppendTraitNode(builder, skillTraitState, skillDefinition, runtimeManager, traitLevel);
            }

            if (skillTraitState.AcquiredTraitNodes.Count > 0)
            {
                continue;
            }

            foreach (TraitLevel traitLevel in skillTraitState.Traits)
            {
                if (traitLevel.Level > 0)
                {
                    AppendTraitNode(builder, skillTraitState, skillDefinition, runtimeManager, traitLevel);
                }
            }
        }

        return builder.ToString();
    }

    static void AppendTraitNode(
        StringBuilder builder,
        SkillTraitState skillTraitState,
        SkillDefinitionSO skillDefinition,
        ISkillRuntimeManager runtimeManager,
        TraitLevel traitLevel)
    {
        if (traitLevel.Level <= 0)
        {
            return;
        }

        TraitPresentationData presentation = default;
        bool hasPresentation = runtimeManager != null
            && runtimeManager.TryGetTraitPresentation(traitLevel.TraitId, traitLevel.Level, out presentation);

        BalanceReportCsvWriter.AppendCsvLine(
            builder,
            skillTraitState.SkillId,
            BalanceReportNameUtility.GetSkillName(skillDefinition),
            traitLevel.TraitId,
            traitLevel.Level,
            hasPresentation ? BalanceReportNameUtility.GetLocalizedString(presentation.Title) : string.Empty,
            hasPresentation ? presentation.Rank.ToString() : string.Empty,
            hasPresentation ? presentation.PresentationType.ToString() : string.Empty,
            hasPresentation ? GetHighlightText(presentation) : string.Empty);
    }

    static string GetHighlightText(TraitPresentationData presentation)
    {
        if (!string.IsNullOrWhiteSpace(presentation.HighlightValue))
        {
            return presentation.HighlightValue;
        }

        if (presentation.HighlightValues == null || presentation.HighlightValues.Count == 0)
        {
            return string.Empty;
        }

        StringBuilder builder = new();
        for (int index = 0; index < presentation.HighlightValues.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(" | ");
            }

            builder.Append(presentation.HighlightValues[index].Value);
        }

        return builder.ToString();
    }
}
#endif
