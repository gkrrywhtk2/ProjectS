#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Localization.Pseudo;
using UnityEngine.Localization.Tables;
using UnityEngine.Rendering;

/// <summary>Uses Unity's font/texture profiler, Localization pseudo locale and TMP CJK rules.</summary>
public static class ProjectSGlobalTypographyAudit
{
    [Serializable] public sealed class Report
    {
        public string unityVersion;
        public bool matchMaterialPresets, missingGlyphWarnings, cjkRulesConnected;
        public long uniqueAtlasEditorBytes;
        public int preservedShaderVariants;
        public List<FontRecord> fonts = new();
        public List<PseudoSample> pseudoSamples = new();
        public List<string> errors = new();
    }
    [Serializable] public sealed class FontRecord
    {
        public string locale, name, guid, source, mode;
        public int characters, atlasCount, sampling, padding;
        public bool multiAtlas, clearOnBuild, sourceDataIncluded;
        public long atlasEditorBytes;
        public string[] fallbackFonts;
    }
    [Serializable] public sealed class PseudoSample { public string key, source, expanded; }

    public const string VariantsPath = "Assets/Resources/UI/Typography/ProjectSFontShaderVariants.shadervariants";
    static IEnumerable<ShaderVariantCollection.ShaderVariant> RequiredVariants(UiTypographyTheme theme)
    {
        var shaders = ProjectSTypographyFontBuilder.ReleasedProfiles(theme).Where(p => p.outlineKeyword)
            .SelectMany(p => p.Fonts).Select(f => f.material.shader).Distinct();
        foreach (var shader in shaders)
            for (int mask = 0; mask < 8; mask++)
            {
                var keys = new List<string>();
                if ((mask & 1) != 0) keys.Add("OUTLINE_ON");
                if ((mask & 2) != 0) keys.Add("UNITY_UI_CLIP_RECT");
                if ((mask & 4) != 0) keys.Add("UNITY_UI_ALPHACLIP");
                yield return new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, keys.ToArray());
            }
    }
    static SerializedObject GraphicsAsset() => new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset").First());
    public static void PrepareShaderVariants(UiTypographyTheme theme)
    {
        var variants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(VariantsPath);
        if (variants == null)
        {
            variants = new ShaderVariantCollection { name = "ProjectS Font Shader Variants" };
            AssetDatabase.CreateAsset(variants, VariantsPath);
        }
        foreach (var variant in RequiredVariants(theme)) variants.Add(variant);
        EditorUtility.SetDirty(variants); AssetDatabase.SaveAssetIfDirty(variants);
        var settings = GraphicsAsset(); var preloaded = settings.FindProperty("m_PreloadedShaders");
        bool found = Enumerable.Range(0, preloaded.arraySize).Any(i => preloaded.GetArrayElementAtIndex(i).objectReferenceValue == variants);
        if (!found)
        {
            int index = preloaded.arraySize; preloaded.arraySize++;
            preloaded.GetArrayElementAtIndex(index).objectReferenceValue = variants;
            settings.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets();
        }
    }
    public static PseudoLocale CreateLayoutPseudoLocale()
    {
        var pseudo = PseudoLocale.CreatePseudoLocale();
        pseudo.Methods.Clear(); pseudo.Methods.Add(new PreserveTags());
        var expander = new Expander(); expander.ExpansionRules.Clear();
        expander.ExpansionRules.Add(new Expander.ExpansionRule(0, int.MaxValue, .3f));
        expander.PaddingCharacters.Clear(); expander.PaddingCharacters.Add('W');
        pseudo.Methods.Add(expander); pseudo.Methods.Add(new Encapsulator());
        return pseudo;
    }

    public static List<string> VerifyPreparedFonts()
    {
        var errors = new List<string>();
        var theme = UiTypographyTheme.Current;
        if (theme == null) { errors.Add("Missing UI typography theme."); return errors; }
        errors.AddRange(theme.GetConfigurationErrors(ProjectSLanguageCatalog.Load()));
        if (errors.Count > 0) return errors;
        foreach (var profile in ProjectSTypographyFontBuilder.ReleasedProfiles(theme))
        {
            string code = profile.locale;
            foreach (var font in profile.Fonts)
            {
                if (font == null) { errors.Add(code + ": missing approved font."); continue; }
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font.sourceFontFile)) as TrueTypeFontImporter;
                if (font.sourceFontFile == null || importer == null || !importer.includeFontData)
                    errors.Add(font.name + ": Dynamic glyph generation needs included source font data.");
                var serialized = new SerializedObject(font);
                if (serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue)
                    errors.Add(font.name + ": build would discard prewarmed glyphs.");
                if (font.atlasPopulationMode == AtlasPopulationMode.Dynamic && !font.isMultiAtlasTexturesEnabled)
                    errors.Add(font.name + ": Dynamic mixed-name fonts require Multi Atlas.");
                if (font.boldStyle != 0 || font.boldSpacing != 0)
                    errors.Add(font.name + ": synthetic bold is enabled.");
                string missing = ProjectSTypographyFontBuilder.MissingCharacters(font, ProjectSTypographyFontBuilder.Characters(code));
                if (missing.Length > 0) errors.Add(font.name + ": unprepared codepoints " + string.Join(",", missing.Select(c => "U+" + ((int)c).ToString("X4"))));
            }
        }
        // TMP also clears dynamic fallback assets during player builds and
        // editor shutdown. Preserve already-prewarmed fallback glyphs, even
        // when the font is not a primary font in a locale profile.
        var roots = ProjectSTypographyFontBuilder.ReleasedProfiles(theme).SelectMany(p => p.Fonts)
            .Concat(TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>());
        if (TMP_Settings.defaultFontAsset != null) roots = roots.Append(TMP_Settings.defaultFontAsset);
        errors.AddRange(PrewarmedFallbackBuildErrors(roots));
        var variants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(VariantsPath);
        if (variants == null || RequiredVariants(theme).Any(v => !variants.Contains(v)))
            errors.Add("TMP mobile outline / mask shader variants are not preserved for the build.");
        else
        {
            var preloaded = GraphicsAsset().FindProperty("m_PreloadedShaders");
            if (!Enumerable.Range(0, preloaded.arraySize).Any(i => preloaded.GetArrayElementAtIndex(i).objectReferenceValue == variants))
                errors.Add("TMP shader variant collection must be in Graphics > Preloaded Shaders.");
        }
        return errors;
    }

    internal static IEnumerable<string> PrewarmedFallbackBuildErrors(IEnumerable<TMP_FontAsset> roots)
    {
        var seen = new HashSet<TMP_FontAsset>();
        var pending = new Queue<TMP_FontAsset>(roots.Where(font => font != null));
        while (pending.Count > 0)
        {
            var font = pending.Dequeue();
            if (font == null || !seen.Add(font)) continue;
            foreach (var fallback in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>())
                if (fallback != null) pending.Enqueue(fallback);
            if (font.atlasPopulationMode != AtlasPopulationMode.Dynamic && font.atlasPopulationMode != AtlasPopulationMode.DynamicOS)
                continue;
            if (font.characterTable == null || font.characterTable.Count == 0)
                continue;
            if (new SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild").boolValue)
                yield return font.name + ": build or editor shutdown would discard prewarmed fallback glyphs.";
        }
    }

    [MenuItem("Tools/ProjectS/Typography/Audit Global Font Readiness")]
    public static void Run()
    {
        var report = new Report { unityVersion = Application.unityVersion,
            matchMaterialPresets = TMP_Settings.matchMaterialPreset,
            missingGlyphWarnings = !TMP_Settings.warningsDisabled,
            cjkRulesConnected = TMP_Settings.leadingCharacters != null && TMP_Settings.followingCharacters != null };
        report.errors = VerifyPreparedFonts();
        report.preservedShaderVariants = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(VariantsPath)?.variantCount ?? 0;
        var textures = new HashSet<Texture2D>();
        var theme = UiTypographyTheme.Current;
        foreach (var profile in ProjectSTypographyFontBuilder.ReleasedProfiles(theme))
        {
            string code = profile.locale;
            foreach (var font in profile.Fonts)
            {
                var atlases = font.atlasTextures.Where(t => t != null).ToArray();
                var row = new FontRecord { locale = code, name = font.name,
                    guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(font)),
                    source = AssetDatabase.GetAssetPath(font.sourceFontFile), mode = font.atlasPopulationMode.ToString(),
                    characters = font.characterTable.Count, atlasCount = atlases.Length,
                    sampling = (int)font.faceInfo.pointSize, padding = font.atlasPadding,
                    multiAtlas = font.isMultiAtlasTexturesEnabled,
                    clearOnBuild = new SerializedObject(font).FindProperty("m_ClearDynamicDataOnBuild").boolValue,
                    sourceDataIncluded = (AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(font.sourceFontFile)) as TrueTypeFontImporter)?.includeFontData ?? false,
                    atlasEditorBytes = atlases.Sum(t => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t)),
                    fallbackFonts = font.fallbackFontAssetTable.Where(f => f != null).Select(f => f.name).ToArray() };
                report.fonts.Add(row);
                foreach (var texture in atlases) textures.Add(texture);
            }
        }
        report.uniqueAtlasEditorBytes = textures.Sum(t => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t));
        var pseudo = PseudoLocale.CreatePseudoLocale();
        // This preview uses literal table entries. Smart templates are validated and
        // rendered with actual arguments by the existing localization validator.

        try
        {
            foreach (string tableName in new[] { "ButtomUI", "Stage", "Rune" })
            {
                var table = AssetDatabase.LoadAssetAtPath<StringTable>("Assets/_Locale/Tables/" + tableName + "_en.asset");
                foreach (var entry in table.Values.Where(e => !string.IsNullOrEmpty(e.LocalizedValue) && !e.LocalizedValue.Contains("{")).Take(10))
                    report.pseudoSamples.Add(new PseudoSample { key = tableName + "/" + entry.Key,
                        source = entry.LocalizedValue, expanded = pseudo.GetPseudoString(entry.LocalizedValue) });
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(pseudo); }
        const string path = "Docs/TypographyReferences/MultilingualImplementation/unity-global-readiness.json";
        Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path, JsonUtility.ToJson(report, true));
        Debug.Log($"[Typography] Native global audit: {report.fonts.Count} fonts; {report.uniqueAtlasEditorBytes} Editor atlas bytes; {report.errors.Count} errors.");
    }
}

/// <summary>Read-only build gate: never silently regenerate or replace a user's font.</summary>
public sealed class ProjectSTypographyBuildPreflight : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report)
    {
        var errors = ProjectSGlobalTypographyAudit.VerifyPreparedFonts();
        if (errors.Count > 0) throw new BuildFailedException("Typography preflight failed. Run Tools/ProjectS/Typography/Create Missing Font Assets:\n" + string.Join("\n", errors));
    }
}
#endif
