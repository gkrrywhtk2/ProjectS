#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class RemoteSnapshotSaveServiceTests
{
    const string PlayerId = "snapshot-test-player";
    string directory;
    RemoteSnapshotSaveOutbox outbox;

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "project-s-snapshot-test-" + Guid.NewGuid().ToString("N"));
        outbox = new RemoteSnapshotSaveOutbox(directory);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    [Test]
    public void OutboxPersistsExactRequestAndSeparatesPlayers()
    {
        RemotePlayerSnapshotSaveRequest request = Request("first-request", 4, 73);
        outbox.Enqueue(PlayerId, request);

        RemoteSnapshotSaveOutbox reopened = new(directory);
        IReadOnlyList<PendingRemoteSnapshotSave> pending = reopened.LoadAll(PlayerId);
        Assert.That(pending, Has.Count.EqualTo(1));
        Assert.That(pending[0].RequestId, Is.EqualTo(request.requestId));
        Assert.That(pending[0].Request.expectedSnapshotVersion, Is.EqualTo(4));
        Assert.That(pending[0].Request.snapshot.wallet.gold, Is.EqualTo(73));
        Assert.That(reopened.LoadAll("another-player"), Is.Empty);
        Assert.That(new RemoteSnapshotSaveOutbox("live", directory).LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void OutboxRoundTripsNestedGameplaySnapshotWithoutChangingTheRequest()
    {
        RemotePlayerSnapshotSaveRequest request = Request("full-request", 7, 91);
        request.snapshot.profileState = new RemotePlayerState
        {
            playerId = PlayerId,
            profile = new RemotePlayerProfile { displayName = "Player", level = 3 }
        };
        request.snapshot.resources = new RemoteResourceState { normalKey = 4, energy = 16 };
        request.snapshot.heroes = new RemoteHeroState
        {
            selectedHeroId = "hero_shuri",
            heroes = new[] { new RemoteHeroProgress { heroId = "hero_shuri", isOwned = true, level = 5 } }
        };
        request.snapshot.stages = new RemoteStageState
        {
            stages = new[] { new RemoteStageProgress
            {
                stageNumber = 2, stageLevel = 1, cleared = true,
                rewardBoxes = new[] { new RemoteStageRewardBox { boxIndex = 1, unlocked = true } }
            } }
        };
        request.snapshot.runes = new RemoteRuneState
        {
            equipment = new[] { new RemoteRuneEquipment
            {
                heroId = "hero_shuri", slots = new[] { "owned-rune-1", "" }
            } }
        };
        request.snapshot.runeInstances = new[] { new RemoteRuneInstance
        {
            ownedRuneId = "owned-rune-1", runeDefinitionId = "100101",
            location = "EQUIPPED", equippedHeroId = "hero_shuri", equippedSlotIndex = 0
        } };
        request.snapshot.dailyDeals = new RemoteDailyDealsState
        {
            dayKey = "2026-10-18", randomItemIds = new[] { "item-a" },
            purchasedItemIds = new[] { "item-a" }
        };

        string exactRequestJson = JsonUtility.ToJson(request);
        outbox.Enqueue(PlayerId, request);
        RemotePlayerSnapshotSaveRequest restored = new RemoteSnapshotSaveOutbox(directory)
            .LoadAll(PlayerId)[0].Request;

        Assert.That(JsonUtility.ToJson(restored), Is.EqualTo(exactRequestJson));
    }

    [Test]
    public void CorruptOutboxFailsClosedAndRetainsTheFile()
    {
        outbox.Enqueue(PlayerId, Request("corrupt-request", 0, 30));
        string path = Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(path, "{}");

        Assert.Throws<InvalidDataException>(() => outbox.LoadAll(PlayerId));
        Assert.That(File.Exists(path), Is.True);
    }

    [Test]
    public async Task LostAcknowledgementReplaysSameIdThenPersistsLatestRuntimeState()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        RemoteSnapshotSaveService firstSession = new(store, outbox);
        Assert.ThrowsAsync<IOException>(async () => await firstSession.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => Snapshot(0, 0),
            baseline => Snapshot(baseline.snapshotVersion, 10), _ => { }));

        string firstRequestId = outbox.LoadAll(PlayerId)[0].RequestId;
        RemoteSnapshotSaveService secondSession = new(store, new RemoteSnapshotSaveOutbox(directory));
        RemotePlayerSnapshotSaveResponse saved = await secondSession.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.StageEnded, () => Snapshot(1, 10),
            baseline => Snapshot(baseline.snapshotVersion, 25), _ => { });

        Assert.That(store.RequestIds, Has.Count.EqualTo(3));
        Assert.That(store.RequestIds[0], Is.EqualTo(firstRequestId));
        Assert.That(store.RequestIds[1], Is.EqualTo(firstRequestId));
        Assert.That(store.RequestIds[2], Is.Not.EqualTo(firstRequestId));
        Assert.That(saved.snapshotVersion, Is.EqualTo(2));
        Assert.That(saved.snapshot.wallet.gold, Is.EqualTo(25));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task StartupRecoveryUsesPendingRequestBeforeProjectingServerState()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        RemoteSnapshotSaveService firstSession = new(store, outbox);
        Assert.ThrowsAsync<IOException>(async () => await firstSession.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => Snapshot(0, 0),
            baseline => Snapshot(baseline.snapshotVersion, 50), _ => { }));

        RemoteSnapshotSaveService restarted = new(store, new RemoteSnapshotSaveOutbox(directory));
        RemotePlayerSnapshotSaveResponse recovered = await restarted.RecoverPendingAsync(PlayerId);

        Assert.That(recovered.replayed, Is.True);
        Assert.That(recovered.snapshot.wallet.gold, Is.EqualTo(50));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task StartupRecoveryReplaysTwoDurableRequestsInOrder()
    {
        outbox.Enqueue(PlayerId, Request("first-request", 0, 10));
        outbox.Enqueue(PlayerId, Request("second-request", 1, 20));
        FakeSnapshotStore store = new();

        RemotePlayerSnapshotSaveResponse recovered = await new RemoteSnapshotSaveService(
            store, new RemoteSnapshotSaveOutbox(directory)).RecoverPendingAsync(PlayerId);

        Assert.That(store.RequestIds, Is.EqualTo(new[] { "first-request", "second-request" }));
        Assert.That(recovered.snapshotVersion, Is.EqualTo(2));
        Assert.That(recovered.snapshot.wallet.gold, Is.EqualTo(20));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task ConcurrentSavesReadTheLatestAcknowledgedBaselineInsideTheGate()
    {
        FakeSnapshotStore store = new()
        {
            FirstSaveRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        RemoteSnapshotSaveService service = new(store, outbox);
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 0);

        Task<RemotePlayerSnapshotSaveResponse> first = service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => baseline, state => Snapshot(state.snapshotVersion, 11), state => baseline = state);
        Task<RemotePlayerSnapshotSaveResponse> second = service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.StageEnded,
            () => baseline, state => Snapshot(state.snapshotVersion, 22), state => baseline = state);
        Assert.That(store.RequestIds, Has.Count.EqualTo(1));

        store.FirstSaveRelease.SetResult(true);
        await Task.WhenAll(first, second);

        Assert.That(first.Result.snapshotVersion, Is.EqualTo(1));
        Assert.That(second.Result.snapshotVersion, Is.EqualTo(2));
        Assert.That(second.Result.snapshot.wallet.gold, Is.EqualTo(22));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task RuntimeMutationDuringCredentialWaitCannotChangeTheDurableRequestBody()
    {
        FakeSnapshotStore store = new()
        {
            FirstSaveRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        RemoteEconomySnapshotResponse runtime = Snapshot(0, 10);
        RemoteSnapshotSaveService service = new(store, outbox);

        Task<RemotePlayerSnapshotSaveResponse> save = service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => Snapshot(0, 0), _ => runtime, _ => { });
        runtime.wallet.gold = 999;
        Assert.That(outbox.LoadAll(PlayerId)[0].Request.snapshot.wallet.gold, Is.EqualTo(10));

        store.FirstSaveRelease.SetResult(true);
        RemotePlayerSnapshotSaveResponse response = await save;
        Assert.That(response.snapshot.wallet.gold, Is.EqualTo(10));
    }

    [Test]
    public async Task LaterServerWriteCannotBeOverwrittenByStaleRuntimeAfterReplay()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        RemoteSnapshotSaveService firstSession = new(store, outbox);
        Assert.ThrowsAsync<IOException>(async () => await firstSession.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => Snapshot(0, 0), _ => Snapshot(0, 10), _ => { }));

        store.ReplayOverride = Snapshot(2, 100);
        RemoteSnapshotSaveService stillRunning = new(store, new RemoteSnapshotSaveOutbox(directory));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await stillRunning.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.StageEnded,
            () => Snapshot(1, 10), state => Snapshot(state.snapshotVersion, 10), _ => { }));
        Assert.That(store.RequestIds, Has.Count.EqualTo(2));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));

        RemotePlayerSnapshotSaveResponse recovered = await new RemoteSnapshotSaveService(
            store, new RemoteSnapshotSaveOutbox(directory)).RecoverPendingAsync(PlayerId);
        Assert.That(recovered.snapshotVersion, Is.EqualTo(2));
        Assert.That(recovered.snapshot.wallet.gold, Is.EqualTo(100));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void RevisionConflictPreservesPendingRequestForManualRecovery()
    {
        outbox.Enqueue(PlayerId, Request("stale-request", 0, 30));
        FakeSnapshotStore store = new() { CurrentVersion = 1 };
        RemoteSnapshotSaveService service = new(store, outbox);

        Assert.ThrowsAsync<RemotePlayerApiException>(async () =>
            await service.RecoverPendingAsync(PlayerId));
        Assert.That(outbox.LoadAll(PlayerId)[0].RequestId, Is.EqualTo("stale-request"));
    }

    [Test]
    public void ProgressionConflictRestoresFreshStateWithoutCapturingStaleRuntime()
    {
        outbox.Enqueue(PlayerId, Request("obsolete-progression", 0, 99999));
        FakeSnapshotStore store = new() { RejectForProgression = true, ProgressionResponse = Progression(5, 73, 8) };
        RemoteSnapshotSaveService service = new(store, outbox);
        bool captured = false;
        bool adopted = false;
        var failure = Assert.ThrowsAsync<RemoteSnapshotProgressionConflictException>(async () => await service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => Snapshot(0, 99999),
            baseline => { captured = true; return Snapshot(baseline.snapshotVersion, 99999); }, _ => adopted = true));

        Assert.That(failure.Snapshot.wallet.gold, Is.EqualTo(73));
        Assert.That(failure.Snapshot.profileState.profile.progressionVersion, Is.EqualTo(8));
        Assert.That(captured, Is.False);
        Assert.That(adopted, Is.False, "The caller must project the whole authoritative runtime before another save.");
        Assert.That(store.RequestIds, Is.EqualTo(new[] { "obsolete-progression" }));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void AdminEditSnapshotConflictRestoresFreshStateAndUnblocksPendingRecovery()
    {
        outbox.Enqueue(PlayerId, Request("before-admin-edit", 0, 99999));
        FakeSnapshotStore store = new() { CurrentVersion = 5, ProgressionResponse = Progression(5, 73, 8) };

        var failure = Assert.ThrowsAsync<RemoteSnapshotProgressionConflictException>(async () =>
            await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId));

        Assert.That(failure.Snapshot.wallet.gold, Is.EqualTo(73));
        Assert.That(failure.Snapshot.profileState.profile.progressionVersion, Is.EqualTo(8));
        Assert.That(store.ProgressionLoadCount, Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void SnapshotConflictWithoutNewerProgressionPreservesPendingUpload()
    {
        var request = Request("ordinary-conflict", 0, 99);
        request.snapshot.profileState = new RemotePlayerState
        {
            playerId = PlayerId, profile = new RemotePlayerProfile { progressionVersion = 8 }
        };
        outbox.Enqueue(PlayerId, request);
        FakeSnapshotStore store = new() { CurrentVersion = 5, ProgressionResponse = Progression(5, 73, 8) };

        Assert.ThrowsAsync<RemotePlayerApiException>(async () =>
            await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId));

        Assert.That(outbox.LoadAll(PlayerId)[0].RequestId, Is.EqualTo("ordinary-conflict"));
    }

    [Test]
    public void RecoveryDiscardsOnlyIndividuallyRejectedObsoleteEnvelopes()
    {
        outbox.Enqueue(PlayerId, Request("obsolete-one", 0, 11));
        outbox.Enqueue(PlayerId, Request("obsolete-two", 0, 22));
        FakeSnapshotStore store = new() { RejectForProgression = true, ProgressionResponse = Progression(5, 73, 8) };
        var failure = Assert.ThrowsAsync<RemoteSnapshotProgressionConflictException>(async () =>
            await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId));
        Assert.That(failure.Snapshot.wallet.gold, Is.EqualTo(73));
        Assert.That(store.RequestIds, Is.EqualTo(new[] { "obsolete-one", "obsolete-two" }));
        Assert.That(store.ProgressionLoadCount, Is.EqualTo(2));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void FailedProgressionRefreshRetainsTheRejectedEnvelopeUntilStateCanBeRecovered()
    {
        outbox.Enqueue(PlayerId, Request("obsolete-offline", 0, 99999));
        FakeSnapshotStore store = new() { RejectForProgression = true, ProgressionLoadFailure = new IOException("offline") };
        Assert.ThrowsAsync<IOException>(async () =>
            await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId));
        Assert.That(outbox.LoadAll(PlayerId)[0].RequestId, Is.EqualTo("obsolete-offline"));
    }

    [Test]
    public void WrongAccountProgressionRecoveryRetainsTheEnvelope()
    {
        outbox.Enqueue(PlayerId, Request("obsolete-wrong-account", 0, 99999));
        var response = Progression(5, 73, 8);
        response.snapshot.profileState.playerId = "another-player";
        FakeSnapshotStore store = new() { RejectForProgression = true, ProgressionResponse = response };
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    static RemotePlayerProgressionResponse Progression(int version, int gold, long progressionVersion)
    {
        var snapshot = Snapshot(version, gold);
        snapshot.profileState = new RemotePlayerState
        {
            playerId = PlayerId,
            profile = new RemotePlayerProfile { level = 3, exp = 10, progressionVersion = progressionVersion }
        };
        return new RemotePlayerProgressionResponse
        {
            snapshot = snapshot,
            progression = new RemotePlayerProgressionState { version = progressionVersion, level = 3, exp = 10 }
        };
    }

    static RemotePlayerSnapshotSaveRequest Request(string id, int version, int gold) => new()
    {
        requestId = id,
        trigger = RemotePlayerSnapshotSaveTrigger.ItemPurchased.ToString(),
        expectedSnapshotVersion = version,
        snapshot = Snapshot(version, gold)
    };

    static RemoteEconomySnapshotResponse Snapshot(int version, int gold) => new()
    {
        snapshotVersion = version,
        wallet = new RemoteWalletState { gold = gold }
    };

    sealed class FakeSnapshotStore : IRemotePlayerSnapshotDataStore, IRemotePlayerProgressionDataStore
    {
        readonly Dictionary<string, RemotePlayerSnapshotSaveResponse> ledger = new();
        public readonly List<string> RequestIds = new();
        public int CurrentVersion;
        public bool LoseNextAcknowledgement;
        public RemoteEconomySnapshotResponse ReplayOverride;
        public TaskCompletionSource<bool> FirstSaveRelease;
        public bool RejectForProgression;
        public RemotePlayerProgressionResponse ProgressionResponse;
        public Exception ProgressionLoadFailure;
        public int ProgressionLoadCount;
        bool hasBlockedFirstSave;

        public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
        {
            ProgressionLoadCount++;
            return ProgressionLoadFailure != null
                ? Task.FromException<RemotePlayerProgressionResponse>(ProgressionLoadFailure)
                : Task.FromResult(ProgressionResponse);
        }

        public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public async Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(
            RemotePlayerSnapshotSaveRequest request, CancellationToken cancellationToken = default)
        {
            RequestIds.Add(request.requestId);
            if (RejectForProgression)
                throw new RemotePlayerApiException(409, "PROGRESSION_REVISION_CONFLICT", "");
            if (FirstSaveRelease != null && !hasBlockedFirstSave)
            {
                hasBlockedFirstSave = true;
                await FirstSaveRelease.Task;
            }
            if (ledger.TryGetValue(request.requestId, out RemotePlayerSnapshotSaveResponse saved))
                return new RemotePlayerSnapshotSaveResponse
                {
                    requestId = request.requestId,
                    replayed = true,
                    snapshotVersion = ReplayOverride?.snapshotVersion ?? saved.snapshotVersion,
                    snapshot = ReplayOverride ?? saved.snapshot
                };
            if (request.expectedSnapshotVersion != CurrentVersion)
                throw new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "");

            CurrentVersion++;
            RemotePlayerSnapshotSaveResponse response = new()
            {
                requestId = request.requestId,
                snapshotVersion = CurrentVersion,
                snapshot = Snapshot(CurrentVersion, request.snapshot.wallet.gold)
            };
            ledger.Add(request.requestId, response);
            if (LoseNextAcknowledgement)
            {
                LoseNextAcknowledgement = false;
                throw new IOException("The response was lost after the server committed the save.");
            }
            return response;
        }
    }
}
#endif
