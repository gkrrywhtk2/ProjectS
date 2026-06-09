using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class LocalizedFontManager : MonoBehaviour
{
    [System.Serializable]
    private class LocalizedFontMapping
    {
        [SerializeField] private TMP_FontAsset sourceFont = null;
        [SerializeField] private TMP_FontAsset englishFont = null;
        [SerializeField] private TMP_FontAsset koreanFont = null;
        [SerializeField] private TMP_FontAsset japaneseFont = null;

        public bool Matches(TMP_FontAsset font)
        {
            return font != null && (font == sourceFont || font == englishFont);
        }

        public TMP_FontAsset GetFont(string localeCode)
        {
            if (localeCode.StartsWith("ko") && koreanFont != null)
                return koreanFont;

            if (localeCode.StartsWith("ja") && japaneseFont != null)
                return japaneseFont;

            return englishFont != null ? englishFont : sourceFont;
        }
    }

    [Header("English")]
    [SerializeField] private TMP_FontAsset englishTitleFont;
    [SerializeField] private TMP_FontAsset englishDescFont;

    [Header("Korean")]
    [SerializeField] private TMP_FontAsset koreanTitleFont;
    [SerializeField] private TMP_FontAsset koreanDescFont;

    [Header("Japanese")]
    [SerializeField] private TMP_FontAsset japaneseTitleFont;
    [SerializeField] private TMP_FontAsset japaneseDescFont;

    [Header("Original Font Mappings")]
    [SerializeField] private bool applyMappedFontsByOriginalFont = true;
    [SerializeField] private List<LocalizedFontMapping> fontMappings = new();

    [SerializeField] private bool includeInactive = true;

    private readonly List<UIFontRoleComponent> roleComponents = new();
    private readonly List<TMP_Text> textComponents = new();
    private readonly Dictionary<TMP_Text, TMP_FontAsset> originalFontsByText = new();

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

        textComponents.Clear();
        GetComponentsInChildren(includeInactive, textComponents);
        RegisterOriginalFonts(textComponents);
    }

    private void OnLocaleChanged(Locale locale)
    {
        RefreshTargets();
        ApplyFonts();
    }

    public void ApplyFonts()
    {
        if (applyMappedFontsByOriginalFont)
        {
            foreach (var text in textComponents)
            {
                ApplyMappedFont(text);
            }
        }

        foreach (var roleComponent in roleComponents)
        {
            ApplyFont(roleComponent);
        }
    }

    public void ApplyFonts(Transform root)
    {
        if (root == null)
            return;

        if (applyMappedFontsByOriginalFont)
        {
            var texts = root.GetComponentsInChildren<TMP_Text>(includeInactive);
            RegisterOriginalFonts(texts);

            foreach (var text in texts)
            {
                ApplyMappedFont(text);
            }
        }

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

        RegisterOriginalFont(roleComponent.Text);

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
        var code = GetLocaleCode();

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

    private void ApplyMappedFont(TMP_Text text)
    {
        if (text == null)
            return;

        RegisterOriginalFont(text);

        if (!originalFontsByText.TryGetValue(text, out var originalFont))
            return;

        var font = GetMappedFont(originalFont);
        if (font != null)
            text.font = font;
    }

    private TMP_FontAsset GetMappedFont(TMP_FontAsset originalFont)
    {
        if (originalFont == null)
            return null;

        var code = GetLocaleCode();
        foreach (var mapping in fontMappings)
        {
            if (mapping != null && mapping.Matches(originalFont))
                return mapping.GetFont(code);
        }

        return null;
    }

    private string GetLocaleCode()
    {
        var locale = LocalizationSettings.SelectedLocale;
        return locale != null ? locale.Identifier.Code : "en";
    }

    private void RegisterOriginalFonts(IEnumerable<TMP_Text> texts)
    {
        foreach (var text in texts)
        {
            RegisterOriginalFont(text);
        }
    }

    private void RegisterOriginalFont(TMP_Text text)
    {
        if (text == null || originalFontsByText.ContainsKey(text))
            return;

        originalFontsByText[text] = text.font;
    }
}
