#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class TutorialLocalProgressTests
{
    string directory;
    TutorialCommandOutbox outbox;
    FakeRemote remote;

    [SetUp]
    public void SetUp()
    {
        directory = Path.GetFullPath("Temp/TutorialLocalProgressTests/" + Guid.NewGuid().ToString("N"));
        outbox = new TutorialCommandOutbox(directory, "test", "tutorial-test-player");
        remote = new FakeRemote();
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    static TutorialProgress Account(int oldWave = 0) => new TutorialProgress
    {
        playerId = "tutorial-test-player", eligibleVersion = TutorialCatalog.Version,
        status = oldWave > 0 ? "RUNNING" : "NOT_STARTED", checkpoint = Checkpoint(oldWave)
    };
    static TutorialCheckpoint Checkpoint(int wave) => new TutorialCheckpoint
    {
        completedWave = wave, level = TutorialCatalog.CheckpointLevels[wave], exp = TutorialCatalog.CheckpointExperience[wave],
        choices = new[] { TutorialCatalog.FirstChoice, "acquire:3", TutorialCatalog.FinalChoices[0] }
            .Take(Math.Max(0, Math.Min(3, wave - 1))).ToArray()
    };
    ServerTutorialProgressStore Store(TutorialProgress account = null, Func<bool> current = null) =>
        new ServerTutorialProgressStore(remote, outbox, account ?? Account(), current ?? (() => true));
    static async Task PlayFirstFourAsync(ServerTutorialProgressStore store)
    {
        await store.LoadAsync(default);
        await store.StartAsync(default);
        for (int wave = 1; wave < TutorialCatalog.WaveCount; wave++) await store.CommitAsync(Checkpoint(wave), default);
    }

    [Test]
    public async Task FirstRunPlaysAllFiveWavesWithoutAnyServerOrDiskSaveBeforeCompletion()
    {
        var host = new FakeHost();
        host.BeforeWave = wave =>
        {
            Assert.That(remote.Commands, Is.Zero, "No server request may precede the end of wave 5.");
            Assert.That(remote.Reads, Is.Zero);
            Assert.That(outbox.Load(), Is.Null);
            Assert.That(Directory.Exists(directory), Is.False, "Intermediate play must not create a disk save.");
        };
        var module = new TutorialModule();
        using var session = await module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host, Store(), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.Completed));
        Assert.That(host.Waves, Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(host.SavingWaves, Is.EqualTo(new[] { 5 }));
        Assert.That(remote.Commands, Is.EqualTo(1));
        Assert.That(remote.Reads, Is.Zero, "Use the completion response directly without a confirmation GET.");
        Assert.That(remote.Applied, Is.EqualTo(1));
        Assert.That(outbox.Load(), Is.Null);
        Assert.That(host.Restores, Is.EqualTo(1));
        Assert.That(module.IsBusy, Is.False);
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public async Task LeavingAnUnfinishedRunDiscardsAllProgressAndNextSessionStartsAtWaveOne(int completed)
    {
        using (var store = Store())
        {
            await store.LoadAsync(default);
            await store.StartAsync(default);
            for (int wave = 1; wave <= completed; wave++) await store.CommitAsync(Checkpoint(wave), default);
        }
        using var restarted = Store(Account(completed));
        var fresh = await restarted.LoadAsync(default);
        Assert.That(fresh.checkpoint.completedWave, Is.Zero);
        Assert.That(fresh.checkpoint.choices, Is.Empty);
        Assert.That(fresh.checkpoint.level, Is.EqualTo(1));
        Assert.That(fresh.checkpoint.exp, Is.Zero);
        Assert.That(remote.Commands + remote.Reads, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
    }

    [TestCase("start")]
    [TestCase("checkpoint")]
    public async Task OldIntermediateOutboxCommandsAreDiscardedWithoutSendingOrResuming(string operation)
    {
        outbox.Save(new PendingTutorialCommand { operation = operation, request = new RemoteTutorialCheckpointRequest
        { requestId = Guid.NewGuid().ToString(), runId = "old-run", expectedRevision = 3, checkpoint = Checkpoint(3) } });
        using var store = Store(Account(2));
        var progress = await store.LoadAsync(default);
        Assert.That(progress.checkpoint.completedWave, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
        Assert.That(remote.Commands + remote.Reads, Is.Zero);
    }

    [Test]
    public async Task LostFinalReplyRetriesTheSameCompletionWithoutRepeatingGameplay()
    {
        using var store = Store();
        await PlayFirstFourAsync(store);
        remote.LoseReply = true;
        Assert.ThrowsAsync<TutorialPersistenceException>(() => store.CommitAsync(Checkpoint(5), default));
        var pending = outbox.Load();
        Assert.That(pending.operation, Is.EqualTo("complete"));
        Assert.That(pending.request.checkpoint, Is.Null, "The durable retry command contains no gameplay checkpoint.");
        Assert.That(pending.request.runId, Is.Empty);
        string json = File.ReadAllText(Directory.GetFiles(directory, "*.json").Single());
        foreach (string field in new[] { "checkpoint", "completedWave", "choices", "level", "exp", "runId", "expectedRevision" })
            Assert.That(json, Does.Not.Contain("\"" + field + "\""), "Persist only completion metadata.");
        var completed = await store.CommitAsync(Checkpoint(5), default);
        Assert.That(completed.Completed, Is.True);
        Assert.That(remote.RequestIds, Is.EqualTo(new[] { pending.request.requestId, pending.request.requestId }));
        Assert.That(remote.Applied, Is.EqualTo(1));
        Assert.That(remote.Reads, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
    }

    [Test]
    public async Task RestartAfterAnUnconfirmedFinalReplyRecoversOnlyTheCompletedPlaythrough()
    {
        using (var store = Store())
        {
            await PlayFirstFourAsync(store);
            remote.LoseReply = true;
            Assert.ThrowsAsync<TutorialPersistenceException>(() => store.CommitAsync(Checkpoint(5), default));
        }
        var host = new FakeHost();
        using var session = await new TutorialModule().PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host, Store(), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.Completed));
        Assert.That(host.Waves, Is.Empty);
        Assert.That(remote.Applied, Is.EqualTo(1));
        Assert.That(remote.Commands, Is.EqualTo(2));
        Assert.That(outbox.Load(), Is.Null);
    }

    [Test]
    public async Task LegacyFinalCommandRecoversAsCompletionWithoutRestoringOldChoices()
    {
        string id = Guid.NewGuid().ToString();
        outbox.Save(new PendingTutorialCommand { operation = "complete", request = new RemoteTutorialCheckpointRequest
        { requestId = id, runId = "old-run", expectedRevision = 5, checkpoint = Checkpoint(5) } });
        using var store = Store(Account(4));
        Assert.That((await store.LoadAsync(default)).Completed, Is.True);
        Assert.That(remote.RequestIds, Is.EqualTo(new[] { id }));
        Assert.That(remote.Reads, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
    }

    [Test]
    public async Task AlreadyCommittedLegacyFinalPayloadConfirmsCompletionBeforeClearingTheOldCommand()
    {
        outbox.Save(new PendingTutorialCommand { operation = "complete", request = new RemoteTutorialCheckpointRequest
        { requestId = Guid.NewGuid().ToString(), runId = "old-run", expectedRevision = 5, checkpoint = Checkpoint(5) } });
        remote.LegacyReceiptCommitted = true;
        using var store = Store();
        Assert.That((await store.LoadAsync(default)).Completed, Is.True);
        Assert.That(remote.Commands, Is.EqualTo(1));
        Assert.That(remote.Reads, Is.EqualTo(1), "Only a legacy receipt mismatch needs a confirmation GET.");
        Assert.That(outbox.Load(), Is.Null);
    }

    [Test]
    public async Task BootstrapConfirmedCompletionClearsAStaleOutboxWithoutAnyNetworkRequest()
    {
        outbox.Save(new PendingTutorialCommand { operation = "complete", request = new RemoteTutorialCheckpointRequest
        { requestId = Guid.NewGuid().ToString() } });
        var account = Account(); account.status = "COMPLETED";
        using var store = Store(account);
        Assert.That((await store.LoadAsync(default)).Completed, Is.True);
        Assert.That(remote.Commands + remote.Reads, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
    }

    [Test]
    public async Task WaveFailureRetriesUsingOnlyTheCurrentSessionsMemory()
    {
        var host = new FakeHost { FailWaveOnce = 3 };
        using var session = await new TutorialModule().PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host, Store(), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.Completed));
        Assert.That(host.Waves, Is.EqualTo(new[] { 1, 2, 3, 3, 4, 5 }));
        Assert.That(host.Retries, Is.EqualTo(new[] { false }));
        Assert.That(host.SavingWaves, Is.EqualTo(new[] { 5 }));
        Assert.That(remote.Commands, Is.EqualTo(1));
    }

    [Test]
    public async Task NetworkFailureAtTheEndRetriesOnlyCompletion()
    {
        var host = new FakeHost();
        remote.FailOnce = true;
        using var session = await new TutorialModule().PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host, Store(), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.Completed));
        Assert.That(host.Waves, Is.EqualTo(new[] { 1, 2, 3, 4, 5 }));
        Assert.That(host.Retries, Is.EqualTo(new[] { true }));
        Assert.That(host.SavingWaves, Is.EqualTo(new[] { 5, 5 }));
        Assert.That(remote.RequestIds.Distinct().Count(), Is.EqualTo(1));
        Assert.That(remote.Applied, Is.EqualTo(1));
    }

    [Test]
    public async Task AccountChangeDuringGameplayCancelsWithoutAnyTutorialRequest()
    {
        bool current = true;
        var host = new FakeHost { CurrentAccount = () => current };
        host.BeforeWave = wave => { if (wave == 3) current = false; };
        using var session = await new TutorialModule().PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host,
            Store(current: () => current), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.CanceledByAccountChange));
        Assert.That(remote.Commands + remote.Reads, Is.Zero);
        Assert.That(outbox.Load(), Is.Null);
        Assert.That(host.Restores, Is.EqualTo(1));
    }

    [Test]
    public async Task AccountChangeWhileCompletionIsInFlightDoesNotApplyItsReplyToTheNewAccount()
    {
        bool current = true;
        using var store = Store(current: () => current);
        await PlayFirstFourAsync(store);
        remote.BeforeReply = () => current = false;
        Assert.CatchAsync<OperationCanceledException>(() => store.CommitAsync(Checkpoint(5), default));
        Assert.That(outbox.Load(), Is.Not.Null);
        Assert.That(new TutorialCommandOutbox(directory, "test", "other-player").Load(), Is.Null);
    }

    [TestCase("player")]
    [TestCase("version")]
    [TestCase("incomplete")]
    public async Task InvalidCompletionReplyKeepsThePendingCommandAndDoesNotFinishLocally(string invalid)
    {
        using var store = Store();
        await PlayFirstFourAsync(store);
        remote.InvalidReply = invalid;
        Assert.ThrowsAsync<TutorialPersistenceException>(() => store.CommitAsync(Checkpoint(5), default));
        Assert.That(outbox.Load(), Is.Not.Null);
        remote.InvalidReply = null;
        Assert.That((await store.CommitAsync(Checkpoint(5), default)).Completed, Is.True);
    }

    [Test]
    public async Task ReplayStillRunsEntirelyInMemoryWithoutShowingSaving()
    {
        var host = new FakeHost();
        using var session = await new TutorialModule().PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay), host,
            new VolatileTutorialProgressStore(), default);
        Assert.That(await session.RunAsync(default), Is.EqualTo(TutorialResult.Completed));
        Assert.That(host.Waves.Count, Is.EqualTo(5));
        Assert.That(host.SavingWaves, Is.Empty);
        Assert.That(remote.Commands + remote.Reads, Is.Zero);
    }

    sealed class FakeRemote : IRemoteTutorialDataStore
    {
        readonly HashSet<string> receipts = new HashSet<string>();
        public readonly List<string> RequestIds = new List<string>();
        public int Reads, Commands, Applied;
        public bool LoseReply, FailOnce, LegacyReceiptCommitted;
        public Action BeforeReply;
        public string InvalidReply;
        public Task<TutorialProgress> LoadTutorialAsync(CancellationToken token)
        {
            Reads++;
            if (!LegacyReceiptCommitted) throw new InvalidOperationException("This playthrough must not fetch tutorial progress.");
            var progress = Account(); progress.status = "COMPLETED";
            return Task.FromResult(progress);
        }
        public Task<TutorialProgress> ExecuteTutorialAsync(PendingTutorialCommand command, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Assert.That(command.operation, Is.EqualTo("complete"));
            Assert.That(command.request.checkpoint, Is.Null);
            Assert.That(command.request.runId, Is.Empty);
            Assert.That(command.request.expectedRevision, Is.Zero);
            Commands++;
            RequestIds.Add(command.request.requestId);
            if (LegacyReceiptCommitted) throw new RemotePlayerApiException(409, "TUTORIAL_REQUEST_MISMATCH", "");
            if (FailOnce) { FailOnce = false; throw new RemotePlayerApiException(503, "UNAVAILABLE", ""); }
            if (receipts.Add(command.request.requestId)) Applied++;
            if (LoseReply) { LoseReply = false; throw new IOException("Lost reply after successful server commit."); }
            var progress = Account();
            progress.status = InvalidReply == "incomplete" ? "RUNNING" : "COMPLETED";
            if (InvalidReply == "player") progress.playerId = "other-player";
            if (InvalidReply == "version") progress.contentVersion++;
            BeforeReply?.Invoke();
            return Task.FromResult(progress);
        }
    }

    sealed class FakeHost : ITutorialHost
    {
        public readonly List<int> Waves = new List<int>(), SavingWaves = new List<int>();
        public readonly List<bool> Retries = new List<bool>();
        public Action<int> BeforeWave;
        public Func<bool> CurrentAccount = () => true;
        public int FailWaveOnce, Restores;
        int wave;
        public bool CanBegin => true;
        public bool IsAccountCurrent => CurrentAccount();
        public Task PrepareAsync(TutorialLaunchRequest request, CancellationToken token) => Task.CompletedTask;
        public void PrepareWave(TutorialDirector director, TutorialCheckpoint checkpoint)
        {
            wave = director.Wave;
            Assert.That(checkpoint.completedWave, Is.EqualTo(wave - 1));
        }
        public Task<TutorialCheckpoint> PlayWaveAsync(TutorialDirector director, CancellationToken token)
        {
            BeforeWave?.Invoke(wave);
            Waves.Add(wave);
            if (wave == FailWaveOnce) { FailWaveOnce = 0; return Task.FromResult<TutorialCheckpoint>(null); }
            return Task.FromResult(Checkpoint(wave));
        }
        public Task WaitForRetryAsync(bool networkFailure, CancellationToken token)
        { Retries.Add(networkFailure); return Task.CompletedTask; }
        public void ShowSaving() => SavingWaves.Add(wave);
        public Task ShowCompletedAsync(TutorialMode mode, CancellationToken token) => Task.CompletedTask;
        public void Restore(TutorialLaunchRequest request, TutorialResult result) => Restores++;
    }
}
#endif
