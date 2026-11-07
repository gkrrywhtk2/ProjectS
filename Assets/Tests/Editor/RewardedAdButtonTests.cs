#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class RewardedAdButtonTests
{
    const string Day = "2026-11-07";
    GameObject root;
    CurrencyManager currency;
    string directory;
    object previousState, previousHandshake;

    static FieldInfo SessionField(string field) => typeof(BackendSession).GetField(field, BindingFlags.NonPublic | BindingFlags.Static);

    [SetUp]
    public async Task SetUp()
    {
        previousState = SessionField("state").GetValue(null);
        previousHandshake = SessionField("handshakeResult").GetValue(null);
        SessionField("state").SetValue(null, BackendSessionState.Bypassed);
        SessionField("handshakeResult").SetValue(null, null);
        directory = Path.Combine(Path.GetTempPath(), "rewarded-button-" + Guid.NewGuid().ToString("N"));
        root = new GameObject("RewardedButtonTests");
        root.SetActive(false);
        currency = root.AddComponent<CurrencyManager>();
        currency.SetDataStore(new LocalCurrencyDataStore(directory));
        await currency.EnsureLoadedAsync();
        currency.SetGold(100);
        currency.SetGem(20);
        currency.SetEnerge(30);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(root);
        SessionField("state").SetValue(null, previousState);
        SessionField("handshakeResult").SetValue(null, previousHandshake);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Test]
    public async Task DifferentPlacementsAndMultipleRewardsPersistIndependentLimits()
    {
        var claim = new RewardedAdClaimTransaction(() => Task.CompletedTask, () =>
        {
            currency.AddGold(500);
            currency.AddGem(10);
            return currency.TryRecordRewardedAdClaim("event_reward", Day, 1);
        }, () => currency.SaveAsync());
        Assert.That(await claim.ClaimAsync(), Is.True);
        Assert.That(currency.TryRecordRewardedAdClaim("free_gold", Day, 3), Is.True);
        await currency.SaveAsync();
        await currency.LoadAsync();
        Assert.That(currency.Gold, Is.EqualTo(600));
        Assert.That(currency.Gem, Is.EqualTo(30));
        Assert.That(currency.GetRewardedAdsRemaining("event_reward", Day, 1), Is.Zero);
        Assert.That(currency.GetRewardedAdsRemaining("free_gold", Day, 3), Is.EqualTo(2));
        Assert.That(currency.GetEnergyAdsRemaining(Day, 5), Is.EqualTo(5));
    }

    [Test]
    public async Task EnergyPlacementPreservesLegacyCountsAndSeparateGemPurchaseLimit()
    {
        Assert.That(currency.TryClaimAdEnergy(15, 5, Day), Is.EqualTo(EnergyPurchaseResult.Success));
        Assert.That(currency.TryRecordRewardedAdClaim(CurrencyManager.EnergyAdPlacementId, Day, 5), Is.True);
        currency.AddEnerge(15);
        await currency.SaveAsync();
        await currency.LoadAsync();
        Assert.That(currency.NowEnerge, Is.EqualTo(60));
        Assert.That(currency.GetRewardedAdsRemaining(CurrencyManager.EnergyAdPlacementId, Day, 5), Is.EqualTo(3));
        Assert.That(currency.GetEnergyPurchasesRemaining(Day, 5), Is.EqualTo(5));
        Assert.That(currency.GetCurrentDataSnapshot().rewardedAdClaims, Is.Empty);
    }

    [Test]
    public async Task SaveRetryAndDuplicateEarnedCallbacksNeverGrantOrCountTwice()
    {
        int grants = 0, saves = 0;
        var claim = new RewardedAdClaimTransaction(() => Task.CompletedTask, () =>
        {
            grants++;
            currency.AddGold(1000);
            return currency.TryRecordRewardedAdClaim("free_gold", Day, 3);
        }, () => ++saves == 1 ? Task.FromException(new IOException("lost response")) : currency.SaveAsync());
        Assert.ThrowsAsync<IOException>(async () => await claim.ClaimAsync());
        Assert.That(claim.HasPendingSave, Is.True);
        Assert.That(await claim.ClaimAsync(), Is.True);
        Assert.That(await claim.ClaimAsync(), Is.True);
        Assert.That(grants, Is.EqualTo(1));
        Assert.That(saves, Is.EqualTo(2));
        Assert.That(currency.Gold, Is.EqualTo(1100));
        Assert.That(currency.GetRewardedAdsRemaining("free_gold", Day, 3), Is.EqualTo(2));
    }

    [Test]
    public async Task RepeatedClickWhileSavingDoesNotApplyAnotherGrant()
    {
        int grants = 0;
        var saved = new TaskCompletionSource<bool>();
        var claim = new RewardedAdClaimTransaction(() => Task.CompletedTask, () => { grants++; return true; }, () => saved.Task);
        Task<bool> first = claim.ClaimAsync();
        Assert.That(await claim.ClaimAsync(), Is.False);
        saved.SetResult(true);
        Assert.That(await first, Is.True);
        Assert.That(grants, Is.EqualTo(1));
    }

    [Test]
    public void AccountChangeBeforeGrantNeverMutatesRewards()
    {
        int grants = 0;
        var claim = new RewardedAdClaimTransaction(() => Task.FromException(new OperationCanceledException()),
            () => { grants++; return true; }, () => Task.CompletedTask);
        Assert.CatchAsync<OperationCanceledException>(async () => await claim.ClaimAsync());
        Assert.That(grants, Is.Zero);
        Assert.That(claim.HasPendingSave, Is.False);
    }

    [Test]
    public void PlacementLimitResetsOnNextDayAndNeverOnClockRollback()
    {
        Assert.That(currency.TryRecordRewardedAdClaim("event_reward", Day, 1), Is.True);
        Assert.That(currency.TryRecordRewardedAdClaim("event_reward", "2026-11-06", 1), Is.False);
        Assert.That(currency.TryRecordRewardedAdClaim("event_reward", "2026-11-08", 1), Is.True);
        Assert.That(currency.GetRewardedAdsRemaining("event_reward", "2026-11-08", 1), Is.Zero);
        Assert.That(currency.GetRewardedAdsRemaining("event_reward", "2026-11-08", 0), Is.EqualTo(int.MaxValue));
        Assert.That(currency.TryRecordRewardedAdClaim("bad id", Day, 1), Is.False);
        Assert.That(currency.TryRecordRewardedAdClaim("free_gold\n", Day, 1), Is.False);
    }

    [Test]
    public void CentralIdChangeAppliesToDifferentButtonsAndKeepsPlatformIdsSeparate()
    {
        RewardedAdSettings settings = RewardedAdSettings.Load();
        Assert.That(settings, Is.Not.Null, "The central settings asset must be included in Resources.");
        var serialized = new SerializedObject(settings);
        string originalIos = serialized.FindProperty("iosAdUnitId").stringValue;
        string originalAndroid = serialized.FindProperty("androidAdUnitId").stringValue;
        bool wasDirty = EditorUtility.IsDirty(settings);
        try
        {
            serialized.FindProperty("iosAdUnitId").stringValue = "ios-first";
            serialized.FindProperty("androidAdUnitId").stringValue = "android-first";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            RewardedAdButton first = CreateButton("free_gold");
            RewardedAdButton second = CreateButton("event_reward");
            RewardedAdPlacement previousFirst = Placement(first);
            Assert.That(previousFirst.AdUnitId, Is.EqualTo(settings.ActiveAdUnitId));
            Assert.That(Placement(second).AdUnitId, Is.EqualTo(settings.ActiveAdUnitId));

            serialized.FindProperty("iosAdUnitId").stringValue = "ios-updated";
            serialized.FindProperty("androidAdUnitId").stringValue = "android-updated";
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Assert.That(settings.GetAdUnitId(true), Is.EqualTo("ios-updated"));
            Assert.That(settings.GetAdUnitId(false), Is.EqualTo("android-updated"));
            Assert.That(Placement(first).AdUnitId, Is.EqualTo(settings.ActiveAdUnitId));
            Assert.That(Placement(second).AdUnitId, Is.EqualTo(settings.ActiveAdUnitId));
            Assert.That(Placement(first), Is.Not.SameAs(previousFirst));
            Assert.That(Placement(first).Id, Is.EqualTo("free_gold"));
            Assert.That(Placement(second).Id, Is.EqualTo("event_reward"));
        }
        finally
        {
            serialized.FindProperty("iosAdUnitId").stringValue = originalIos;
            serialized.FindProperty("androidAdUnitId").stringValue = originalAndroid;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            if (!wasDirty) EditorUtility.ClearDirty(settings);
        }
    }

    [Test]
    public void MissingCentralSettingsDoesNotFallBackToAnEmbeddedId()
    {
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        FieldInfo cached = typeof(RewardedAdSettings).GetField("cachedSettings", flags);
        FieldInfo attempted = typeof(RewardedAdSettings).GetField("loadAttempted", flags);
        object previousSettings = cached.GetValue(null), previousAttempted = attempted.GetValue(null);
        try
        {
            cached.SetValue(null, null);
            attempted.SetValue(null, true);
            Assert.That(Placement(CreateButton("free_gold")).AdUnitId, Is.Null);
        }
        finally
        {
            cached.SetValue(null, previousSettings);
            attempted.SetValue(null, previousAttempted);
        }
    }

    RewardedAdButton CreateButton(string id)
    {
        var host = new GameObject(id, typeof(RectTransform), typeof(Button));
        host.transform.SetParent(root.transform, false);
        RewardedAdButton button = host.AddComponent<RewardedAdButton>();
        button.Configure(id, Array.Empty<RewardItemStack>(), 3);
        return button;
    }

    static RewardedAdPlacement Placement(RewardedAdButton button) => (RewardedAdPlacement)typeof(RewardedAdButton)
        .GetProperty("Placement", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(button);
}
#endif
