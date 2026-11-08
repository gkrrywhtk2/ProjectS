#if UNITY_INCLUDE_TESTS
using System;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using Object = UnityEngine.Object;

public sealed class LocalizationGeneralizationTests
{
    [Test]
    public void EditingANewLanguageNeverEditsEnglishOrAnotherLanguage()
    {
        var owner = new GameObject("Independent locale calibration", typeof(RectTransform), typeof(TextMeshProUGUI));
        try
        {
            var style = UiTextStyle.SetRole(owner.GetComponent<TMP_Text>(), UiTextRole.Label);
            var english = style.EditLocale("en"); english.pointSize = 34;
            var french = style.EditLocale("fr"); french.pointSize = 37;
            var german = style.EditLocale("de"); german.pointSize = 39;
            Assert.That(french, Is.Not.SameAs(english));
            Assert.That(german, Is.Not.SameAs(french));
            Assert.That(style.EditLocale("fr").pointSize, Is.EqualTo(37));
            Assert.That(english.pointSize, Is.EqualTo(34));
            Assert.That(style.EditLocale("en-US"), Is.SameAs(english));
        }
        finally { Object.DestroyImmediate(owner); }
    }

    [Test]
    public void EightProfileIdentitiesAndMaterialsAreSelectedFromData()
    {
        var theme = ScriptableObject.CreateInstance<UiTypographyTheme>();
        try
        {
            string[] codes = { "fr", "de", "es", "it", "pt-BR", "vi", "id", "pl" };
            for (int i = 0; i < codes.Length; i++)
                theme.localeProfiles.Add(new UiTypographyTheme.LocaleProfile {
                    locale = codes[i], fonts = UiTypographyTheme.Current.english,
                    styles = new[] { new UiTypographyTheme.RoleStyle(UiTextRole.Numeric, 40 + i, 32, 60, .1f + i * .01f) }
                });
            var materials = codes.Select(code => theme.GetMaterial(theme.GetFont(UiTextRole.Numeric, code),
                UiTextRole.Numeric, code)).ToArray();
            Assert.That(materials.Distinct().Count(), Is.EqualTo(8));
            for (int i = 0; i < codes.Length; i++)
            {
                Assert.That(theme.GetStyle(UiTextRole.Numeric, codes[i]).size, Is.EqualTo(40 + i));
                Assert.That(theme.GetMaterial(theme.GetFont(UiTextRole.Numeric, codes[i]),
                    UiTextRole.Numeric, codes[i]), Is.SameAs(materials[i]));
            }
            Assert.Throws<InvalidOperationException>(() => theme.GetProfile("unregistered"));
        }
        finally { Object.DestroyImmediate(theme); }
    }

    [Test]
    public void MissingReleasedProfileCannotSilentlyUseEnglish()
    {
        var theme = ScriptableObject.CreateInstance<UiTypographyTheme>();
        try
        {
            theme.localeProfiles = UiTypographyTheme.Current.localeProfiles.Where(p => p.locale != "ja").ToList();
            Assert.That(theme.GetConfigurationErrors(ProjectSLanguageCatalog.Load()),
                Has.Some.Contains("Released language has no approved typography profile: ja"));
            Assert.Throws<InvalidOperationException>(() => theme.GetProfile("ja"));
        }
        finally { Object.DestroyImmediate(theme); }
    }

