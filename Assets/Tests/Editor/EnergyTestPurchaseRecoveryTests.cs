#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class EnergyTestPurchaseRecoveryTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Day = "2026-11-16";
    string directory;
    RemoteSnapshotSaveOutbox snapshots;
    RemoteEnergyTestPurchaseOutbox energy;
    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "projects-energy-test-" + Guid.NewGuid().ToString("N"));
        snapshots = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshots"));
        energy = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy"));
    }
    [TearDown] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    static RemoteEconomySnapshotResponse Snapshot(int revision, int walletRevision, int resourceRevision, int gem, int amount, int count) => new()
    {
        snapshotVersion = revision,
        profileState = new RemotePlayerState { playerId = Player, version = 1 },
        wallet = new RemoteWalletState { version = walletRevision, gold = 15, gem = gem },
        resources = new RemoteResourceState { version = resourceRevision, energy = amount, energyPurchaseDayKey = Day, energyPurchasesToday = count },
        heroes = new RemoteHeroState { version = 1 }, skills = new RemoteSkillState { version = 1 },
        stages = new RemoteStageState { version = 1 }, box = new RemoteBoxState { version = 1 }, runes = new RemoteRuneState { version = 1 }
    };
    [Test]
    public async Task SaveThenPurchasePreservesInFlightEnergyChangesAndSerializesSaves()
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        int gem = 120, runtimeEnergy = 25, count = 0;
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        var purchase = service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, gem, runtimeEnergy, count),
            next => baseline = next, (response, _) => { gem = response.snapshot.wallet.gem; runtimeEnergy += response.energyGranted; count = response.energyPurchasesToday; }, () => true);
        Assert.That(energy.Load(Player), Is.Not.Null);
        runtimeEnergy -= 5;
        var queued = service.SaveAsync(Player, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, gem, runtimeEnergy, count), next => baseline = next);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        store.Release.SetResult(true);
        await purchase; await queued;
        Assert.That(gem, Is.EqualTo(20));
        Assert.That(runtimeEnergy, Is.EqualTo(40));
        Assert.That(count, Is.EqualTo(1));
        Assert.That(queued.Result.snapshot.resources.energy, Is.EqualTo(40));
        Assert.That(energy.Load(Player), Is.Null);
    }

    [Test]
    public void CorruptEnergyJournalBlocksRecoveryWithoutDeletingTheFile()
    {
        var request = new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
            expectedSnapshotVersion = 3, expectedWalletVersion = 2, expectedResourceVersion = 2 };
        energy.Save(Player, request, new RemoteWalletState { version = 2, gem = 120, gold = 15 },
            new RemoteResourceState { version = 2, energy = 25, energyPurchaseDayKey = Day, energyPurchasesToday = 0 });
        string file = Directory.GetFiles(directory, "pending.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(file, "{}");
        Assert.Throws<InvalidDataException>(() => energy.Load(Player));
        Assert.That(File.Exists(file), Is.True);
    }
    [Test]
    public async Task LostResponseSurvivesRestartAndReplaysWithoutDoublePurchase()
    {
        var store = new FakeStore { LoseResponse = true };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        Assert.ThrowsAsync<IOException>(async () => await service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 25, 0),
            next => baseline = next, (_, _) => Assert.Fail("No lost response may be projected."), () => true));
        var pending = new RemoteEnergyTestPurchaseOutbox(Path.Combine(directory, "energy")).Load(Player);
        Assert.That(pending, Is.Not.Null);
        var replay = await store.PurchaseTestEnergyAsync(pending.request);
        Assert.That(replay.replayed, Is.True);
        Assert.That(replay.snapshot.wallet.gem, Is.EqualTo(20));
        Assert.That(store.CommitCount, Is.EqualTo(1));
        var validator = typeof(RemoteSnapshotSaveService).GetMethod("ValidateEnergyTestResponse", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validator.Invoke(null, new object[] { Player, pending, replay, null, true }));
    }
    [Test]
    public void ServerNaturalRecoveryDuringPurchaseDefersProjectionAndRetainsOutbox()
    {
        var store = new FakeStore { AdditionalRecovery = 1 };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 25, 0),
            next => baseline = next, (_, _) => Assert.Fail("Natural recovery must not be applied twice."), () => true));
        var pending = energy.Load(Player);
        Assert.That(pending, Is.Not.Null);
        var validator = typeof(RemoteSnapshotSaveService).GetMethod("ValidateEnergyTestResponse", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validator.Invoke(null, new object[] { Player, pending, store.Committed, null, true }));
    }

    [Test]
    public void ServerNewDayResetsPurchaseCountDuringRecovery()
    {
        var baseline = Snapshot(3, 2, 2, 120, 25, 4);
        var request = new RemoteEnergyTestPurchaseRequest { requestId = Guid.NewGuid().ToString("N"),
            expectedSnapshotVersion = 3, expectedWalletVersion = 2, expectedResourceVersion = 2 };
        var pending = energy.Save(Player, request, baseline.wallet, baseline.resources);
        var after = Snapshot(4, 3, 3, 20, 45, 1);
        after.resources.energyPurchaseDayKey = "2026-11-17";
        var response = new RemoteEnergyTestPurchaseResponse { requestId = request.requestId, command = "PurchaseEnergyTest",
            replayed = true, committedSnapshotVersion = 4, gemCost = 100, energyGranted = 20,
            energyPurchaseDayKey = "2026-11-17", energyPurchasesToday = 1, snapshot = after };
        var validator = typeof(RemoteSnapshotSaveService).GetMethod("ValidateEnergyTestResponse", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validator.Invoke(null, new object[] { Player, pending, response, null, true }));
    }
    [TestCase("INSUFFICIENT_CURRENCY", false)] [TestCase("STATE_REVISION_CONFLICT", false)]
    [TestCase("TEST_ENERGY_FINAL_INSUFFICIENT_CURRENCY", true)] [TestCase("TEST_ENERGY_FINAL_DAILY_LIMIT", true)]
    [TestCase("TEST_ENERGY_FINAL_STORAGE_LIMIT", true)]
    public void OnlyAtomicFinalRejectionsRemoveTheCommand(string reason, bool final)
    {
        var store = new FakeStore { RejectReason = reason };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 25, 0),
            next => baseline = next, (_, _) => Assert.Fail("A rejected purchase must not project."), () => true));
        Assert.That(energy.Load(Player) == null, Is.EqualTo(final));
    }
    [Test]
    public void FinalRevisionConflictSavesInFlightProgressAndAppliesRefund()
    {
        var store = new FakeStore { RejectReason = "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT", Release = new TaskCompletionSource<bool>(), RefundOnSecondSave = true };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        int gem = 120, runtimeEnergy = 25;
        var service = new RemoteSnapshotSaveService(store, snapshots,
            projectRefundAdjustment: (_, delta) => gem += delta, energyTestOutbox: energy);
        var purchase = service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, gem, runtimeEnergy, 0),
            next => baseline = next, (_, _) => Assert.Fail("Rejected purchase must not be projected."), () => true);
        runtimeEnergy -= 5;
        store.Release.SetResult(true);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await purchase);
        Assert.That(store.LastSavedEnergy, Is.EqualTo(20));
        Assert.That(gem, Is.Zero);
        Assert.That(baseline.wallet.gem, Is.Zero);
        Assert.That(energy.Load(Player), Is.Null);
        Assert.That(snapshots.LoadAll(Player), Is.Empty);
    }

    [Test]
    public void FinalRevisionConflictWithFailedSaveKeepsBothJournals()
    {
        var store = new FakeStore { RejectReason = "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT", FailSecondSave = true };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        Assert.ThrowsAsync<IOException>(async () => await service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 20, 0),
            next => baseline = next, (_, _) => Assert.Fail("Rejected purchase must not project."), () => true));
        Assert.That(energy.Load(Player), Is.Not.Null);
        Assert.That(snapshots.LoadAll(Player).Count, Is.EqualTo(1));
        Assert.That(snapshots.LoadAll(Player)[0].Request.snapshot.resources.energy, Is.EqualTo(20));
    }

    [Test]
    public void AccountChangeAtFinalConflictRetainsOriginalCommand()
    {
        var store = new FakeStore { RejectReason = "TEST_ENERGY_FINAL_STATE_REVISION_CONFLICT", Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0); bool same = true;
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        var purchase = service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 20, 0),
            next => baseline = next, (_, _) => Assert.Fail("Rejected purchase must not project."), () => same);
        same = false;
        store.Release.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await purchase);
        Assert.That(energy.Load(Player), Is.Not.Null);
        Assert.That(snapshots.LoadAll(Player), Is.Empty);
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void AccountChangeAfterCommitRetainsCommandWithoutProjection()
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0); bool same = true, projected = false;
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        var purchase = service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 25, 0),
            next => baseline = next, (_, _) => projected = true, () => same);
        same = false; store.Release.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await purchase);
        Assert.That(projected, Is.False);
        Assert.That(energy.Load(Player), Is.Not.Null);
    }
    [TestCase(false)] [TestCase(true)]
    public void BaselineMutatedInPlaceWhileWaitingRetainsCommand(bool withoutVersionChange)
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 120, 25, 0);
        var service = new RemoteSnapshotSaveService(store, snapshots, energyTestOutbox: energy);
        var purchase = service.PurchaseTestEnergyAsync(Player, store, () => baseline,
            source => Snapshot(source.snapshotVersion, source.wallet.version, source.resources.version, 120, 25, 0),
            next => baseline = next, (_, _) => Assert.Fail("A changed baseline must not be projected."), () => true);
        if (withoutVersionChange) baseline.wallet.gold++;
        else baseline.heroes.version++;
        store.Release.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await purchase);
        Assert.That(energy.Load(Player), Is.Not.Null);
    }
    sealed class FakeStore : IRemotePlayerSnapshotDataStore, IRemoteEnergyTestPurchaseDataStore
    {
        public int SaveCount, CommitCount, AdditionalRecovery;
        public bool LoseResponse, RefundOnSecondSave, FailSecondSave;
        public int LastSavedEnergy;
        public string RejectReason;
        public TaskCompletionSource<bool> Release;
        public RemoteEnergyTestPurchaseResponse Committed;
        public Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(RemotePlayerSnapshotSaveRequest request, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            LastSavedEnergy = request.snapshot.resources.energy;
            if (SaveCount == 2 && FailSecondSave) throw new IOException("Lost save response.");
            var next = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(request.snapshot));
            next.snapshotVersion++; next.wallet.version++; next.resources.version++;
            int adjustment = SaveCount == 2 && RefundOnSecondSave ? -120 : 0;
            if (adjustment != 0) { next.snapshotVersion++; next.wallet.gem += adjustment; }
            return Task.FromResult(new RemotePlayerSnapshotSaveResponse { requestId = request.requestId, snapshotVersion = next.snapshotVersion,
                committedSnapshotVersion = next.snapshotVersion, refundGemAdjustment = adjustment, snapshot = next });
        }
        public async Task<RemoteEnergyTestPurchaseResponse> PurchaseTestEnergyAsync(RemoteEnergyTestPurchaseRequest request, CancellationToken cancellationToken = default)
        {
            if (Release != null) await Release.Task;
            if (Committed != null) return new RemoteEnergyTestPurchaseResponse { requestId = Committed.requestId, command = Committed.command,
                replayed = true, committedSnapshotVersion = Committed.committedSnapshotVersion, gemCost = 100, energyGranted = 20,
                energyPurchaseDayKey = Day, energyPurchasesToday = 1, snapshot = Committed.snapshot };
            if (RejectReason != null) throw new RemotePlayerApiException(409, RejectReason, "");
            CommitCount++;
            var snapshot = Snapshot(request.expectedSnapshotVersion + 1, request.expectedWalletVersion + 1,
                request.expectedResourceVersion + 1, 20, 45 + AdditionalRecovery, 1);
            Committed = new RemoteEnergyTestPurchaseResponse { requestId = request.requestId, command = "PurchaseEnergyTest",
                committedSnapshotVersion = snapshot.snapshotVersion, gemCost = 100, energyGranted = 20,
                energyPurchaseDayKey = Day, energyPurchasesToday = 1, snapshot = snapshot };
            if (LoseResponse) { LoseResponse = false; throw new IOException("The committed response was lost."); }
            return Committed;
        }
    }
}
#endif
