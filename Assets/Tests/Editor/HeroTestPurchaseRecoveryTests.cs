#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class HeroTestPurchaseRecoveryTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const int TestCost = 713; // Synthetic command fixture, independent of the live hero assets.
    string directory;
    RemoteSnapshotSaveOutbox snapshots;
    RemoteHeroTestPurchaseOutbox heroes;

    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "projects-hero-test-" + Guid.NewGuid().ToString("N"));
        snapshots = new RemoteSnapshotSaveOutbox(Path.Combine(directory, "snapshots"));
        heroes = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes"));
    }
    [TearDown] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    static RemoteEconomySnapshotResponse Snapshot(int revision, int walletRevision, int heroRevision, int gem, bool owned) => new()
    {
        snapshotVersion = revision,
        profileState = new RemotePlayerState { playerId = Player, version = 1 },
        wallet = new RemoteWalletState { version = walletRevision, gold = 15, gem = gem },
        heroes = new RemoteHeroState { version = heroRevision, contentVersion = "test-v1", heroes = new[]
            { new RemoteHeroProgress { heroId = "hero_cozic", isOwned = owned } } },
        resources = new RemoteResourceState { version = 1 }, skills = new RemoteSkillState { version = 1 },
        stages = new RemoteStageState { version = 1 }, box = new RemoteBoxState { version = 1 }, runes = new RemoteRuneState { version = 1 }
    };

    static RemoteHeroTestPurchaseRequest HeroRequest(string heroId, int cost) => new()
    {
        requestId = Guid.NewGuid().ToString("N"), heroId = heroId, expectedGemCost = cost,
        contentVersion = "test-v1", expectedSnapshotVersion = 3, expectedWalletVersion = 2, expectedHeroVersion = 2
    };

    [TestCase("Cozic")] [TestCase("Dunk")] [TestCase("Enerzen")] [TestCase("Firero")]
    [TestCase("Hook")] [TestCase("Opti")] [TestCase("Soni")]
    public void JournalBindsHeroAndCostAndRejectsDifferentReceipts(string asset)
    {
        var hero = AssetDatabase.LoadAssetAtPath<HeroData>($"Assets/Scripts/Hero/SO/HeroData_{asset}.asset");
        Assert.That(hero, Is.Not.Null);
        string heroId = hero.HeroId;
        int cost = hero.price;
        Assert.That(cost, Is.Positive);
        var request = HeroRequest(heroId, cost);
        heroes.Save(Player, request, new RemoteWalletState { gem = cost, gold = 15 });
        var entry = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes")).Load(Player);
        Assert.That(entry.schemaVersion, Is.EqualTo(3));
        Assert.That(entry.request.expectedGemCost, Is.EqualTo(cost));
        Assert.That(RemoteHeroTestPurchaseOutbox.ExpectedCost(entry), Is.EqualTo(cost));
        var snapshot = Snapshot(4, 3, 3, 0, true);
        snapshot.heroes.heroes[0].heroId = heroId;
        var response = new RemoteHeroTestPurchaseResponse { requestId = request.requestId, command = "PurchaseHeroTest",
            heroId = heroId, gemCost = cost, committedSnapshotVersion = 4, snapshot = snapshot };
        var validator = typeof(RemoteSnapshotSaveService).GetMethod("ValidateHeroTestResponse", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validator.Invoke(null, new object[] { Player, entry, response, null, true }));
        response.heroId = heroId == "hero_cozic" ? "hero_dunk" : "hero_cozic";
        Assert.Throws<TargetInvocationException>(() => validator.Invoke(null, new object[] { Player, entry, response, null, true }));
        response.heroId = null;
        Assert.Throws<TargetInvocationException>(() => validator.Invoke(null, new object[] { Player, entry, response, null, true }));
        response.heroId = heroId;
        response.gemCost++;
        Assert.Throws<TargetInvocationException>(() => validator.Invoke(null, new object[] { Player, entry, response, null, true }));
        Assert.That(heroes.Load(Player), Is.Not.Null);
    }

    [TestCase(0)] [TestCase(-1)]
    public void NewJournalRejectsMissingOrNegativePrice(int cost)
    {
        Assert.Throws<ArgumentException>(() => heroes.Save(Player, HeroRequest("hero_cozic", cost),
            new RemoteWalletState { gem = 1500, gold = 15 }));
        Assert.That(heroes.Load(Player), Is.Null);
    }

    [Test]
    public void JournalRetainsButRejectsAnInconsistentRequestPrice()
    {
        var entry = heroes.Save(Player, HeroRequest("hero_cozic", TestCost), new RemoteWalletState { gem = 1500 });
        entry.request.expectedGemCost++;
        string file = Directory.GetFiles(directory, "pending.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(file, JsonUtility.ToJson(entry));
        Assert.Throws<InvalidDataException>(() => heroes.Load(Player));
        Assert.That(File.Exists(file), Is.True);
    }

    [Test]
    public async Task SaveThenPurchaseRetainsSubsequentGameplayAndSerializesSave()
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        int runtimeGem = 1500, runtimeGold = 15; bool runtimeOwned = false;
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        var purchase = service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store, () => baseline,
            source => { var next = Snapshot(source.snapshotVersion, source.wallet.version, source.heroes.version, runtimeGem, runtimeOwned); next.wallet.gold = runtimeGold; return next; },
            next => baseline = next, next => { runtimeGem = next.wallet.gem; runtimeOwned = true; }, () => true);
        Assert.That(heroes.Load(Player).request.expectedGemCost, Is.EqualTo(TestCost));
        runtimeGold = 42;
        var queued = service.SaveAsync(Player, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            source => { var next = Snapshot(source.snapshotVersion, source.wallet.version, source.heroes.version, runtimeGem, runtimeOwned); next.wallet.gold = runtimeGold; return next; }, next => baseline = next);
        Assert.That(store.SaveCount, Is.EqualTo(1));
        store.Release.SetResult(true);
        await purchase; await queued;
        Assert.That(runtimeGem, Is.EqualTo(1500 - TestCost));
        Assert.That(runtimeOwned, Is.True);
        Assert.That(queued.Result.snapshot.wallet.gold, Is.EqualTo(42));
        Assert.That(heroes.Load(Player), Is.Null);
    }

    [Test]
    public void DifferentChargeWithMatchingWalletIsNotProjected()
    {
        var store = new FakeStore { ChargedCost = TestCost + 1 };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.PurchaseTestHeroAsync(
            Player, "hero_cozic", TestCost, store, () => baseline, next => next,
            next => baseline = next, _ => Assert.Fail("A different price must not be projected."), () => true));
        Assert.That(store.CommitCount, Is.EqualTo(1));
        Assert.That(baseline.wallet.gem, Is.EqualTo(1500));
        Assert.That(heroes.Load(Player).request.expectedGemCost, Is.EqualTo(TestCost));
    }

    [Test]
    public void CorruptHeroJournalBlocksRecoveryWithoutDeletingTheFile()
    {
        var request = HeroRequest("hero_cozic", TestCost);
        heroes.Save(Player, request, new RemoteWalletState { version = 2, gem = 1500, gold = 15 });
        string file = Directory.GetFiles(directory, "pending.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(file, "{}");
        Assert.Throws<InvalidDataException>(() => heroes.Load(Player));
        Assert.That(File.Exists(file), Is.True);
    }

    [Test]
    public void PendingPlayPurchaseBlocksHeroBeforeCreatingASecondJournal()
    {
        var play = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "play"));
        play.GetOrCreate(Player, "pending-play-token");
        var store = new FakeStore();
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, googlePlayOutbox: play, heroTestOutbox: heroes);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail(), () => true));
        Assert.That(store.SaveCount, Is.Zero);
        Assert.That(heroes.Load(Player), Is.Null);
        Assert.That(play.HasUnsettled(Player), Is.True);
    }

    [Test]
    public async Task UncertainHeroPurchaseBlocksQueuedPlayClaimBeforeCreatingASecondJournal()
    {
        var play = new RemoteGooglePlayIapOutbox(Path.Combine(directory, "play"));
        var store = new FakeStore { Release = new TaskCompletionSource<bool>(), LoseResponse = true };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, googlePlayOutbox: play, heroTestOutbox: heroes);
        var purchase = service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store, () => baseline,
            next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail(), () => true);
        var claim = service.ClaimGooglePlayTestAsync(Player, "next-play-token", store, () => baseline,
            next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail(), () => true);
        store.Release.SetResult(true);
        // The queued claim resumes on Unity's main thread when the purchase
        // releases the gate. Do not synchronously wait for that continuation.
        try { await purchase; Assert.Fail("The purchase response should be lost."); }
        catch (IOException) { }
        try { await claim; Assert.Fail("An unresolved purchase must block the claim."); }
        catch (InvalidOperationException) { }
        Assert.That(heroes.Load(Player), Is.Not.Null);
        Assert.That(play.LoadAll(Player), Is.Empty);
    }

    [Test]
    public async Task LostResponseRetainsExactCommandAndStartupReplayDoesNotDoubleSpend()
    {
        var store = new FakeStore { LoseResponse = true };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<IOException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("No lost response may be projected."), () => true));
        var pending = new RemoteHeroTestPurchaseOutbox(Path.Combine(directory, "heroes")).Load(Player);
        Assert.That(pending, Is.Not.Null);
        var replay = await store.PurchaseTestHeroAsync(pending.request);
        Assert.That(replay.replayed, Is.True);
        Assert.That(replay.snapshot.wallet.gem, Is.EqualTo(1500 - TestCost));
        Assert.That(store.CommitCount, Is.EqualTo(1));
        var validator = typeof(RemoteSnapshotSaveService).GetMethod("ValidateHeroTestResponse", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.DoesNotThrow(() => validator.Invoke(null, new object[] { Player, pending, replay, null, true }));
    }

    [Test]
    public void AccountSwitchAfterCommitDoesNotProjectAndRetainsOutbox()
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        bool same = true, projected = false;
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        var purchase = service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store, () => baseline,
            next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => projected = true, () => same);
        same = false; store.Release.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await purchase);
        Assert.That(projected, Is.False);
        Assert.That(heroes.Load(Player), Is.Not.Null);
        Assert.That(heroes.Load("12345678-1234-4234-8234-123456789abd"), Is.Null);
    }

    [Test]
    public void UnexpectedConcurrentServerChangeRetainsOutbox()
    {
        var store = new FakeStore { ChangeResourceVersion = true };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("Concurrent change must not project."), () => true));
        Assert.That(heroes.Load(Player), Is.Not.Null);
    }

    [Test]
    public void AcknowledgedBaselineMutatedInPlaceWhileWaitingRetainsCommand()
    {
        var store = new FakeStore { Release = new TaskCompletionSource<bool>() };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        var purchase = service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("A changed baseline must not be projected."), () => true);
        baseline.resources.version++;
        store.Release.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await purchase);
        Assert.That(heroes.Load(Player), Is.Not.Null);
    }

    [TestCase("INSUFFICIENT_CURRENCY")] [TestCase("ALREADY_OWNED")] [TestCase("TEST_HERO_PRICE_MISMATCH")]
    public void RejectionWithoutAtomicDecisionRetainsCommandForRecovery(string reason)
    {
        var store = new FakeStore { RejectReason = reason };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("A rejected purchase must not project."), () => true));
        Assert.That(heroes.Load(Player), Is.Not.Null);
        Assert.That(store.CommitCount, Is.Zero);
    }

    [TestCase("TEST_HERO_FINAL_INSUFFICIENT_CURRENCY")] [TestCase("TEST_HERO_FINAL_ALREADY_OWNED")]
    [TestCase("TEST_HERO_FINAL_PRICE_MISMATCH")]
    public void AtomicFinalRejectionRemovesCommand(string reason)
    {
        var store = new FakeStore { RejectReason = reason };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("A rejected purchase must not project."), () => true));
        Assert.That(heroes.Load(Player), Is.Null);
        Assert.That(store.CommitCount, Is.Zero);
    }

    [Test]
    public void AmbiguousRevisionConflictRetainsCommandForRecovery()
    {
        var store = new FakeStore { RejectStateConflict = true };
        var baseline = Snapshot(0, 1, 1, 1500, false);
        var service = new RemoteSnapshotSaveService(store, snapshots, heroTestOutbox: heroes);
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.PurchaseTestHeroAsync(Player, "hero_cozic", TestCost, store,
            () => baseline, next => Snapshot(next.snapshotVersion, next.wallet.version, next.heroes.version, 1500, false),
            next => baseline = next, _ => Assert.Fail("An ambiguous response must not project."), () => true));
        Assert.That(heroes.Load(Player), Is.Not.Null);
    }

    sealed class FakeStore : IRemotePlayerSnapshotDataStore, IRemoteHeroTestPurchaseDataStore, IRemoteGooglePlayIapDataStore
    {
        public int SaveCount, CommitCount;
        public int ChargedCost = TestCost;
        public bool LoseResponse, ChangeResourceVersion, RejectStateConflict;
        public string RejectReason;
        public TaskCompletionSource<bool> Release;
        RemoteHeroTestPurchaseResponse committed;
        public Task<RemoteGooglePlayIapStatusResponse> GetGooglePlayIapStatusAsync(
            RemoteGooglePlayIapStatusRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<RemoteGooglePlayIapClaimResponse> ClaimGooglePlayIapAsync(
            RemoteGooglePlayIapClaimRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(RemotePlayerSnapshotSaveRequest request, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            var next = JsonUtility.FromJson<RemoteEconomySnapshotResponse>(JsonUtility.ToJson(request.snapshot));
            next.snapshotVersion++; next.wallet.version++; next.heroes.version++;
            return Task.FromResult(new RemotePlayerSnapshotSaveResponse { requestId = request.requestId, snapshotVersion = next.snapshotVersion, snapshot = next });
        }
        public async Task<RemoteHeroTestPurchaseResponse> PurchaseTestHeroAsync(RemoteHeroTestPurchaseRequest request, CancellationToken cancellationToken = default)
        {
            if (Release != null) await Release.Task;
            if (committed != null) return new RemoteHeroTestPurchaseResponse { requestId = committed.requestId, command = committed.command,
                heroId = committed.heroId, replayed = true, committedSnapshotVersion = committed.committedSnapshotVersion,
                gemCost = committed.gemCost, snapshot = committed.snapshot };
            if (RejectReason != null) throw new RemotePlayerApiException(409, RejectReason, "");
            if (RejectStateConflict) throw new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "");
            CommitCount++;
            var snapshot = Snapshot(request.expectedSnapshotVersion + 1, request.expectedWalletVersion + 1,
                request.expectedHeroVersion + 1, 1500 - ChargedCost, true);
            if (ChangeResourceVersion) snapshot.resources.version++;
            committed = new RemoteHeroTestPurchaseResponse { requestId = request.requestId, command = "PurchaseHeroTest",
                heroId = request.heroId, committedSnapshotVersion = snapshot.snapshotVersion, gemCost = ChargedCost, snapshot = snapshot };
            if (LoseResponse) { LoseResponse = false; throw new IOException("The committed response was lost."); }
            return committed;
        }
    }
}
#endif
