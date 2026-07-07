using System;
using UnityEngine;
using UnityEngine.Localization.Settings;

public enum RewardItemType
{
    Gold,
    Energe,
    SkillPiece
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

    [Header("Skill Reward")]
    [SerializeField] private SkillDefinitionSO skillDefinition;

    public string ItemId => itemId;
    public RewardItemType ItemType => itemType;
    public string ItemName => GetLocalizedString(localizedName, itemName);
    public string Description => GetLocalizedString(localizedDescription, description);
    public TraitLocalizationEntry LocalizedName => localizedName;
    public TraitLocalizationEntry LocalizedDescription => localizedDescription;
    public RewardFrameColorPreset FrameColorPreset => frameColorPreset;
    public Color Bg => bg;
    public Color Light => light;
    public Color Border => border;
    public Sprite Icon => icon;
    public SkillDefinitionSO SkillDefinition => skillDefinition;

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
}