    [Test]
    public void AnUnsupportedStartupLocaleUsesTheDisplayFallbackBeforeFontsAreApplied()
    {
        Locale previous = LocalizationSettings.SelectedLocale;
        var future = Locale.CreateLocale("fr");
        GameObject owner = null;
        try
        {
            LocalizationSettings.SelectedLocale = future;
            string fallback = ProjectSLanguageCatalog.Load().DefaultLanguageCode;
            Assert.That(ProjectSLocalization.SelectedCode, Is.EqualTo(fallback));
            owner = new GameObject("Startup fallback", typeof(RectTransform), typeof(TextMeshProUGUI));
            UiTextStyle.SetRole(owner.GetComponent<TMP_Text>(), UiTextRole.Numeric);
            Assert.That(owner.GetComponent<TMP_Text>().font,
                Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, fallback)));
            var generated = (TMP_Text)typeof(PlayerContentGate).GetMethod("Text",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null,
                new object[] { owner.transform, "Generated label", "Loading", 38f, TextAlignmentOptions.Center, UiTextRole.Body });
            Assert.That(generated.font,
                Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, fallback)));
        }
        finally
        {
            if (owner != null) Object.DestroyImmediate(owner);
            LocalizationSettings.SelectedLocale = previous;
            Object.DestroyImmediate(future);
        }
    }

    [Test]
    public void GeneratedBootstrapAndServerDataMatchTheirAuthoritativeInputs()
    {
        Assert.That(ProjectSLocalizationContentBuilder.GetGeneratedDataErrors(ProjectSLanguageCatalog.Load()), Is.Empty);
        Assert.That(ProjectSLocalizationContentBuilder.CreateSnapshot(ProjectSLanguageCatalog.Load()).entries
            .Any(e => e.table == "Tutorial" && e.key == "wave.1"), Is.True);
    }

    [TestCase("ko"), TestCase("en"), TestCase("ja")]
    public void FontInventoryIncludesTutorialAndMigratedTips(string code)
    {
        string characters = ProjectSTypographyFontBuilder.Characters(code);
        foreach (var entry in ProjectSLocalizationContentBuilder.CreateSnapshot(ProjectSLanguageCatalog.Load()).entries
            .Where(e => e.table == "Tutorial" || e.key.StartsWith("stage.tip.", StringComparison.Ordinal)))
            foreach (char character in entry.values.Single(v => v.locale == code).text)
                if (!char.IsControl(character)) Assert.That(characters.IndexOf(character.ToString(), StringComparison.Ordinal),
                    Is.GreaterThanOrEqualTo(0), entry.key);
    }

    [Test]
    public void FormattingUsesTheGameLocaleRatherThanTheOperatingSystemCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.That(ProjectSLocalization.Format("{0:N1}", false, "en-US", 1234.5), Is.EqualTo("1,234.5"));
            Assert.That(ProjectSLocalization.Format("{0:N1}", false, "fr-FR", 1234.5),
                Is.EqualTo(1234.5.ToString("N1", CultureInfo.GetCultureInfo("fr-FR"))));
            Assert.That(ProjectSLocalization.Format("{0:plural:one apple|{} apples}", true, "en", 2),
                Is.EqualTo("2 apples"));
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [TestCase("ko", "플레이어 Lv.7에 해금", "시즌 종료")]
    [TestCase("en", "Unlock at player Lv.7", "SEASON ENDED")]
    [TestCase("ja", "プレイヤーLv.7で解放", "シーズン終了")]
    public void MigratedCopyPreservesEachExistingLanguage(string code, string unlock, string ended)
    {
        Locale previous = LocalizationSettings.SelectedLocale;
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
            Assert.That(SkillUnlockText.Locked(7), Is.EqualTo(unlock));
            Assert.That(BossSeasonCountdown.Format("2026-01-01T00:00:00Z",
                DateTimeOffset.Parse("2026-01-02T00:00:00Z"), code), Is.EqualTo(ended));
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }

    [Test]
    public void JsonUtilityReadsNewLanguageEntriesAndLegacyFieldsInBothResponses()
    {
        const string json = "{\"ko\":\"이전\",\"en\":\"Legacy\",\"ja\":\"既存\",\"entries\":[{\"locale\":\"fr\",\"text\":\"Nouveau\"}]}";
        var mail = JsonUtility.FromJson<RemoteLocalizedMailText>(json);
        var service = JsonUtility.FromJson<RemoteServiceControlMessage>(json);
        foreach (var text in new RemoteLocalizedText[] { mail, service })
        {
            Assert.That(text.Get("fr"), Is.EqualTo("Nouveau"));
            Assert.That(text.Get("ko"), Is.EqualTo("이전"));
            Assert.That(text.Get("en"), Is.EqualTo("Legacy"));
            Assert.That(text.Get("ja"), Is.EqualTo("既存"));
            Assert.That(JsonUtility.FromJson<RemoteLocalizedMailText>(JsonUtility.ToJson(text)).Get("fr"), Is.EqualTo("Nouveau"));
        }
    }

    [Test]
    public void MainLanguagePickerHasExactlyTheReleasedCatalogRows()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var manager = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
            var settings = manager.settingUI;
            settings.EnsureLanguageRows();
            string[] codes = settings.buttons.Select(b => b.LocaleCode).ToArray();
            Assert.That(codes, Is.Unique);
            Assert.That(codes, Is.EquivalentTo(ProjectSLanguageCatalog.Load().Languages
                .Where(l => l.State == ProjectSLanguageState.Released).Select(l => l.Code)));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
