#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Creates the shared, prewarmed TMP assets from the licensed source fonts.</summary>
public static class ProjectSTypographyFontBuilder
{
    const string Output = "Assets/Resources/UI/Typography";
    const string Sources = "Assets/FontDownload/Typography/";

    [MenuItem("Tools/ProjectS/Typography/Create Missing Font Assets")]
    public static void Build()
    {
        Directory.CreateDirectory(Output);
        AssetDatabase.Refresh();
        string themePath = "Assets/Resources/UI/UiTypographyTheme.asset";
        UiTypographyTheme theme = AssetDatabase.LoadAssetAtPath<UiTypographyTheme>(themePath);
        if (theme == null)
        {
            theme = ScriptableObject.CreateInstance<UiTypographyTheme>();
            AssetDatabase.CreateAsset(theme, themePath);
        }
        theme.english = new UiTypographyTheme.FontSet
        {
            title = Font("Sen-ExtraBold", Sources + "Sen-ExtraBold.ttf", "en"),
            body = Font("Sen-Bold", Sources + "Sen-Bold.ttf", "en"),
            label = Font("Sen-Bold", Sources + "Sen-Bold.ttf", "en"),
            caption = Font("Sen-Medium", Sources + "Sen-Medium.ttf", "en")
        };
        theme.korean = new UiTypographyTheme.FontSet
        {
            title = Korean("Bold"), body = Korean("Bold"), label = Korean("Bold"), caption = Korean("Medium")
        };
        theme.japanese = new UiTypographyTheme.FontSet
        {
            title = Font("NotoSansJP-ExtraBold", "Assets/FontDownload/JA/NotoSansJP-ExtraBold.ttf", "ja"),
            body = Font("NotoSansJP-Bold", "Assets/FontDownload/JA/NotoSansJP-Bold.ttf", "ja"),
            label = Font("NotoSansJP-Bold", "Assets/FontDownload/JA/NotoSansJP-Bold.ttf", "ja"),
            caption = Font("NotoSansJP-Medium", Sources + "NotoSansJP-Medium.otf", "ja")
        };
        PrepareKorean(theme);
        PrepareInternational(theme);
        EditorUtility.SetDirty(theme.english.body);
        EditorUtility.SetDirty(theme.english.label);
        EditorUtility.SetDirty(theme.english.title);
        EditorUtility.SetDirty(theme.japanese.body);
        EditorUtility.SetDirty(theme.japanese.label);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        Debug.Log("[Typography] Shared title, body and label fonts are ready for en/ko/ja.");
    }

