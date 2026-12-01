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
    public void DeviceLanguageWinsOverCountry(SystemLanguage device, string expected)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, device, null, "KR"), Is.EqualTo(expected));
    }

    [TestCase("pt-BR", "PT", "pt-BR")]
    [TestCase("pt-PT", "BR", "pt-PT")]
    [TestCase("pt_PT", null, "pt-PT")]
    [TestCase("", "PT", "pt-PT")]
    [TestCase("", "BR", "pt-BR")]
    [TestCase("en-US", "PT", "pt-PT")]
    [TestCase("", null, "pt-BR")]
    public void PortugueseVariantUsesCultureThenCountry(string culture, string country, string expected)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, SystemLanguage.Portuguese, culture, country),
            Is.EqualTo(expected));
    }

    [TestCase("KR", "ko")]
    [TestCase("kr", "ko")]
    [TestCase(" JP ", "ja")]
    [TestCase("BR", "pt-BR")]
    [TestCase("PT", "pt-PT")]
    [TestCase("FR", "fr")]
    [TestCase("DE", "de")]
    [TestCase("RU", "ru")]
    [TestCase("TH", "th")]
    [TestCase("VN", "vi")]
    [TestCase("MX", "es-419")]
    [TestCase("ES", "es-419")]
    [TestCase("US", "en")]
    [TestCase("CN", "en")]
    [TestCase("", "en")]
    [TestCase(null, "en")]
    [TestCase("KOR", "en")]
    public void UnsupportedDeviceLanguageFallsBackToCountryThenDefault(string country, string expected)
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, SystemLanguage.ChineseSimplified, null, country),
            Is.EqualTo(expected));
        Assert.That(ProjectSInitialLanguageResolver.Resolve(Catalog, SystemLanguage.Unknown, null, country),
            Is.EqualTo(expected));
    }

    [Test]
    public void ResultIsAlwaysAReleasedCatalogLanguage()
    {
        foreach (SystemLanguage device in System.Enum.GetValues(typeof(SystemLanguage)))
            foreach (string country in new[] { null, "", "KR", "BR", "US", "ES", "ZZ" })
            {
                string code = ProjectSInitialLanguageResolver.Resolve(Catalog, device, "pt-PT", country);
                Assert.That(Catalog.GetReleasedCode(code), Is.EqualTo(code), $"{device}/{country}");
            }
    }

    [Test]
    public void MissingCatalogFallsBackToEnglish()
    {
        Assert.That(ProjectSInitialLanguageResolver.Resolve(null, SystemLanguage.Korean, null, "KR"), Is.EqualTo("en"));
    }

    [Test]
    public void ReleasedDeviceChoiceOnThisDeviceIsKeptForANewProfile()
    {
        bool hadKey = PlayerPrefs.HasKey(ProjectSInitialLanguageResolver.LocalePreferenceKey);
        string previous = PlayerPrefs.GetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, "");
        try
        {
            PlayerPrefs.SetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, "ja");
            Assert.That(ProjectSInitialLanguageResolver.ResolveForNewProfile("KR"), Is.EqualTo("ja"));
            PlayerPrefs.SetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, "xx");
            Assert.That(Catalog.GetReleasedCode(ProjectSInitialLanguageResolver.ResolveForNewProfile("KR")), Is.Not.Null);
        }
        finally
        {
            if (hadKey) PlayerPrefs.SetString(ProjectSInitialLanguageResolver.LocalePreferenceKey, previous);
            else PlayerPrefs.DeleteKey(ProjectSInitialLanguageResolver.LocalePreferenceKey);
        }
    }
}
#endif
