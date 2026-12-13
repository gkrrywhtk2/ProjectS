#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ShopBoxRewardedAdTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> created = new();
    GameObject root;
    CurrencyManager currency;
    string directory;
    object previousState, previousHandshake;

    [SetUp]
    public async Task SetUp()
    {
        previousState = typeof(BackendSession).GetField("state", Static).GetValue(null);
        previousHandshake = typeof(BackendSession).GetField("handshakeResult", Static).GetValue(null);
        typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.Bypassed);
        typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null, null);
        directory = Path.Combine(Path.GetTempPath(), "shop-box-ads-" + Guid.NewGuid().ToString("N"));
        root = new GameObject("ShopBoxAdTests");
        root.SetActive(false);
        currency = root.AddComponent<CurrencyManager>();
        currency.SetDataStore(new LocalCurrencyDataStore(directory));
        await currency.EnsureLoadedAsync();
        currency.SetGem(1000);
        currency.SetNormalKey(10);
        currency.SetEpicKey(10);
    }

    [TearDown]
    public void TearDown()
    {
        for (int index = created.Count - 1; index >= 0; index--)
            if (created[index] != null) UnityEngine.Object.DestroyImmediate(created[index]);
        created.Clear();
        UnityEngine.Object.DestroyImmediate(root);
        typeof(BackendSession).GetField("state", Static).SetValue(null, previousState);
        typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null, previousHandshake);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Test]
    public void MainAdButtonsUseIndependentOnePerDayPlacementsAndKeepPaidButtons()
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            Transform canvas = scene.GetRootGameObjects().Single(item => item.name == "UIRoot").transform.Find("Canvas");
            var manager = canvas.Find("Shop").GetComponent<ShopBoxManager>();
            foreach (var item in new[] {
                ("NormalBox", ProjectSShopBoxRewardedAdInstaller.NormalPlacement, manager.normalBoxData, "NormalBoxShowTapItnow"),
                ("EpicBox", ProjectSShopBoxRewardedAdInstaller.EpicPlacement, manager.epicBoxData, "EpicBoxShowTapItnow") })
            {
                Transform card = canvas.Find(ProjectSShopBoxDropInfoInstaller.BoxCards + item.Item1);
                RewardedAdButton ad = card.GetComponentsInChildren<RewardedAdButton>(true).Single();
                Assert.That(ad.PlacementId, Is.EqualTo(item.Item2));
                Assert.That(ad.DailyLimit, Is.EqualTo(0));
                Assert.That(ad.CooldownSeconds, Is.EqualTo(item.Item2 == ProjectSShopBoxRewardedAdInstaller.EpicPlacement ? 7200 : 3600));
                Assert.That(ad.GetComponent<ShopBoxAdButton>().BoxData, Is.SameAs(item.Item3));
                var button = ad.GetComponent<Button>();
                Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1));
                Assert.That(button.onClick.GetPersistentTarget(0), Is.SameAs(ad));
                Assert.That(button.onClick.GetPersistentMethodName(0), Is.EqualTo("WatchAd"));
                Assert.That(ad.GetComponent<CanvasGroup>(), Is.Not.Null);
                var config = new SerializedObject(ad);
                Assert.That(config.FindProperty("exhaustedVisual").objectReferenceValue, Is.SameAs(ad.GetComponent<CanvasGroup>()));
                Assert.That(config.FindProperty("buttonText").objectReferenceValue, Is.Null);
                Assert.That(card.GetComponentsInChildren<Button>(true).Count(candidate =>
                    Enumerable.Range(0, candidate.onClick.GetPersistentEventCount())
                        .Any(index => candidate.onClick.GetPersistentMethodName(index) == item.Item4)), Is.EqualTo(1));
            }
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    [Test]
    public async Task BoxQuotasPersistSeparatelyAndRestoreOpacityAtNextKoreanDay()
    {
        DateTimeOffset now = new(2026, 11, 7, 3, 0, 0, TimeSpan.Zero);
        Set(currency, "resourceServerTime", now.ToUnixTimeSeconds());
        Set(currency, "resourceServerTimeReceivedAt", Time.realtimeSinceStartupAsDouble);
        RewardedAdButton normal = CreateAd(ProjectSShopBoxRewardedAdInstaller.NormalPlacement);
        RewardedAdButton epic = CreateAd(ProjectSShopBoxRewardedAdInstaller.EpicPlacement);
        string day = DailyDealsCalendar.GetDayKey(now);
        Assert.That(currency.TryRecordRewardedAdClaim(normal.PlacementId, day, 1), Is.True);
        await currency.SaveAsync();
        await currency.LoadAsync();
        normal.Refresh(); epic.Refresh();
        Assert.That(normal.RemainingToday, Is.Zero);
        Assert.That(normal.GetComponent<Button>().interactable, Is.False);
        Assert.That(normal.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.45f).Within(0.001f));
        Assert.That(epic.RemainingToday, Is.EqualTo(1));
        Assert.That(epic.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
        Assert.That(currency.TryRecordRewardedAdClaim(normal.PlacementId, day, 1), Is.False);
        Assert.That(currency.TryRecordRewardedAdClaim(epic.PlacementId, day, 1), Is.True);
        epic.Refresh();
        Assert.That(epic.GetComponent<CanvasGroup>().alpha, Is.EqualTo(0.45f).Within(0.001f));
        Set(currency, "resourceServerTime", now.AddDays(1).ToUnixTimeSeconds());
        Set(currency, "resourceServerTimeReceivedAt", Time.realtimeSinceStartupAsDouble);
        normal.Refresh(); epic.Refresh();
        Assert.That(normal.RemainingToday, Is.EqualTo(1));
        Assert.That(epic.RemainingToday, Is.EqualTo(1));
        Assert.That(normal.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
        Assert.That(epic.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
    }

    [TestCase("Normal")]
    [TestCase("Epic")]
    public void BoxRewardSourceRollsOnceWithoutSpendingHeldKeysOrGems(string grade)
    {
        ShopBoxData box = Box(grade);
        var host = new GameObject("BoxSource", typeof(RectTransform), typeof(Button));
        host.transform.SetParent(root.transform);
        var source = host.AddComponent<ShopBoxAdButton>();
        Set(source, "boxData", box);
        UnityEngine.Random.State random = UnityEngine.Random.state;
        try
        {
            var rewards = (IReadOnlyList<RewardItemStack>)typeof(ShopBoxAdButton)
                .GetMethod("RollRewards", Private).Invoke(source, null);
            Assert.That(rewards, Has.Count.EqualTo(1));
            Assert.That(rewards[0].IsValid, Is.True);
            Assert.That(currency.Gem, Is.EqualTo(1000));
            Assert.That(currency.NormalKey, Is.EqualTo(10));
            Assert.That(currency.EpicKey, Is.EqualTo(10));
        }
        finally { UnityEngine.Random.state = random; }
    }

    [TestCase("Normal")]
    [TestCase("Epic")]
    public void SavedRewardPresentationDoesNotGrantOrChargeAgain(string grade)
    {
        var host = new GameObject("BoxPresentation"); created.Add(host);
        var manager = host.AddComponent<ShopBoxManager>();
        manager.currencyManager = currency;
        var page = new GameObject("RewardPage", typeof(RewardPageColorSet)); created.Add(page);
        manager.rewardPage = page.GetComponent<RewardPageColorSet>();
        var background = new GameObject("Background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(page.transform);
        manager.rewardPage.background = background.GetComponent<Image>();
        manager.rewardPage.normals = new[] { Color.blue };
        manager.rewardPage.epics = new[] { Color.magenta };
        page.SetActive(false);
        var cards = new GameObject("Cards", typeof(RectTransform)); cards.transform.SetParent(page.transform);
        manager.itemFrameRoot = cards.transform;
        var catalog = AssetDatabase.LoadAssetAtPath<MailRewardCatalog>("Assets/Resources/MailRewardCatalog.asset");
        manager.itemFramePrefab = catalog.RewardItemFramePrefab;
        manager.tapitnow = new GameObject("NormalCover", typeof(RectTransform), typeof(Button));
        manager.tapitnow.transform.SetParent(host.transform); manager.tapitnow.SetActive(false);
        manager.epicTapitnow = new GameObject("EpicCover", typeof(RectTransform), typeof(Button));
        manager.epicTapitnow.transform.SetParent(host.transform); manager.epicTapitnow.SetActive(false);
        var cover = grade == "Normal" ? manager.tapitnow : manager.epicTapitnow;
        var rewards = new[] { new RewardItemStack(catalog.Find("gold"), 100) };
        int gold = currency.Gold;
        Assert.That(manager.ShowRewardedBoxRewards(Box(grade), rewards), Is.True);
        Assert.That(cover.activeSelf, Is.True);
        Assert.That(cover.GetComponent<Button>().interactable, Is.True);
        Assert.That(page.activeSelf, Is.False, "Saved ad rewards must wait for a cover tap.");
        for (int i = 0; i < 30; i++) typeof(ShopBoxManager).GetMethod("LateUpdate", Private).Invoke(manager, null);
        Assert.That(cover.activeSelf, Is.True);
        Assert.That(manager.ShowRewardedBoxRewards(Box(grade), rewards), Is.False);
        host.SetActive(false);
        typeof(ShopBoxManager).GetMethod("OnDisable", Private).Invoke(manager, null);
        host.SetActive(true);
        typeof(ShopBoxManager).GetMethod("OnEnable", Private).Invoke(manager, null);
        Assert.That(cover.activeSelf, Is.True, "A temporarily hidden shop restores the pending cover.");
        host.SetActive(false);
        typeof(ShopBoxManager).GetMethod("OnDisable", Private).Invoke(manager, null);
        typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.NotStarted);
        host.SetActive(true);
        typeof(ShopBoxManager).GetMethod("OnEnable", Private).Invoke(manager, null);
        Assert.That(cover.activeSelf, Is.False, "A previous account's pending cover must not appear after an account change.");
        typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.Bypassed);
        Assert.That(manager.ShowRewardedBoxRewards(Box(grade), rewards), Is.True);
        if (grade == "Normal") manager.EpicBoxPlayAnim(); else manager.NormalBoxPlayAnim();
        Assert.That(cover.activeSelf, Is.True, "The other cover cannot start the presentation.");
        if (grade == "Normal") manager.NormalBoxPlayAnim(); else manager.EpicBoxPlayAnim();
        Assert.That(page.activeSelf, Is.True);
        Assert.That(manager.rewardPage.background.color, Is.EqualTo(grade == "Normal" ? Color.blue : Color.magenta));
        Assert.That(cards.transform.childCount, Is.EqualTo(1));
        if (grade == "Normal") manager.NormalBoxPlayAnim(); else manager.EpicBoxPlayAnim();
        Assert.That(cards.transform.childCount, Is.EqualTo(1), "Repeated taps cannot duplicate rewards.");
        Assert.That(manager.ShowRewardedBoxRewards(Box(grade), rewards), Is.False);
        Assert.That(currency.Gold, Is.EqualTo(gold));
        Assert.That(currency.Gem, Is.EqualTo(1000));
        Assert.That(currency.NormalKey, Is.EqualTo(10));
        Assert.That(currency.EpicKey, Is.EqualTo(10));
    }

    [Test]
    public void DifferentPlacementsSharePreparationOfTheSameAdUnit()
    {
        FieldInfo prepared = typeof(RewardedAdPipeline).GetField("preparedPlacement", Static);
        FieldInfo request = typeof(RewardedAdPipeline).GetField("loadRequest", Static);
        FieldInfo state = typeof(BackendSession).GetField("state", Static);
        object oldState = state.GetValue(null);
        object oldPrepared = prepared.GetValue(null), oldRequest = request.GetValue(null);
        try
        {
            // Editor builds with a production/development app ID require a ready session to request ads.
            state.SetValue(null, BackendSessionState.Ready);
            prepared.SetValue(null, new RewardedAdPlacement("shop_box_normal", "shared-unit"));
            request.SetValue(null, new object());
            Assert.That(RewardedAdPipeline.GetAvailability(new RewardedAdPlacement("shop_box_epic", "shared-unit")),
                Is.EqualTo(RewardedAdAvailability.Loading));
            Assert.That(RewardedAdPipeline.GetAvailability(new RewardedAdPlacement("other", "different-unit")),
                Is.EqualTo(RewardedAdAvailability.Idle));
        }
        finally { prepared.SetValue(null, oldPrepared); request.SetValue(null, oldRequest); state.SetValue(null, oldState); }
    }

    RewardedAdButton CreateAd(string placement)
    {
        var host = new GameObject(placement, typeof(RectTransform), typeof(Button), typeof(CanvasGroup));
        host.transform.SetParent(root.transform);
        var ad = host.AddComponent<RewardedAdButton>();
        Set(ad, "currency", currency);
        Set(ad, "exhaustedVisual", host.GetComponent<CanvasGroup>());
        ad.Configure(placement, Array.Empty<RewardItemStack>(), 1);
        return ad;
    }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    static ShopBoxData Box(string grade) => AssetDatabase.LoadAssetAtPath<ShopBoxData>("Assets/Scripts/Shop/ShopBox/Data/" + grade + "ShopBox.asset");
}
#endif
