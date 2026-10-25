using System;
using UnityEngine;
using UnityEngine.Localization.Settings;

public enum RewardItemType
{
    Gold,
    Energe,
    SkillPiece,
    Rune,
    Gem,
    DungeonKey,
    NormalKey,
    EpicKey,
    HeroExp,
    PlayerExp
}

public enum RewardFrameColorPreset
{
    OffWhite,
    Navy,
    Gray,
    Green,
    Blue,
    Purple,
    Yellow,
    Red,
    Hologram
}

[CreateAssetMenu(
    fileName = "RewardItemData",
    menuName = "ProjectS/Stage/Result/Reward Item Data")]
public class RewardItemData : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string itemId;
    [SerializeField] private RewardItemType itemType = RewardItemType.Gold;

    [Header("Display")]
    [SerializeField] private string itemName;
    [TextArea]
    [SerializeField] private string description;
    [SerializeField] private TraitLocalizationEntry localizedName;
    [SerializeField] private TraitLocalizationEntry localizedDescription;

    [Header("Frame Color")]
    [SerializeField] private RewardFrameColorPreset frameColorPreset = RewardFrameColorPreset.OffWhite;
    [SerializeField] private Color bg = new Color(0.94509804f, 0.96862745f, 0.99607843f, 1f);
    [SerializeField] private Color light = Color.white;
    [SerializeField] private Color border = new Color(0.101960786f, 0.105882354f, 0.17254902f, 1f);

    [Header("Icon")]
    [SerializeField] private Sprite icon;

    [Header("Daily Bonus Icon")]
    [SerializeField] private Sprite dailyBonusIcon;

    [Header("Item Reward Popup Icon")]
    [SerializeField] private Vector2 popupIconSize = new Vector2(164f, 164f);
    [SerializeField] private Vector2 popupIconPosition = new Vector2(0f, 4.4f);

    [Header("Skill Reward")]
    [SerializeField] private SkillDefinitionSO skillDefinition;

    [Header("Rune Reward")]
    [SerializeField] private RuneData runeData;

    [Header("Hero EXP Reward")]
    [SerializeField] private HeroData heroData;

    public string ItemId => itemId;
    public RewardItemType ItemType => itemType;
    public string ItemName => GetDisplayName();
    public string Description => GetDescription();
    public TraitLocalizationEntry LocalizedName => localizedName;
    public TraitLocalizationEntry LocalizedDescription => localizedDescription;
    public RewardFrameColorPreset FrameColorPreset => frameColorPreset;
    public Color Bg => bg;
    public Color Light => light;
    public Color Border => border;
    public Sprite Icon => icon;
    public Sprite DailyBonusIcon => dailyBonusIcon != null ? dailyBonusIcon : icon;
    public Vector2 PopupIconSize => popupIconSize;
    public Vector2 PopupIconPosition => popupIconPosition;
    public SkillDefinitionSO SkillDefinition => skillDefinition;
    public RuneData RuneData => runeData;
    public HeroData HeroData => heroData;

    private void OnValidate()
    {
        ApplyFrameColorPreset();
    }

    [ContextMenu("Apply Frame Color Preset")]
    private void ApplyFrameColorPreset()
    {
        GetFrameColors(frameColorPreset, out bg, out light, out border);
    }

    public static void GetFrameColors(
        RewardFrameColorPreset preset,
        out Color bg,
        out Color light,
        out Color border)
    {
        switch (preset)
        {
            case RewardFrameColorPreset.Navy:
                bg = new Color(0.30588236f, 0.30588236f, 0.5294118f, 1f);
                light = new Color(0.47058824f, 0.47058824f, 0.76862746f, 1f);
                border = new Color(0.09411765f, 0.09411765f, 0.20392157f, 1f);
                break;
            case RewardFrameColorPreset.Gray:
                bg = new Color(0.38039216f, 0.49411765f, 0.5411765f, 1f);
                light = new Color(0.50980395f, 0.627451f, 0.67058825f, 1f);
                border = new Color(0.09411765f, 0.09411765f, 0.20392157f, 1f);
                break;
            case RewardFrameColorPreset.Green:
                bg = new Color(0.3254902f, 0.84705883f, 0.015686275f, 1f);
                light = new Color(0.69803923f, 0.94509804f, 0.12156863f, 1f);
                border = new Color(0.007843138f, 0.30588236f, 0.25882354f, 1f);
                break;
            case RewardFrameColorPreset.Blue:
                bg = new Color(0f, 0.7529412f, 1f, 1f);
                light = new Color(0.20784314f, 0.9843137f, 1f, 1f);
                border = new Color(0.11372549f, 0.24705882f, 0.69411767f, 1f);
                break;
            case RewardFrameColorPreset.Purple:
                bg = new Color(0.78431374f, 0.33333334f, 1f, 1f);
                light = new Color(1f, 0.5411765f, 1f, 1f);
                border = new Color(0.26666668f, 0f, 0.627451f, 1f);
                break;
            case RewardFrameColorPreset.Yellow:
                bg = new Color(1f, 0.84705883f, 0.3137255f, 0.9843137f);
                light = new Color(0.99607843f, 0.99215686f, 0.30588236f, 1f);
                border = new Color(0.54901963f, 0.09019608f, 0.011764706f, 1f);
                break;
            case RewardFrameColorPreset.Red:
                bg = new Color(1f, 0.21176471f, 0.3019608f, 1f);
                light = new Color(1f, 0.56078434f, 0.6117647f, 1f);
                border = new Color(0.39215687f, 0.02745098f, 0.14509805f, 1f);
                break;
            case RewardFrameColorPreset.Hologram:
                bg = new Color(0.7372549f, 0.5764706f, 1f, 1f);
                light = new Color(0.8627451f, 0.9647059f, 0.99215686f, 1f);
                border = new Color(0.7372549f, 0.5764706f, 1f, 1f);
                break;
            default:
                bg = new Color(0.94509804f, 0.96862745f, 0.99607843f, 1f);
                light = Color.white;
                border = new Color(0.101960786f, 0.105882354f, 0.17254902f, 1f);
                break;
        }
    }

    static string GetLocalizedString(TraitLocalizationEntry entry, string fallback)
    {
        if (string.IsNullOrWhiteSpace(entry.TableKey) || string.IsNullOrWhiteSpace(entry.Key))
        {
            return fallback;
        }

        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(entry.TableKey, entry.Key);
            return string.IsNullOrEmpty(localized) ? fallback : localized;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    string GetDisplayName()
    {
        if (itemType == RewardItemType.Rune && runeData != null)
        {
            return GetRuneDisplayName(runeData);
        }

        return GetLocalizedString(localizedName, itemName);
    }

    string GetDescription()
    {
        if (itemType == RewardItemType.Rune && runeData != null)
        {
            return GetRuneDescription(runeData);
        }

        return GetLocalizedString(localizedDescription, description);
    }

    static string GetRuneDisplayName(RuneData data)
    {
        return data == null
            ? string.Empty
            : $"{data.RuneName}  {GetRuneGradeRomanLevel(data.Grade)}";
    }

    static string GetRuneDescription(RuneData data)
    {
        if (data == null)
        {
            return string.Empty;
        }

        string description = data.Description;
        string values = GetRuneEffectValues(data);

        if (string.IsNullOrEmpty(values))
        {
            return description;
        }

        if (string.IsNullOrEmpty(description))
        {
            return values;
        }

        return $"{description}\n{values}";
    }

    static string GetRuneEffectValues(RuneData data)
    {
        if (data == null || data.Effects == null)
        {
            return string.Empty;
        }

        string values = string.Empty;
        foreach (RuneEffect effect in data.Effects)
        {
            if (!string.IsNullOrEmpty(values))
            {
                values += "\n";
            }

            values += GetRuneEffectValueText(effect);
        }

        return values;
    }

    static string GetRuneEffectValueText(RuneEffect effect)
    {
        switch (effect.EffectType)
        {
            case RuneEffectType.EndGameGoldRewardMultiplier:
            case RuneEffectType.EndGameExpRewardMultiplier:
                return $"x{effect.Value:0.##}";
            case RuneEffectType.AttackPercent:
            case RuneEffectType.AttackSpeedPercent:
            case RuneEffectType.CriticalChanceFlat:
            case RuneEffectType.CriticalChancePercent:
            case RuneEffectType.CriticalDamageFlat:
            case RuneEffectType.CriticalDamagePercent:
            case RuneEffectType.AllSkillDamagePercent:
            case RuneEffectType.SkillDamagePercent:
                return $"+{effect.Value:0.##}%";
            default:
                return $"+{effect.Value:0.##}";
        }
    }

    static string GetRuneGradeRomanLevel(RuneGrade grade)
    {
        switch (grade)
        {
            case RuneGrade.Grade1:
                return "I";
            case RuneGrade.Grade2:
                return "II";
            case RuneGrade.Grade3:
                return "III";
            case RuneGrade.Grade4:
                return "IV";
            case RuneGrade.Grade5:
                return "V";
            case RuneGrade.Grade6:
                return "VI";
            default:
                return "I";
        }
    }
}
