#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using UnityEngine;

public sealed class ProjectSInitialLanguageResolverTests
{
    static ProjectSLanguageCatalog Catalog => ProjectSLanguageCatalog.Load();

    [TestCase(SystemLanguage.Korean, "ko")]
    [TestCase(SystemLanguage.Japanese, "ja")]
    [TestCase(SystemLanguage.French, "fr")]
    [TestCase(SystemLanguage.German, "de")]
    [TestCase(SystemLanguage.Russian, "ru")]
    [TestCase(SystemLanguage.Thai, "th")]
    [TestCase(SystemLanguage.Vietnamese, "vi")]
    [TestCase(SystemLanguage.English, "en")]
    [TestCase(SystemLanguage.Spanish, "es-419")]
    public void DeviceLanguageSelectsMappedReleasedLanguage(SystemLanguage device, string expected)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, device, null), Is.EqualTo(expected));
    }

    [TestCase("pt-BR", "pt-BR")]
    [TestCase("pt-PT", "pt-PT")]
    [TestCase("pt_PT", "pt-PT")]
    [TestCase("pt-AO", "pt-PT")]
    [TestCase("", "pt-BR")]
    [TestCase("en-US", "pt-BR")]
    public void PortugueseDeviceCultureSelectsVariant(string culture, string expected)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, SystemLanguage.Portuguese, culture),
            Is.EqualTo(expected));
    }

    [TestCase(SystemLanguage.ChineseSimplified)]
    [TestCase(SystemLanguage.Unknown)]
    public void UnsupportedDeviceLanguageFallsBackToCatalogDefault(SystemLanguage device)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, device, null), Is.EqualTo(Catalog.DefaultLanguageCode));
    }

    [Test]
    public void ResultIsAlwaysAReleasedCatalogLanguage()
    {
        foreach (SystemLanguage device in System.Enum.GetValues(typeof(SystemLanguage)))
            foreach (string culture in new[] { null, "", "pt-BR", "pt-PT" })
            {
                string code = ProjectSInitialLanguageResolver.Resolve(Catalog, device, culture);
                Assert.That(Catalog.GetReleasedCode(code), Is.EqualTo(code), $"{device}/{culture}");
            }
    }

    [Test]
    public void MissingCatalogFallsBackToEnglish()
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(null, SystemLanguage.Korean, null), Is.EqualTo("en"));
    }

    [Test]
    public void ExplicitUserChoiceWinsAndLegacyLocalePreferenceDoesNot()
    {
        bool hadLegacyKey = PlayerPrefs.HasKey(ProjectSInitialLanguageResolver.LocalePreferenceKey);
        string previousLegacy = PlayerPrefs.GetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, "");
        bool hadExplicitKey = PlayerPrefs.HasKey(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey);
        string previousExplicit = PlayerPrefs.GetString(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey, "");
        string deviceChoice = ProjectSInitialLanguageResolver.Resolve(Catalog, Application.systemLanguage,
            System.Globalization.CultureInfo.CurrentUICulture?.Name);
        try
        {
            PlayerPrefs.SetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, "en");
            PlayerPrefs.DeleteKey(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey);
            Assert.That(ProjectSInitialLanguageResolver.ResolveForNewProfile(), Is.EqualTo(deviceChoice));

            PlayerPrefs.SetString(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey, "ja");
            Assert.That(ProjectSInitialLanguageResolver.ResolveForNewProfile(), Is.EqualTo("ja"));
            PlayerPrefs.SetString(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey, "xx");
            Assert.That(ProjectSInitialLanguageResolver.ResolveForNewProfile(), Is.EqualTo(deviceChoice));
        }
        finally
        {
            if (hadLegacyKey) PlayerPrefs.SetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, previousLegacy);
            else PlayerPrefs.DeleteKey(ProjectSInitialLanguageResolver.LocalePreferenceKey);
            if (hadExplicitKey) PlayerPrefs.SetString(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey, previousExplicit);
            else PlayerPrefs.DeleteKey(ProjectSInitialLanguageResolver.ExplicitLocalePreferenceKey);
        }
    }
}
#endif
