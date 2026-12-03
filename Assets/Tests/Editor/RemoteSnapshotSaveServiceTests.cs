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
    public async Task BeforeCaptureRunsAfterPendingReplayAndUsesItsAcknowledgedVersion()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        RemoteSnapshotSaveService service = new(store, outbox);
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 0);
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => baseline, state => Snapshot(state.snapshotVersion, 10), state => baseline = state));

        int calls = 0;
        RemotePlayerSnapshotSaveResponse saved = await service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => baseline, state => Snapshot(state.snapshotVersion, 20), state => baseline = state,
            beforeCapture: () => { calls++; Assert.That(baseline.snapshotVersion, Is.EqualTo(1)); });

        Assert.That(calls, Is.EqualTo(1));
        Assert.That(saved.snapshotVersion, Is.EqualTo(2));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
        Assert.That(store.RequestIds, Has.Count.EqualTo(3));
        Assert.That(store.RequestIds[0], Is.EqualTo(store.RequestIds[1]));
    }

    [Test]
    public async Task RetryingAfterLostAcknowledgementDoesNotRepeatPendingMutation()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        RemoteSnapshotSaveService service = new(store, outbox);
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 0);
        bool applied = false;
        int mutations = 0;
        Action prepare = () => { if (!applied) { applied = true; mutations++; } };
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => baseline, state => Snapshot(state.snapshotVersion, 20), state => baseline = state,
            beforeCapture: prepare));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
        await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => baseline, state => Snapshot(state.snapshotVersion, 20), state => baseline = state,
            beforeCapture: prepare);
        Assert.That(mutations, Is.EqualTo(1));
        Assert.That(store.RequestIds[0], Is.EqualTo(store.RequestIds[1]));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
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
    public async Task SnapshotConfirmationUsesTheDurableRequestOnlyAfterServerAcknowledgement()
    {
        FakeSnapshotStore store = new()
        {
            FirstSaveRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        RemoteEconomySnapshotResponse runtime = Snapshot(0, 10);
        int confirmations = 0;
        RemoteSnapshotSaveService service = new(store, outbox, snapshotConfirmed: (sent, acknowledged) =>
        {
            confirmations++;
            Assert.That(sent.wallet.gold, Is.EqualTo(10));
            Assert.That(acknowledged.wallet.gold, Is.EqualTo(10));
        });
        Task<RemotePlayerSnapshotSaveResponse> save = service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => Snapshot(0, 0), _ => runtime, _ => { });
        runtime.wallet.gold = 999;
        Assert.That(confirmations, Is.Zero);
        store.FirstSaveRelease.SetResult(true);
        await save;
        Assert.That(confirmations, Is.EqualTo(1));
    }

    [Test]
    public async Task UncertainSaveDoesNotConfirmUntilARecoveredSaveIsAcknowledged()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        int confirmations = 0;
        RemoteSnapshotSaveService service = new(store, outbox, snapshotConfirmed: (_, _) => confirmations++);
        RemoteEconomySnapshotResponse baseline = Snapshot(0, 0);
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(
            PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased, () => baseline,
            state => Snapshot(state.snapshotVersion, 10), state => baseline = state));
        Assert.That(confirmations, Is.Zero);
        await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.StageEnded, () => baseline,
            state => Snapshot(state.snapshotVersion, 10), state => baseline = state);
        Assert.That(confirmations, Is.EqualTo(1));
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

    [Test]
    public async Task ClaimAllSendsOneCombinedRequestAndProjectsOneFinalSnapshot()
    {
        FakeSnapshotStore store = new();
        int projections = 0;
        var service = new RemoteSnapshotSaveService(store, outbox, (snapshot, _) =>
        {
            projections++;
            Assert.That(snapshot.wallet.gold, Is.EqualTo(44));
            return Task.CompletedTask;
        });
        string[] ids = { "mail-a", "mail-b", "mail-c" };
        var response = await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => Snapshot(0, 0), _ => Snapshot(0, 41), _ => { }, mailIds: ids);
        Assert.That(store.RequestIds, Has.Count.EqualTo(1));
        Assert.That(response.claimedMailIds, Is.EqualTo(ids));
        Assert.That(projections, Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task LostBatchResponseReplaysExactEnvelopeWithoutAnotherUpload()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        string[] ids = { "mail-a", "mail-b" };
        var service = new RemoteSnapshotSaveService(store, outbox, (_, _) => Task.CompletedTask);
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            _ => Snapshot(0, 10), _ => { }, mailIds: ids));
        var envelope = new RemoteSnapshotSaveOutbox(directory).LoadAll(PlayerId)[0];
        Assert.That(envelope.Request.mailIds, Is.EqualTo(ids));
        var result = await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => Snapshot(0, 0), _ => throw new Exception("Must not capture stale runtime"), _ => { }, mailIds: ids);
        Assert.That(result.replayed, Is.True);
        Assert.That(result.snapshot.wallet.gold, Is.EqualTo(12));
        Assert.That(store.RequestIds.Distinct().Count(), Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task FailedBatchProjectionRetainsReceiptUntilProjectionCanFinish()
    {
        FakeSnapshotStore store = new();
        string[] ids = { "mail-a" };
        var service = new RemoteSnapshotSaveService(store, outbox, (_, _) => throw new IOException("projection failed"));
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, 5),
            _ => { }, mailIds: ids));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
        var retry = new RemoteSnapshotSaveService(store, outbox, (_, _) => Task.CompletedTask);
        var result = await retry.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => Snapshot(0, 0), _ => throw new Exception("Must replay"), _ => { }, mailIds: ids);
        Assert.That(result.snapshot.wallet.gold, Is.EqualTo(6));
        Assert.That(store.RequestIds.Distinct().Count(), Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task OrdinarySaveProjectsPendingBatchBeforeCapturingRuntime()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        int runtimeGold = 9;
        var service = new RemoteSnapshotSaveService(store, outbox, (snapshot, _) =>
        { runtimeGold = snapshot.wallet.gold; return Task.CompletedTask; });
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, runtimeGold),
            _ => { }, mailIds: new[] { "mail-a", "mail-b" }));
        var result = await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => Snapshot(0, 0), baseline => Snapshot(baseline.snapshotVersion, runtimeGold), _ => { });
        Assert.That(result.snapshot.wallet.gold, Is.EqualTo(11));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task StartupRecoveryReplaysPendingMailboxBatchAfterAppRestart()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        var service = new RemoteSnapshotSaveService(store, outbox, (_, _) => Task.CompletedTask);
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, 8),
            _ => { }, mailIds: new[] { "mail-a" }));
        var restarted = new RemoteSnapshotSaveService(store, new RemoteSnapshotSaveOutbox(directory));
        var response = await restarted.RecoverPendingAsync(PlayerId);
        Assert.That(response.snapshot.wallet.gold, Is.EqualTo(9));
        Assert.That(response.claimedMailIds, Is.EqualTo(new[] { "mail-a" }));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task CrashBetweenBatchAndFollowingSaveProjectsLatestEnvelopeBeforeAnotherCapture()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        int runtimeGold = 8;
        var service = new RemoteSnapshotSaveService(store, outbox, (snapshot, _) =>
        { runtimeGold = snapshot.wallet.gold; return Task.CompletedTask; });
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, 8),
            _ => { }, mailIds: new[] { "mail-a" }));
        // The next envelope was written, but the process stopped before removing
        // the previous acknowledged batch. Preserve this newer runtime as well.
        outbox.Enqueue(PlayerId, Request("following-save", 2, 27));
        var response = await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ItemPurchased,
            () => Snapshot(0, 0), baseline => Snapshot(baseline.snapshotVersion, runtimeGold), _ => { });
        Assert.That(response.snapshot.wallet.gold, Is.EqualTo(27));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void BatchReplayAfterAnotherWriterKeepsEnvelopeAndRejectsStaleRuntime()
    {
        FakeSnapshotStore store = new() { LoseNextAcknowledgement = true };
        var service = new RemoteSnapshotSaveService(store, outbox, (_, _) => Task.CompletedTask);
        var ids = new[] { "mail-a" };
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, 8),
            _ => { }, mailIds: ids));
        store.ReplayOverride = Snapshot(15, 100);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            _ => throw new Exception("Must not capture stale runtime"), _ => { }, mailIds: ids));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task DevProgressionUsesOneSaveAndReplaysWithoutRecapturingUnconfirmedRuntime()
    {
        var store = new FakeSnapshotStore { LoseNextAcknowledgement = true };
        int projected = 0;
        var service = new RemoteSnapshotSaveService(store, outbox, (_, _) => { projected++; return Task.CompletedTask; });
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0), _ => Snapshot(0, 71),
            _ => { }, devProgression: true));
        Assert.That(outbox.LoadAll(PlayerId)[0].Request.devProgression, Is.True);
        var response = await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => Snapshot(0, 0), _ => throw new Exception("Must replay the one level-up save"), _ => { }, devProgression: true);
        Assert.That(response.devProgression, Is.True);
        Assert.That(projected, Is.EqualTo(1));
        Assert.That(store.RequestIds.Distinct().Count(), Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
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

    [Test]
    public async Task RefundRebasePreservesRuntimeChangesMadeWhileSaveWaits()
    {
        var release = new TaskCompletionSource<bool>();
        RefundRebaseStore store = new() { Release = release };
        int runtimeGem = 10, adjustmentCount = 0;
        var baseline = Snapshot(0, 0);
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, delta) =>
        {
            runtimeGem += delta;
            adjustmentCount++;
        });
        Task<RemotePlayerSnapshotSaveResponse> pending = service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => baseline,
            b => GemSnapshot(b.snapshotVersion, runtimeGem), s => baseline = s);
        Assert.That(store.LastRequest.allowRefundRebase, Is.True);
        runtimeGem -= 5;
        release.SetResult(true);
        var result = await pending;
        Assert.That(result.snapshot.wallet.gem, Is.EqualTo(-110));
        Assert.That(runtimeGem, Is.EqualTo(-115));
        Assert.That(adjustmentCount, Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task LostRefundRebaseResponseReplaysAndProjectsOnlyOnce()
    {
        RefundRebaseStore store = new() { LoseFirstResponse = true };
        int runtimeGem = 10, adjustmentCount = 0;
        var baseline = Snapshot(0, 0);
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, delta) =>
        {
            runtimeGem += delta;
            adjustmentCount++;
        });
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => baseline,
            b => GemSnapshot(b.snapshotVersion, runtimeGem), s => baseline = s));
        runtimeGem -= 5;
        await service.SaveAsync(PlayerId, RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured,
            () => baseline, b => GemSnapshot(b.snapshotVersion, runtimeGem), s => baseline = s);
        Assert.That(runtimeGem, Is.EqualTo(-115));
        Assert.That(adjustmentCount, Is.EqualTo(1));
        Assert.That(store.LastRequest.snapshot.wallet.gem, Is.EqualTo(-115));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public async Task StartupReplaysRefundRebaseWithoutApplyingRuntimeDeltaAgain()
    {
        RefundRebaseStore store = new() { LoseFirstResponse = true };
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) => Assert.Fail());
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => { }));
        var recovered = await new RemoteSnapshotSaveService(store, outbox).RecoverPendingAsync(PlayerId);
        Assert.That(recovered.snapshot.wallet.gem, Is.EqualTo(-110));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [TestCase(RemotePlayerSnapshotSaveTrigger.ItemPurchased)]
    [TestCase(RemotePlayerSnapshotSaveTrigger.RewardedAd)]
    [TestCase(RemotePlayerSnapshotSaveTrigger.StageEnded)]
    public async Task GameplayRebasePreservesSavedRuntimeState(RemotePlayerSnapshotSaveTrigger trigger)
    {
        RefundRebaseStore store = new();
        int runtimeGem = 10;
        var baseline = Snapshot(0, 0);
        var service = new RemoteSnapshotSaveService(store, outbox,
            projectRefundAdjustment: (_, delta) => runtimeGem += delta);
        var result = await service.SaveAsync(PlayerId, trigger, () => baseline, b =>
        {
            var snapshot = GemSnapshot(b.snapshotVersion, runtimeGem);
            snapshot.resources = new RemoteResourceState
            {
                energy = 7, energyAdVersion = 1, energyAdDayKey = "2026-11-16", energyAdsClaimedToday = 1
            };
            return snapshot;
        }, s => baseline = s);
        Assert.That(store.LastRequest.allowRefundRebase, Is.True);
        Assert.That(runtimeGem, Is.EqualTo(-110));
        Assert.That(result.snapshot.resources.energy, Is.EqualTo(7));
        Assert.That(result.snapshot.resources.energyAdsClaimedToday, Is.EqualTo(1));
        Assert.That(outbox.LoadAll(PlayerId), Is.Empty);
    }

    [Test]
    public void StageEndedRefundRebaseFailsClosedWhenServerHasAnActiveRun()
    {
        RefundRebaseStore store = new() { HasStageRun = true };
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) => Assert.Fail());
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.StageEnded, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => { }));
        Assert.That(store.LastRequest.allowRefundRebase, Is.True);
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    [Test]
    public void FailedRuntimeRefundProjectionRetainsRequestAndRequiresRestart()
    {
        string playerId = PlayerId + "-projection-failure";
        RefundRebaseStore store = new();
        int projections = 0;
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) =>
        {
            projections++;
            throw new IOException("runtime projection failed");
        });
        Assert.ThrowsAsync<IOException>(async () => await service.SaveAsync(playerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10, playerId), _ => { }));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(playerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10, playerId), _ => { }));
        Assert.That(projections, Is.EqualTo(1));
        Assert.That(outbox.LoadAll(playerId), Has.Count.EqualTo(1));
    }

    [Test]
    public void InvalidRefundAcknowledgementKeepsTheOriginalPendingRequest()
    {
        RefundRebaseStore store = new() { ReturnInvalidRefundGem = true };
        int projections = 0;
        var service = new RemoteSnapshotSaveService(store, outbox,
            projectRefundAdjustment: (_, _) => projections++);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => { }));
        Assert.That(projections, Is.Zero);
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    [Test]
    public void RefundAcknowledgementForAnotherAccountIsNotApplied()
    {
        RefundRebaseStore store = new() { ReturnWrongAccount = true };
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) => Assert.Fail());
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => { }));
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    [Test]
    public void LegacyPendingRequestDoesNotOptInToARefundRebase()
    {
        var legacy = Request("legacy", 0, 0);
        legacy.trigger = nameof(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
        legacy.snapshot.wallet.gem = 10;
        outbox.Enqueue(PlayerId, legacy);
        RefundRebaseStore store = new();
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) => Assert.Fail());
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => { }));
        Assert.That(outbox.LoadAll(PlayerId)[0].RequestId, Is.EqualTo("legacy"));
    }

    [Test]
    public void UnsupportedRefundAwareConflictRetainsProgressInsteadOfProjectingServerState()
    {
        FakeSnapshotStore store = new() { RejectForState = true };
        var service = new RemoteSnapshotSaveService(store, outbox, projectRefundAdjustment: (_, _) => Assert.Fail());
        Assert.ThrowsAsync<RemotePlayerApiException>(async () => await service.SaveAsync(PlayerId,
            RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured, () => Snapshot(0, 0),
            b => GemSnapshot(b.snapshotVersion, 10), _ => Assert.Fail()));
        Assert.That(store.ProgressionLoadCount, Is.Zero);
        Assert.That(outbox.LoadAll(PlayerId), Has.Count.EqualTo(1));
    }

    static RemoteEconomySnapshotResponse GemSnapshot(int version, int gems, string playerId = PlayerId) => new()
    {
        snapshotVersion = version,
        wallet = new RemoteWalletState { gem = gems },
        profileState = new RemotePlayerState { playerId = playerId }
    };

    sealed class RefundRebaseStore : IRemotePlayerSnapshotDataStore
    {
        readonly Dictionary<string, RemotePlayerSnapshotSaveResponse> ledger = new();
        int version = 1; // Refund already advanced snapshot 0 to 1.
        public TaskCompletionSource<bool> Release;
        public bool LoseFirstResponse;
        public bool ReturnInvalidRefundGem;
        public bool ReturnWrongAccount;
        public bool HasStageRun;
        public RemotePlayerSnapshotSaveRequest LastRequest;

        public async Task<RemotePlayerSnapshotSaveResponse> SaveAllAsync(
            RemotePlayerSnapshotSaveRequest request, CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            if (Release != null) { var waiting = Release; Release = null; await waiting.Task; }
            if (ledger.TryGetValue(request.requestId, out var saved))
                return new RemotePlayerSnapshotSaveResponse
                {
                    requestId = saved.requestId, replayed = true, snapshot = saved.snapshot,
                    snapshotVersion = saved.snapshotVersion, committedSnapshotVersion = saved.committedSnapshotVersion,
                    refundGemAdjustment = saved.refundGemAdjustment
                };
            bool rebased = request.expectedSnapshotVersion != version;
            if (rebased && (!request.allowRefundRebase || (HasStageRun && request.trigger == nameof(RemotePlayerSnapshotSaveTrigger.StageEnded))))
                throw new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "");
            int adjustment = rebased ? -120 : 0;
            version++;
            var response = new RemotePlayerSnapshotSaveResponse
            {
                requestId = request.requestId, snapshotVersion = version,
                committedSnapshotVersion = rebased ? version : 0,
                refundGemAdjustment = adjustment,
                snapshot = GemSnapshot(version, request.snapshot.wallet.gem + adjustment)
            };
            response.snapshot.resources = request.snapshot.resources;
            response.snapshot.profileState = request.snapshot.profileState;
            if (rebased && ReturnInvalidRefundGem) response.snapshot.wallet.gem++;
            if (rebased && ReturnWrongAccount) response.snapshot.profileState = new RemotePlayerState { playerId = "other-account" };
            ledger.Add(request.requestId, response);
            if (LoseFirstResponse) { LoseFirstResponse = false; throw new IOException("lost reply"); }
            return response;
        }
    }

    sealed class FakeSnapshotStore : IRemotePlayerSnapshotDataStore, IRemotePlayerProgressionDataStore
    {
        readonly Dictionary<string, RemotePlayerSnapshotSaveResponse> ledger = new();
        public readonly List<string> RequestIds = new();
        public int CurrentVersion;
        public bool LoseNextAcknowledgement;
        public RemoteEconomySnapshotResponse ReplayOverride;
        public TaskCompletionSource<bool> FirstSaveRelease;
        public bool RejectForProgression;
        public bool RejectForState;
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
            if (RejectForState)
                throw new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "");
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
                    snapshot = ReplayOverride ?? saved.snapshot,
                    committedSnapshotVersion = saved.committedSnapshotVersion,
                    claimedMailIds = saved.claimedMailIds,
                    skippedMails = saved.skippedMails,
                    devProgression = saved.devProgression
                };
            if (request.expectedSnapshotVersion != CurrentVersion)
                throw new RemotePlayerApiException(409, "STATE_REVISION_CONFLICT", "");

            int rewards = request.mailIds?.Length ?? 0;
            CurrentVersion += 1 + rewards;
            RemotePlayerSnapshotSaveResponse response = new()
            {
                requestId = request.requestId,
                snapshotVersion = CurrentVersion,
                snapshot = Snapshot(CurrentVersion, request.snapshot.wallet.gold + rewards),
                committedSnapshotVersion = rewards > 0 ? CurrentVersion : 0,
                claimedMailIds = request.mailIds,
                skippedMails = rewards > 0 ? Array.Empty<RemoteMailClaimFailure>() : null,
                devProgression = request.devProgression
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
