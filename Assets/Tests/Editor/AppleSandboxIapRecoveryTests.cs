#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class AppleSandboxIapRecoveryTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Product = "projects.gems.pouch";
    const string Signed = "header.payload.signature";
    string directory;
    RemoteSnapshotSaveOutbox snapshots;
    RemoteAppleIapOutbox purchases;

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "projects-apple-iap-" + Guid.NewGuid().ToString("N"));
        snapshots = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshots"));
        purchases = new RemoteAppleIapOutbox(Path.Combine(directory, "purchases"));
    }
    [TearDown]
    public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    [Test]
    public void StoreProductIdsAreScopedToTheMatchingAppAndBackend()
    {
        const string dev = "com.ninedragonsgames.shootshoothero.dev";
        const string live = "com.komopirates.shootshoothero";
        foreach (string id in GooglePlayTestGemCatalog.ProductIds)
        {
            Assert.That(AppleSandboxPurchaseService.StoreProductId(id, dev, "dev"), Is.EqualTo(id));
            Assert.That(AppleSandboxPurchaseService.StoreProductId(id, live, "live"),
                Is.EqualTo(id.Replace("projects.", "projects.ios.")));
        }
        Assert.That(AppleSandboxPurchaseService.StoreProductId(GooglePlayNoAdsCatalog.ProductId, live, "live"),
            Is.EqualTo("projects.ios.noads.permanent"));
        Assert.That(AppleSandboxPurchaseService.StoreProductId(GooglePlayNoAdsCatalog.UidProductId, live, "live"),
            Is.EqualTo("projects.ios.noads.uid"));
        Assert.That(AppleSandboxPurchaseService.StoreProductId(GooglePlayNoAdsCatalog.UidProductId, dev, "dev"),
            Is.EqualTo("projects.noads.uid"));
        Assert.That(GooglePlayNoAdsCatalog.CheckoutProductId(GooglePlayNoAdsCatalog.ProductId, false),
            Is.EqualTo(GooglePlayNoAdsCatalog.ProductId));
        Assert.That(GooglePlayNoAdsCatalog.CheckoutProductId(GooglePlayNoAdsCatalog.ProductId, true),
            Is.EqualTo(GooglePlayNoAdsCatalog.UidProductId));
        Assert.That(GooglePlayNoAdsCatalog.CheckoutProductId("projects.gems.handful", true),
            Is.EqualTo("projects.gems.handful"));
        Assert.That(AppleSandboxPurchaseService.StoreProductId(Product, live, "dev"), Is.Null);
        Assert.That(AppleSandboxPurchaseService.StoreProductId(Product, dev, "live"), Is.Null);
        Assert.That(AppleSandboxPurchaseService.StoreProductId("projects.unknown", live, "live"), Is.Null);
    }

    [TestCase("dev", "com.ninedragonsgames.shootshoothero.dev", RuntimePlatform.IPhonePlayer, false, true)]
    [TestCase("dev", "com.ninedragonsgames.shootshoothero.dev", RuntimePlatform.OSXEditor, false, true)]
    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.IPhonePlayer, true, true)]
    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.IPhonePlayer, false, false)]
    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.Android, true, false)]
    [TestCase("live", "com.ninedragonsgames.shootshoothero.dev", RuntimePlatform.IPhonePlayer, true, false)]
    [TestCase("other", "com.komopirates.shootshoothero", RuntimePlatform.IPhonePlayer, true, false)]
    public void AppleSandboxRequestAllowsOnlyScopedOfficialLiveIosOrExistingDevRecovery(string environment,
        string applicationId, RuntimePlatform platform, bool capability, bool expected)
    {
        var check = typeof(RemotePlayerDataStore).GetMethod("CanUseAppleSandbox",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(check, Is.Not.Null);
        Assert.That(check.Invoke(null, new object[] { environment, applicationId, platform, capability }),
            Is.EqualTo(expected));
    }

    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.IPhonePlayer, false, true, true)]
    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.IPhonePlayer, false, false, false)]
    [TestCase("live", "com.komopirates.shootshoothero", RuntimePlatform.Android, false, true, false)]
    [TestCase("live", "com.ninedragonsgames.shootshoothero.dev", RuntimePlatform.IPhonePlayer, false, true, false)]
    public void AppleLiveRecoveryRequiresOfficialIosAndServerCapability(string environment, string applicationId,
        RuntimePlatform platform, bool sandbox, bool production, bool expected)
    {
        var check = typeof(RemotePlayerDataStore).GetMethod("CanUseApplePurchase", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(check.Invoke(null, new object[] { environment, applicationId, platform, sandbox, production }), Is.EqualTo(expected));
    }

    [TestCase(true, false, false, true)]
    [TestCase(true, true, false, false)]
    [TestCase(false, true, false, false)]
    [TestCase(true, true, true, true)]
    [TestCase(false, true, true, true)]
    [TestCase(false, false, true, false)]
    public void AppleCheckoutCanBeStoppedWithoutDisablingRecovery(bool sandbox, bool recovery, bool checkout, bool expected)
    {
        var check = typeof(AppleSandboxPurchaseService).GetMethod("CheckoutAllowed", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.That(check.Invoke(null, new object[] { sandbox, recovery, checkout }), Is.EqualTo(expected));
    }

    [Test]
    public void StoreDisconnectionReleasesRestoreAndAccountChangeBlock()
    {
        var owner = new GameObject("Apple restore disconnection test");
        try
        {
            var service = owner.AddComponent<AppleSandboxPurchaseService>();
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            typeof(AppleSandboxPurchaseService).GetField("noAdsRequest", flags).SetValue(service, AppleNoAdsRequest.Restore);
            Assert.That(service.IsRestoringPurchases, Is.True);
            Assert.That(service.BlocksAccountChanges, Is.True);
            typeof(AppleSandboxPurchaseService).GetMethod("OnDisconnected", flags).Invoke(service, new object[] { null });
            Assert.That(service.IsRestoringPurchases, Is.False);
            Assert.That(service.BlocksAccountChanges, Is.False);
            Assert.That(service.State, Is.EqualTo(AppleSandboxPurchaseState.Unavailable));
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void NonApplePopupKeepsOriginalPurchasePositionWithoutRestoreButton()
    {
        var previous = LocalizationSettings.SelectedLocale;
        var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var source = sourceScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<AdFreeShopPopup>(true)).Single();
            var root = new GameObject("Restore test canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(root, preview);
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)root.transform).sizeDelta = new Vector2(1170, 2532);
            var copy = UnityEngine.Object.Instantiate(source.gameObject, root.transform, false);
            copy.SetActive(true);
            var popup = copy.GetComponent<AdFreeShopPopup>();
            var panel = copy.transform.Find("Popup_Ticket");
            var purchase = (RectTransform)panel.Find("Button_Price");
            var original = (RectTransform)source.transform.Find("Popup_Ticket/Button_Price");
            var originalPosition = original.anchoredPosition;
            foreach (string code in new[] { "ko", "en", "ja", "ko" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                popup.Close(); popup.Open();
                Assert.That(panel.Find("Button_RestorePurchases"), Is.Null, code);
                Assert.That(purchase.anchoredPosition, Is.EqualTo(originalPosition), code);
            }
        }
        finally
        {
            LocalizationSettings.SelectedLocale = previous;
            EditorSceneManager.ClosePreviewScene(preview);
            EditorSceneManager.ClosePreviewScene(sourceScene);
        }
    }

    [Test]
    public void JournalSurvivesRestartAndIsScopedToTheOriginalPlayer()
    {
        var entry = purchases.GetOrCreate(Player, Signed, Product);
        purchases.Prepare(entry, Snapshot(5, 3, 11, 22));
        var restarted = new RemoteAppleIapOutbox(Path.Combine(directory, "purchases"));
        Assert.That(restarted.Find(Player, Signed).expectedGems, Is.EqualTo(330));
        Assert.That(restarted.Find(Player, Signed).baselineGem, Is.EqualTo(22));
        Assert.That(restarted.LoadAll("12345678-1234-4234-8234-123456789abd"), Is.Empty);
        Assert.That(Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)[0], Does.Not.Contain(Signed));
        Assert.Throws<InvalidOperationException>(() => restarted.GetOrCreate(Player, "another.signature", Product));
    }

    [Test]
    public async Task LostClaimResponseBlocksSaveThenReplaysWithoutDuplicateGrant()
    {
        var store = new Store { LoseClaimResponse = true };
        var baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshots, appleIapOutbox: purchases);
        Func<Task<RemoteAppleIapClaimResponse>> claim = () => service.ClaimAppleSandboxAsync(Player, Signed, Product, store,
            () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true);
        Assert.ThrowsAsync<IOException>(async () => await claim());
        Assert.That(purchases.HasUnsettled(Player), Is.True);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(Player,
            RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem), state => baseline = state));
        var response = await claim();
        Assert.That(response.replayed, Is.True);
        Assert.That(runtimeGem, Is.EqualTo(350));
        Assert.That(store.ClaimCount, Is.EqualTo(2));
        Assert.That(purchases.Find(Player, Signed).granted, Is.True);
    }

    [Test]
    public async Task AConcurrentSaveWaitsForTheGrantAndPreservesRuntimeChanges()
    {
        var store = new Store { ClaimRelease = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 10, 20);
        int runtimeGold = 11, runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshots, appleIapOutbox: purchases);
        var claim = service.ClaimAppleSandboxAsync(Player, Signed, Product, store, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, runtimeGold, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true);
        runtimeGold = 55;
        var save = service.SaveAsync(Player, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, runtimeGold, runtimeGem), state => baseline = state);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        store.ClaimRelease.SetResult(true);
        await claim;
        await save;
        Assert.That((save.Result.snapshot.wallet.gold, save.Result.snapshot.wallet.gem), Is.EqualTo((55, 350)));
    }

    [Test]
    public void AccountChangeAfterCommitCannotProjectIntoTheNewAccount()
    {
        var store = new Store { ClaimRelease = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 10, 20);
        bool sameAccount = true;
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshots, appleIapOutbox: purchases);
        var claim = service.ClaimAppleSandboxAsync(Player, Signed, Product, store, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => sameAccount);
        sameAccount = false; store.ClaimRelease.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await claim);
        Assert.That(runtimeGem, Is.EqualTo(20));
        Assert.That(purchases.HasUnsettled(Player), Is.True);
    }

    [Test]
    public void MismatchedReceiptKeepsTheJournalAndDoesNotProject()
    {
        var store = new Store { WrongReceipt = true };
        var baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshots, appleIapOutbox: purchases);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.ClaimAppleSandboxAsync(Player,
            Signed, Product, store, () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true));
        Assert.That(runtimeGem, Is.EqualTo(20));
        Assert.That(purchases.HasUnsettled(Player), Is.True);
    }

    static RemoteEconomySnapshotResponse Snapshot(int snapshotVersion, int walletVersion, int gold, int gem) => new()
    {
        snapshotVersion = snapshotVersion, wallet = new RemoteWalletState { version = walletVersion, gold = gold, gem = gem },
        profileState = new RemotePlayerState { playerId = Player, version = 1 }
    };

    sealed class Store : IRemotePlayerSnapshotDataStore, IRemoteAppleIapDataStore
    {
        public int SaveCount, ClaimCount;
        public bool LoseClaimResponse, WrongReceipt;
        public TaskCompletionSource<bool> ClaimRelease;
        RemoteEconomySnapshotResponse serverSnapshot;
        bool granted;
        public Task<RemoteAppleIapStatusResponse> GetAppleIapStatusAsync(RemoteAppleIapStatusRequest request,
            CancellationToken cancellationToken = default) => Task.FromResult(new RemoteAppleIapStatusResponse
            { granted = granted, productId = Product, gems = 330, snapshot = granted ? serverSnapshot : null });
        public Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(RemotePlayerSnapshotSaveRequest request,
            CancellationToken cancellationToken = default)
        {
            SaveCount++;
            serverSnapshot = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(request.snapshot));
            serverSnapshot.snapshotVersion++;
            return Task.FromResult(new RemotePlayerSnapshotSaveResponse
            { requestId = request.requestId, snapshotVersion = serverSnapshot.snapshotVersion, snapshot = serverSnapshot });
        }
        public async Task<RemoteAppleIapClaimResponse> ClaimAppleIapAsync(RemoteAppleIapClaimRequest request,
            CancellationToken cancellationToken = default)
        {
            ClaimCount++;
            if (ClaimRelease != null) await ClaimRelease.Task;
            bool replayed = granted;
            if (!granted)
            {
                serverSnapshot = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(serverSnapshot));
                serverSnapshot.snapshotVersion++; serverSnapshot.wallet.version++; serverSnapshot.wallet.gem += 330;
                granted = true;
            }
            if (LoseClaimResponse) { LoseClaimResponse = false; throw new IOException("lost response"); }
            return new RemoteAppleIapClaimResponse { replayed = replayed, productId = WrongReceipt ? "other" : Product,
                gems = 330, snapshot = serverSnapshot };
        }
    }
}
#endif
