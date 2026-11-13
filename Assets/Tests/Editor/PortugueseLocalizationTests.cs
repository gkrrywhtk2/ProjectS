#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEditor.Localization;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Reflection;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.SmartFormat.Extensions;
using UnityEngine.Localization.Tables;

public sealed class PortugueseLocalizationTests
{
    [TestCase(8, false), TestCase(11, false), TestCase(14, true)]
    public void LanguageListAccommodatesGrowthAndScrollsOnlyWhenNeeded(int count, bool scrolling)
    {
        var actual = ProjectSLanguageCatalog.Load();
        var cache = typeof(ProjectSLanguageCatalog).GetField("cached", BindingFlags.Static | BindingFlags.NonPublic);
        var fixture = ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(actual), fixture);
        var data = new SerializedObject(fixture); var rows = data.FindProperty("languages");
        rows.arraySize = count;
        string[] codes = { "en", "ko", "ja", "pt-PT", "pt-BR", "fr", "de", "es-419", "ru", "th", "vi", "it", "nl", "sv" };
        for (int i = 0; i < count; i++)
        {
            var row = rows.GetArrayElementAtIndex(i);
            row.FindPropertyRelative("code").stringValue = codes[i];
            row.FindPropertyRelative("nativeName").stringValue = codes[i];
            row.FindPropertyRelative("pickerLabel").stringValue = codes[i];
            row.FindPropertyRelative("flagResourcePath").stringValue = "CountryFlags/US";
            row.FindPropertyRelative("aliases").arraySize = 0;
            row.FindPropertyRelative("state").enumValueIndex = 1;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        // Synthetic future languages need explicit profiles too: production never
        // silently guesses an unregistered locale's typography.
        var themeCache = typeof(UiTypographyTheme).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
        var actualTheme = UiTypographyTheme.Current;
        var fixtureTheme = ScriptableObject.CreateInstance<UiTypographyTheme>();
        fixtureTheme.localeProfiles = actualTheme.localeProfiles.ToList();
        var english = actualTheme.GetProfile("en");
        foreach (string code in codes.Take(count).Where(code => fixtureTheme.localeProfiles.All(p => p.locale != code)))
            fixtureTheme.localeProfiles.Add(new UiTypographyTheme.LocaleProfile { locale = code,
                fonts = english.fonts, roleFonts = english.roleFonts, styles = english.styles });
        var previousLocale = LocalizationSettings.SelectedLocale;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            cache.SetValue(null, fixture); themeCache.SetValue(null, fixtureTheme);
            LocalizationSettings.SelectedLocale = actual.Find("en").Locale;
            var settings = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<SettingUI>(true))
                .First(s => s.selectedLanguageLabel != null);
            settings.EnsureLanguageRows(); settings.EnsureLanguageRows();
            Assert.That(settings.buttons.Select(b => b.LocaleCode), Is.EquivalentTo(codes.Take(count)));
            Assert.That(settings.buttons.Select(b => b.LocaleCode), Is.Unique);
            var scroll = settings.buttons[0].GetComponentInParent<ScrollRect>(true);
            Assert.That(scroll != null, Is.EqualTo(scrolling));
            if (scroll != null)
            {
                Assert.That(scroll.horizontal, Is.False);
                Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
                Assert.That(scroll.GetComponent<RectMask2D>(), Is.Not.Null);
            }
            else
            {
                var grid = settings.buttons[0].transform.parent.GetComponent<GridLayoutGroup>();
                Assert.That(grid, Is.Not.Null);
                int columns = grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount ? grid.constraintCount
                    : Mathf.Max(1, Mathf.FloorToInt((((RectTransform)grid.transform).rect.width - grid.padding.horizontal + grid.spacing.x) / (grid.cellSize.x + grid.spacing.x)));
                float required = grid.padding.vertical + Mathf.CeilToInt((float)count / columns) * (grid.cellSize.y + grid.spacing.y) - grid.spacing.y;
                Assert.That(required, Is.LessThanOrEqualTo(((RectTransform)grid.transform).rect.height), "Unscrolled language rows must fit the viewport.");
            }
            foreach (var button in settings.buttons) Assert.That(((RectTransform)button.transform).rect.height, Is.GreaterThanOrEqualTo(85));
        }
        finally
        {
            cache.SetValue(null, actual); themeCache.SetValue(null, actualTheme); LocalizationSettings.SelectedLocale = previousLocale;
            EditorSceneManager.ClosePreviewScene(scene); UnityEngine.Object.DestroyImmediate(fixture);
            UnityEngine.Object.DestroyImmediate(fixtureTheme);
        }
    }
    static IEnumerable<TestCaseData> Plurals()
    {
        foreach (var sample in new[] {
            (0m, "other", "one"), (1m, "one", "one"), (2m, "other", "other"),
            (1.0m, "other", "one"), (1.5m, "other", "one"), (.5m, "other", "one"),
            (1000000m, "many", "many"), (1000000.0m, "other", "other"), (-1m, "one", "one") })
        {
            yield return new TestCaseData("pt-PT", sample.Item1, sample.Item2).SetName("PortugalPlural_" + sample.Item1.ToString(CultureInfo.InvariantCulture));
            yield return new TestCaseData("pt-BR", sample.Item1, sample.Item3).SetName("BrazilPlural_" + sample.Item1.ToString(CultureInfo.InvariantCulture));
        }
    }
    [TestCaseSource(nameof(Plurals))]
    public void RegionalPluralsAgreeInBootstrapAndUnityDatabase(string code, decimal number, string expected)
    {
        const string format = "{0:plural:one|many|other}";
        Assert.That(ProjectSLocalization.Format(format, true, code, number), Is.EqualTo(expected));
        var formatter = LocalizationSettings.StringDatabase.SmartFormatter;
        Assert.That(formatter.GetFormatterExtension<PluralLocalizationFormatter>(), Is.TypeOf<ProjectSRegionalPluralFormatter>());
        Assert.That(formatter.Format(ProjectSLocalization.CultureFor(code), format, number), Is.EqualTo(expected));
        Assert.That(ProjectSLocalization.Format("{0:plural(pt-PT):one|many|other}", true, "pt-BR", number),
            Is.EqualTo(formatter.Format(ProjectSLocalization.CultureFor("pt-PT"), format, number)));
    }
    [TestCase("pt-PT"), TestCase("pt-BR")]
    public void RegionalNumericAndDateOutputHasDirectSenGlyphs(string code)
    {
        var culture = ProjectSLocalization.CultureFor(code);
        Assert.That(culture.Name, Is.EqualTo(code));
        foreach (string format in new[] { "N0", "N1", "N2", "P1", "C2" })
        {
            string actual = ProjectSLocalization.Format("{0:" + format + "}", false, code, 1234567.89m);
            Assert.That(actual, Is.EqualTo(1234567.89m.ToString(format, culture)));
            foreach (var font in UiTypographyTheme.Current.GetProfile(code).Fonts)
                Assert.That(ProjectSTypographyFontBuilder.MissingCharacters(font, actual), Is.Empty, font.name + ": " + actual);
        }
        Assert.That(ProjectSLocalization.Format("{0:g}", false, code, new DateTime(2026, 11, 7, 13, 45, 59)),
            Is.EqualTo(new DateTime(2026, 11, 7, 13, 45, 59).ToString("g", culture)));
    }
    [Test]
    public void AllTranslationsHaveExplicitRegionalEntriesAndOriginalSharedIds()
    {
        int count = 0;
        foreach (var collection in LocalizationEditorSettings.GetStringTableCollections())
        {
            var english = (StringTable)collection.GetTable(new LocaleIdentifier("en"));
            foreach (string code in new[] { "pt-PT", "pt-BR" })
            {
                var table = (StringTable)collection.GetTable(new LocaleIdentifier(code));
                Assert.That(table, Is.Not.Null, collection.TableCollectionName + code);
                Assert.That(table.SharedData, Is.SameAs(english.SharedData));
                foreach (var key in collection.SharedData.Entries)
                {
                    var entry = table.GetEntry(key.Id);
                    Assert.That(entry?.LocalizedValue, Is.Not.Null.And.Not.Empty, collection.TableCollectionName + key.Key + code);
                    Assert.That(entry.IsSmart, Is.EqualTo(english.GetEntry(key.Id).IsSmart));
                }
            }
            count += collection.SharedData.Entries.Count;
        }
        // Existing translations must cover the current baseline; later content may add keys.
        Assert.That(count, Is.GreaterThanOrEqualTo(1001));
    }
    [Test]
    public void PortugueseRegionsRemainIndependentAndReuseExistingSenAssets()
    {
        var theme = UiTypographyTheme.Current; var portugal = theme.GetProfile("pt-PT"); var brazil = theme.GetProfile("pt-BR");
        Assert.That(portugal, Is.Not.SameAs(brazil).And.Not.SameAs(theme.GetProfile("en")));
        Assert.That(portugal.styles, Is.Not.SameAs(brazil.styles));
        foreach (UiTextRole role in Enum.GetValues(typeof(UiTextRole)))
        {
            if (role == UiTextRole.Unassigned) continue;
            Assert.That(theme.GetFont(role, "pt-PT"), Is.SameAs(theme.GetFont(role, "en")));
            Assert.That(theme.GetFont(role, "pt-BR"), Is.SameAs(theme.GetFont(role, "en")));
        }
        Assert.That(ProjectSLanguageCatalog.Load().Find("pt").Code, Is.EqualTo("pt-BR"));
        Assert.That(ProjectSLanguageCatalog.Load().Find("pt-PT").Code, Is.EqualTo("pt-PT"));
        Assert.That(ProjectSLanguageCatalog.Load().Find("pt-BR").Code, Is.EqualTo("pt-BR"));
    }
    [TestCase("en", 0, "other"), TestCase("en", 1, "one"), TestCase("en", 2, "other")]
    [TestCase("ko", 0, "other"), TestCase("ja", 0, "other")]
    public void OriginalLanguagesKeepTheirPackagePluralBehaviour(string code, int number, string expected)
    {
        // The package's CJK binary plural convention picks the final branch.
        var package = UnityEngine.Localization.SmartFormat.Smart.CreateDefaultSmartFormat();
        string original = package.Format(ProjectSLocalization.CultureFor(code), "{0:plural:one|other}", number);
        Assert.That(ProjectSLocalization.Format("{0:plural:one|other}", true, code, number), Is.EqualTo(original));
        if (code == "en") Assert.That(original, Is.EqualTo(expected));
    }
}
#endif
