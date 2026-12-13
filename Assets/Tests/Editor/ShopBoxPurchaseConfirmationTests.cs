#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Threading;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class ShopBoxPurchaseConfirmationTests
{
    const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> created = new();
    GameObject root, popup;
    ShopManager shop;
    ShopBoxManager boxes;
    CurrencyManager currency;
    object previousState, previousHandshake;
    object previousCacheDirectory;
    string directory;
    UnityEngine.Random.State random;

    [SetUp]
    public async Task SetUp()
    {
        previousState = typeof(BackendSession).GetField("state", StaticFields).GetValue(null);
        previousHandshake = typeof(BackendSession).GetField("handshakeResult", StaticFields).GetValue(null);
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, BackendSessionState.Bypassed);
        typeof(BackendSession).GetField("handshakeResult", StaticFields).SetValue(null, null);
        random = UnityEngine.Random.state;
        directory = Path.Combine(Path.GetTempPath(), "shop-box-confirm-" + Guid.NewGuid().ToString("N"));
        var cacheDirectory = typeof(PlayerDataCacheDirectory).GetField("ValidationDirectory", StaticFields);
        previousCacheDirectory = cacheDirectory.GetValue(null);
        cacheDirectory.SetValue(null, directory);
        root = new GameObject("BoxPurchaseConfirmationTests");
        currency = root.AddComponent<CurrencyManager>();
        currency.SetDataStore(new LocalCurrencyDataStore(directory));
        await currency.EnsureLoadedAsync();
        currency.SetGold(0);
        currency.SetGem(1000);
        currency.SetNormalKey(0);
        currency.SetEpicKey(0);
        var heroes = root.AddComponent<HeroManager>();
        Set(heroes, "applyOnAwake", false);
        Set(heroes, "heroDataSO", new[] { AssetDatabase.LoadAssetAtPath<HeroData>("Assets/Scripts/Hero/SO/HeroData_Shuri.asset") });
        root.AddComponent<HeroProgressManager>().SetDataStore(new LocalHeroProgressDataStore(directory));
        root.AddComponent<SkillProgressManager>().SetDataStore(new LocalSkillProgressDataStore(directory));
        root.AddComponent<StageProgressManager>().SetDataStore(new LocalStageProgressDataStore(directory));
        root.AddComponent<BoxProgressManager>().SetDataStore(new LocalBoxProgressDataStore(directory));
        root.AddComponent<UserProfileManager>().SetDataStore(new LocalUserProfileDataStore(directory));
        root.AddComponent<BoxSkinUnlockService>();
        var coordinator = root.AddComponent<PlayerDataCoordinator>();
        Set(coordinator, "currencyManager", currency);
        Set(coordinator, "heroManager", heroes);
        Set(coordinator, "maxOperationAttempts", 1);
        popup = new GameObject("Confirmation");
        popup.transform.SetParent(root.transform);
        popup.SetActive(false);
        shop = root.AddComponent<ShopManager>();
        shop.confirmUI = popup;
        boxes = root.AddComponent<ShopBoxManager>();
        boxes.currencyManager = currency;
        boxes.tapitnow = Cover("NormalCover");
        boxes.epicTapitnow = Cover("EpicCover");
        var grant = root.AddComponent<ResultRewardGrantService>();
        Set(grant, "currencyManager", currency);
        Set(boxes, "rewardGrantService", grant);
        boxes.normalBoxData = Box(ShopBoxGrade.Normal, 80);
        boxes.epicBoxData = Box(ShopBoxGrade.Epic, 300);
    }

    [TearDown]
    public void TearDown()
    {
        if (root != null) UnityEngine.Object.DestroyImmediate(root);
        foreach (var item in created) if (item != null) UnityEngine.Object.DestroyImmediate(item);
        created.Clear();
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, previousState);
        typeof(BackendSession).GetField("handshakeResult", StaticFields).SetValue(null, previousHandshake);
        typeof(PlayerDataCacheDirectory).GetField("ValidationDirectory", StaticFields).SetValue(null, previousCacheDirectory);
        UnityEngine.Random.state = random;
        if (directory != null && Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void BoxButtonsOpenConfirmationAndCancelDoesNotCharge(bool epic, bool keys)
    {
        SetKeys(epic, keys ? 2 : 0);
        Open(epic);
        Assert.That(popup.activeSelf, Is.True);
        AssertBalances(1000, keys ? 2 : 0, epic, 0);
        shop.CloseDailyDealConfirmation();
        Assert.That(popup.activeSelf, Is.False);
        shop.ConfirmDailyDealPurchase();
        AssertBalances(1000, keys ? 2 : 0, epic, 0);
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task ConfirmSavesRewardsBeforeCoverAndTapDoesNotChargeAgain(bool epic, bool keys)
    {
        SetKeys(epic, keys ? 2 : 0);
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        Assert.That(popup.activeSelf, Is.False);
        Assert.That((epic ? boxes.epicTapitnow : boxes.tapitnow).activeSelf, Is.True);
        AssertBalances(keys ? 1000 : 1000 - (epic ? 300 : 80), 0, epic, keys ? 2 : 1);
        await currency.LoadAsync();
        AssertBalances(keys ? 1000 : 1000 - (epic ? 300 : 80), 0, epic, keys ? 2 : 1);
        Tap(epic);
        Tap(epic);
        AssertBalances(keys ? 1000 : 1000 - (epic ? 300 : 80), 0, epic, keys ? 2 : 1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ConfirmedCoverStaysVisibleWithoutTouchAfterPurchase(bool epic)
    {
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        var cover = epic ? boxes.epicTapitnow : boxes.tapitnow;
        Assert.That(cover.activeSelf, Is.True);
        Assert.That(cover.GetComponent<Button>().interactable, Is.True);
        Set(boxes, "firstFrameDeadline", -1f);
        for (int i = 0; i < 30; i++)
            typeof(ShopBoxManager).GetMethod("LateUpdate", InstanceFields).Invoke(boxes, null);
        Assert.That(cover.activeSelf, Is.True);
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PaymentMethodChangeWhilePopupOpenNeverSpendsAnotherCurrency(bool epic)
    {
        SetKeys(epic, 2);
        Open(epic);
        SetKeys(epic, 0);
        shop.ConfirmDailyDealPurchase();
        AssertBalances(1000, 0, epic, 0);

        Open(epic);
        SetKeys(epic, 2);
        shop.ConfirmDailyDealPurchase();
        AssertBalances(1000, 2, epic, 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void KeyCountChangeWhilePopupOpenDoesNotConsumeKeys(bool epic)
    {
        SetKeys(epic, 2);
        Open(epic);
        SetKeys(epic, 1);
        shop.ConfirmDailyDealPurchase();
        AssertBalances(1000, 1, epic, 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PaymentMethodChangeWhileWaitingForTapDoesNotChargeAgain(bool epic)
    {
        SetKeys(epic, 2);
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        SetKeys(epic, 2);
        Tap(epic);
        AssertBalances(1000, 2, epic, 2);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void KeyCountChangeWhileWaitingForTapDoesNotConsumeMoreKeys(bool epic)
    {
        SetKeys(epic, 2);
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        SetKeys(epic, 1);
        Tap(epic);
        AssertBalances(1000, 1, epic, 2);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SessionChangeWhilePopupOpenDoesNotCharge(bool epic)
    {
        Open(epic);
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, BackendSessionState.NotStarted);
        shop.ConfirmDailyDealPurchase();
        AssertBalances(1000, 0, epic, 0);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SessionChangeWhileWaitingForTapDoesNotChargeAgain(bool epic)
    {
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        typeof(BackendSession).GetField("state", StaticFields).SetValue(null, BackendSessionState.NotStarted);
        Tap(epic);
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void DisablingShopRestoresPaidCoverWithoutChargingAgain(bool epic)
    {
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        Assert.That((epic ? boxes.epicTapitnow : boxes.tapitnow).activeSelf, Is.True);
        typeof(ShopBoxManager).GetMethod("OnDisable", InstanceFields).Invoke(boxes, null);
        Assert.That((epic ? boxes.epicTapitnow : boxes.tapitnow).activeSelf, Is.False);
        typeof(ShopBoxManager).GetMethod("OnEnable", InstanceFields).Invoke(boxes, null);
        Assert.That((epic ? boxes.epicTapitnow : boxes.tapitnow).activeSelf, Is.True);
        Tap(epic);
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task FailedSaveRetriesOriginalPurchaseBeforeShowingCover(bool epic)
    {
        Set(currency, "dataStore", new FailFirstSave(new LocalCurrencyDataStore(directory)));
        Open(epic);
        shop.ConfirmDailyDealPurchase();
        var cover = epic ? boxes.epicTapitnow : boxes.tapitnow;
        Assert.That(cover.activeSelf, Is.False, "Do not show the box before the save succeeds.");
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
        Open(epic); // Retry the original save, without another roll or payment.
        Assert.That(cover.activeSelf, Is.True);
        await currency.LoadAsync();
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
        Tap(epic);
        AssertBalances(1000 - (epic ? 300 : 80), 0, epic, 1);
    }

    sealed class FailFirstSave : ICurrencyDataStore
    {
        readonly ICurrencyDataStore inner;
        bool failed;
        public FailFirstSave(ICurrencyDataStore inner) { this.inner = inner; }
        public Task<CurrencyData> LoadAsync(CancellationToken token = default) => inner.LoadAsync(token);
        public Task SaveAsync(CurrencyData data, CancellationToken token = default)
        {
            if (!failed) { failed = true; return Task.FromException(new IOException("Isolated save failure")); }
            return inner.SaveAsync(data, token);
        }
    }

    [Test]
    public void SharedConfirmationClearsOldBoxCallbackOnCancelOrGoldOffer()
    {
        int calls = 0;
        shop.OpenBoxPurchaseConfirmation(() => calls++);
        shop.CloseDailyDealConfirmation();
        shop.ConfirmDailyDealPurchase();
        Assert.That(calls, Is.Zero);
        shop.OpenBoxPurchaseConfirmation(() => calls++);
        var product = AssetDatabase.LoadAssetAtPath<ShopCurrencyProduct>("Assets/Data/Shop/CurrencyProducts/gold_pouch.asset");
        Assert.That(product, Is.Not.Null);
        shop.OpenGoldPackConfirmation(product);
        shop.CloseDailyDealConfirmation();
        shop.ConfirmDailyDealPurchase();
        Assert.That(calls, Is.Zero);
    }

    [Test]
    public void DailyOfferReplacesThePendingBoxCallback()
    {
        int calls = 0;
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        Assert.That(definition, Is.Not.Null);
        var offer = definition.GuaranteedItems.First(item => item != null && item.IsValid);
        shop.OpenBoxPurchaseConfirmation(() => calls++);
        shop.OpenDailyDealConfirmation(offer);
        Assert.That(popup.activeSelf, Is.True);
        Assert.That(typeof(ShopManager).GetField("pendingPurchase", InstanceFields).GetValue(shop), Is.SameAs(offer));
        shop.CloseDailyDealConfirmation();
        shop.ConfirmDailyDealPurchase();
        Assert.That(calls, Is.Zero);
    }

    void Open(bool epic)
    {
        if (epic) boxes.EpicBoxShowTapItnow();
        else boxes.NormalBoxShowTapItnow();
    }

    void Tap(bool epic)
    {
        if (epic) boxes.EpicBoxPlayAnim();
        else boxes.NormalBoxPlayAnim();
    }

    GameObject Cover(string name)
    {
        var cover = new GameObject(name, typeof(RectTransform), typeof(Button));
        cover.transform.SetParent(root.transform, false);
        cover.SetActive(false);
        return cover;
    }

    void SetKeys(bool epic, int count)
    {
        if (epic) currency.SetEpicKey(count); else currency.SetNormalKey(count);
    }

    void AssertBalances(int gem, int keys, bool epic, int gold)
    {
        Assert.That(currency.Gem, Is.EqualTo(gem));
        Assert.That(epic ? currency.EpicKey : currency.NormalKey, Is.EqualTo(keys));
        Assert.That(currency.Gold, Is.EqualTo(gold));
    }

    ShopBoxData Box(ShopBoxGrade grade, int price)
    {
        var gold = ScriptableObject.CreateInstance<RewardItemData>(); created.Add(gold);
        var entry = new WeightedRewardEntry(); Set(entry, "item", gold);
        var pool = ScriptableObject.CreateInstance<ShopBoxDropPool>(); created.Add(pool);
        Set(pool, "entries", new[] { entry });
        var box = ScriptableObject.CreateInstance<ShopBoxData>(); created.Add(box);
        Set(box, "grade", grade); Set(box, "gemPrice", price); Set(box, "dropPool", pool);
        return box;
    }

    static void Set(object target, string field, object value)
        => target.GetType().GetField(field, InstanceFields).SetValue(target, value);
}
#endif
