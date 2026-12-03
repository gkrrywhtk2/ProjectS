#if UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class BossRankingIdentityTests
{
    const string RankingPath = "Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/Prefabs/Prefabs_DemoScene_Panels/Ranking_All.prefab";
    const string DefinitionsPath = "Assets/Scripts/UI/UserProfile/ProfileIcon/";
    GameObject root;
    BossRankingPopup popup;
    Transform row;
    ProfileIconDefinitionSO defaultIcon;
    ProfileIconDefinitionSO selectedIcon;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Ranking Identity Test");
        root.SetActive(false);
        popup = root.AddComponent<BossRankingPopup>();
        ProfileIcon catalog = root.AddComponent<ProfileIcon>();
        defaultIcon = AssetDatabase.LoadAssetAtPath<ProfileIconDefinitionSO>(DefinitionsPath + "ProfileIconDefinition.asset");
        selectedIcon = AssetDatabase.LoadAssetAtPath<ProfileIconDefinitionSO>(DefinitionsPath + "ProfileIconDefinition 3.asset");
        Set(catalog, "definitions", new[] { defaultIcon, selectedIcon });
        Set(popup, "iconCatalog", catalog);
        Set(popup, "profileIconPrefab", AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UserIcon.prefab").GetComponent<UserIcon>());
        GameObject rankingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RankingPath);
        row = Object.Instantiate(rankingPrefab.transform.Find("ScrollRect/Viewport/Content/List (1)"), root.transform);
    }

    [TearDown]
    public void TearDown() => Object.DestroyImmediate(root);

    [TestCase("KR", "en")]
    [TestCase("US", "ko")]
    [TestCase("JP", "en")]
    public void CountryFlagsStayHiddenRegardlessOfCountryOrLanguage(string country, string language)
    {
        Bind(new BossRankingEntry { countryCode = country, languageCode = language });
        Image flag = row.Find("Icon_Flag").GetComponent<Image>();
        Assert.That(flag.enabled, Is.False);
        Assert.That(flag.gameObject.activeSelf, Is.False);
        Assert.That(flag.sprite, Is.Null);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ZZ")]
    [TestCase("../../KR")]
    public void MissingCountryHidesTheFlagInsteadOfDisplayingTheLanguageFlag(string country)
    {
        Bind(new BossRankingEntry { countryCode = "KR", languageCode = "ko" });
        Bind(new BossRankingEntry { countryCode = country, languageCode = "en" });
        Image flag = row.Find("Icon_Flag").GetComponent<Image>();
        Assert.That(flag.enabled, Is.False);
        Assert.That(flag.sprite, Is.Null);
    }

    [Test]
    public void SelectedBoxReplacesDemoHeroAndReusesTheLobbyProfileRenderer()
    {
        Bind(new BossRankingEntry { profileIconId = selectedIcon.IconId });
        UserIcon icon = row.Find("UserProfileIcon").GetComponent<UserIcon>();
        Assert.That(row.Cast<Transform>().Single(child => child.name.StartsWith("Profile_")).gameObject.activeSelf, Is.False);
        Assert.That(icon.Definition, Is.SameAs(selectedIcon));
        Assert.That(icon.mainIcon.sprite, Is.SameAs(selectedIcon.MainIcon));
        Assert.That(icon.mainColor.color, Is.EqualTo(selectedIcon.MainColorTint));
        Assert.That(icon.border.sprite, Is.SameAs(selectedIcon.Border));
        Assert.That(icon.IsUnlocked, Is.True);
        Assert.That(icon.IsEquipped, Is.False);
        Assert.That(icon.GetComponentsInChildren<Graphic>(true).All(graphic => !graphic.raycastTarget), Is.True);
        RectTransform iconRect = (RectTransform)icon.transform;
        RectTransform placeholder = (RectTransform)row.Cast<Transform>().Single(child => child.name.StartsWith("Profile_"));
        Assert.That(iconRect.rect.width * iconRect.localScale.x,
            Is.EqualTo(placeholder.rect.width * placeholder.localScale.x).Within(0.01f));
        Assert.That(icon.mainIcon.rectTransform.rect.width * icon.mainIcon.rectTransform.localScale.x,
            Is.LessThan(iconRect.rect.width), "The box must fit inside its frame without cropping.");

        Bind(new BossRankingEntry { profileIconId = "unknown" });
        Assert.That(row.GetComponentsInChildren<UserIcon>(true).Length, Is.EqualTo(1));
        Assert.That(icon.Definition, Is.SameAs(defaultIcon));
    }

    [Test]
    public void OwnRowUsesNewlyEquippedBoxEvenWhileRankingCacheIsOld()
    {
        Set(popup, "viewerProfile", new UserProfileData { uid = "self", equippedProfileIconId = selectedIcon.IconId });
        Bind(new BossRankingEntry { playerId = "self", profileIconId = defaultIcon.IconId });
        Assert.That(row.Find("UserProfileIcon").GetComponent<UserIcon>().Definition, Is.SameAs(selectedIcon));
        Bind(new BossRankingEntry { playerId = "other", profileIconId = defaultIcon.IconId });
        Assert.That(row.Find("UserProfileIcon").GetComponent<UserIcon>().Definition, Is.SameAs(defaultIcon));
    }

    [Test]
    public void OwnRowUsesTheCurrentNameWhileOtherRowsUseTheRankingResponse()
    {
        Set(popup, "viewerProfile", new UserProfileData { uid = "self", userName = "New name" });
        Bind(new BossRankingEntry { playerId = "self", displayName = "Old name" });
        Assert.That(row.Find("Text_Name").GetComponent<TMP_Text>().text, Is.EqualTo("New name"));
        Bind(new BossRankingEntry { playerId = "other", displayName = "Other player" });
        Assert.That(row.Find("Text_Name").GetComponent<TMP_Text>().text, Is.EqualTo("Other player"));
    }

    [Test]
    public void CountryInTheLocalCacheCannotOverrideServerCountry()
    {
        UserProfileData local = new() { countryCode = "US", languageCode = "en" };
        RemotePlayerProfile projection = RemoteUserProfileProjection.FromLocal(local,
            new RemotePlayerProfile { countryCode = "KR" });
        Assert.That(projection.countryCode, Is.EqualTo("KR"));
        RemoteUserProfileProjection.ApplyToLocalCache(local,
            new RemotePlayerState { playerId = "self", profile = new RemotePlayerProfile { countryCode = "JP" } });
        Assert.That(local.countryCode, Is.EqualTo("JP"));
    }

    void Bind(BossRankingEntry entry) => typeof(BossRankingPopup)
        .GetMethod("BindRow", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(popup, new object[] { row, entry });

    static void Set(object target, string field, object value) => target.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
}
#endif
