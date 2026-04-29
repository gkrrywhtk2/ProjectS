using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class LocalizedFontManager : MonoBehaviour
{
    [Header("English")]
    [SerializeField] private TMP_FontAsset englishTitleFont;
    [SerializeField] private TMP_FontAsset englishDescFont;

    [Header("Korean")]
    [SerializeField] private TMP_FontAsset koreanTitleFont;
    [SerializeField] private TMP_FontAsset koreanDescFont;

    [Header("Japanese")]
    [SerializeField] private TMP_FontAsset japaneseTitleFont;
    [SerializeField] private TMP_FontAsset japaneseDescFont;

    [SerializeField] private bool includeInactive = true;

    private readonly List<UIFontRoleComponent> roleComponents = new();

    private void Awake()
    {
        RefreshTargets();
    }

    private async void Start()
    {
        await LocalizationSettings.InitializationOperation.Task;

        if (!this)
            return;

        RefreshTargets();
        ApplyFonts();
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        RefreshTargets();
        ApplyFonts();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    public void RefreshTargets()
    {
        roleComponents.Clear();
        GetComponentsInChildren(includeInactive, roleComponents);
    }

    private void OnLocaleChanged(Locale locale)
    {
        RefreshTargets();
        ApplyFonts();
    }

    public void ApplyFonts()
    {
        foreach (var roleComponent in roleComponents)
        {
            ApplyFont(roleComponent);
        }
    }

    public void ApplyFonts(Transform root)
    {
        if (root == null)
            return;

        var roles = root.GetComponentsInChildren<UIFontRoleComponent>(includeInactive);
        foreach (var roleComponent in roles)
        {
            ApplyFont(roleComponent);
        }
    }

    public void ApplyFont(UIFontRoleComponent roleComponent)
    {
        if (roleComponent == null || roleComponent.Text == null)
            return;

        var font = GetFont(roleComponent.role);
        if (font != null)
            roleComponent.Text.font = font;
    }

    private void OnTransformChildrenChanged()
    {
        if (!isActiveAndEnabled)
            return;

        RefreshTargets();
        ApplyFonts();
    }

    private TMP_FontAsset GetFont(UIFontRole role)
    {
        var locale = LocalizationSettings.SelectedLocale;
        var code = locale != null ? locale.Identifier.Code : "en";

        if (code.StartsWith("ko"))
            return role == UIFontRole.Title ? koreanTitleFont : koreanDescFont;

        if (code.StartsWith("ja"))
            return role == UIFontRole.Title ? japaneseTitleFont : japaneseDescFont;

        return role switch
        {
            UIFontRole.Title => englishTitleFont,
            _ => englishDescFont,
        };
    }
}
