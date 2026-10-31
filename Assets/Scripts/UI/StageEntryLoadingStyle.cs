using System;
using TMPro;
using UnityEngine;

[Serializable]
public sealed class StageEntryTip
{
    [TextArea(1, 3)] public string korean;
    [TextArea(1, 3)] public string english;
    [TextArea(1, 3)] public string japanese;

    public string GetText(string locale)
    {
        if (locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(japanese))
            return japanese;
        if (locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(korean))
            return korean;
        return string.IsNullOrWhiteSpace(english) ? korean : english;
    }
}

[CreateAssetMenu(menuName = "ProjectS/UI/Stage Entry Loading", fileName = "StageEntryLoadingStyle")]
public sealed class StageEntryLoadingStyle : ScriptableObject
{
    public const string ResourcePath = "UI/StageEntryLoadingStyle";

    [Header("Existing artwork")]
    public Sprite fallbackHero;
    [Tooltip("Fixed character silhouette used for both covering and revealing the screen.")]
    public Sprite silhouetteHero;
    public Sprite background;
    public Sprite loadingIndicator;
    public TMP_FontAsset font;
    public TMP_FontAsset koreanFont;
    public TMP_FontAsset japaneseFont;

    [Header("Colours")]
    public Color backgroundTint = new(0.23f, 0.24f, 0.3f, 1f);
    public Color textColor = new(0.93f, 0.94f, 0.97f, 1f);
    public Color accentColor = new(0.36f, 0.8f, 0.9f, 1f);

    [Header("Energy spend before cover")]
    public Color energySpendColor = new(0.2f, 0.7f, 1f, 1f);
    [Min(0f)] public float energySpendSeconds = 0.65f;
    [Min(0f)] public float energySpendRise = 64f;

    [Header("Transition")]
    [Min(0f)] public float coverSeconds = 0.4f;
    [Min(0f)] public float revealSeconds = 0.4f;
    [Min(0f)] public float minimumDisplaySeconds = 1f;
    [Min(1f)] public float tipIntervalSeconds = 6f;
    public StageEntryTip[] tips;

    public TMP_FontAsset GetFont(string locale)
    {
        if (locale.StartsWith("ko", StringComparison.OrdinalIgnoreCase) && koreanFont != null) return koreanFont;
        if (locale.StartsWith("ja", StringComparison.OrdinalIgnoreCase) && japaneseFont != null) return japaneseFont;
        return font;
    }
}
