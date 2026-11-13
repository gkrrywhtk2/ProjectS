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
    public void FixedRectangleSizingCanPreserveLocaleMaximumWithoutChangingLegacyCallers()
    {
        var legacy = new GameObject("Legacy fixed rectangle", typeof(RectTransform), typeof(TextMeshProUGUI));
        var calibrated = new GameObject("Calibrated fixed rectangle", typeof(RectTransform), typeof(TextMeshProUGUI));
        try
        {
            var legacyStyle = UiTextStyle.SetRole(legacy.GetComponent<TMP_Text>(), UiTextRole.Title);
            var calibratedStyle = UiTextStyle.SetRole(calibrated.GetComponent<TMP_Text>(), UiTextRole.Title);
            legacyStyle.EditLocale("en").pointSize = 37;
            calibratedStyle.EditLocale("en").pointSize = 37;
            calibratedStyle.EditLocale("pt-PT").pointSize = 42;
            legacyStyle.SetAutoSizeInFixedRect(.5f);
            calibratedStyle.SetAutoSizeInFixedRect(.5f, true);
            legacyStyle.Apply("en");
            calibratedStyle.Apply("en");
            var legacyText = legacy.GetComponent<TMP_Text>();
            var calibratedText = calibrated.GetComponent<TMP_Text>();
            Assert.That(legacyText.fontSizeMax, Is.Not.EqualTo(37));
            Assert.That(calibratedText.fontSizeMax, Is.EqualTo(37));
            Assert.That(calibratedText.fontSizeMin, Is.EqualTo(18.5f));
            calibratedStyle.Apply("pt-PT");
            Assert.That(calibratedText.fontSizeMax, Is.EqualTo(42));
            Assert.That(calibratedText.fontSizeMin, Is.EqualTo(21));
            Assert.That(calibratedText.maxVisibleLines, Is.EqualTo(1));
        }
        finally { Object.DestroyImmediate(legacy); Object.DestroyImmediate(calibrated); }
    }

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
            string[] codes = { "fr", "de", "es-419", "it", "pt-BR", "vi", "id", "pl" };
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
        var future = Locale.CreateLocale("it");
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
    public void FrenchPercentUsesTheFrenchUiSymbolWithoutChangingOtherCultureSettings()
    {
        var actual = ProjectSLocalization.CultureFor("fr");
        Assert.That(actual.NumberFormat.PercentSymbol, Is.EqualTo("%"));
        Assert.That(actual.NumberFormat.NumberDecimalSeparator,
            Is.EqualTo(System.Globalization.CultureInfo.GetCultureInfo("fr").NumberFormat.NumberDecimalSeparator));
        Assert.That(ProjectSLocalization.Format("{0:P1}", false, "fr", .125m), Does.Contain("%"));
        Assert.That(ProjectSLocalization.CultureFor("fr"), Is.SameAs(actual));
    }

    [Test]
    public void LatinAmericanSpanishUsesAnExplicitDisplayCulture()
    {
        var culture = ProjectSLocalization.CultureFor("es-419");
        Assert.That(culture.Name, Is.EqualTo("es-MX"));
        Assert.That(1234567.89m.ToString("N2", culture), Is.EqualTo("1,234,567.89"));
        Assert.That(UiTypographyTheme.ProfileCode("es"), Is.EqualTo("es-419"));
    }

    [Test]
    public void GeneratedLocalBootstrapDataMatchesUnityStringTables()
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

    [TestCase("ko", "시즌 12 보스 랭킹 보상", "최종 17위 · 보상 구간 3입니다. 기간 내 수령해 주세요.")]
    [TestCase("en", "Season 12 boss ranking reward", "Final rank 17, reward tier 3. Claim before expiry.")]
    [TestCase("ja", "シーズン12 ボスランキング報酬", "最終順位 17、報酬区分 3。期限内にお受け取りください。")]
    public void ServerMessageCodesUseUnityStringTablesWithTypedArguments(string language, string expectedTitle, string expectedBody)
    {
        var title = JsonUtility.FromJson<RemoteLocalizedMailText>("{\"code\":\"BOSS_SEASON_REWARD_TITLE\",\"seasonNumber\":12}");
        var body = JsonUtility.FromJson<RemoteLocalizedMailText>("{\"code\":\"BOSS_SEASON_REWARD_BODY\",\"rank\":17,\"tier\":3}");
        Assert.That(title.Get(language), Is.EqualTo(expectedTitle));
        Assert.That(body.Get(language), Is.EqualTo(expectedBody));
        var unknown = JsonUtility.FromJson<RemoteLocalizedMailText>("{\"code\":\"UNKNOWN\"}");
        Assert.That(unknown.Get(language), Is.Empty);
    }

    [Test]
    public void EveryReleasedLanguageResolvesServerCodesLocally()
    {
        var title = JsonUtility.FromJson<RemoteLocalizedMailText>("{\"code\":\"BOSS_SEASON_REWARD_TITLE\",\"seasonNumber\":12}");
        var body = JsonUtility.FromJson<RemoteLocalizedMailText>("{\"code\":\"BOSS_SEASON_REWARD_BODY\",\"rank\":17,\"tier\":3}");
        var service = JsonUtility.FromJson<RemoteServiceControlMessage>("{\"code\":\"SERVICE_MAINTENANCE\"}");
        foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released))
        {
            Assert.That(title.Get(language.Code), Does.Contain("12"), language.Code);
            Assert.That(body.Get(language.Code), Does.Contain("17").And.Contain("3"), language.Code);
            Assert.That(service.Get(language.Code), Is.Not.Empty, language.Code);
            Assert.That(ProjectSLocalization.TryGet("RuntimeUI", "mail.boss_reward_title", language.Code, out _, 12), Is.True, language.Code);
            Assert.That(ProjectSLocalization.TryGet("RuntimeUI", "mail.boss_reward_body", language.Code, out _, 17, 3), Is.True, language.Code);
        }
    }

    [Test]
    public void CommonMailMessagesResolveFromEveryReleasedUnityStringTable()
    {
        string[] codes = { "MAIL_GIFT_THANKS", "MAIL_EVENT_GIFT", "MAIL_MAINTENANCE_GIFT", "MAIL_COMPENSATION" };
        foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released))
            foreach (string code in codes)
            {
                var text = new RemoteLocalizedMailText { code = code };
                string key = "mail.message_" + code.Substring("MAIL_".Length).ToLowerInvariant();
                Assert.That(ProjectSLocalization.TryGet("RuntimeUI", key, language.Code, out string translated), Is.True,
                    language.Code + "/" + code);
                Assert.That(text.Get(language.Code), Is.EqualTo(translated).And.Not.Empty,
                    language.Code + "/" + code);
            }
    }

    [Test]
    public void MessageCodeCacheFollowsTheLocaleCodeAndNumericValues()
    {
        var text = new RemoteLocalizedMailText { code = "BOSS_SEASON_REWARD_TITLE", seasonNumber = 12 };
        Assert.That(text.Get("en"), Is.EqualTo("Season 12 boss ranking reward"));
        text.seasonNumber = 13;
        Assert.That(text.Get("en"), Is.EqualTo("Season 13 boss ranking reward"));
        Assert.That(text.Get("ko"), Is.EqualTo("시즌 13 보스 랭킹 보상"));
        text.code = "MAIL_DEFAULT_TITLE";
        Assert.That(text.Get("en"), Is.EqualTo("Reward"));
    }

    [Test]
    public void RepeatedServiceCodeLookupsReuseTheResolvedText()
    {
        Locale previous = LocalizationSettings.SelectedLocale;
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("en");
            LocalizationSettings.InitializationOperation.WaitForCompletion();
            LocalizationSettings.SelectedLocaleAsync.WaitForCompletion();
            var service = new RemoteServiceControlMessage { code = "SERVICE_MAINTENANCE" };
            string expected = service.Get("en");
            for (int i = 0; i < 100; i++) service.Get("en");
            var watch = new System.Diagnostics.Stopwatch();
            long startBytes = GC.GetAllocatedBytesForCurrentThread();
            watch.Start();
            for (int i = 0; i < 1000; i++) service.Get("en");
            watch.Stop();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - startBytes;
            TestContext.Progress.WriteLine($"1000 cached service lookups: {watch.Elapsed.TotalMilliseconds:F3} ms; {allocated} managed bytes");
            Assert.That(allocated, Is.LessThan(4096));
            Assert.That(service.Get("en"), Is.EqualTo(expected));
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }

    [Test]
    public void CodeBasedMailTitleBindsToTheActualMailboxPrefabForAllReleasedLanguages()
    {
        Locale previous = LocalizationSettings.SelectedLocale;
        var root = new GameObject("Code mail validation", typeof(RectTransform), typeof(Canvas));
        TMP_Text.MissingCharacterEventCallback missingCallback = null;
        ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<MailList>("Assets/Scripts/UI/Mail/ListFrame03_Yellow.prefab");
            Assert.That(prefab, Is.Not.Null);
            var row = Object.Instantiate(prefab, root.transform);
            row.gameObject.SetActive(true);
            var reward = Resources.Load<MailRewardCatalog>("MailRewardCatalog")?.Find("gold");
            Assert.That(reward, Is.Not.Null);
            var failures = new System.Collections.Generic.List<string>();
            missingCallback = (unicode, _, __, font, text) => {
                if (text == row.itemName)
                    failures.Add(MailUI.SelectedLanguage + ": missing U+" + unicode.ToString("X4") + " in " + font?.name);
            };
            TMP_Text.OnMissingCharacter += missingCallback;
            foreach (var language in ProjectSLanguageCatalog.Load().Languages.Where(l => l.State == ProjectSLanguageState.Released))
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(language.Code);
                foreach (var title in new[] {
                    new RemoteLocalizedMailText { code = "MAIL_DEFAULT_TITLE" },
                    new RemoteLocalizedMailText { code = "MAIL_GIFT_THANKS" },
                    new RemoteLocalizedMailText { code = "MAIL_EVENT_GIFT" },
                    new RemoteLocalizedMailText { code = "MAIL_MAINTENANCE_GIFT" },
                    new RemoteLocalizedMailText { code = "MAIL_COMPENSATION" },
                    new RemoteLocalizedMailText { code = "BOSS_SEASON_REWARD_TITLE", seasonNumber = 12 },
                    new RemoteLocalizedMailText { code = "BOSS_SEASON_REWARD_TITLE", seasonNumber = 999 }
                })
                {
                    var mail = new RemoteMail { mailId = "test", itemId = "gold", quantity = 1,
                        title = title, expiresAt = 86400 };
                    row.Bind(mail, reward, 1, null, null, null);
                    row.itemName.GetComponent<UiTextStyle>()?.Apply(language.Code);
                    row.dayLeft.GetComponent<UiTextStyle>()?.Apply(language.Code);
                    var action = row.claim.GetComponentInChildren<TMP_Text>(true);
                    action?.GetComponent<UiTextStyle>()?.Apply(language.Code);
                    Canvas.ForceUpdateCanvases();
                    row.itemName.ForceMeshUpdate(true, true);
                    row.dayLeft.ForceMeshUpdate(true, true);
                    action?.ForceMeshUpdate(true, true);
                    Assert.That(row.itemName.text, Is.EqualTo(title.Get(language.Code)), language.Code);
                    if (row.itemName.isTextOverflowing || row.itemName.isTextTruncated)
                        failures.Add(language.Code + ": overflow: " + row.itemName.text);
                    if (ProjectSKoreanTypographyValidation.TryDrawingBounds(row.itemName, out Bounds drawing))
                    {
                        Rect area = row.itemName.rectTransform.rect;
                        if (drawing.min.x < area.xMin - 1 || drawing.max.x > area.xMax + 1
                            || drawing.min.y < area.yMin - 1 || drawing.max.y > area.yMax + 1)
                            failures.Add(language.Code + ": drawing outside text area: " + row.itemName.text);
                        Vector3 a = row.transform.InverseTransformPoint(row.itemName.transform.TransformPoint(drawing.min));
                        Vector3 b = row.transform.InverseTransformPoint(row.itemName.transform.TransformPoint(drawing.max));
                        Rect titleArea = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
                        foreach (var other in new[] { row.dayLeft, action })
                        {
                            if (other == null || !ProjectSKoreanTypographyValidation.TryDrawingBounds(other, out Bounds otherDrawing)) continue;
                            Vector3 c = row.transform.InverseTransformPoint(other.transform.TransformPoint(otherDrawing.min));
                            Vector3 d = row.transform.InverseTransformPoint(other.transform.TransformPoint(otherDrawing.max));
                            if (titleArea.Overlaps(Rect.MinMaxRect(c.x, c.y, d.x, d.y)))
                                failures.Add(language.Code + ": title overlaps " + other.name + ": " + row.itemName.text);
                        }
                    }
                }
            }
            Assert.That(failures, Is.Empty, string.Join("\n", failures));
        }
        finally
        {
            if (missingCallback != null) TMP_Text.OnMissingCharacter -= missingCallback;
            LocalizationSettings.SelectedLocale = previous;
            Object.DestroyImmediate(root);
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
            foreach (var button in settings.buttons)
            {
                var language = ProjectSLanguageCatalog.Load().Find(button.LocaleCode);
                if (string.IsNullOrEmpty(language?.FlagResourcePath)) continue;
                Assert.That(button.countryFlag.sprite, Is.SameAs(Resources.Load<Sprite>(language.FlagResourcePath)), button.LocaleCode);
                Assert.That(button.countryFlag.gameObject.activeSelf, Is.True, button.LocaleCode);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
