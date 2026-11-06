#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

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
