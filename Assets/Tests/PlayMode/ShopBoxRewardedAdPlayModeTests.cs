#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class ShopBoxRewardedAdPlayModeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Private).SetValue(owner, value);

    [TestCase(ShopBoxGrade.Normal, true)]
    [TestCase(ShopBoxGrade.Epic, true)]
    [TestCase(ShopBoxGrade.Normal, false)]
    [TestCase(ShopBoxGrade.Epic, false)]
    public Task AdCallbackGrantsAndSavesOneBoxOnlyWhenEarned(ShopBoxGrade grade, bool earned)
        => VerifyClaim(grade, earned);

    [TestCase(ShopBoxGrade.Normal)]
    [TestCase(ShopBoxGrade.Epic)]
    public Task AdRemovalGrantsAndSavesABoxWithoutAdSettingsOrSdkLoading(ShopBoxGrade grade)
        => VerifyClaim(grade, true, skipAd: true);

    [Test]
    public Task AdRemovalUsesTheSameFixedEnergyRewardAndFivePerDayLimit()
        => VerifyClaim(null, true, skipAd: true);

    [Test]
    public Task AdRemovalDoesNotWaitForAnExistingAdLoad()
        => VerifyClaim(ShopBoxGrade.Normal, true, skipAd: true, loadingAd: true);

    [Test]
    public Task AdRemovalSaveRetryKeepsTheOriginalRollEvenAfterOwnershipIsRevoked()
        => VerifyClaim(ShopBoxGrade.Normal, true, skipAd: true, retrySave: true);

    [Test]
    public Task OwnershipRevokedWhileResolvingRewardsCannotGrantAFreeBox()
        => VerifyClaim(ShopBoxGrade.Normal, true, skipAd: true, revokeBeforeGrant: true);

    static async Task VerifyClaim(ShopBoxGrade? grade, bool earned, bool skipAd = false, bool retrySave = false,
        bool loadingAd = false, bool revokeBeforeGrant = false)
    {
        var state = typeof(BackendSession).GetField("state", Static);
        var handshake = typeof(BackendSession).GetField("handshakeResult", Static);
        object oldState = state.GetValue(null), oldHandshake = handshake.GetValue(null);
        var oldProvider = (IRewardedAdEntitlementProvider)typeof(RewardedAdEntitlements).GetField("provider", Static).GetValue(null);
        var cachedSettings = typeof(RewardedAdSettings).GetField("cachedSettings", Static);
        var settingsAttempted = typeof(RewardedAdSettings).GetField("loadAttempted", Static);
        object oldSettings = cachedSettings.GetValue(null), oldAttempted = settingsAttempted.GetValue(null);
        string directory = Path.Combine(Path.GetTempPath(), "shop-ad-play-" + Guid.NewGuid().ToString("N"));
        var pipeline = new Dictionary<FieldInfo, object>();
        foreach (string name in new[] { "cachedAd", "preparedPlacement", "loadRequest", "initialization", "activeShow", "loadedAt", "retryAfter" })
        {
            var field = typeof(RewardedAdPipeline).GetField(name, Static);
            pipeline.Add(field, field.GetValue(null));
        }
        var assets = new List<UnityEngine.Object>();
        var root = new GameObject("ShopAdCallbackTest");
        root.SetActive(false);
        try
        {
            RewardedAdEntitlements.SetProvider(null);
            state.SetValue(null, BackendSessionState.Bypassed);
            handshake.SetValue(null, null);
            bool energy = !grade.HasValue;
            var currency = root.AddComponent<CurrencyManager>();
            var game = root.AddComponent<GameStateManager>();
            Set(game, "currentState", GameState.Playing); // No SDK preload while constructing the fixture.
            var skills = root.AddComponent<SkillProgressManager>();
            var heroes = root.AddComponent<HeroManager>();
            Set(heroes, "applyOnAwake", false);
            Set(heroes, "heroDataSO", new[] { AssetDatabase.LoadAssetAtPath<HeroData>("Assets/Scripts/Hero/SO/HeroData_Shuri.asset") });
            root.AddComponent<HeroProgressManager>().SetDataStore(new LocalHeroProgressDataStore(directory));
            root.AddComponent<StageProgressManager>().SetDataStore(new LocalStageProgressDataStore(directory));
            root.AddComponent<BoxProgressManager>().SetDataStore(new LocalBoxProgressDataStore(directory));
            root.AddComponent<BoxSkinUnlockService>();
            root.AddComponent<UserProfileManager>().SetDataStore(new LocalUserProfileDataStore(directory));
            skills.SetDataStore(new LocalSkillProgressDataStore(directory));
            var grants = root.AddComponent<ResultRewardGrantService>();
            Set(grants, "currencyManager", currency);
            Set(grants, "skillProgressManager", skills);
            var coordinator = root.AddComponent<PlayerDataCoordinator>();
            Set(coordinator, "currencyManager", currency);
            Set(coordinator, "skillProgressManager", skills);

            var item = ScriptableObject.CreateInstance<RewardItemData>(); assets.Add(item);
            Set(item, "itemId", "shop-ad-reward-test"); Set(item, "itemType", energy ? RewardItemType.Energe : RewardItemType.Gold);
            var entry = new WeightedRewardEntry();
            Set(entry, "item", item); Set(entry, "minCount", 37); Set(entry, "maxCount", 37); Set(entry, "weight", 1);
            var pool = ScriptableObject.CreateInstance<ShopBoxDropPool>(); assets.Add(pool);
            Set(pool, "entries", new[] { entry });
            var box = ScriptableObject.CreateInstance<ShopBoxData>(); assets.Add(box);
            Set(box, "grade", grade ?? ShopBoxGrade.Normal); Set(box, "dropPool", pool);
            var manager = root.AddComponent<ShopBoxManager>();
            manager.currencyManager = currency;
            var page = new GameObject("RewardPage", typeof(RectTransform), typeof(RewardPageColorSet));
            page.transform.SetParent(root.transform); page.SetActive(false);
            manager.rewardPage = page.GetComponent<RewardPageColorSet>();
            manager.itemFrameRoot = page.transform;
            manager.itemFramePrefab = AssetDatabase.LoadAssetAtPath<MailRewardCatalog>("Assets/Resources/MailRewardCatalog.asset").RewardItemFramePrefab;

            var host = new GameObject("AdButton", typeof(RectTransform), typeof(Button), typeof(CanvasGroup));
            host.transform.SetParent(root.transform);
            var ad = host.AddComponent<RewardedAdButton>();
            Set(ad, "currency", currency); Set(ad, "gameState", game); Set(ad, "rewardGrantService", grants);
            Set(ad, "exhaustedVisual", host.GetComponent<CanvasGroup>());
            string placement = energy ? CurrencyManager.EnergyAdPlacementId
                : grade == ShopBoxGrade.Normal ? "shop_box_normal" : "shop_box_epic";
            ad.Configure(placement, energy ? new[] { new RewardItemStack(item, 15) } : Array.Empty<RewardItemStack>(), energy ? 5 : 1);
            if (!energy)
            {
                var source = host.AddComponent<ShopBoxAdButton>();
                Set(source, "boxData", box); Set(source, "boxManager", manager);
            }
            root.SetActive(true);
            // Awake creates default stores; replace them before any test reward or save.
            ICurrencyDataStore walletStore = new LocalCurrencyDataStore(directory);
            if (retrySave)
            {
                walletStore = new FailFirstSave(walletStore);
                Set(coordinator, "maxOperationAttempts", 1);
            }
            currency.SetDataStore(walletStore);
            skills.SetDataStore(new LocalSkillProgressDataStore(directory));
            await currency.EnsureLoadedAsync();
            currency.SetGold(0); currency.SetGem(1000); currency.SetNormalKey(10); currency.SetEpicKey(10); currency.SetEnerge(30);

            var client = new CallbackAdClient();
            RewardedAd nativeAd = null;
            if (!skipAd)
            {
                MobileAdsEventExecutor.Initialize();
                nativeAd = (RewardedAd)Activator.CreateInstance(typeof(RewardedAd),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { client }, null);
            }
            void Seed(string field, object value) => typeof(RewardedAdPipeline).GetField(field, Static).SetValue(null, value);
            Seed("cachedAd", nativeAd);
            Seed("preparedPlacement", new RewardedAdPlacement(placement, RewardedAdSettings.Load().ActiveAdUnitId));
            Seed("loadedAt", Time.realtimeSinceStartupAsDouble);
            Seed("loadRequest", null); Seed("activeShow", null); Seed("retryAfter", 0d);
            Seed("initialization", Task.FromResult(false)); // Subsequent preload cannot contact the SDK.
            object sdkInitialization = typeof(RewardedAdPipeline).GetField("initialization", Static).GetValue(null);
            object pendingLoad = loadingAd ? new object() : null;
            if (skipAd)
            {
                // Even missing central settings must not require a load or prevent a verified claim.
                if (!loadingAd) { cachedSettings.SetValue(null, null); settingsAttempted.SetValue(null, true); }
                Seed("loadRequest", pendingLoad);
                if (loadingAd)
                {
                    Set(game, "currentState", GameState.Ready);
                    ad.Refresh();
                    Assert.That(ad.CanInteract, Is.False);
                }
                RewardedAdEntitlements.SetProvider(new AdRemovalProvider());
                if (loadingAd) Assert.That(host.GetComponent<Button>().interactable, Is.True,
                    "Ownership changes should refresh an already visible loading button immediately.");
                foreach (var blocked in new[] { GameState.Playing, GameState.Paused, GameState.Clear, GameState.GameOver })
                {
                    Set(game, "currentState", blocked);
                    Assert.That(ad.CanInteract, Is.False, blocked.ToString());
                    await ad.WatchAdAsync();
                    Assert.That(currency.Gold, Is.Zero);
                    Assert.That(currency.NowEnerge, Is.EqualTo(30));
                }
            }
            if (revokeBeforeGrant)
                ad.SetRewardSource(() =>
                {
                    RewardedAdEntitlements.SetProvider(null);
                    return box.RollRewards(1, false);
                }, rewards => manager.ShowRewardedBoxRewards(box, rewards));
            Set(game, "currentState", GameState.Ready);
            ad.Refresh();
            Assert.That(ad.CanInteract, Is.True);
            ad.PrepareAd();
            Task claim = ad.WatchAdAsync();
            Assert.That(client.Shows, Is.EqualTo(skipAd ? 0 : 1));
            if (!skipAd)
            {
                Assert.That(currency.Gold, Is.Zero, "Showing alone must not grant a box.");
                client.Complete(earned);
            }
            if (revokeBeforeGrant)
            {
                Assert.CatchAsync<OperationCanceledException>(async () => await claim);
                Assert.That(currency.Gold, Is.Zero);
                Assert.That(ad.RemainingToday, Is.EqualTo(1));
                Assert.That(ad.HasPendingSave, Is.False);
                Assert.That(page.activeSelf, Is.False);
                return;
            }
            if (retrySave)
            {
                Assert.ThrowsAsync<IOException>(async () => await claim);
                Assert.That(ad.HasPendingSave, Is.True);
                Assert.That(page.activeSelf, Is.False);
                Set(entry, "minCount", 99); Set(entry, "maxCount", 99);
                RewardedAdEntitlements.SetProvider(null);
                Assert.That(ad.CanInteract, Is.True, "A previously earned save must remain retryable without ownership or an ad ID.");
                claim = ad.WatchAdAsync();
            }
            Assert.That(await Task.WhenAny(claim, Task.Delay(10000)), Is.SameAs(claim));
            await claim;
            Assert.That(currency.Gold, Is.EqualTo(earned && !energy ? 37 : 0));
            Assert.That(currency.NowEnerge, Is.EqualTo(earned && energy ? 45 : 30));
            Assert.That(currency.Gem, Is.EqualTo(1000));
            Assert.That(currency.NormalKey, Is.EqualTo(10));
            Assert.That(currency.EpicKey, Is.EqualTo(10));
            Assert.That(ad.RemainingToday, Is.EqualTo((energy ? 5 : 1) - (earned ? 1 : 0)));
            Assert.That(page.activeSelf, Is.EqualTo(earned && !energy));
            Assert.That(host.GetComponent<CanvasGroup>().alpha, Is.EqualTo(earned && !energy ? 0.45f : 1f).Within(0.001f));
            if (skipAd)
            {
                Assert.That(typeof(RewardedAdPipeline).GetField("initialization", Static).GetValue(null), Is.SameAs(sdkInitialization));
                Assert.That(typeof(RewardedAdPipeline).GetField("loadRequest", Static).GetValue(null), Is.SameAs(pendingLoad));
                Assert.That(typeof(RewardedAdPipeline).GetField("cachedAd", Static).GetValue(null), Is.Null);
            }
            if (earned)
            {
                await currency.LoadAsync();
                Assert.That(currency.Gold, Is.EqualTo(energy ? 0 : 37));
                Assert.That(currency.NowEnerge, Is.EqualTo(energy ? 45 : 30));
                if (!energy)
                {
                    Assert.That(ad.RemainingToday, Is.Zero);
                    page.SetActive(false);
                    await ad.WatchAdAsync();
                    Assert.That(client.Shows, Is.EqualTo(skipAd ? 0 : 1));
                }
            }
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            RewardedAdEntitlements.SetProvider(null);
            foreach (var asset in assets) UnityEngine.Object.DestroyImmediate(asset);
            foreach (var saved in pipeline) saved.Key.SetValue(null, saved.Value);
            state.SetValue(null, oldState); handshake.SetValue(null, oldHandshake);
            cachedSettings.SetValue(null, oldSettings); settingsAttempted.SetValue(null, oldAttempted);
            if (oldProvider != null) RewardedAdEntitlements.SetProvider(oldProvider);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    sealed class AdRemovalProvider : IRewardedAdEntitlementProvider
    {
        public event Action Changed { add { } remove { } }
        public bool IsResolved => true;
        public bool IsOwned => true;
        public bool CanSkipAd(string placementId) => true;
    }

    sealed class FailFirstSave : ICurrencyDataStore
    {
        readonly ICurrencyDataStore inner;
        bool failed;
        public FailFirstSave(ICurrencyDataStore inner) => this.inner = inner;
        public Task<CurrencyData> LoadAsync(CancellationToken token = default) => inner.LoadAsync(token);
        public Task SaveAsync(CurrencyData data, CancellationToken token = default)
        {
            if (!failed) { failed = true; return Task.FromException(new IOException("save unavailable")); }
            return inner.SaveAsync(data, token);
        }
    }

    // Actual RewardedAd/RewardedAdPipeline callbacks, with no video playback or network request.
    internal sealed class CallbackAdClient : IRewardedAdClient
    {
        public int Shows { get; private set; }
        public long PlacementId { get; set; }
        public event Action<Reward> OnUserEarnedReward;
        public event Action OnAdDidDismissFullScreenContent;
        public event Action OnAdLoaded { add { } remove { } }
        public event Action<LoadAdErrorClientEventArgs> OnAdFailedToLoad { add { } remove { } }
        public event Action<AdValue> OnPaidEvent { add { } remove { } }
        public event Action<AdErrorClientEventArgs> OnAdFailedToPresentFullScreenContent { add { } remove { } }
        public event Action OnAdDidPresentFullScreenContent { add { } remove { } }
        public event Action OnAdDidRecordImpression { add { } remove { } }
        public event Action OnAdClicked { add { } remove { } }
        public void CreateRewardedAd() { }
        public void LoadAd(string unit, AdRequest request) { }
        public Reward GetRewardItem() => new() { Type = "test", Amount = 1 };
        public void Show() => Shows++;
        public string GetAdUnitID() => "test";
        public bool IsAdAvailable(string unit) => false;
        public IRewardedAdClient PollAd(string unit) => null;
        public void SetServerSideVerificationOptions(ServerSideVerificationOptions options) { }
        public IResponseInfoClient GetResponseInfoClient() => null;
        public void DestroyRewardedAd() { }
        public void Complete(bool earned)
        {
            if (earned)
            {
                Earn();
                Earn(); // A duplicate must still grant only once.
            }
            Close();
        }
        public void Earn() => OnUserEarnedReward?.Invoke(GetRewardItem());
        public void Close() => OnAdDidDismissFullScreenContent?.Invoke();
    }
}
#endif
