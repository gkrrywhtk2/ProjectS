#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class AuthoritativeRenamePreviewTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Other = "12345678-1234-4234-8234-123456789abd";
    string root;
    FakeStore store;

    [SetUp] public void Setup()
    {
        root = Path.Combine(Path.GetTempPath(), "projects-authoritative-rename-" + Guid.NewGuid().ToString("N"));
        store = new FakeStore();
    }

    [TearDown] public void Cleanup() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    static RemoteEconomySnapshotResponse Baseline() => new() {
        snapshotVersion = 7,
        profileState = new RemotePlayerState { playerId = Player, version = 4,
            storageMode = RemoteAuthoritativeRenamePreview.StorageMode,
            profile = new RemotePlayerProfile { displayName = "Before", level = 6, exp = 21 } },
        wallet = new RemoteWalletState { version = 5, gem = 500, gold = 30 }
    };

    [Test] public async Task ValidResponseAppliesExactlyOneConfirmedRename()
    {
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        RemoteEconomySnapshotResponse applied = null;
        var result = await service.RenameAsync(Player, Baseline(), "After", () => true, () => 7, x => applied = x);
        Assert.That(result.replayed, Is.False);
        Assert.That(applied.profileState.profile.displayName, Is.EqualTo("After"));
        Assert.That(applied.profileState.profile.level, Is.EqualTo(6));
        Assert.That(applied.wallet.gem, Is.EqualTo(200));
        Assert.That(store.Commits, Is.EqualTo(1));
        Assert.That(service.Load(Player), Is.Null);
    }

    [Test] public async Task LostResponseSurvivesRestartAndReplaysSameRequest()
    {
        store.LoseResponse = true;
        var first = new RemoteAuthoritativeRenamePreview(store, root);
        Assert.ThrowsAsync<IOException>(async () => await first.RenameAsync(Player, Baseline(), "After", () => true, () => 7, _ => Assert.Fail()));
        string requestId = first.Load(Player).request.requestId;
        var restarted = new RemoteAuthoritativeRenamePreview(store, root);
        RemoteEconomySnapshotResponse applied = null;
        var replay = await restarted.RecoverAsync(Player, () => true, () => 7, x => applied = x);
        Assert.That(replay.replayed, Is.True);
        Assert.That(store.LastRequestId, Is.EqualTo(requestId));
        Assert.That(store.Commits, Is.EqualTo(1));
        Assert.That(applied.wallet.gem, Is.EqualTo(200));
        Assert.That(restarted.Load(Player), Is.Null);
    }

    [Test] public async Task AccountChangeWhileRequestIsInFlightNeverAppliesOrDeletesJournal()
    {
        var pending = new TaskCompletionSource<bool>();
        store.Release = pending;
        bool current = true;
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        bool applied = false;
        var request = service.RenameAsync(Player, Baseline(), "After", () => current, () => 7, _ => applied = true);
        Assert.That(service.Load(Player), Is.Not.Null);
        Assert.That(service.Load(Other), Is.Null);
        current = false;
        pending.SetResult(true);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await request);
        Assert.That(applied, Is.False);
        Assert.That(service.Load(Player), Is.Not.Null);
        current = true;
        await service.RecoverAsync(Player, () => current, () => 7, _ => applied = true);
        Assert.That(applied, Is.True);
        Assert.That(store.Commits, Is.EqualTo(1));
    }

    [Test] public async Task LaterSnapshotOnReplayIsNotReplacedByTheHistoricalSnapshot()
    {
        store.LoseResponse = true;
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        Assert.ThrowsAsync<IOException>(async () => await service.RenameAsync(Player, Baseline(), "After", () => true, () => 7, _ => Assert.Fail()));
        store.AdvanceAfterCommit = true;
        RemoteEconomySnapshotResponse applied = null;
        await service.RecoverAsync(Player, () => true, () => 7, x => applied = x);
        Assert.That(applied.snapshotVersion, Is.EqualTo(9));
        Assert.That(applied.profileState.profile.displayName, Is.EqualTo("Later"));
        Assert.That(applied.wallet.gem, Is.EqualTo(180));
        Assert.That(store.Commits, Is.EqualTo(1));
    }

    [Test] public void CorruptJournalFailsClosedWithoutDeletingEvidence()
    {
        store.LoseResponse = true;
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        Assert.ThrowsAsync<IOException>(async () => await service.RenameAsync(Player, Baseline(), "After", () => true, () => 7, _ => Assert.Fail()));
        string path = Directory.GetFiles(root, "pending.json", SearchOption.AllDirectories)[0];
        File.WriteAllText(path, "{}");
        Assert.Throws<InvalidDataException>(() => service.Load(Player));
        Assert.That(File.Exists(path), Is.True);
    }

    [Test] public void InvalidResponseNeverProjectsOrClearsJournal()
    {
        store.WrongCost = true;
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        bool applied = false;
        Assert.ThrowsAsync<InvalidDataException>(async () => await service.RenameAsync(Player, Baseline(), "After", () => true, () => 7, _ => applied = true));
        Assert.That(applied, Is.False);
        Assert.That(service.Load(Player), Is.Not.Null);
    }

    [Test] public async Task OlderServerReplyCannotOverwriteNewerLocallyProjectedSnapshot()
    {
        var service = new RemoteAuthoritativeRenamePreview(store, root);
        bool applied = false;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await service.RenameAsync(
            Player, Baseline(), "After", () => true, () => 9, _ => applied = true));
        Assert.That(applied, Is.False);
        Assert.That(service.Load(Player), Is.Not.Null);
        store.AdvanceAfterCommit = true;
        await service.RecoverAsync(Player, () => true, () => 9, _ => applied = true);
        Assert.That(applied, Is.True);
        Assert.That(store.Commits, Is.EqualTo(1));
    }

    sealed class FakeStore : IRemoteAuthoritativeRenamePreviewStore
    {
        public bool LoseResponse, WrongCost, AdvanceAfterCommit;
        public TaskCompletionSource<bool> Release;
        public int Commits;
        public string LastRequestId;
        RemoteAuthoritativeRenameResponse recorded;

        public async Task<RemoteAuthoritativeRenameResponse> RenameAuthoritativePreviewAsync(
            RemoteAuthoritativeRenameRequest request, CancellationToken cancellationToken = default)
        {
            LastRequestId = request.requestId;
            if (Release != null) { var release = Release; Release = null; await release.Task; }
            if (recorded == null)
            {
                Commits++;
                var snapshot = Baseline();
                snapshot.snapshotVersion++;
                snapshot.profileState.version++;
                snapshot.profileState.profile.displayName = request.displayName;
                snapshot.wallet.version++;
                snapshot.wallet.gem -= 300;
                recorded = new RemoteAuthoritativeRenameResponse { requestId = request.requestId,
                    command = request.command, gemCost = 300, committedSnapshotVersion = snapshot.snapshotVersion,
                    snapshot = snapshot };
                if (LoseResponse) { LoseResponse = false; throw new IOException("Response lost after commit"); }
            }
            else
            {
                Assert.That(request.requestId, Is.EqualTo(recorded.requestId));
                recorded.replayed = true;
                if (AdvanceAfterCommit)
                {
                    recorded.snapshot.snapshotVersion++;
                    recorded.snapshot.profileState.version++;
                    recorded.snapshot.profileState.profile.displayName = "Later";
                    recorded.snapshot.wallet.version++;
                    recorded.snapshot.wallet.gem = 180;
                }
            }
            if (WrongCost) recorded.gemCost = 100;
            return recorded;
        }
    }
}
#endif
