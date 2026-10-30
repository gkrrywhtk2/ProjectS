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
            body = Font("Sen-Medium", Sources + "Sen-Medium.ttf", "en"),
            label = Font("Sen-Bold", Sources + "Sen-Bold.ttf", "en")
        };
        theme.korean = new UiTypographyTheme.FontSet
        {
            title = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/FontDownload/KR/Cafe24Ssurround-v2.asset"),
            body = Font("NotoSansKR-Bold", Sources + "NotoSansKR-Bold.otf", "ko"),
            label = Font("NotoSansKR-Bold", Sources + "NotoSansKR-Bold.otf", "ko")
        };
        theme.japanese = new UiTypographyTheme.FontSet
        {
            title = Font("NotoSansJP-ExtraBold", "Assets/FontDownload/JA/NotoSansJP-ExtraBold.ttf", "ja"),
            body = Font("NotoSansJP-Medium", Sources + "NotoSansJP-Medium.otf", "ja"),
            label = Font("NotoSansJP-Bold", "Assets/FontDownload/JA/NotoSansJP-Bold.ttf", "ja")
        };
        // User names can mix scripts. Use each locale's chosen font for the corresponding role.
        theme.english.body.fallbackFontAssetTable = new List<TMP_FontAsset> { theme.korean.body, theme.japanese.body };
        theme.english.label.fallbackFontAssetTable = new List<TMP_FontAsset> { theme.korean.label, theme.japanese.label };
        theme.english.title.fallbackFontAssetTable = new List<TMP_FontAsset> { theme.korean.title, theme.japanese.title };
        theme.japanese.body.fallbackFontAssetTable = new List<TMP_FontAsset> { theme.korean.body };
        theme.japanese.label.fallbackFontAssetTable = new List<TMP_FontAsset> { theme.korean.label };
        EditorUtility.SetDirty(theme.english.body);
        EditorUtility.SetDirty(theme.english.label);
        EditorUtility.SetDirty(theme.english.title);
        EditorUtility.SetDirty(theme.japanese.body);
        EditorUtility.SetDirty(theme.japanese.label);
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        Debug.Log("[Typography] Shared title, body and label fonts are ready for en/ko/ja.");
    }

    static TMP_FontAsset Font(string name, string sourcePath, string locale)
    {
        string path = Output + "/" + name + " SDF.asset";
        TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        if (existing != null) return existing;
        UnityEngine.Font source = AssetDatabase.LoadAssetAtPath<UnityEngine.Font>(sourcePath);
        if (source == null) throw new FileNotFoundException("Typography source font is missing", sourcePath);
        int atlasSize = locale == "en" ? 1024 : 2048;
        TMP_FontAsset font = TMP_FontAsset.CreateFontAsset(source, 40, 5, GlyphRenderMode.SDFAA,
            atlasSize, atlasSize, AtlasPopulationMode.Dynamic, true);
        font.name = name + " SDF";
        font.atlasTextures[0].name = font.name + " Atlas";
        font.material.name = font.name + " Material";
        font.TryAddCharacters(Characters(locale), out _);
        AssetDatabase.CreateAsset(font, path);
        AssetDatabase.AddObjectToAsset(font.material, font);
        foreach (Texture2D atlas in font.atlasTextures)
            if (atlas != null && !AssetDatabase.Contains(atlas)) AssetDatabase.AddObjectToAsset(atlas, font);
        EditorUtility.SetDirty(font);
        return font;
    }

    static string Characters(string locale)
    {
        HashSet<char> characters = new(Enumerable.Range(32, 95).Select(value => (char)value));
        foreach (string path in Directory.GetFiles("Assets/_Locale/Tables", "*_" + locale + ".asset"))
        {
            string text = Regex.Replace(File.ReadAllText(path), @"\\u([0-9a-fA-F]{4})",
                match => ((char)System.Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
            foreach (char character in text)
                if (!char.IsControl(character) && !char.IsSurrogate(character)) characters.Add(character);
        }
        return new string(characters.OrderBy(value => value).ToArray());
    }
}
#endif
