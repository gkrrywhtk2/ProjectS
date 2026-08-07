using System;
using UnityEngine;
using UnityEngine.Localization.Settings;

public class StageVisualUI : MonoBehaviour
{
    [SerializeField] private TraitLocalizationEntry stageName;

    public TraitLocalizationEntry StageName => stageName;

    public string GetLocalizedStageName(string fallback)
    {
        if (string.IsNullOrWhiteSpace(stageName.TableKey) || string.IsNullOrWhiteSpace(stageName.Key))
        {
            return fallback;
        }

        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(stageName.TableKey, stageName.Key);
            return string.IsNullOrEmpty(localized) ? fallback : localized;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
