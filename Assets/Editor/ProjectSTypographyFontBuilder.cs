#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Prepares existing approved profiles without replacing fonts, weights, fallbacks or layout.</summary>
public static class ProjectSTypographyFontBuilder
{
    [MenuItem("Tools/ProjectS/Typography/Create Missing Font Assets")]
    public static void Build()
    {
        var theme = UiTypographyTheme.Current;
        if (theme == null) throw new FileNotFoundException("Restore the approved typography theme; no font assets are generated.");
        var errors = theme.GetConfigurationErrors(ProjectSLanguageCatalog.Load()).ToArray();
        if (errors.Length > 0) throw new InvalidOperationException(string.Join("\n", errors));
        FontEngine.InitializeFontEngine();
        ProjectSGlobalTypographyAudit.PrepareShaderVariants(theme);
        foreach (var profile in ReleasedProfiles(theme)) Prepare(profile);
        Debug.Log("[Typography] Prepared existing fonts for all released language profiles.");
    }

    internal static IEnumerable<UiTypographyTheme.LocaleProfile> ReleasedProfiles(UiTypographyTheme theme)
    {
        var catalog = ProjectSLanguageCatalog.Load()
            ?? throw new InvalidOperationException("The language catalog is missing.");
        foreach (var language in catalog.Languages)
            if (language.State == ProjectSLanguageState.Released) yield return theme.GetProfile(language.Code);
    }

    /// <summary>Explicit development preparation; never changes the catalog's release gate.</summary>
    [MenuItem("Tools/ProjectS/Typography/Prepare Selected Locale")]
    static void PrepareSelectedLocale() => PrepareLocale(((UnityEngine.Localization.Locale)Selection.activeObject).Identifier.Code);

    [MenuItem("Tools/ProjectS/Typography/Prepare Selected Locale", true)]
    static bool CanPrepareSelectedLocale() => Selection.activeObject is UnityEngine.Localization.Locale;

    public static void PrepareLocale(string code)
    {
        var language = ProjectSLanguageCatalog.Load()?.Find(code)
            ?? throw new ArgumentException("Register the language before preparing its approved fonts: " + code);
        var theme = UiTypographyTheme.Current
            ?? throw new FileNotFoundException("Restore the approved typography theme.");
        FontEngine.InitializeFontEngine();
        ProjectSGlobalTypographyAudit.PrepareShaderVariants(theme);
        Prepare(theme.GetProfile(language.Code));
    }

    // Compatibility entry points. The profile data owns all language-specific font choices.
    public static void PrepareInternational(UiTypographyTheme theme)
    {
        FontEngine.InitializeFontEngine();
        ProjectSGlobalTypographyAudit.PrepareShaderVariants(theme);
        foreach (var profile in ReleasedProfiles(theme).Where(p => !p.legacyKoreanPresentation)) Prepare(profile);
    }
    public static void PrepareKorean(UiTypographyTheme theme)
    {
        FontEngine.InitializeFontEngine();
        Prepare(theme.GetProfile("ko"));
    }

    static void Prepare(UiTypographyTheme.LocaleProfile profile)
    {
        string required = Characters(profile.locale);
        foreach (var font in profile.Fonts)
        {
            string missing = MissingCharacters(font, required);
            if (missing.Length == 0) continue;
            if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic)
                throw new InvalidOperationException(font.name + ": ask the user to prepare missing glyphs in this approved static TMP asset.");
            font.TryAddCharacters(missing, out _, profile.useMarkPositioning);
            missing = MissingCharacters(font, required);
            if (missing.Length > 0)
                throw new InvalidOperationException(font.name + ": missing " + missing + ". Ask the user for a compatible font; the asset is not replaced.");
            EditorUtility.SetDirty(font);
            foreach (var atlas in font.atlasTextures)
                if (atlas != null && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
            AssetDatabase.SaveAssetIfDirty(font);
        }
    }

    internal static string MissingCharacters(TMP_FontAsset font, string text)
    {
        var missing = new System.Text.StringBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            int codepoint = char.ConvertToUtf32(text, i);
            if (!font.HasCharacter(codepoint)) missing.Append(char.ConvertFromUtf32(codepoint));
            if (char.IsSurrogatePair(text, i)) i++;
        }
        return missing.ToString();
    }

    internal static string Characters(string locale)
    {
        var characters = new HashSet<int>(Enumerable.Range(32, 95));
        void Include(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            for (int i = 0; i < text.Length; i++)
            {
                int codepoint = char.ConvertToUtf32(text, i);
                if (!char.IsControl(text, i)) characters.Add(codepoint);
                if (char.IsSurrogatePair(text, i)) i++;
            }
        }
        bool includeDecomposed = UiTypographyTheme.Current.GetProfile(locale).useMarkPositioning;
        foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
            foreach (var table in ProjectSLocalizationValidator.GetTablesWithoutRepair(collection))
                if (table != null && table.LocaleIdentifier.Code == locale)
                    foreach (var entry in table.Values)
                    {
                        Include(entry.LocalizedValue);
                        if (includeDecomposed && !string.IsNullOrEmpty(entry.LocalizedValue))
                            Include(entry.LocalizedValue.Normalize(System.Text.NormalizationForm.FormD));
                    }
        // Formatting creates separators/symbols not necessarily present in literal templates.
        var culture = ProjectSLocalization.CultureFor(locale);
        foreach (string format in new[] { "N0", "N1", "N2", "P1", "C2" })
            Include(1234567.89m.ToString(format, culture));
        Include(new DateTime(2026, 11, 7, 13, 45, 59).ToString("g", culture));
        return string.Concat(characters.OrderBy(value => value).Select(char.ConvertFromUtf32));
    }
}
#endif
