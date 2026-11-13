#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using Object = UnityEngine.Object;

public sealed class BossRankRewardsTests
{
    static readonly string[] Labels = { "1", "2", "3", "4-10", "11-100", "101-500", "501-1000" };
    static BossRankRewardTable Table => AssetDatabase.LoadAssetAtPath<BossRankRewardTable>(ProjectSBossRankRewardsInstaller.TablePath);
    static BossRankRewardPopup Prefab => AssetDatabase.LoadAssetAtPath<BossRankRewardPopup>(ProjectSBossRankRewardsInstaller.PrefabPath);

    [TestCase(1,1000)] [TestCase(2,500)] [TestCase(3,300)] [TestCase(4,200)] [TestCase(10,200)]
    [TestCase(11,100)] [TestCase(100,100)] [TestCase(101,70)] [TestCase(500,70)] [TestCase(501,50)] [TestCase(1000,50)]
    public void WorkbookBoundariesUseAbsoluteRanks(int rank, int gems)
    {
        Assert.That(Table.Tiers.Count, Is.EqualTo(7));
        Assert.That(Table.Tiers.All(t => t.IsFixedRank && t.TopPercent == 0), Is.True);
        foreach (int participants in new[] { rank, 1000, 10000 })
            Assert.That(Table.FindTier(rank, participants).Rewards.Last().Count, Is.EqualTo(gems));
    }

    [TestCase(0,1000)] [TestCase(1001,1001)] [TestCase(1001,10000)] [TestCase(1,0)] [TestCase(10,9)]
    public void NoParticipationOrPercentageFallback(int rank, int participants) => Assert.That(Table.FindTier(rank, participants), Is.Null);