    static TMP_FontAsset Korean(string style)
    {
        string path = $"Assets/TextMesh Pro/Fonts/GmarketSansTTF{style} SDF.asset";
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path)
            ?? throw new FileNotFoundException("Use the validated, user-created Korean TMP asset.", path);
    }

    public static void PrepareInternational(UiTypographyTheme theme)
    {
        FontEngine.InitializeFontEngine();
        ProjectSGlobalTypographyAudit.PrepareShaderVariants(theme);
        foreach (string locale in new[] { "en", "ja" })
        {
            var set = locale == "en" ? theme.english : theme.japanese;
            foreach (var font in new[] { set.title, set.body, set.label, set.caption }.Distinct())
            {
                if (font == null) throw new FileNotFoundException("A validated locale font asset is required: " + locale);
                // Keep fixed UI glyphs in the shipped atlas; Dynamic remains available
                // for user names. Global TMP defaults otherwise clear them on build/exit.
                var settings = new SerializedObject(font);
                settings.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
                settings.ApplyModifiedPropertiesWithoutUndo();
                font.normalStyle = font.boldStyle = font.boldSpacing = 0;
                font.material.SetFloat(ShaderUtilities.ID_WeightNormal, 0);
                font.material.SetFloat(ShaderUtilities.ID_WeightBold, 0);
                var weights = font.fontWeightTable;
                weights[7].regularTypeface = font == set.title ? set.title : set.label;
                weights[8].regularTypeface = set.title;
                // The approved Korean fonts already fall back to JP. Use a terminal KR face
                // here so mixed names work without creating a JP -> KR -> JP cycle.
                var koreanFallback = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Output
                    + (font == set.caption ? "/NotoSansKR-Medium SDF.asset" : "/NotoSansKR-Bold SDF.asset"));
                if (koreanFallback == null) throw new FileNotFoundException("Restore the existing KR fallback asset; do not generate a replacement with a new GUID.");
                var fallbacks = new List<TMP_FontAsset> { koreanFallback };
                if (locale == "en") fallbacks.Insert(0, font == set.caption ? theme.japanese.caption : theme.japanese.label);
                font.fallbackFontAssetTable = fallbacks.Where(f => f != null && f != font).Distinct().ToList();
                string required = Characters(locale);
                string additions = new string(required.Where(c => !font.HasCharacter(c, false, false)).ToArray());
                // TMP reports the entire input as missing when every glyph is already present.
                // Add only new characters, then verify the actual lookup without fallback.
                if (additions.Length > 0) font.TryAddCharacters(additions, out _);
                string missing = new string(required.Where(c => !font.HasCharacter(c, false, false)).ToArray());
                if (!string.IsNullOrEmpty(missing))
                    throw new System.InvalidOperationException($"{font.name} is missing translation characters: {missing}");
                EditorUtility.SetDirty(font);
                foreach (var atlas in font.atlasTextures)
                    if (atlas != null && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
                AssetDatabase.SaveAssetIfDirty(font);
            }
        }
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssetIfDirty(theme);
    }

    public static void PrepareKorean(UiTypographyTheme theme)
    {
        theme.korean = new UiTypographyTheme.FontSet {
            title = Korean("Bold"), body = Korean("Bold"), label = Korean("Bold"), caption = Korean("Medium") };
        foreach (TMP_FontAsset font in new[] { theme.korean.body, theme.korean.caption })
        {
            bool medium = font == theme.korean.caption;
            font.fallbackFontAssetTable = new List<TMP_FontAsset> {
                medium ? (theme.japanese.caption != null ? theme.japanese.caption : theme.japanese.body) : theme.japanese.label,
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(Output + (medium ? "/NotoSansKR-Medium SDF.asset" : "/NotoSansKR-Bold SDF.asset"))
            }.Where(f => f != null && f != font).ToList();
            string required = Characters("ko");
            string additions = new string(required.Where(c => !font.HasCharacter(c, false, false)).ToArray());
            if (additions.Length > 0) font.TryAddCharacters(additions, out _);
            string missing = new string(required.Where(c => !font.HasCharacter(c, false, false)).ToArray());
            if (missing.Length > 0) throw new System.InvalidOperationException(font.name + " is missing Korean UI characters: " + missing);
            EditorUtility.SetDirty(font);
            foreach (Texture2D atlas in font.atlasTextures)
                if (atlas != null && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
            AssetDatabase.SaveAssetIfDirty(font);
        }
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssetIfDirty(theme);
    }

    static TMP_FontAsset Font(string name, string sourcePath, string locale)
    {
        string path = Output + "/" + name + " SDF.asset";
        return AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path)
            ?? throw new FileNotFoundException("Ask the user to prepare/restore the TMP asset from " + sourcePath + "; keep its approved GUID.", path);
    }

    internal static string Characters(string locale)
    {
        HashSet<char> characters = new(Enumerable.Range(32, 95).Select(value => (char)value));
        foreach (string path in Directory.GetFiles("Assets/_Locale/Tables", "*_" + locale + ".asset"))
        {
            string text = Regex.Replace(File.ReadAllText(path), @"\\u([0-9a-fA-F]{4})",
                match => ((char)System.Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
            foreach (char character in text)
                if (!char.IsControl(character) && !char.IsSurrogate(character)) characters.Add(character);
        }
        // Stage-entry tips are authored in this catalog rather than String Tables.
        var stageTips = AssetDatabase.LoadAssetAtPath<StageEntryLoadingStyle>("Assets/Resources/UI/StageEntryLoadingStyle.asset");
        if (stageTips != null && stageTips.tips != null)
            foreach (var tip in stageTips.tips)
                if (tip != null)
                    foreach (char character in tip.GetText(locale))
                        if (!char.IsControl(character) && !char.IsSurrogate(character)) characters.Add(character);
        return new string(characters.OrderBy(value => value).ToArray());
    }
}
#endif
