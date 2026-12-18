#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Purchasing;

public sealed class GooglePlayIapRecoveryTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    string directory;
    RemoteSnapshotSaveOutbox snapshotOutbox;
    RemoteGooglePlayIapOutbox purchaseOutbox;

    sealed class ReceiptBoundaryReached : Exception { }
    sealed class ReceiptBoundaryCredentials : IAwsCredentialProvider
    {
        public int Calls;
        public Task<AwsTemporaryCredentials> GetCredentialsAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromException<AwsTemporaryCredentials>(new ReceiptBoundaryReached());
        }
    }

    sealed class GoogleInfo : IOrderInfo, IGoogleOrderInfo
    {
        public IAppleOrderInfo Apple => null;
        public IGoogleOrderInfo Google => this;
        public IPaymentProvidersOrderInfo PaymentProviders => null;
        public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
        public string Receipt => "";
        public string TransactionID => "test-token";
        public string ObfuscatedAccountId { get; set; }
        public string ObfuscatedProfileId { get; set; }
        public string OrderId => null;
        public string PurchaseToken => TransactionID;
    }

    static ConfirmedOrder NoAdsOrder(string owner, string productId = GooglePlayNoAdsCatalog.ProductId)
    {
        var definition = new ProductDefinition(productId, productId == GooglePlayNoAdsCatalog.UidProductId
            ? ProductType.Consumable : ProductType.NonConsumable);
        var constructor = typeof(Product).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(ProductDefinition), typeof(ProductMetadata), typeof(bool) }, null);
        var product = (Product)constructor.Invoke(new object[] {
            definition, new ProductMetadata("$4.99", "Test", "Test", "USD", 4.99m), true });
        return new ConfirmedOrder(new Cart(product), new GoogleInfo { ObfuscatedAccountId = owner });
    }

    [Test]
    public void GoogleRestoreSelectsOnlyTheCurrentGameAccount()
    {
        string owner = RemoteGooglePlayIapOutbox.AccountIdForPlayer(Player);
        string friend = RemoteGooglePlayIapOutbox.AccountIdForPlayer("12345678-1234-4234-8234-123456789abd");
        var check = typeof(GooglePlayTestPurchaseService).GetMethod("IsNoAdsOrderForAccount",
            BindingFlags.Static | BindingFlags.NonPublic);
        bool Matches(ConfirmedOrder order) => (bool)check.Invoke(null, new object[] { order, owner });
        Assert.That(Matches(NoAdsOrder(owner)), Is.True);
        Assert.That(Matches(NoAdsOrder(owner, GooglePlayNoAdsCatalog.UidProductId)), Is.True);
        Assert.That(Matches(NoAdsOrder(friend)), Is.False);
        Assert.That(Matches(NoAdsOrder(null)), Is.False);
    }

    [Test]
    public void PaidDevNoAdsOrderCanReachReceiptVerificationAfterCheckoutIsDisabled()
    {
        const BindingFlags staticFields = BindingFlags.Static | BindingFlags.NonPublic;
        var handshakeField = typeof(BackendSession).GetField("handshakeResult", staticFields);
        object previousHandshake = handshakeField.GetValue(null);
        var settings = ScriptableObject.CreateInstance<ProjectSBackendSettings>();
        var credentials = new ReceiptBoundaryCredentials();
        try
        {
            typeof(ProjectSBackendSettings).GetField("developmentIdentityPoolId", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(settings, "ap-northeast-2:00000000-0000-0000-0000-000000000000");
            typeof(ProjectSBackendSettings).GetField("developmentApiEndpoint", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(settings, "https://example.invalid/dev");
            var capabilities = new RemotePlayerCapabilities { googlePlayDevNoAds = true, googlePlayDevNoAdsCheckout = false };
            handshakeField.SetValue(null, new RemoteGuestBootstrapResult(
                new RemotePlayerBootstrapResponse { capabilities = capabilities }, new RemoteEconomySnapshotResponse(),
                new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true)));
            using var store = new RemotePlayerDataStore(settings, credentials);
            var claim = new RemoteLiveGoogleNoAdsClaimRequest {
                purchaseToken = "already-paid-token", packageName = "com.ninedragonsgames.shootshoothero.dev", restore = false };
            Assert.ThrowsAsync<ReceiptBoundaryReached>(async () => await store.ClaimDevGoogleNoAdsAsync(claim));
            Assert.That(credentials.Calls, Is.EqualTo(1), "The authenticated server must decide whether this receipt is valid.");
        }
        finally
        {
            handshakeField.SetValue(null, previousHandshake);
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    static Task<bool> CheckUidNoAdsCheckout(
        Func<Task<RemoteLiveGoogleNoAdsEntitlementResponse>> lookup, Func<bool> current,
        Func<bool> grantedDuringLookup, Action<bool> update)
    {
        var method = typeof(GooglePlayTestPurchaseService).GetMethod("CheckUidNoAdsCheckoutAsync",
            BindingFlags.Static | BindingFlags.NonPublic);
        return (Task<bool>)method.Invoke(null, new object[] { lookup, current, grantedDuringLookup, update });
    }

    [Test]
    public async Task UidCheckoutRechecksOwnershipBeforeOfferingAnotherPayment()
    {
        bool projectedOwnership = false;
        var owned = new RemoteLiveGoogleNoAdsEntitlementResponse {
            owned = true, productId = GooglePlayNoAdsCatalog.ProductId };
        bool mayPurchase = await CheckUidNoAdsCheckout(() => Task.FromResult(owned),
            () => true, () => false, value => projectedOwnership = value);
        Assert.That(mayPurchase, Is.False, "A purchase on the same UID's other device must prevent another charge.");
        Assert.That(projectedOwnership, Is.True);

        var unowned = new RemoteLiveGoogleNoAdsEntitlementResponse { owned = false };
        mayPurchase = await CheckUidNoAdsCheckout(() => Task.FromResult(unowned),
            () => true, () => false, value => projectedOwnership = value);
        Assert.That(mayPurchase, Is.True);
        Assert.That(projectedOwnership, Is.False);
    }

    [Test]
    public async Task UidCheckoutDoesNotOverwriteAConcurrentGrantOrCrossAnAccountChange()
    {
        bool projected = false, current = true, grantArrived = false;
        var response = new TaskCompletionSource<RemoteLiveGoogleNoAdsEntitlementResponse>();
        var pending = CheckUidNoAdsCheckout(() => response.Task, () => current,
            () => grantArrived, value => projected = value);
        grantArrived = true;
        response.SetResult(new RemoteLiveGoogleNoAdsEntitlementResponse { owned = false });
        Assert.That(await pending, Is.False);
        Assert.That(projected, Is.True, "An older lookup must not erase a purchase that just settled.");

        projected = false;
        response = new TaskCompletionSource<RemoteLiveGoogleNoAdsEntitlementResponse>();
        pending = CheckUidNoAdsCheckout(() => response.Task, () => current, () => false, value => projected = true);
        current = false;
        response.SetResult(new RemoteLiveGoogleNoAdsEntitlementResponse { owned = false });
        Assert.That(await pending, Is.False);
        Assert.That(projected, Is.False, "A response for the previous UID must not open a new checkout.");
    }

    [Test]
    public void UidCheckoutDoesNotUseAnOldNegativeStatusWhenLookupFails()
    {
        bool projected = false;
        var pending = CheckUidNoAdsCheckout(
            () => Task.FromException<RemoteLiveGoogleNoAdsEntitlementResponse>(new IOException("offline")),
            () => true, () => false, _ => projected = true);
        Assert.ThrowsAsync<IOException>(async () => await pending);
        Assert.That(projected, Is.False);
    }

    [SetUp]
    public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "projects-google-iap-" + Guid.NewGuid().ToString("N"));
        snapshotOutbox = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshot"));
        purchaseOutbox = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
    }

    [TearDown]
    public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    [Test]
    public void JournalSurvivesRestartAndIsScopedToOriginalAccount()
    {
        var pending = purchaseOutbox.GetOrCreate(Player, "test-token");
        purchaseOutbox.Prepare(pending, Snapshot(5, 3, 11, 22));
        var restored = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
        var entry = restored.Find(Player, "test-token");
        Assert.That(entry.prepared, Is.True);
        Assert.That(entry.expectedSnapshotVersion, Is.EqualTo(5));
        Assert.That(entry.baselineGem, Is.EqualTo(22));
        Assert.That(restored.LoadAll("12345678-1234-4234-8234-123456789abd"), Is.Empty);
        Assert.That(Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)[0], Does.Not.Contain("test-token"));
        Assert.That(RemoteGooglePlayIapOutbox.AccountIdForPlayer(Player), Has.Length.EqualTo(64));
        Assert.That(RemoteGooglePlayIapOutbox.AccountIdForPlayer(Player), Is.Not.EqualTo(Player));
    }

    [Test]
    public void PurchaseJournalPreservesNegativeGemBaseline()
    {
        var pending = purchaseOutbox.GetOrCreate(Player, "debt-token");
        purchaseOutbox.Prepare(pending, Snapshot(5, 3, 11, -80));
        var restored = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
        Assert.That(restored.Find(Player, "debt-token").baselineGem, Is.EqualTo(-80));
    }

    [TestCase("projects.gems.handful", 120)]
    [TestCase("projects.gems.pouch", 330)]
    [TestCase("projects.gems.basket", 720)]
    [TestCase("projects.gems.chest", 1560)]
    [TestCase("projects.gems.vault", 4200)]
    public void JournalRetainsTheProductAndExpectedGrantAcrossRestart(string productId, int expectedGems)
    {
        var pending = purchaseOutbox.GetOrCreate(Player, "product-token", productId);
        purchaseOutbox.Prepare(pending, Snapshot(5, 3, 11, 22));
        var restored = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
        var entry = restored.Find(Player, "product-token");
        Assert.That(entry.schemaVersion, Is.EqualTo(2));
        Assert.That(RemoteGooglePlayIapOutbox.ProductId(entry), Is.EqualTo(productId));
        Assert.That(RemoteGooglePlayIapOutbox.ExpectedGems(entry), Is.EqualTo(expectedGems));
        Assert.That(RemoteGooglePlayIapOutbox.MatchesReceipt(entry, productId, expectedGems), Is.True);
        Assert.That(RemoteGooglePlayIapOutbox.MatchesReceipt(entry, productId, expectedGems + 1), Is.False);
        string other = productId == "projects.gems.handful" ? "projects.gems.pouch" : "projects.gems.handful";
        Assert.Throws<InvalidDataException>(() => restored.GetOrCreate(Player, "product-token", other));
        Assert.Throws<ArgumentException>(() => restored.GetOrCreate(Player, "product-token", "projects.gems.free.daily"));
    }

    [Test]
    public void OldOneProductJournalIsReadWithoutGuessingNewProductIds()
    {
        purchaseOutbox.GetOrCreate(Player, "legacy-token");
        string path = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(path, "{\"schemaVersion\":1,\"environment\":\"dev\",\"playerId\":\"" + Player
            + "\",\"purchaseToken\":\"legacy-token\",\"prepared\":false,\"expectedSnapshotVersion\":-1,\"granted\":false}");
        var restored = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "purchase"));
        var entry = restored.Find(Player, "legacy-token");
        Assert.That(RemoteGooglePlayIapOutbox.ProductId(entry), Is.EqualTo("projects.gems.handful"));
        Assert.That(RemoteGooglePlayIapOutbox.ExpectedGems(entry), Is.EqualTo(120));
        Assert.That(RemoteGooglePlayIapOutbox.MatchesReceipt(entry, null, 0), Is.True);
        Assert.That(RemoteGooglePlayIapOutbox.MatchesReceipt(entry, "projects.gems.pouch", 330), Is.False);
        Assert.Throws<InvalidDataException>(() => restored.GetOrCreate(Player, "legacy-token", "projects.gems.pouch"));
        Assert.That(File.Exists(path), Is.True);
    }

    [TestCase("projects.gems.handful", 120)]
    [TestCase("projects.gems.pouch", 330)]
    [TestCase("projects.gems.basket", 720)]
    [TestCase("projects.gems.chest", 1560)]
    [TestCase("projects.gems.vault", 4200)]
    public async Task MultipleProductPurchaseRecoversLostResponseWithItsOwnAmount(string product, int gems)
    {
        FakeStore store = new() { LoseClaimResponse = true, GrantGems = gems, ReceiptProductId = product };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Func<Task<RemoteGooglePlayIapClaimResponse>> claim = () => service.ClaimGooglePlayTestAsync(Player,
            "product-token", store, () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true, productId: product);
        Assert.ThrowsAsync<IOException>(async () => await claim());
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
        Assert.That(runtimeGem, Is.EqualTo(20));
        var response = await claim();
        Assert.That(response.replayed, Is.True);
        Assert.That(runtimeGem, Is.EqualTo(20 + gems));
        Assert.That(purchaseOutbox.Find(Player, "product-token").granted, Is.True);
    }

    [Test]
    public void MismatchedProductReceiptNeverProjectsOrDeletesPendingPurchase()
    {
        FakeStore store = new() { GrantGems = 330, ReceiptProductId = "projects.gems.basket" };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.ClaimGooglePlayTestAsync(Player,
            "wrong-product", store, () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true, productId: "projects.gems.pouch"));
        Assert.That(runtimeGem, Is.EqualTo(20));
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
    }

    [Test]
    public void CorruptPurchaseJournalBlocksRecoveryAndIsRetained()
    {
        purchaseOutbox.GetOrCreate(Player, "test-token");
        string path = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(path, "{}");
        Assert.Throws<InvalidDataException>(() => purchaseOutbox.LoadAll(Player));
        Assert.That(File.Exists(path), Is.True);
    }

    [Test]
    public async Task PurchaseSerializesSavesAndKeepsChangesMadeWhileWaiting()
    {
        FakeStore store = new() { ClaimRelease = new TaskCompletionSource<bool>() };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        int runtimeGold = 11, runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Task<RemoteGooglePlayIapClaimResponse> claim = service.ClaimGooglePlayTestAsync(Player, "test-token", store,
            () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, runtimeGold, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true);
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
        runtimeGold = 55;
        Task<RemotePlayerSnapshotSaveResponse> queuedSave = service.SaveAsync(Player,
            RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, runtimeGold, runtimeGem), state => baseline = state);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        store.ClaimRelease.SetResult(true);
        await claim;
        await queuedSave;
        Assert.That(runtimeGem, Is.EqualTo(140));
        Assert.That(queuedSave.Result.snapshot.wallet.gold, Is.EqualTo(55));
        Assert.That(queuedSave.Result.snapshot.wallet.gem, Is.EqualTo(140));
        Assert.That(purchaseOutbox.Find(Player, "test-token").granted, Is.True);
    }

    [Test]
    public async Task LostClaimResponseBlocksSnapshotsThenReplaysOnce()
    {
        FakeStore store = new() { LoseClaimResponse = true };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Func<Task<RemoteGooglePlayIapClaimResponse>> claim = () => service.ClaimGooglePlayTestAsync(Player, "test-token", store,
            () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true);
        Assert.ThrowsAsync<IOException>(async () => await claim());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(Player,
            RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem), state => baseline = state));
        var response = await claim();
        Assert.That(response.replayed, Is.True);
        Assert.That(runtimeGem, Is.EqualTo(140));
        Assert.That(store.ClaimCount, Is.EqualTo(2));
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.False);
    }

    [Test]
    public async Task VerifiedPurchaseRepaysDebtAndRecoversLostResponseOnce()
    {
        FakeStore store = new() { LoseClaimResponse = true };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, -80);
        int runtimeGem = -80;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Func<Task<RemoteGooglePlayIapClaimResponse>> claim = () => service.ClaimGooglePlayTestAsync(Player, "debt-token", store,
            () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => true);
        Assert.ThrowsAsync<IOException>(async () => await claim());
        Assert.That(runtimeGem, Is.EqualTo(-80));
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
        var response = await claim();
        Assert.That(response.replayed, Is.True);
        Assert.That(runtimeGem, Is.EqualTo(40));
        Assert.That(store.ClaimCount, Is.EqualTo(2));
        Assert.That(purchaseOutbox.Find(Player, "debt-token").granted, Is.True);
    }

    [Test]
    public void AccountChangeAfterServerCommitNeverProjectsIntoNewSession()
    {
        FakeStore store = new() { ClaimRelease = new TaskCompletionSource<bool>() };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        int runtimeGem = 20;
        bool sameAccount = true;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        var claim = service.ClaimGooglePlayTestAsync(Player, "test-token", store, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, runtimeGem),
            state => baseline = state, delta => runtimeGem += delta, () => sameAccount);
        sameAccount = false;
        store.ClaimRelease.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await claim);
        Assert.That(runtimeGem, Is.EqualTo(20));
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
    }

    [Test]
    public void AccountChangeDuringPurchasePresaveDoesNotAdoptOldAccountSnapshot()
    {
        FakeStore store = new() { SaveRelease = new TaskCompletionSource<bool>() };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        bool sameAccount = true;
        int adoptions = 0;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        var claim = service.ClaimGooglePlayTestAsync(Player, "test-token", store, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, 20),
            state => { adoptions++; baseline = state; }, delta => Assert.Fail("Unexpected grant"), () => sameAccount);
        sameAccount = false;
        store.SaveRelease.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await claim);
        Assert.That(adoptions, Is.Zero, "The old account snapshot must not be adopted after the session changes.");
        Assert.That(snapshotOutbox.LoadAll(Player), Has.Count.EqualTo(1), "Retain the uncertain save for the original account.");
    }

    [Test]
    public void AccountChangeDuringProgressionConflictDoesNotDiscardOldOutbox()
    {
        FakeStore store = new() { SaveProgressionConflict = true,
            ProgressionRelease = new TaskCompletionSource<RemotePlayerProgressionResponse>() };
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 1, 10, 20);
        bool sameAccount = true;
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        var claim = service.ClaimGooglePlayTestAsync(Player, "test-token", store, () => baseline,
            state => Snapshot(state.snapshotVersion, state.wallet.version, 10, 20),
            state => Assert.Fail("Old snapshot must not be adopted"), delta => Assert.Fail("Unexpected grant"), () => sameAccount);
        var newer = Snapshot(2, 1, 10, 20);
        newer.profileState.profile = new RemotePlayerProfile { progressionVersion = 1 };
        sameAccount = false;
        store.ProgressionRelease.SetResult(new RemotePlayerProgressionResponse
        {
            snapshot = newer, progression = new RemotePlayerProgressionState { version = 1 }
        });
        Assert.ThrowsAsync<InvalidOperationException>(async () => await claim);
        Assert.That(snapshotOutbox.LoadAll(Player), Has.Count.EqualTo(1), "A different session cannot discard the original account's pending save.");
    }

    [Test]
    public void DefinitiveServerCancellationRemovesOnlyUnpaidPurchaseJournal()
    {
        var store = new FakeStore { ClaimFailure = new RemotePlayerApiException(409, "PURCHASE_FINAL_CANCELLED", "") };
        var baseline = Snapshot(0, 1, 10, 20);
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.ClaimGooglePlayTestAsync(Player,
            "test-token", store, () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, 20),
            state => baseline = state, delta => Assert.Fail("A cancelled purchase must not grant gems"), () => true));
        Assert.That(purchaseOutbox.LoadAll(Player), Is.Empty);
        Assert.That(baseline.wallet.gem, Is.EqualTo(20));
    }

    [TestCase(409, "PAYMENT_PENDING")]
    [TestCase(503, "GOOGLE_PLAY_IAP_VERIFICATION_UNAVAILABLE")]
    [TestCase(409, "PURCHASE_ALREADY_GRANTED")]
    public void NonFinalPurchaseErrorsRetainJournal(int status, string code)
    {
        var store = new FakeStore { ClaimFailure = new RemotePlayerApiException(status, code, "") };
        var baseline = Snapshot(0, 1, 10, 20);
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.ClaimGooglePlayTestAsync(Player,
            "test-token", store, () => baseline, state => Snapshot(state.snapshotVersion, state.wallet.version, 10, 20),
            state => baseline = state, delta => Assert.Fail(), () => true));
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
    }

    [Test]
    public void RedeliveredPurchaseAlreadyOnServerNeverUploadsStaleWallet()
    {
        FakeStore store = new() { AlreadyGranted = true };
        RemoteEconomySnapshotResponse baseline = Snapshot(4, 3, 10, 20);
        var service = new RemoteSnapshotSaveService(store, snapshotOutbox, null, purchaseOutbox);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.ClaimGooglePlayTestAsync(
            Player, "test-token", store, () => baseline, state => state, state => baseline = state,
            delta => Assert.Fail("A stale wallet must not be projected"), () => true));
        Assert.That(store.SaveCount, Is.Zero);
        Assert.That(store.ClaimCount, Is.Zero);
        Assert.That(purchaseOutbox.HasUnsettled(Player), Is.True);
    }

    static RemoteEconomySnapshotResponse Snapshot(int snapshotVersion, int walletVersion, int gold, int gem) => new()
    {
        snapshotVersion = snapshotVersion,
        wallet = new RemoteWalletState { version = walletVersion, gold = gold, gem = gem },
        profileState = new RemotePlayerState { playerId = Player, version = 1 }
    };

    sealed class FakeStore : IRemotePlayerSnapshotDataStore, IRemoteGooglePlayIapDataStore, IRemotePlayerProgressionDataStore
    {
        public int SaveCount, ClaimCount;
        public int GrantGems = 120;
        public string ReceiptProductId;
        public bool LoseClaimResponse;
        public bool AlreadyGranted, SaveProgressionConflict;
        public Exception ClaimFailure;
        public TaskCompletionSource<bool> ClaimRelease, SaveRelease;
        public TaskCompletionSource<RemotePlayerProgressionResponse> ProgressionRelease;
        RemoteEconomySnapshotResponse serverSnapshot;
        bool granted;

        public Task<RemoteGooglePlayIapStatusResponse> GetGooglePlayIapStatusAsync(
            RemoteGooglePlayIapStatusRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new RemoteGooglePlayIapStatusResponse { granted = granted || AlreadyGranted });

        public async Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(RemotePlayerSnapshotSaveRequest request,
            CancellationToken cancellationToken = default)
        {
            SaveCount++;
            if (SaveRelease != null) await SaveRelease.Task;
            if (SaveProgressionConflict) throw new RemotePlayerApiException(409, "PROGRESSION_REVISION_CONFLICT", "");
            serverSnapshot = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(request.snapshot));
            serverSnapshot.snapshotVersion++;
            return new RemotePlayerSnapshotSaveResponse
            {
                requestId = request.requestId, snapshotVersion = serverSnapshot.snapshotVersion, snapshot = serverSnapshot
            };
        }

        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
            => ProgressionRelease?.Task ?? throw new InvalidOperationException("Unexpected progression lookup");
        public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public async Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayIapAsync(RemoteGooglePlayIapClaimRequest request,
            CancellationToken cancellationToken = default)
        {
            ClaimCount++;
            if (ClaimRelease != null) await ClaimRelease.Task;
            if (ClaimFailure != null) throw ClaimFailure;
            bool replay = granted;
            if (!granted)
            {
                serverSnapshot = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(serverSnapshot));
                serverSnapshot.snapshotVersion++;
                serverSnapshot.wallet.version++;
                serverSnapshot.wallet.gem += GrantGems;
                granted = true;
            }
            if (LoseClaimResponse) { LoseClaimResponse = false; throw new IOException("lost response"); }
            return new RemoteGooglePlayIapClaimResponse { replayed = replay, snapshot = serverSnapshot,
                productId = ReceiptProductId, gems = ReceiptProductId == null ? 0 : GrantGems };
        }
    }
}
#endif