    [Test]
    public void SavedPrefabKeepsOriginalRankPresentationAndLocalizesOnlyOtherText()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSBossRankRewardsInstaller.SourcePath);
        var rows = source.transform.Find("Popup04_TopBar/ScrollView/Viewport/Content");
        Assert.That(Prefab.rowViews.Count, Is.EqualTo(7));
        Assert.That(((RectTransform)Prefab.transform.Find("Popup04_TopBar")).sizeDelta, Is.EqualTo(new Vector2(1020,1560)));
        VerifySavedFallback(Prefab.title);
        for (int i = 0; i < 7; i++)
        {
            var original = rows.GetChild(i).Find("Text").GetComponent<TMP_Text>();
            var rank = Prefab.rowViews[i].rankLabel;
            Assert.That(rank.text, Is.EqualTo(Labels[i]));
            Assert.That(rank.font, Is.SameAs(original.font));
            Assert.That(rank.fontSharedMaterial, Is.SameAs(original.fontSharedMaterial));
            Assert.That(rank.fontSize, Is.EqualTo(original.fontSize));
            Assert.That(rank.enableAutoSizing, Is.EqualTo(original.enableAutoSizing));
            Assert.That(rank.fontSizeMin, Is.EqualTo(original.fontSizeMin));
            Assert.That(rank.fontSizeMax, Is.EqualTo(original.fontSizeMax));
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentBossRewardRank(rank), Is.True);
            Assert.That(Prefab.rowViews[i].secondQuantity.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Numeric));
            VerifySavedFallback(Prefab.rowViews[i].firstQuantity);
            VerifySavedFallback(Prefab.rowViews[i].secondQuantity);
        }
    }

    static void VerifySavedFallback(TMP_Text label)
    {
        var settings = new SerializedObject(label.GetComponent<UiTextStyle>());
        Assert.That(settings.FindProperty("autoSizeInFixedRect").boolValue, Is.True);
        Assert.That(settings.FindProperty("preserveLocaleSizeInFixedRect").boolValue, Is.True);
        Assert.That(settings.FindProperty("minimumSizeRatio").floatValue, Is.EqualTo(.5f));
    }

    [Test]
    public void ExcelImportRefreshesPrefabPreviewWithoutReplacingAuthoredRankFonts()
    {
        var fonts = Prefab.rowViews.Select(row => row.rankLabel.font).ToArray();
        var materials = Prefab.rowViews.Select(row => row.rankLabel.fontSharedMaterial).ToArray();
        Assert.That(BossRankRewardWorkbookImporter.Import(Table), Is.True);
        for (int i = 0; i < Table.Tiers.Count; i++)
        {
            var row = Prefab.rowViews[i]; var rewards = Table.Tiers[i].Rewards;
            Assert.That(row.rankLabel.text, Is.EqualTo(Labels[i]));
            Assert.That(row.rankLabel.font, Is.SameAs(fonts[i]));
            Assert.That(row.rankLabel.fontSharedMaterial, Is.SameAs(materials[i]));
            Assert.That(row.secondIcon.sprite, Is.SameAs(rewards.Last().Item.Icon));
            Assert.That(row.secondQuantity.text, Is.EqualTo(rewards.Last().Count.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    [Test]
    public void RebindingServerSnapshotsDoesNotChangeWorkbookAndClearsOldRewards()
    {
        using var fixture = new Fixture();
        var before = JsonUtility.ToJson(Table);
        var response = new BossSeasonResponse { seasonId = "season-test", rewardTiers = new[] {
            new BossRewardTierResponse { tierOrder = 1, rankMin = 1, rankMax = 1,
                rewards = new[] { new BossRewardResponse { itemId = "gem", quantity = 123 } } } } };
        var serverView = Table.CreateServerView(response);
        try
        {
            fixture.popup.rowViews[0].Bind(RewardFixture(5, 1000));
            Assert.That(fixture.popup.rowViews[0].firstIcon.gameObject.activeSelf, Is.True);
            fixture.popup.Initialize(serverView, null);
            Assert.That(fixture.popup.rowViews.Count(row => row.gameObject.activeSelf), Is.EqualTo(1));
            Assert.That(fixture.popup.rowViews[0].firstIcon.gameObject.activeSelf, Is.False);
            Assert.That(fixture.popup.rowViews[0].firstIcon.sprite, Is.Null);
            Assert.That(fixture.popup.rowViews[0].firstQuantity.text, Is.Empty);
            Assert.That(fixture.popup.rowViews[0].secondQuantity.text, Is.EqualTo("123"));
            Assert.That(JsonUtility.ToJson(Table), Is.EqualTo(before));
        }
        finally { Object.DestroyImmediate(serverView); }
    }

    static BossRankRewardTier RewardFixture(int keys, int gems) => new(1, 1, 1, 0,
        new List<RewardItemStack> {
            new(Table.ItemCatalog.Single(item => item.ItemId == "epic_key"), keys),
            new(Table.ItemCatalog.Single(item => item.ItemId == "gem"), gems) });

    [Test]
    public void ZeroKeysHideTheirEntireSlotAndPositiveRebindingRestoresIt()
    {
        using var fixture = new Fixture();
        var row = fixture.popup.rowViews[0];
        foreach (int quantity in new[] { 5, 0, 3, 0 })
        {
            Assert.That(row.Bind(RewardFixture(quantity,1000)), Is.True);
            Assert.That(row.firstIcon.gameObject.activeSelf, Is.EqualTo(quantity > 0));
            Assert.That(row.firstQuantity.text, Is.EqualTo(quantity > 0 ? quantity.ToString() : ""));
            Assert.That(row.firstIcon.sprite != null, Is.EqualTo(quantity > 0));
            Assert.That(row.secondIcon.gameObject.activeSelf, Is.True);
            Assert.That(row.secondIcon.sprite, Is.SameAs(Table.ItemCatalog.Single(item => item.ItemId == "gem").Icon));
            Assert.That(row.secondQuantity.text, Is.EqualTo("1,000"));
        }
        row.Bind(RewardFixture(0,0));
        Assert.That(row.firstIcon.gameObject.activeSelf || row.secondIcon.gameObject.activeSelf, Is.False);
        Assert.That(row.secondIcon.sprite, Is.Null);
        Assert.That(row.secondQuantity.text, Is.Empty);
        row.Bind(RewardFixture(5,1000));
        Assert.That(row.firstIcon.gameObject.activeSelf && row.secondIcon.gameObject.activeSelf, Is.True);
    }

    [TestCase(0, true)] [TestCase(-1, false)]
    public void ServerViewOmitsZeroKeysButRejectsNegativeAmounts(int quantity, bool valid)
    {
        var response = new BossSeasonResponse { seasonId = "season-zero", rewardTiers = new[] {
            new BossRewardTierResponse { tierOrder = 1, rankMin = 1, rankMax = 1,
                rewards = new[] { new BossRewardResponse { itemId = "epic_key", quantity = quantity },
                    new BossRewardResponse { itemId = "gem", quantity = 1000 } } } } };
        var view = Table.CreateServerView(response);
        try
        {
            Assert.That(view != null, Is.EqualTo(valid));
            if (valid)
            {
                Assert.That(view.Tiers[0].Rewards.Count, Is.EqualTo(1));
                Assert.That(view.Tiers[0].Rewards[0].Item.ItemId, Is.EqualTo("gem"));
            }
        }
        finally { if (view != null) Object.DestroyImmediate(view); }
    }

    public static IEnumerator VerifyPlayerLoop()
    {
        using var fontGuard = new FontPopulationFreeze();
        using var fixture = new Fixture();
        var live = Object.Instantiate(Table);
        var missingGlyphs = new List<string>();
        TMP_Text.MissingCharacterEventCallback missing = (unicode, _, __, font, text) => {
            if (text != null && text.GetComponentInParent<BossRankRewardPopup>(true) == fixture.popup)
                missingGlyphs.Add(text.name + "/U+" + unicode.ToString("X4") + "/" + font?.name);
        };
        TMP_Text.OnMissingCharacter += missing;
        try
        {
            var locales = ProjectSLanguageCatalog.Load().Languages
                .Where(language => language.State == ProjectSLanguageState.Released)
                .Select(language => language.Code).ToArray();
            int closes = 0;
            fixture.popup.Initialize(live, () => { closes++; fixture.popup.gameObject.SetActive(false); });
            fixture.popup.gameObject.SetActive(true); fixture.root.SetActive(true);
            yield return null;
            var identities = fixture.popup.rowViews.Select(row => row.GetInstanceID()).ToArray();
            for (int cycle = 0; cycle < 2; cycle++)
                foreach (string locale in locales)
                {
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
                    yield return null;
                    Assert.That(fixture.popup.title.text, Is.EqualTo(ProjectSLocalization.Runtime("boss.rewards_title")));
                    VerifyTitle(fixture.popup, locale);
                    for (int i = 0; i < 7; i++)
                    {
                        var row = fixture.popup.rowViews[i]; var original = Prefab.rowViews[i].rankLabel;
                        Assert.That(row.rankLabel.text, Is.EqualTo(Labels[i]));
                        Assert.That(row.rankLabel.font, Is.SameAs(original.font), locale);
                        Assert.That(row.rankLabel.fontSharedMaterial, Is.SameAs(original.fontSharedMaterial), locale);
                        Assert.That(row.secondQuantity.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, locale)));
                        VerifyQuantities(row, locale, false);
                    }
                    fixture.popup.closeButton.onClick.Invoke(); yield return null;
                    fixture.popup.gameObject.SetActive(true); yield return null;
                    Assert.That(fixture.popup.rowViews.Select(row => row.GetInstanceID()), Is.EqualTo(identities));
                    VerifyTitle(fixture.popup, locale);
                    Assert.That(missingGlyphs, Is.Empty, locale);
                }
            Assert.That(closes, Is.EqualTo(locales.Length * 2));
            var maximumTiers = Table.Tiers.ToList();
            maximumTiers[0] = RewardFixture(1000000, 1000000);
            live.ReplaceImportedData("maximum-server-rewards", maximumTiers);
            yield return null;
            foreach (string locale in locales)
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
                yield return null;
                var row = fixture.popup.rowViews[0];
                string expected = 1000000.ToString("N0", ProjectSLocalization.CultureFor(locale));
                Assert.That(row.firstQuantity.text, Is.EqualTo(expected), locale);
                Assert.That(row.secondQuantity.text, Is.EqualTo(expected), locale);
                VerifyQuantities(row, locale, true);
                Assert.That(missingGlyphs, Is.Empty, locale);
            }
            foreach (int keys in new[] { 5, 0, 3, 0 })
            {
                var tiers = Table.Tiers.ToList(); tiers[0] = RewardFixture(keys,1000);
                live.ReplaceImportedData("zero-rebind", tiers); yield return null;
                Assert.That(fixture.popup.rowViews[0].firstIcon.gameObject.activeSelf, Is.EqualTo(keys > 0));
                fixture.popup.gameObject.SetActive(false); yield return null;
                fixture.popup.gameObject.SetActive(true); yield return null;
                Assert.That(fixture.popup.rowViews[0].firstIcon.gameObject.activeSelf, Is.EqualTo(keys > 0));
                Assert.That(fixture.popup.rowViews[0].secondIcon.gameObject.activeSelf, Is.True);
            }
            var changed = Table.Tiers.ToList();
            changed[6] = new BossRankRewardTier(7, 501, 1000, 0,
                new List<RewardItemStack> { new(Table.Tiers[6].Rewards[0].Item, 88) });
            live.ReplaceImportedData("updated", changed); yield return null;
            Assert.That(fixture.popup.rowViews[6].secondQuantity.text, Is.EqualTo("88"));
            fixture.popup.gameObject.SetActive(false);
            live.ReplaceImportedData("fewer", changed.Take(4).ToList()); yield return null;
            fixture.popup.gameObject.SetActive(true); yield return null;
            Assert.That(fixture.popup.rowViews.Count(row => row.gameObject.activeSelf), Is.EqualTo(4));
            var extended = changed.Concat(new[] { new BossRankRewardTier(8,1001,1100,0, changed[6].Rewards.ToList()) }).ToList();
            live.ReplaceImportedData("cloning-fixture-only", extended); yield return null;
            Assert.That(fixture.popup.rowViews.Count, Is.EqualTo(8));
            Assert.That(fixture.popup.rowViews[7].rankLabel.font, Is.SameAs(Prefab.rowViews[3].rankLabel.font));
            Assert.That(ProjectSKoreanTypographyValidation.IsLanguageIndependentBossRewardRank(fixture.popup.rowViews[7].rankLabel), Is.True);
        }
        finally
        {
            TMP_Text.OnMissingCharacter -= missing;
            Object.DestroyImmediate(live);
        }
    }

    static void VerifyTitle(BossRankRewardPopup popup, string locale)
    {
        Canvas.ForceUpdateCanvases();
        var title = popup.title;
        var header = (RectTransform)popup.transform.Find("Popup04_TopBar/Top");
        var ink = ProjectSBossRankRewardsValidation.DrawingIn(title, header, out bool present);
        Assert.That(present, Is.True, locale);
        Assert.That(title.textInfo.lineCount, Is.EqualTo(1), locale);
        Assert.That(title.isTextTruncated, Is.False, locale);
        Assert.That(ProjectSBossRankRewardsValidation.Outside(ink, header.rect), Is.False, locale);
        Assert.That(ink.Overlaps(ProjectSBossRankRewardsValidation.RectIn((RectTransform)header.Find("Icon_Deco_Leaf"), header)), Is.False, locale);
        Assert.That(ink.Overlaps(ProjectSBossRankRewardsValidation.RectIn((RectTransform)header.Find("Icon_Deco_Right"), header)), Is.False, locale);
        var titleInk = ProjectSBossRankRewardsValidation.DrawingIn(title, title.rectTransform, out present);
        Assert.That(ProjectSBossRankRewardsValidation.Outside(titleInk, title.rectTransform.rect), Is.False, locale);
        Assert.That(title.enableAutoSizing, Is.True, locale);
        Assert.That(title.maxVisibleLines, Is.EqualTo(1), locale);
        var unchanged = new Dictionary<string, float> {
            { "ko", 56 }, { "en", 56 }, { "ja", 60 }, { "pt-PT", 58 },
            { "pt-BR", 58 }, { "th", 64 }, { "vi", 60 }
        };
        if (unchanged.TryGetValue(locale, out float size))
            Assert.That(title.fontSize, Is.EqualTo(size).Within(.01f), locale);
    }

    static void VerifyQuantities(BossRankRewardRow row, string locale, bool maximum)
    {
        var owner = (RectTransform)row.transform;
        foreach (var quantity in new[] { row.firstQuantity, row.secondQuantity })
        {
            if (!quantity.gameObject.activeInHierarchy || string.IsNullOrEmpty(quantity.text)) continue;
            var ink = ProjectSBossRankRewardsValidation.DrawingIn(quantity, quantity.rectTransform, out bool present);
            Assert.That(present, Is.True, locale);
            Assert.That(ProjectSBossRankRewardsValidation.Outside(ink, quantity.rectTransform.rect), Is.False, locale);
            ink = ProjectSBossRankRewardsValidation.DrawingIn(quantity, owner, out present);
            Assert.That(ProjectSBossRankRewardsValidation.Outside(ink, owner.rect), Is.False, locale);
            Assert.That(quantity.textInfo.lineCount, Is.EqualTo(1), locale);
            Assert.That(quantity.isTextTruncated, Is.False, locale);
            Assert.That(quantity.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Numeric, locale)), locale);
            if (maximum) Assert.That(quantity.fontSize, Is.LessThan(quantity.fontSizeMax), locale);
            else
            {
                float expected = locale is "fr" or "de" or "es-419" or "th" ? 42 : 40;
                Assert.That(quantity.fontSize, Is.EqualTo(expected).Within(.01f), locale);
            }
        }
        if (row.firstQuantity.gameObject.activeInHierarchy && row.secondQuantity.gameObject.activeInHierarchy)
        {
            var first = ProjectSBossRankRewardsValidation.DrawingIn(row.firstQuantity, owner, out bool firstPresent);
            var second = ProjectSBossRankRewardsValidation.DrawingIn(row.secondQuantity, owner, out bool secondPresent);
            Assert.That(firstPresent && secondPresent && first.Overlaps(second), Is.False, locale);
            Assert.That(first.xMax, Is.LessThanOrEqualTo(second.xMin - 10), locale);
        }
    }

    sealed class FontPopulationFreeze : IDisposable
    {
        readonly List<(TMP_FontAsset font, AtlasPopulationMode mode)> modes = ProjectSAdditionalLanguageCapture.FreezeFontPopulation();
        public void Dispose()
        {
            foreach (var (font, mode) in modes) if (font != null) font.atlasPopulationMode = mode;
        }
    }

    sealed class Fixture : IDisposable
    {
        readonly KoreanTypographyLifecyclePlayModeTests localization = new();
        public readonly GameObject root;
        public readonly BossRankRewardPopup popup;
        public Fixture()
        {
            localization.SetUpForEditorCapture();
            root = new GameObject("Boss rewards fixture", typeof(RectTransform), typeof(Canvas)); root.SetActive(false);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            popup = Object.Instantiate(Prefab, root.transform);
            foreach (var animator in popup.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        }
        public void Dispose() { Object.DestroyImmediate(root); localization.TearDown(); }
    }
}
#endif
