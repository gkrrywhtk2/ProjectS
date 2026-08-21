#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.Localization.Settings;

public static class BalanceReportNameUtility
{
    public static string GetSkillName(SkillDefinitionSO skillDefinition)
    {
        if (skillDefinition == null)
        {
            return string.Empty;
        }

        string displayName = GetLocalizedString(skillDefinition.DisplayName);
        return !string.IsNullOrWhiteSpace(displayName)
            ? displayName
            : skillDefinition.name;
    }

    public static string GetLocalizedString(TraitLocalizationEntry entry)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return entry.Key;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(entry.TableKey, entry.Key);
    }
}
#endif
