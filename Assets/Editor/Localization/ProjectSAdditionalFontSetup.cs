using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Explicit development-only migration for new scripts; never changes released font profiles.</summary>
public static class ProjectSAdditionalFontSetup
{
    const string Directory = "Assets/Resources/UI/Typography/";
    static readonly string[] Weights = { "Medium", "Bold", "ExtraBold" };
    [MenuItem("Tools/ProjectS/Typography/Prepare Additional Script Fonts")]
    public static void Prepare()
    {
        var catalog = ProjectSLanguageCatalog.Load(); var theme = UiTypographyTheme.Current;
        foreach (var code in new[] { "ru", "vi", "th" })
            if (catalog.Find(code)?.State != ProjectSLanguageState.Development)
                throw new InvalidOperationException("The migration is limited to development profiles: " + code);
        var latin = Weights.Select(w => GetOrCreate("NotoSans-Latin", "Assets/FontDownload/International/NotoSans-" + w + ".ttf", w)).ToArray();
        var thai = Weights.Select(w => AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Directory + "NotoSansThai-" + w + " SDF.asset")
            ?? throw new InvalidOperationException("Missing Thai font " + w)).ToArray();
        var japanese = new[] { theme.GetFont(UiTextRole.Caption, "ja"), theme.GetFont(UiTextRole.Body, "ja"), theme.GetFont(UiTextRole.Title, "ja") };
        ConfigureFamily(latin, japanese); ConfigureFamily(thai, japanese);
        foreach (var code in new[] { "ru", "vi", "th" })
        {
            var profile = theme.GetProfile(code);
            var family = code == "th" ? thai : latin;
            var previous = code == "th" ? thai : japanese;
            if (profile.fonts.title != previous[2] && profile.fonts.title != family[2])
                throw new InvalidOperationException("Unexpected existing development profile; preserve its font: " + code);
            profile.fonts.title = family[2]; profile.fonts.body = family[1];
            profile.fonts.label = family[1]; profile.fonts.caption = family[0];
            foreach (var binding in profile.roleFonts) if (binding != null) binding.font = family[2];
            profile.useMarkPositioning = true;
        }
        EditorUtility.SetDirty(theme); AssetDatabase.SaveAssetIfDirty(theme);
        // A font may already contain base glyphs before its combining marks arrive.
        // Ask TMP's importer for the source positioning records, then keep only
        // pairs for prepared glyphs below.
        var importFeatures = typeof(TMP_FontAsset).GetMethod("ImportFontFeatures", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("This Unity TMP version has no font feature importer.");
        foreach (var font in latin.Concat(thai))
        {
            if (font.fontFeatureTable.MarkToBaseAdjustmentRecords.Count == 0)
                importFeatures.Invoke(font, null);
            EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font);
        }
        var failures = new List<string>();
        foreach (string code in new[] { "fr", "de", "ru", "es-419", "th", "vi" })
        {
            try { ProjectSTypographyFontBuilder.PrepareLocale(code); }
            catch (Exception error) { failures.Add(code + ": " + error); }
        }
        foreach (var font in latin.Concat(thai)) TrimFeaturesToPreparedGlyphs(font);
        System.IO.Directory.CreateDirectory("Logs/AdditionalLanguages");
        System.IO.File.WriteAllLines("Logs/AdditionalLanguages/font-prepare-errors.txt", failures);
        if (failures.Count > 0) throw new InvalidOperationException("Some development fonts are not ready; see Logs/AdditionalLanguages/font-prepare-errors.txt");
    }

    static void TrimFeaturesToPreparedGlyphs(TMP_FontAsset font)
    {
        // The TMP feature importer reads the source's whole OpenType table.
        // Keep only records whose glyphs are actually in this atlas; subsequent
        // dynamic additions prepare their own records through Font Builder/TMP.
        var present = font.glyphTable.Select(g => g.index).ToHashSet();
        var features = font.fontFeatureTable;
        features.MarkToBaseAdjustmentRecords.RemoveAll(r => !present.Contains(r.baseGlyphID) || !present.Contains(r.markGlyphID));
        features.MarkToMarkAdjustmentRecords.RemoveAll(r => !present.Contains(r.baseMarkGlyphID) || !present.Contains(r.combiningMarkGlyphID));
        features.glyphPairAdjustmentRecords.RemoveAll(r => !present.Contains(r.firstAdjustmentRecord.glyphIndex) || !present.Contains(r.secondAdjustmentRecord.glyphIndex));
        features.ligatureRecords.RemoveAll(r => !present.Contains(r.ligatureGlyphID) || r.componentGlyphIDs == null || r.componentGlyphIDs.Any(id => !present.Contains(id)));
        font.ReadFontAssetDefinition();
        EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font);
    }

    [MenuItem("Tools/ProjectS/Typography/Diagnose Additional Language Characters")]
    public static void DiagnoseCharacters()
    {
        var lines = new List<string>();
        foreach (string region in new[] { "fr-FR", "fr-CA", "de-DE", "ru-RU", "es-MX", "th-TH", "vi-VN" })
        {
            var c = System.Globalization.CultureInfo.GetCultureInfo(region);
            lines.Add("specific=" + region + " percent=" + c.NumberFormat.PercentSymbol + " percentFormat=" + 1234567.89m.ToString("P1", c));
        }
        foreach (string code in new[] { "en", "ko", "ja", "pt-PT", "pt-BR", "fr", "de", "ru", "es-419", "th", "vi" })
        {
            var culture = ProjectSLocalization.CultureFor(code);
            var required = ProjectSTypographyFontBuilder.Characters(code);
            lines.Add(code + " culture=" + culture.Name + " percent=" + culture.NumberFormat.PercentSymbol +
                " percentFormat=" + 1234567.89m.ToString("P1", culture));
            foreach (var font in UiTypographyTheme.Current.GetProfile(code).Fonts)
                lines.Add("  " + font.name + " missing=" + string.Join(",", ProjectSTypographyFontBuilder.MissingCharacters(font, required).Select(c => "U+" + ((int)c).ToString("X4"))));
        }
        System.IO.Directory.CreateDirectory("Logs/AdditionalLanguages");
        System.IO.File.WriteAllLines("Logs/AdditionalLanguages/font-character-diagnostics.txt", lines);
    }

    static TMP_FontAsset GetOrCreate(string family, string sourcePath, string weight)
    {
        string path = Directory + family + "-" + weight + " SDF.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;
        var source = AssetDatabase.LoadAssetAtPath<Font>(sourcePath)
            ?? throw new InvalidOperationException("Missing source font: " + sourcePath);
        var asset = TMP_FontAsset.CreateFontAsset(source, 40, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true)
            ?? throw new InvalidOperationException("Cannot create TMP font from " + sourcePath);
        asset.name = family + "-" + weight + " SDF";
        asset.boldStyle = 0; asset.boldSpacing = 0;
        var serialized = new SerializedObject(asset);
        serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.AddObjectToAsset(asset.material, asset); AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
        EditorUtility.SetDirty(asset); AssetDatabase.SaveAssetIfDirty(asset);
        return asset;
    }

    static void ConfigureFamily(TMP_FontAsset[] family, TMP_FontAsset[] fallbacks)
    {
        for (int i = 0; i < family.Length; i++)
        {
            var font = family[i];
            if (font.fontWeightTable == null || font.fontWeightTable.Length < 9) throw new InvalidOperationException("Unexpected TMP weight table: " + font.name);
            foreach (var pair in new[] { (index: 5, value: family[0]), (index: 7, value: family[1]), (index: 8, value: family[2]) })
            {
                var current = font.fontWeightTable[pair.index];
                if (current.regularTypeface != null && current.regularTypeface != pair.value)
                    throw new InvalidOperationException("Do not overwrite an existing weight: " + font.name);
                current.regularTypeface = pair.value; font.fontWeightTable[pair.index] = current;
            }
            font.boldStyle = 0; font.boldSpacing = 0;
            font.fallbackFontAssetTable ??= new List<TMP_FontAsset>();
            if (font.fallbackFontAssetTable.Count == 0) font.fallbackFontAssetTable.Add(fallbacks[i]);
            else if (font.fallbackFontAssetTable[0] != fallbacks[i])
                throw new InvalidOperationException("Do not overwrite an existing fallback: " + font.name);
            EditorUtility.SetDirty(font); AssetDatabase.SaveAssetIfDirty(font);
        }
    }
}
