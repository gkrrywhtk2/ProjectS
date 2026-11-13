#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class AdditionalLanguageUiTests
{
    [Test]
    public void PreviewFreezeIncludesLoadedFontsOutsideTypographyProfiles()
    {
        var unprofiled = ScriptableObject.CreateInstance<TMP_FontAsset>();
        unprofiled.name = "Unprofiled loaded font";
        unprofiled.atlasPopulationMode = AtlasPopulationMode.Dynamic;
        var modes = ProjectSAdditionalLanguageCapture.FreezeFontPopulation();
        try
        {
            Assert.That(modes.Any(pair => pair.font == unprofiled), Is.True);
            Assert.That(unprofiled.atlasPopulationMode, Is.EqualTo(AtlasPopulationMode.Static));
        }
        finally
        {
            foreach (var (font, mode) in modes) if (font != null) font.atlasPopulationMode = mode;
            Object.DestroyImmediate(unprofiled);
        }
    }

    [Test]
    public void PrewarmedFallbackCannotBeClearedByBuildOrEditorShutdown()
    {
        var source = UnityEditor.AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
            "Assets/Resources/UI/Typography/NotoSansKR-Bold SDF.asset");
        Assert.That(source, Is.Not.Null);
        Assert.That(source.characterTable.Count, Is.GreaterThan(0));
        Assert.That(new UnityEditor.SerializedObject(source).FindProperty("m_ClearDynamicDataOnBuild").boolValue, Is.False);
        // Use a transient font object: cloning a TMP asset shares its atlas
        // and material, which TMP destroys when the clone is disposed.
        var clone = ScriptableObject.CreateInstance<TMP_FontAsset>();
        clone.name = "Prewarmed fallback test";
        var character = source.characterTable[0];
        var glyph = source.glyphTable.First(item => item.index == character.glyphIndex);
        clone.glyphTable.Add(glyph);
        clone.characterTable.Add(new TMP_Character(character.unicode, glyph));
        var atlas = new Texture2D(1, 1, TextureFormat.Alpha8, false);
        var material = new Material(source.material) { mainTexture = atlas };
        clone.atlasTextures = new[] { atlas };
        try
        {
            clone.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            var serialized = new UnityEditor.SerializedObject(clone);
            serialized.FindProperty("m_Material").objectReferenceValue = material;
            serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(ProjectSGlobalTypographyAudit.PrewarmedFallbackBuildErrors(new[] { clone })
                .Any(error => error.Contains(clone.name)), Is.True);
            serialized.Update(); serialized.FindProperty("m_ClearDynamicDataOnBuild").boolValue = false;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(ProjectSGlobalTypographyAudit.PrewarmedFallbackBuildErrors(new[] { clone })
                .Any(error => error.Contains(clone.name)), Is.False);
        }
        finally { Object.DestroyImmediate(clone); }
    }

    [Test]
    public void DevelopmentFontMigrationCannotOverwriteAReleasedProfile()
    {
        var actual = ProjectSLanguageCatalog.Load();
        var fixture = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        UnityEditor.EditorJsonUtility.FromJsonOverwrite(UnityEditor.EditorJsonUtility.ToJson(actual), fixture);
        var serialized = new UnityEditor.SerializedObject(fixture);
        var languages = serialized.FindProperty("languages");
        for (int i = 0; i < languages.arraySize; i++)
        {
            var row = languages.GetArrayElementAtIndex(i);
            if (row.FindPropertyRelative("code").stringValue == "ru") row.FindPropertyRelative("state").enumValueIndex = 1;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        var cache = typeof(ProjectSLanguageCatalog).GetField("cached", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var theme = UiTypographyTheme.Current;
        string before = JsonUtility.ToJson(theme);
        try
        {
            cache.SetValue(null, fixture);
            Assert.Throws<System.InvalidOperationException>(() => ProjectSAdditionalFontSetup.Prepare());
            Assert.That(JsonUtility.ToJson(theme), Is.EqualTo(before));
        }
        finally { cache.SetValue(null, actual); Object.DestroyImmediate(fixture); }
    }

    [TestCase("fr"), TestCase("de"), TestCase("ru"), TestCase("es-419"), TestCase("th"), TestCase("vi"), TestCase("pt-PT"), TestCase("pt-BR")]
    public void NativeNamesRetainTheirReadableTypefaceAcrossInterfaceLanguages(string code)
    {
        var root = new GameObject("Language row", typeof(RectTransform), typeof(Button), typeof(LanguageList_Button));
        var icon = new GameObject("Flag", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        icon.transform.SetParent(root.transform, false);
        try
        {
            var row = root.GetComponent<LanguageList_Button>(); row.countryFlag = icon.GetComponent<Image>();
            var language = ProjectSLanguageCatalog.Load().Find(code);
            Assert.That(language, Is.Not.Null);
            row.ConfigureLanguage(language);
            var text = root.GetComponentsInChildren<TMP_Text>(true).Single();
            var style = text.GetComponent<UiTextStyle>();
            var expected = UiTypographyTheme.Current.GetFont(UiTextRole.Label, code);
            foreach (string current in new[] { "en", "ko", "ja", "pt-BR", "en" })
            {
                style.Apply(current);
                Assert.That(text.font, Is.SameAs(expected), code + " while using " + current);
                Assert.That(text.text, Is.EqualTo(language.PickerLabel));
            }
            if (string.IsNullOrEmpty(language.FlagResourcePath))
                Assert.That(icon.activeSelf, Is.False, "A language without a representative flag must not show a blank flag.");
            else
            {
                Assert.That(icon.activeSelf, Is.True, code);
                Assert.That(row.countryFlag.sprite, Is.Not.Null, code);
                Assert.That(row.countryFlag.sprite, Is.SameAs(Resources.Load<Sprite>(language.FlagResourcePath)), code);
                Assert.That(row.countryFlag.preserveAspect, Is.True, code);
            }
            row.SetSelected(true); row.SetSelected(false);
            Assert.That(text.font, Is.SameAs(expected));
        }
        finally { Object.DestroyImmediate(root); }
    }

    [Test]
    public void NativeLabelCanRejoinLocaleChangesAndSurvivesReactivation()
    {
        var previous = LocalizationSettings.SelectedLocale;
        var root = new GameObject("Native locale listener", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        UiTextStyle style = null;
        // Edit Mode components do not receive the runtime lifecycle automatically.
        void Lifecycle(string method) => typeof(UiTextStyle).GetMethod(method,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(style, null);
        try
        {
            var catalog = ProjectSLanguageCatalog.Load();
            var text = root.GetComponent<TMP_Text>();
            style = UiTextStyle.SetRole(text, UiTextRole.Label);
            Lifecycle("OnEnable");
            style.SetNativeLabelLocale("th");
            LocalizationSettings.SelectedLocale = catalog.Find("ja").Locale;
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, "th")));

            style.SetNativeLabelLocale(null);
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, "ja")));
            LocalizationSettings.SelectedLocale = catalog.Find("en").Locale;
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, "en")));

            Lifecycle("OnDisable"); root.SetActive(false);
            LocalizationSettings.SelectedLocale = catalog.Find("ko").Locale;
            root.SetActive(true); Lifecycle("OnEnable");
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, "ko")));
            LocalizationSettings.SelectedLocale = catalog.Find("ja").Locale;
            Assert.That(text.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Label, "ja")));
        }
        finally
        {
            if (style != null) Lifecycle("OnDisable");
            Object.DestroyImmediate(root);
            LocalizationSettings.SelectedLocale = previous;
        }
    }

    [TestCase("th"), TestCase("vi"), TestCase("ru")]
    public void MarkFeaturesRestoreAfterLanguageSwitchAndClone(string code)
    {
        var root = new GameObject("Combining marks", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        GameObject clone = null;
        try
        {
            var text = root.GetComponent<TMP_Text>();
            var style = UiTextStyle.SetRole(text, UiTextRole.Body);
            style.Apply("ko");
            var baseline = text.fontFeatures.ToArray();
            style.Apply(code);
            Assert.That(text.fontFeatures, Has.Member(UnityEngine.TextCore.OTL_FeatureTag.mark));
            Assert.That(text.fontFeatures, Has.Member(UnityEngine.TextCore.OTL_FeatureTag.mkmk));
            clone = Object.Instantiate(root);
            var cloneStyle = clone.GetComponent<UiTextStyle>();
            cloneStyle.Apply("ko");
            Assert.That(clone.GetComponent<TMP_Text>().fontFeatures, Is.EqualTo(baseline));
            style.Apply("ko");
            Assert.That(text.fontFeatures, Is.EqualTo(baseline));
            style.Apply(code); style.Apply("en"); style.Apply("ko");
            Assert.That(text.fontFeatures, Is.EqualTo(baseline));
        }
        finally { if (clone != null) Object.DestroyImmediate(clone); Object.DestroyImmediate(root); }
    }

    [Test]
    public void CalibratedDividerRestoresLinesOnLocaleRoundTripAndClone()
    {
        var root = new GameObject("Divider", typeof(RectTransform));
        GameObject clone = null;
        try
        {
            ((RectTransform)root.transform).sizeDelta = new Vector2(700, 100);
            RectTransform Line(string name, float x)
            {
                var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                result.SetParent(root.transform, false); result.sizeDelta = new Vector2(163, 18);
                result.anchoredPosition = new Vector2(x, 0); return result;
            }
            var left = Line("Left", 94); var right = Line("Right", -92);
            var text = new GameObject("Title", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI))
                .GetComponent<TMP_Text>();
            text.transform.SetParent(root.transform, false); text.rectTransform.sizeDelta = new Vector2(316, 100);
            var style = UiTextStyle.SetRole(text, UiTextRole.Title);
            style.ConfigureDivider(left, right);
            var calibration = style.EditLocale("vi"); calibration.size = new Vector2(510, 0); calibration.dividerTextWidth = 510;
            style.Apply("vi");
            Assert.That(left.sizeDelta.x, Is.EqualTo(66).Within(.01f));
            Assert.That(right.sizeDelta.x, Is.EqualTo(66).Within(.01f));
            Assert.That(left.anchoredPosition.x, Is.EqualTo(45.5f).Within(.01f));
            clone = Object.Instantiate(root);
            var cloneStyle = clone.transform.Find("Title").GetComponent<UiTextStyle>();
            cloneStyle.Apply("en");
            Assert.That(((RectTransform)clone.transform.Find("Left")).sizeDelta.x, Is.EqualTo(163).Within(.01f));
            style.Apply("en");
            Assert.That(left.sizeDelta.x, Is.EqualTo(163).Within(.01f));
            Assert.That(right.anchoredPosition.x, Is.EqualTo(-92).Within(.01f));
            style.Apply("vi");
            Assert.That(left.sizeDelta.x, Is.EqualTo(66).Within(.01f));
        }
        finally { if (clone != null) Object.DestroyImmediate(clone); Object.DestroyImmediate(root); }
    }

    [Test]
    public void LocaleTextInsetDoesNotAccumulateOrLeakAcrossSwitchesAndClone()
    {
        var root = new GameObject("Localized inset", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        GameObject clone = null;
        try
        {
            var text = root.GetComponent<TMP_Text>(); text.margin = new Vector4(3, 0, 0, 0);
            var style = UiTextStyle.SetRole(text, UiTextRole.SectionTitle);
            style.Apply("th"); float thaiBase = text.margin.x;
            style.Apply("en"); float englishBase = text.margin.x;
            style.Apply("ko"); float koreanBase = text.margin.x;
            style.EditLocale("th").leftTextPadding = 10;
            style.Apply("th"); style.Apply("th");
            Assert.That(text.margin.x, Is.EqualTo(thaiBase + 10).Within(.01f));
            clone = Object.Instantiate(root);
            clone.GetComponent<UiTextStyle>().Apply("en");
            Assert.That(clone.GetComponent<TMP_Text>().margin.x, Is.EqualTo(englishBase).Within(.01f));
            style.Apply("ko");
            Assert.That(text.margin.x, Is.EqualTo(koreanBase).Within(.01f));
            style.Apply("th");
            Assert.That(text.margin.x, Is.EqualTo(thaiBase + 10).Within(.01f));
        }
        finally { if (clone != null) Object.DestroyImmediate(clone); Object.DestroyImmediate(root); }
    }

    [TestCase("th"), TestCase("vi")]
    public void PreparedFontsContainCombiningMarkPositionRecords(string code)
    {
        var font = UiTypographyTheme.Current.GetFont(UiTextRole.Body, code);
        Assert.That(font.fontFeatureTable.MarkToBaseAdjustmentRecords, Is.Not.Empty);
        Assert.That(font.fontFeatureTable.MarkToMarkAdjustmentRecords, Is.Not.Empty);
        Assert.That(font.boldStyle, Is.Zero);
        Assert.That(font.boldSpacing, Is.Zero);
    }

    [TestCase("th", 0x0E01, 0x0E48), TestCase("vi", 0x0061, 0x0301)]
    public void PreparedMarksHaveAnchorsForActualBaseGlyphs(string code, int baseValue, int markValue)
    {
        var font = UiTypographyTheme.Current.GetFont(UiTextRole.Body, code);
        uint baseCodepoint = (uint)baseValue, markCodepoint = (uint)markValue;
        Assert.That(font.characterLookupTable.ContainsKey(baseCodepoint), Is.True, "base glyph");
        Assert.That(font.characterLookupTable.ContainsKey(markCodepoint), Is.True, "combining mark");
        uint baseGlyph = font.characterLookupTable[baseCodepoint].glyphIndex;
        uint markGlyph = font.characterLookupTable[markCodepoint].glyphIndex;
        Assert.That(font.fontFeatureTable.MarkToBaseAdjustmentRecords.Any(record =>
            record.baseGlyphID == baseGlyph && record.markGlyphID == markGlyph), Is.True, code + " mark-to-base anchor");
    }

    [Test]
    public void LanguageProfilesReuseMaterialsAndReportEditorAtlasFootprint()
    {
        var original = UiTypographyTheme.Current;
        var theme = ScriptableObject.CreateInstance<UiTypographyTheme>();
        theme.localeProfiles = original.localeProfiles.ToList();
        try
        {
            var profiles = theme.localeProfiles.Where(p => p != null).ToArray();
            var roles = System.Enum.GetValues(typeof(UiTextRole)).Cast<UiTextRole>()
                .Where(role => role != UiTextRole.Unassigned).ToArray();
            var materialCount = 0;
            foreach (var profile in profiles)
            foreach (var role in roles)
            {
                var font = theme.GetFont(role, profile.locale);
                var first = theme.GetMaterial(font, role, profile.locale);
                Assert.That(first, Is.Not.Null, profile.locale + "/" + role);
                Assert.That(theme.GetMaterial(font, role, profile.locale), Is.SameAs(first));
                materialCount++;
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int repeat = 0; repeat < 100; repeat++)
                foreach (var profile in profiles)
                    foreach (var role in roles)
                        theme.GetMaterial(theme.GetFont(role, profile.locale), role, profile.locale);
            watch.Stop();
            var released = ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released)
                .Select(l => l.Code).ToHashSet();
            long AtlasBytes(System.Collections.Generic.IEnumerable<UiTypographyTheme.LocaleProfile> source) => source
                .SelectMany(p => p.Fonts).Where(f => f != null).Distinct()
                .SelectMany(f => f.atlasTextures).Where(t => t != null).Distinct()
                .Sum(t => UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t));
            string report = "{\n" +
                "  \"environment\": \"Unity Editor isolated cache lookup; not player frame timing\",\n" +
                "  \"profiles\": " + profiles.Length + ",\n" +
                "  \"distinctProfileRolePairs\": " + materialCount + ",\n" +
                "  \"cacheHitCalls\": " + (100 * materialCount) + ",\n" +
                "  \"cacheHitMilliseconds\": " + watch.Elapsed.TotalMilliseconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ",\n" +
                "  \"releasedAtlasEditorBytes\": " + AtlasBytes(profiles.Where(p => released.Contains(p.locale))) + ",\n" +
                "  \"allAtlasEditorBytes\": " + AtlasBytes(profiles) + "\n}";
            System.IO.Directory.CreateDirectory("Logs/AdditionalLanguages");
            System.IO.File.WriteAllText("Logs/AdditionalLanguages/editor-memory-cache.json", report);
        }
        finally { Object.DestroyImmediate(theme); }
    }

}
#endif
