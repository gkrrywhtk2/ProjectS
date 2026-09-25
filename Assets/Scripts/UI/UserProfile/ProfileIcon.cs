using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class ProfileIcon : MonoBehaviour
{
    const string LocalizationTable = "ProfileIcon";
    const string EquipButtonKey = "profile_icon.button.equip";
    const string EquippedButtonKey = "profile_icon.button.equipped";

    [SerializeField] private UserProfileManager userProfileManager;
    public UserIcon[] icons;
    [SerializeField] private ProfileIconDefinitionSO[] definitions;
    [SerializeField] private RectTransform iconContent;
    public TMP_Text unlockDesc;
    public Button selectButton;
    [SerializeField] private Color equippedButtonDisabledColor = new(0.42f, 0.42f, 0.42f, 1f);

    [Header("Open Animation")]
    [SerializeField, Range(0.1f, 1f)] private float startScale = 0.72f;
    [SerializeField, Range(1f, 1.3f)] private float overshootScale = 1.08f;
    [SerializeField, Min(0.01f)] private float growDuration = 0.18f;
    [SerializeField, Min(0.01f)] private float settleDuration = 0.1f;

    ProfileIconDefinitionSO selectedDefinition;
    TMP_Text selectButtonLabel;
    Sequence openSequence;
    Vector3 originalScale;
    bool hasInitializedIconVisuals;

    void Awake()
    {
        originalScale = transform.localScale;
        CacheReferences();
        InitializeIconVisuals();
    }

    void OnEnable()
    {
        CacheReferences();
        BindEvents();
        EnsureProfileIconData();

        selectedDefinition = GetDefinitionById(userProfileManager?.EquippedProfileIconId)
            ?? GetDefaultDefinition();
        Refresh();
        PlayOpenAnimation();
    }

    void OnDisable()
    {
        StopOpenAnimation();
        UnbindEvents();
    }

    public void OpenProfileIcon()
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            return;
        }

        PlayOpenAnimation();
    }

    public void CloseProfileIcon()
    {
        gameObject.SetActive(false);
    }

    public void Refresh()
    {
        CacheReferences();
        UserProfileData profileData = userProfileManager != null
            ? userProfileManager.EnsureLoaded()
            : null;

        if (icons != null)
        {
            for (int index = 0; index < icons.Length; index++)
            {
                UserIcon icon = icons[index];
                if (icon == null)
                {
                    continue;
                }

                ProfileIconDefinitionSO definition = GetDefinitionAt(index);

                bool isUnlocked = definition != null
                    && userProfileManager != null
                    && userProfileManager.IsProfileIconUnlocked(definition.IconId);
                bool isEquipped = definition != null
                    && profileData != null
                    && string.Equals(profileData.equippedProfileIconId, definition.IconId, StringComparison.Ordinal);
                bool isSelected = definition != null && definition == selectedDefinition;
                icon.SetState(isUnlocked, isEquipped, isSelected);
            }
        }

        RefreshSelectionPanel();
    }

    // Visual assets are stable for the lifetime of this scene. Set them once during
    // startup so opening the popup only changes the current unlock/equip state.
    public void InitializeIconVisuals()
    {
        if (hasInitializedIconVisuals)
        {
            return;
        }

        CacheReferences();
        if (icons != null)
        {
            for (int index = 0; index < icons.Length; index++)
            {
                UserIcon icon = icons[index];
                if (icon != null)
                {
                    icon.SetDefinition(GetDefinitionAt(index));
                }
            }
        }

        hasInitializedIconVisuals = true;
        RefreshContentLayout();
    }

    public void RefreshContentLayout()
    {
        EnsureContentAutoSize();
        if (iconContent != null)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(iconContent);
        }
    }

    public ProfileIconDefinitionSO GetDefinitionById(string iconId)
    {
        if (string.IsNullOrWhiteSpace(iconId))
        {
            return null;
        }

        foreach (ProfileIconDefinitionSO definition in EnumerateDefinitions())
        {
            if (definition != null
                && string.Equals(definition.IconId, iconId, StringComparison.Ordinal))
            {
                return definition;
            }
        }

        return null;
    }

    public ProfileIconDefinitionSO GetDefaultDefinition()
    {
        ProfileIconDefinitionSO firstDefinition = null;
        foreach (ProfileIconDefinitionSO definition in EnumerateDefinitions())
        {
            if (definition == null)
            {
                continue;
            }

            firstDefinition ??= definition;
            if (definition.IsDefaultIcon)
            {
                return definition;
            }
        }

        return firstDefinition;
    }

    public void EnsureProfileIconData()
    {
        CacheReferences();
        userProfileManager?.EnsureProfileIconState(EnumerateDefinitions());
    }

    public bool EvaluateUnlockConditions(ProfileIconUnlockType unlockType, int changedSkillId = -1)
    {
        CacheReferences();
        return userProfileManager != null
            && userProfileManager.EvaluateProfileIconUnlocks(
                EnumerateDefinitions(),
                unlockType,
                changedSkillId);
    }

    void HandleIconClicked(UserIcon icon)
    {
        if (icon == null || icon.Definition == null)
        {
            return;
        }

        selectedDefinition = icon.Definition;
        Refresh();
    }

    void HandleSelectButtonClicked()
    {
        if (selectedDefinition == null || userProfileManager == null)
        {
            return;
        }

        string iconId = selectedDefinition.IconId;
        if (!userProfileManager.IsProfileIconUnlocked(iconId)
            || string.Equals(userProfileManager.EquippedProfileIconId, iconId, StringComparison.Ordinal))
        {
            return;
        }

        userProfileManager.EquipProfileIcon(iconId);
    }

    void RefreshSelectionPanel(Locale locale = null)
    {
        bool hasSelection = selectedDefinition != null;
        bool isUnlocked = hasSelection
            && userProfileManager != null
            && userProfileManager.IsProfileIconUnlocked(selectedDefinition.IconId);
        bool isEquipped = isUnlocked
            && string.Equals(
                userProfileManager.EquippedProfileIconId,
                selectedDefinition.IconId,
                StringComparison.Ordinal);

        if (unlockDesc != null)
        {
            unlockDesc.gameObject.SetActive(hasSelection && !isUnlocked);
            unlockDesc.text = hasSelection
                ? selectedDefinition.GetLocalizedUnlockDescription(locale)
                : string.Empty;
        }

        if (selectButton != null)
        {
            selectButton.gameObject.SetActive(hasSelection && isUnlocked);

            ColorBlock buttonColors = selectButton.colors;
            buttonColors.disabledColor = equippedButtonDisabledColor;
            selectButton.colors = buttonColors;
            selectButton.interactable = isUnlocked && !isEquipped;
        }

        if (selectButtonLabel != null)
        {
            selectButtonLabel.text = isEquipped
                ? GetLocalizedText(EquippedButtonKey, "Equipped", locale)
                : GetLocalizedText(EquipButtonKey, "Equip", locale);
        }
    }

    static string GetLocalizedText(string key, string fallback, Locale locale)
    {
        try
        {
            string localized = LocalizationSettings.StringDatabase.GetLocalizedString(
                LocalizationTable,
                key,
                locale ?? LocalizationSettings.SelectedLocale);
            return string.IsNullOrWhiteSpace(localized) || localized == key
                ? fallback
                : localized;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    void HandleProfileChanged(UserProfileData profileData)
    {
        Refresh();
    }

    void HandleLocaleChanged(Locale locale)
    {
        RefreshSelectionPanel(locale);
    }

    void PlayOpenAnimation()
    {
        StopOpenAnimation();

        transform.localScale = originalScale * startScale;
        openSequence = DOTween.Sequence()
            .SetUpdate(true)
            .SetLink(gameObject, LinkBehaviour.KillOnDisable)
            .Append(transform.DOScale(originalScale * overshootScale, growDuration)
                .SetEase(Ease.OutBack))
            .Append(transform.DOScale(originalScale, settleDuration)
                .SetEase(Ease.InOutSine));
    }

    void StopOpenAnimation()
    {
        if (openSequence != null && openSequence.IsActive())
        {
            openSequence.Kill();
        }

        openSequence = null;
        if (originalScale != Vector3.zero)
        {
            transform.localScale = originalScale;
        }
    }

    void BindEvents()
    {
        UnbindEvents();

        if (icons != null)
        {
            foreach (UserIcon icon in icons)
            {
                if (icon != null)
                {
                    icon.Clicked += HandleIconClicked;
                }
            }
        }

        if (selectButton != null)
        {
            selectButton.onClick.AddListener(HandleSelectButtonClicked);
        }

        if (userProfileManager != null)
        {
            userProfileManager.ProfileChanged += HandleProfileChanged;
        }

        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
    }

    void UnbindEvents()
    {
        if (icons != null)
        {
            foreach (UserIcon icon in icons)
            {
                if (icon != null)
                {
                    icon.Clicked -= HandleIconClicked;
                }
            }
        }

        if (selectButton != null)
        {
            selectButton.onClick.RemoveListener(HandleSelectButtonClicked);
        }

        if (userProfileManager != null)
        {
            userProfileManager.ProfileChanged -= HandleProfileChanged;
        }

        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    void CacheReferences()
    {
        if (userProfileManager == null)
        {
            userProfileManager = FindFirstObjectByType<UserProfileManager>(FindObjectsInactive.Include);
        }

        if (selectButtonLabel == null && selectButton != null)
        {
            selectButtonLabel = selectButton.GetComponentInChildren<TMP_Text>(true);
        }

        if (iconContent == null)
        {
            ScrollRect scrollRect = GetComponentInChildren<ScrollRect>(true);
            iconContent = scrollRect != null ? scrollRect.content : null;
        }
    }

    void EnsureContentAutoSize()
    {
        CacheReferences();
        if (iconContent == null)
        {
            return;
        }

        ContentSizeFitter contentSizeFitter = iconContent.GetComponent<ContentSizeFitter>();
        if (contentSizeFitter == null)
        {
            contentSizeFitter = iconContent.gameObject.AddComponent<ContentSizeFitter>();
        }

        contentSizeFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        contentSizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    ProfileIconDefinitionSO GetDefinitionAt(int index)
    {
        if (definitions != null && index >= 0 && index < definitions.Length && definitions[index] != null)
        {
            return definitions[index];
        }

        return icons != null && index >= 0 && index < icons.Length && icons[index] != null
            ? icons[index].Definition
            : null;
    }

    IEnumerable<ProfileIconDefinitionSO> EnumerateDefinitions()
    {
        HashSet<ProfileIconDefinitionSO> yieldedDefinitions = new();

        if (definitions != null)
        {
            foreach (ProfileIconDefinitionSO definition in definitions)
            {
                if (definition != null && yieldedDefinitions.Add(definition))
                {
                    yield return definition;
                }
            }
        }

        if (icons == null)
        {
            yield break;
        }

        foreach (UserIcon icon in icons)
        {
            ProfileIconDefinitionSO definition = icon != null ? icon.Definition : null;
            if (definition != null && yieldedDefinitions.Add(definition))
            {
                yield return definition;
            }
        }
    }
}
