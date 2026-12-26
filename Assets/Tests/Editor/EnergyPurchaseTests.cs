#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class EnergyPurchaseTests
{
    const string Day = "2026-10-29";
    GameObject root;
    CurrencyManager currency;
    string directory;
    object previousState, previousHandshake;

    [SetUp]
    public async Task SetUp()
    {
        previousState = Field("state").GetValue(null);
        previousHandshake = Field("handshakeResult").GetValue(null);
        Field("state").SetValue(null, BackendSessionState.Bypassed);
        Field("handshakeResult").SetValue(null, null);
        directory = Path.Combine(Path.GetTempPath(), "energy-purchase-" + Guid.NewGuid().ToString("N"));
        root = new GameObject("EnergyPurchaseTest");
        root.SetActive(false);
        currency = root.AddComponent<CurrencyManager>();
        currency.SetDataStore(new LocalCurrencyDataStore(directory));
        await currency.EnsureLoadedAsync();
        currency.SetGem(3000);
        currency.SetEnerge(30);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(root);
        Field("state").SetValue(null, previousState);
        Field("handshakeResult").SetValue(null, previousHandshake);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static FieldInfo Field(string name) => typeof(BackendSession).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);

    static void EnableServerOwnedTestGem()
    {
        var bootstrap = new RemotePlayerBootstrapResponse
        {
            capabilities = new RemotePlayerCapabilities { googlePlayTestServerOwnedGem = true }
        };
        var validation = new RemoteBootstrapServerStateValidation(
            RemoteBootstrapServerStateStatus.ServerStateReady, false, true);
        Field("handshakeResult").SetValue(null, new RemoteGuestBootstrapResult(
            bootstrap, new RemoteEconomySnapshotResponse(), validation));
        Field("state").SetValue(null, BackendSessionState.Ready);
    }

    [TestCase(25, 45)]
    [TestCase(30, 50)]
    [TestCase(50, 70)]
    public async Task PurchasePersistsFullAmountAndDailyCount(int before, int after)
    {
        currency.SetEnerge(before);
        Assert.That(currency.TryPurchaseEnergy(100, 20, 20, Day), Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.Gem, Is.EqualTo(2900));
        Assert.That(currency.NowEnerge, Is.EqualTo(after));
        Assert.That(currency.EnergeRecoveryTimeRemained, Is.Zero);
        await currency.SaveAsync();
        // Exercise replacement of an existing file as well as its first write.
        await currency.SaveAsync();
        currency.SetEnerge(0);
        await currency.LoadAsync();
        Assert.That(currency.NowEnerge, Is.EqualTo(after));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 20), Is.EqualTo(19));
    }

    [Test]
    public void InsufficientGemsDoesNotConsumeAnything()
    {
        currency.SetGem(99);
        Assert.That(currency.TryPurchaseEnergy(100, 20, 20, Day), Is.EqualTo(EnergyPurchaseResult.InsufficientGems));
        Assert.That(currency.Gem, Is.EqualTo(99));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 20), Is.EqualTo(20));
    }

    [Test]
    public async Task RefundDebtSurvivesSaveAndReloadAndFutureGemsReduceIt()
    {
        currency.ApplyAuthoritativeWallet(new RemoteWalletState { gold = 10, gem = -80 });
        Assert.That(currency.Gem, Is.EqualTo(-80));
        Assert.That(currency.TrySpendGem(1), Is.False);
        Assert.That(currency.TryPurchaseEnergy(100, 20, 20, Day), Is.EqualTo(EnergyPurchaseResult.InsufficientGems));
        await currency.SaveAsync();
        currency.SetGem(0);
        await currency.LoadAsync();
        Assert.That(currency.Gem, Is.EqualTo(-80));
        currency.AddGem(100);
        Assert.That(currency.Gem, Is.EqualTo(20));
        Assert.That(currency.TrySpendGem(21), Is.False);
        Assert.That(currency.TrySpendGem(20), Is.True);
        Assert.That(currency.Gem, Is.Zero);
    }

    [Test]
    public void VerifiedTestPurchaseOffsetsRefundDebt()
    {
        currency.ApplyAuthoritativeWallet(new RemoteWalletState { gold = 10, gem = -80 });
        MethodInfo applyDelta = typeof(CurrencyManager).GetMethod("ApplyVerifiedGooglePlayTestGemDelta", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(applyDelta, Is.Not.Null);
        applyDelta.Invoke(currency, new object[] { 120 });
        Assert.That(currency.Gem, Is.EqualTo(40));
    }

    [TestCase(120)]
    [TestCase(330)]
    [TestCase(720)]
    [TestCase(1560)]
    [TestCase(4200)]
    public void VerifiedTestPurchaseAppliesEachCatalogGrantToRuntimeWallet(int amount)
    {
        currency.ApplyAuthoritativeWallet(new RemoteWalletState { gold = 10, gem = -80 });
        MethodInfo applyDelta = typeof(CurrencyManager).GetMethod("ApplyVerifiedGooglePlayTestGemDelta", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(applyDelta, Is.Not.Null);
        applyDelta.Invoke(currency, new object[] { amount });
        Assert.That(currency.Gem, Is.EqualTo(amount - 80));
    }

    [Test]
    public void ServerOwnedTestGemRejectsLocalChangesAndEnergyPurchase()
    {
        EnableServerOwnedTestGem();
        currency.SetGem(20);
        currency.AddGem(100);
        Assert.That(currency.TrySpendGem(10), Is.False);
        Assert.That(currency.TryPurchaseEnergy(100, 20, 20, Day), Is.EqualTo(EnergyPurchaseResult.Unavailable));
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 20), Is.EqualTo(20));

        // Validated server responses still project while local mutations fail closed.
        currency.ApplyAuthoritativeWallet(new RemoteWalletState { gold = 10, gem = -80 });
        MethodInfo applyDelta = typeof(CurrencyManager).GetMethod("ApplyVerifiedGooglePlayTestGemDelta", BindingFlags.Instance | BindingFlags.NonPublic);
        applyDelta.Invoke(currency, new object[] { 120 });
        Assert.That(currency.Gem, Is.EqualTo(40));
    }

    [Test]
    public void ServerOwnedTestGemRejectsMixedRewardBeforeAnyItemIsGranted()
    {
        EnableServerOwnedTestGem();
        var grant = root.AddComponent<ResultRewardGrantService>();
        typeof(ResultRewardGrantService).GetField("currencyManager", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grant, currency);
        typeof(ResultRewardGrantService).GetField("skillProgressManager", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grant, root.AddComponent<SkillProgressManager>());
        var gold = ScriptableObject.CreateInstance<RewardItemData>();
        var gem = ScriptableObject.CreateInstance<RewardItemData>();
        try
        {
            typeof(RewardItemData).GetField("itemType", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(gold, RewardItemType.Gold);
            typeof(RewardItemData).GetField("itemType", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(gem, RewardItemType.Gem);
            var rewards = new[] { new RewardItemStack(gold, 10), new RewardItemStack(gem, 1) };
            int startingGold = currency.Gold;
            Assert.That(grant.CanGrant(rewards, false), Is.False);
            LogAssert.Expect(LogType.Warning, "[ResultRewardGrantService] Gem reward is not available in the server-owned test mode.");
            Assert.That(grant.TryGrant(rewards), Is.False);
            Assert.That(currency.Gold, Is.EqualTo(startingGold));
            Assert.That(currency.Gem, Is.EqualTo(3000));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(gold);
            UnityEngine.Object.DestroyImmediate(gem);
        }
    }

    [Test]
    public void ServerOwnedTestGemDoesNotLeakToAnotherAccount()
    {
        EnableServerOwnedTestGem();
        currency.SetGem(20);
        Assert.That(currency.Gem, Is.EqualTo(3000));

        var ordinaryBootstrap = new RemotePlayerBootstrapResponse { capabilities = new RemotePlayerCapabilities() };
        var validation = new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true);
        Field("handshakeResult").SetValue(null, new RemoteGuestBootstrapResult(
            ordinaryBootstrap, new RemoteEconomySnapshotResponse(), validation));
        currency.SetGem(20);
        Assert.That(currency.Gem, Is.EqualTo(20));
    }

    [Test]
    public async Task ServerEnergyPurchaseWaitsForConfirmationWithoutLocalMutation()
    {
        var pending = new TaskCompletionSource<EnergyPurchaseResult>();
        int persistenceCalls = 0;
        var transaction = new EnergyPurchaseTransaction(currency, () => Task.CompletedTask,
            () => { persistenceCalls++; return Task.CompletedTask; }, () => DateTimeOffset.UtcNow);
        var purchase = transaction.PurchaseServerAsync(100, 20, 5, (_, _, _) => pending.Task);
        Assert.That(transaction.IsBusy, Is.True);
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
        Assert.That(transaction.GrantedCount, Is.Zero);
        pending.SetResult(EnergyPurchaseResult.Success);
        Assert.That(await purchase, Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(transaction.GrantedCount, Is.EqualTo(20));
        Assert.That(persistenceCalls, Is.Zero);
    }

    [Test]
    public async Task ServerEnergyPurchaseDoesNotReportRewardOnRejection()
    {
        var transaction = new EnergyPurchaseTransaction(currency, () => Task.CompletedTask,
            () => Task.CompletedTask, () => DateTimeOffset.UtcNow);
        Assert.That(await transaction.PurchaseServerAsync(100, 20, 5,
            (_, _, _) => Task.FromResult(EnergyPurchaseResult.DailyLimitReached)), Is.EqualTo(EnergyPurchaseResult.DailyLimitReached));
        Assert.That(transaction.GrantedCount, Is.Zero);
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
    }

    [Test]
    public void VerifiedServerEnergyPurchaseAddsOnlyItsDeltaToCurrentRuntime()
    {
        EnableServerOwnedTestGem();
        // Gameplay may consume energy while the command is in flight.
        currency.SetEnerge(25);
        var entry = new PendingRemoteEnergyTestPurchase { baselinePurchaseDayKey = "", baselinePurchasesToday = 0 };
        var response = new RemoteEnergyTestPurchaseResponse
        {
            gemCost = 100, energyGranted = 20, energyPurchaseDayKey = Day, energyPurchasesToday = 1,
            snapshot = new RemoteEconomySnapshotResponse { wallet = new RemoteWalletState { gem = 2900 } }
        };
        MethodInfo apply = typeof(CurrencyManager).GetMethod("ApplyVerifiedTestEnergyPurchase", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(apply, Is.Not.Null);
        apply.Invoke(currency, new object[] { response, entry });
        Assert.That(currency.Gem, Is.EqualTo(2900));
        Assert.That(currency.NowEnerge, Is.EqualTo(45));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 5), Is.EqualTo(4));
    }

    [Test]
    public void VerifiedServerEnergyPurchaseRejectsUnexpectedBalanceBeforeChangingAnything()
    {
        EnableServerOwnedTestGem();
        var entry = new PendingRemoteEnergyTestPurchase { baselinePurchaseDayKey = "", baselinePurchasesToday = 0 };
        var response = new RemoteEnergyTestPurchaseResponse
        {
            gemCost = 100, energyGranted = 20, energyPurchaseDayKey = Day, energyPurchasesToday = 1,
            snapshot = new RemoteEconomySnapshotResponse { wallet = new RemoteWalletState { gem = 2899 } }
        };
        MethodInfo apply = typeof(CurrencyManager).GetMethod("ApplyVerifiedTestEnergyPurchase", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.Throws<TargetInvocationException>(() => apply.Invoke(currency, new object[] { response, entry }));
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 5), Is.EqualTo(5));
    }

    [Test]
    public void TestGameCommandPreSaveWindowBlocksAnotherCommandAndAccountChange()
    {
        var coordinator = root.AddComponent<RemoteEconomyCoordinator>();
        const BindingFlags InstancePrivate = BindingFlags.Instance | BindingFlags.NonPublic;
        const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
        var instanceField = typeof(RemoteEconomyCoordinator).GetField("instance", StaticPrivate);
        object previousInstance = instanceField.GetValue(null);
        var begin = typeof(RemoteEconomyCoordinator).GetMethod("TryBeginTestGemCommand", InstancePrivate);
        var end = typeof(RemoteEconomyCoordinator).GetMethod("EndTestGemCommand", InstancePrivate);
        var accountChange = typeof(GuestLoginSession).GetMethod("ThrowIfGooglePlayPurchasePending", StaticPrivate);
        try
        {
            instanceField.SetValue(null, coordinator);
            Assert.That((bool)begin.Invoke(coordinator, null), Is.True);
            Assert.That(coordinator.TestGemCommandBlocksCheckout, Is.True);
            Assert.That((bool)begin.Invoke(coordinator, null), Is.False);
            var blocked = Assert.Throws<TargetInvocationException>(() => accountChange.Invoke(null, null));
            Assert.That(blocked.InnerException, Is.TypeOf<InvalidOperationException>());
            end.Invoke(coordinator, new object[] { null });
            Assert.That(coordinator.TestGemCommandBlocksCheckout, Is.False);
        }
        finally { instanceField.SetValue(null, previousInstance); }
    }

    [TestCase(true, true, false, false, false, GooglePlayTestPurchaseState.Ready, true)]
    [TestCase(false, true, false, false, false, GooglePlayTestPurchaseState.Ready, false)]
    [TestCase(true, false, false, false, false, GooglePlayTestPurchaseState.Ready, false)]
    [TestCase(true, true, true, false, false, GooglePlayTestPurchaseState.Processing, false)]
    [TestCase(true, true, false, false, false, GooglePlayTestPurchaseState.Deferred, false)]
    [TestCase(true, true, false, false, true, GooglePlayTestPurchaseState.Retry, false)]
    [TestCase(true, true, false, true, true, GooglePlayTestPurchaseState.Processing, false)]
    public void TestGameCommandWaitsForPlayCheckoutAndPurchaseRecovery(bool authorized, bool fetched,
        bool checkout, bool processing, bool pending, GooglePlayTestPurchaseState state, bool expected)
    {
        var policy = typeof(GooglePlayTestPurchaseService).GetMethod("CanStartTestGameCommands", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(policy, Is.Not.Null);
        Assert.That((bool)policy.Invoke(null, new object[] { authorized, fetched, checkout, processing, pending, state }), Is.EqualTo(expected));
    }

    [Test]
    public void DeferredThenCancelledPlayCheckoutReturnsToReady()
    {
        var play = root.AddComponent<GooglePlayTestPurchaseService>();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(GooglePlayTestPurchaseService).GetField("purchasesFetched", Private).SetValue(play, true);
        typeof(GooglePlayTestPurchaseService).GetField("currentPrice", Private).SetValue(play,
            new ShopStorePrice(GooglePlayTestPurchaseService.ProductId, "$0.99", "USD"));
        typeof(GooglePlayTestPurchaseService).GetField("checkoutInProgress", Private).SetValue(play, true);
        typeof(GooglePlayTestPurchaseService).GetMethod("OnPurchaseDeferred", Private).Invoke(play, new object[] { null });
        Assert.That(play.State, Is.EqualTo(GooglePlayTestPurchaseState.Deferred));
        Assert.That(play.BlocksAccountChanges, Is.True);
        typeof(GooglePlayTestPurchaseService).GetMethod("OnPurchaseFailed", Private).Invoke(play, new object[] { null });
        Assert.That(play.State, Is.EqualTo(GooglePlayTestPurchaseState.Ready));
        Assert.That(play.BlocksAccountChanges, Is.False);
    }

    [Test]
    public void UncertainTestGameCommandKeepsCheckoutBlockedAfterItsPreSaveEnds()
    {
        const string player = "12345678-1234-4234-8234-123456789abc";
        var coordinator = root.AddComponent<RemoteEconomyCoordinator>();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        var heroOutbox = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "hero"));
        var request = new RemoteHeroTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"), heroId = "hero_cozic", expectedGemCost = 1000,
            contentVersion = "test-v1", expectedSnapshotVersion = 3, expectedWalletVersion = 2, expectedHeroVersion = 2 };
        heroOutbox.Save(player, request, new RemoteWalletState { gem = 1500, gold = 0 });
        typeof(RemoteEconomyCoordinator).GetField("heroTestPurchaseOutbox", Private).SetValue(coordinator, heroOutbox);
        var begin = typeof(RemoteEconomyCoordinator).GetMethod("TryBeginTestGemCommand", Private);
        var end = typeof(RemoteEconomyCoordinator).GetMethod("EndTestGemCommand", Private);
        Assert.That((bool)begin.Invoke(coordinator, null), Is.True);
        end.Invoke(coordinator, new object[] { player });
        Assert.That(coordinator.TestGemCommandBlocksCheckout, Is.True);
        Assert.That((bool)begin.Invoke(coordinator, null), Is.False);
        heroOutbox.Remove(player, request.requestId);
        end.Invoke(coordinator, new object[] { player });
        Assert.That(coordinator.TestGemCommandBlocksCheckout, Is.False);
    }

    [Test]
    public void DailyLimitResetsAtKoreanMidnightAndNotWhenClockMovesBack()
    {
        DateTimeOffset before = new(2026, 10, 29, 14, 59, 59, TimeSpan.Zero);
        string day = DailyDealsCalendar.GetDayKey(before);
        for (int i = 0; i < 5; i++)
            Assert.That(currency.TryPurchaseEnergy(100, 20, 5, day), Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.TryPurchaseEnergy(100, 20, 5, day), Is.EqualTo(EnergyPurchaseResult.DailyLimitReached));
        Assert.That(currency.GetEnergyPurchasesRemaining(DailyDealsCalendar.GetDayKey(before.AddDays(-1)), 5), Is.Zero);
        string next = DailyDealsCalendar.GetDayKey(before.AddSeconds(1));
        Assert.That(currency.GetEnergyPurchasesRemaining(next, 5), Is.EqualTo(5));
        Assert.That(currency.TryPurchaseEnergy(100, 20, 5, next), Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.GetEnergyPurchasesRemaining(next, 5), Is.EqualTo(4));
    }

    [Test]
    public async Task RetryAfterUnknownSaveOutcomeDoesNotChargeOrGrantAgain()
    {
        int saves = 0;
        EnergyPurchaseTransaction transaction = Transaction(() => ++saves == 1
            ? Task.FromException(new IOException("response lost")) : currency.SaveAsync());
        Assert.ThrowsAsync<IOException>(async () => await transaction.PurchaseAsync(100, 20, 20));
        Assert.That(transaction.HasPendingSave, Is.True);
        Assert.That(await transaction.PurchaseAsync(100, 20, 20), Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.Gem, Is.EqualTo(2900));
        Assert.That(currency.NowEnerge, Is.EqualTo(50));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 20), Is.EqualTo(19));
        Assert.That(transaction.GrantedCount, Is.EqualTo(20));
        Assert.That(transaction.HasPendingSave, Is.False);
    }

    [Test]
    public async Task RepeatedClickDuringSaveIsIgnored()
    {
        TaskCompletionSource<bool> saved = new();
        EnergyPurchaseTransaction transaction = Transaction(() => saved.Task);
        Task<EnergyPurchaseResult> first = transaction.PurchaseAsync(100, 20, 20);
        Assert.That(await transaction.PurchaseAsync(100, 20, 20), Is.EqualTo(EnergyPurchaseResult.Busy));
        saved.SetResult(true);
        Assert.That(await first, Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.Gem, Is.EqualTo(2900));
        Assert.That(currency.NowEnerge, Is.EqualTo(50));
    }

    [Test]
    public void FailedPreparationNeverCharges()
    {
        EnergyPurchaseTransaction transaction = new(currency,
            () => Task.FromException(new InvalidOperationException("server unavailable")),
            () => currency.SaveAsync(), () => new DateTimeOffset(2026, 10, 29, 0, 0, 0, TimeSpan.Zero));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await transaction.PurchaseAsync(100, 20, 20));
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.NowEnerge, Is.EqualTo(30));
        Assert.That(transaction.HasPendingSave, Is.False);
    }

    [Test]
    public void ServerProjectionAndStageConsumptionPreservePurchasedEnergy()
    {
        RemoteResourceState resources = new()
        {
            version = 1, migrationVersion = "server-resource-state-v1", energy = 50,
            maxEnergy = 30, energyRecoverySeconds = 300, serverNow = 1790000000,
            energyPurchaseVersion = 1, energyPurchaseDayKey = Day, energyPurchasesToday = 1
        };
        Assert.That(RemoteEconomyProjection.IsResourceStateComplete(resources), Is.True);
        currency.ApplyAuthoritativeResources(resources);
        Assert.That(currency.NowEnerge, Is.EqualTo(50));
        Assert.That(currency.TrySpendEnerge(5), Is.True);
        Assert.That(currency.NowEnerge, Is.EqualTo(45));
        currency.AddEnerge(5);
        Assert.That(currency.NowEnerge, Is.EqualTo(50));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 20), Is.EqualTo(19));
    }

    [TestCase(50, 50)]
    [TestCase(29, 30)]
    public async Task OfflineRecoveryStopsAtNaturalCapWithoutDestroyingOverflow(int stored, int expected)
    {
        await new LocalCurrencyDataStore(directory).SaveAsync(new CurrencyData
        { nowEnerge = stored, energeRecoveryTimeRemained = 1, lastUpdatedUnixTime = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeSeconds() });
        await currency.LoadAsync();
        Assert.That(currency.NowEnerge, Is.EqualTo(expected));
    }

    [Test]
    public async Task AdEnergyRetryPreservesOriginalGrantAndSeparateLimits()
    {
        int saves = 0;
        var transaction = Transaction(() => ++saves == 1
            ? Task.FromException(new IOException("Lost save response"))
            : currency.SaveAsync());

        Assert.ThrowsAsync<IOException>(async () => { await transaction.ClaimAdAsync(15, 5, Day); });
        Assert.That(transaction.HasPendingSave, Is.True);
        Assert.That(currency.NowEnerge, Is.EqualTo(45));
        Assert.That(await transaction.ClaimAdAsync(15, 5, "2026-10-30"), Is.EqualTo(EnergyPurchaseResult.Success));
        await currency.LoadAsync();
        Assert.That(currency.NowEnerge, Is.EqualTo(45));
        Assert.That(currency.Gem, Is.EqualTo(3000));
        Assert.That(currency.GetEnergyAdsRemaining(Day, 5), Is.EqualTo(4));
        Assert.That(currency.GetEnergyAdsRemaining("2026-10-30", 5), Is.EqualTo(5));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 5), Is.EqualTo(5));
    }

    EnergyPurchaseTransaction Transaction(Func<Task> save) => new(currency, () => Task.CompletedTask, save,
        () => new DateTimeOffset(2026, 10, 29, 0, 0, 0, TimeSpan.Zero));
}
#endif
