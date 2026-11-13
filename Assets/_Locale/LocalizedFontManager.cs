using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class LocalizedFontManager : MonoBehaviour
{
    [System.Serializable]
    private class LocaleFont
    {
        [SerializeField] private string localeCode = "en";
        [SerializeField] private TMP_FontAsset font = null;

        public TMP_FontAsset Font => font;
        public int CodeLength => string.IsNullOrEmpty(localeCode) ? 0 : localeCode.Length;

        public bool Matches(string selectedLocaleCode)
        {
            return font != null
                && !string.IsNullOrEmpty(localeCode)
                && !string.IsNullOrEmpty(selectedLocaleCode)
                && selectedLocaleCode.StartsWith(localeCode, System.StringComparison.OrdinalIgnoreCase);
        }
    }

    [System.Serializable]
    private class LocalizedFontMapping
    {
        [SerializeField] private TMP_FontAsset sourceFont = null;
        [SerializeField] private TMP_FontAsset defaultFont = null;
        [SerializeField] private List<LocaleFont> localeFonts = new();

        public bool Matches(TMP_FontAsset font)
        {
            return font != null && (font == sourceFont || font == defaultFont);
        }

        public TMP_FontAsset GetFont(string localeCode)
        {
            LocaleFont bestMatch = null;
            foreach (var localeFont in localeFonts)
            {
                if (localeFont == null || !localeFont.Matches(localeCode))
                    continue;

                if (bestMatch == null || localeFont.CodeLength > bestMatch.CodeLength)
                    bestMatch = localeFont;
            }

            if (bestMatch != null)
                return bestMatch.Font;

            return defaultFont != null ? defaultFont : sourceFont;
        }
    }

    [Header("Original Font Mappings")]
    [SerializeField] private bool applyMappedFontsByOriginalFont = true;
    [SerializeField] private List<LocalizedFontMapping> fontMappings = new();

    [SerializeField] private bool includeInactive = true;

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
        ApplyAutomaticFonts();
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        RefreshTargets();
        ApplyAutomaticFonts();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    public void RefreshTargets()
    {
        textComponents.Clear();
        GetComponentsInChildren(includeInactive, textComponents);
        RegisterOriginalFonts(textComponents);
    }

    private void OnLocaleChanged(Locale locale)
    {
        RefreshTargets();
        // Styled texts update with their own localization lifecycle.
        ApplyAutomaticFonts();
    }

    private void ApplyAutomaticFonts()
    {
        foreach (var text in textComponents) ApplyMappedFont(text, false);
    }

    public void ApplyFonts()
    {
        foreach (var text in textComponents) ApplyMappedFont(text);
    }

    public void ApplyFonts(Transform root)
    {
        if (root == null)
            return;

        var texts = root.GetComponentsInChildren<TMP_Text>(includeInactive);
        RegisterOriginalFonts(texts);

        foreach (var text in texts) ApplyMappedFont(text);
    }

    private void OnTransformChildrenChanged()
    {
        if (!isActiveAndEnabled)
            return;

        RefreshTargets();
        ApplyAutomaticFonts();
    }

    private void ApplyMappedFont(TMP_Text text, bool applyStyled = true)
    {
        if (text == null)
            return;

        // Roles are stable even when a localized UI is cloned. They take precedence
        // over legacy source-font mappings and the old number-only opt-out marker.
        UiTextStyle style = text.GetComponent<UiTextStyle>();
        if (style != null && style.Role != UiTextRole.Unassigned)
        {
            if (applyStyled) style.Apply(GetLocaleCode());
            return;
        }

        if (!applyMappedFontsByOriginalFont || text.GetComponent<LocalizedFontIgnore>() != null) return;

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
        return ProjectSLocalization.SelectedCode;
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
