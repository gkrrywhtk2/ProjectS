using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public enum ProfileIconUnlockType
{
    Undefined = 0,
    PlayerLevel = 1
}

[CreateAssetMenu(
    fileName = "ProfileIconDefinition",
    menuName = "User Profile/Profile Icon Definition")]
public class ProfileIconDefinitionSO : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string iconId;
    [SerializeField, Min(0)] private int displayOrder;
    [SerializeField] private bool isDefaultIcon;

    [Header("Visual")]
    [SerializeField] private Sprite mainColor;
    [SerializeField] private Color mainColorTint = Color.white;
    [SerializeField] private Sprite mainIcon;
    [SerializeField] private Color mainIconTint = Color.white;
    [SerializeField] private Sprite border;
    [SerializeField] private Color borderTint = Color.white;

    [Header("Unlock")]
    [SerializeField] private ProfileIconUnlockType unlockType = ProfileIconUnlockType.Undefined;
    [SerializeField, Min(1)] private int requiredLevel = 1;
    [SerializeField] private TraitLocalizationEntry unlockDescription;

    public string IconId => iconId;
    public int DisplayOrder => displayOrder;
    public bool IsDefaultIcon => isDefaultIcon;
    public Sprite MainColor => mainColor;
    public Color MainColorTint => mainColorTint;
    public Sprite MainIcon => mainIcon;
    public Color MainIconTint => mainIconTint;
    public Sprite Border => border;
    public Color BorderTint => borderTint;
    public ProfileIconUnlockType UnlockType => unlockType;
    public int RequiredLevel => Mathf.Max(1, requiredLevel);
    public TraitLocalizationEntry UnlockDescriptionLocalization => unlockDescription;
    public string UnlockDescription => GetLocalizedUnlockDescription(LocalizationSettings.SelectedLocale);

    public string GetLocalizedUnlockDescription(Locale locale = null)
    {
        string fallback = unlockType == ProfileIconUnlockType.PlayerLevel
            ? $"Reach Level {RequiredLevel}"
            : string.Empty;

        if (string.IsNullOrWhiteSpace(unlockDescription.TableKey)
            || string.IsNullOrWhiteSpace(unlockDescription.Key))
        {
            return fallback;
        }

        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(
                unlockDescription.TableKey,
                unlockDescription.Key,
                locale ?? LocalizationSettings.SelectedLocale);

            if (string.IsNullOrWhiteSpace(localized) || localized == unlockDescription.Key)
            {
                return fallback;
            }

            return string.Format(localized, RequiredLevel);
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    public void ApplyTo(UserIcon target)
    {
        if (target == null)
        {
            return;
        }

        ApplyImage(target.mainColor, mainColor, mainColorTint);
        ApplyImage(target.mainIcon, mainIcon, mainIconTint);
        ApplyImage(target.border, border, borderTint);
    }

    static void ApplyImage(Image target, Sprite sprite, Color tint)
    {
        if (target == null)
        {
            return;
        }

        target.sprite = sprite;
        target.color = tint;
    }

    void OnValidate()
    {
        displayOrder = Mathf.Max(0, displayOrder);
        requiredLevel = Mathf.Max(1, requiredLevel);
    }
}
