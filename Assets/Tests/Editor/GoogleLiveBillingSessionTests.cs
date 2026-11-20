#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;

public sealed class GoogleLiveBillingSessionTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Other = "12345678-1234-4234-8234-123456789abd";
    const string Package = GoogleLiveBillingTestPolicy.ProductionPackage;

    [Test]
    public void AndroidBuildIdentitySeparatesCurrentLiveFromExistingDevAndIos()
    {
        const string existingDev = "com.ninedragonsgames.shootshoothero.dev";
        Assert.That(ProjectSBuildIdentityProcessor.ResolveMobileApplicationIdentifier(BuildTarget.Android, "production", existingDev),
            Is.EqualTo("com.komopirates.shootshoothero"));
        Assert.That(ProjectSBuildIdentityProcessor.ResolveMobileApplicationIdentifier(BuildTarget.Android, "dev", Package),
            Is.EqualTo(existingDev));
        Assert.That(ProjectSBuildIdentityProcessor.ResolveMobileApplicationIdentifier(BuildTarget.iOS, "production", existingDev),
            Is.EqualTo("com.ninedragonsgames.shootshoothero"));
    }

    [Test]
    public void EntryRequiresEveryTrialBoundaryAndMatchingAccount()
    {
        bool Entry(bool build = true, bool android = true, string environment = "live", string package = Package,
            bool configured = true, bool signedIn = true, bool approved = true, string player = Player, string boot = Player)
            => GoogleLiveBillingTestPolicy.AllowsEntry(build, android, environment, package, configured, signedIn, approved, player, boot);
        Assert.That(Entry(), Is.True);
        Assert.That(Entry(build: false), Is.False);
        Assert.That(Entry(android: false), Is.False);
        Assert.That(Entry(environment: "dev"), Is.False);
        Assert.That(Entry(package: Package + ".dev"), Is.False);
        Assert.That(Entry(package: "com.ninedragonsgames.shootshoothero"), Is.False);
        Assert.That(Entry(configured: false), Is.False);
        Assert.That(Entry(signedIn: false), Is.False);
        Assert.That(Entry(approved: false), Is.False);
        Assert.That(Entry(boot: Other), Is.False);
        Assert.That(Entry(player: "invalid", boot: "invalid"), Is.False);
    }

    [Test]
    public void IdentityMustMatchRegionAndCanonicalForm()
    {
        Assert.That(GoogleLiveBillingTestPolicy.IsValidIdentity("ap-northeast-2:" + Player, "ap-northeast-2"), Is.True);
        Assert.That(GoogleLiveBillingTestPolicy.IsValidIdentity("us-east-1:" + Player, "ap-northeast-2"), Is.False);
        Assert.That(GoogleLiveBillingTestPolicy.IsValidIdentity("ap-northeast-2:" + Player.ToUpperInvariant(), "ap-northeast-2"), Is.False);
        Assert.That(GoogleLiveBillingTestPolicy.IsValidIdentity(null, "ap-northeast-2"), Is.False);
    }

    [Test]
    public void StorageFailureNeverSendsAnUnjournaledRotationEvenOnRetry()
    {
        var state = new GoogleRefreshSession { token = "old" };
        int exchanges = 0;
        Func<Task<string>> refresh = () => GoogleRefreshExchange.ExecuteAsync(state, _ => throw new IOException(),
            (old, next, cancellation) => { exchanges++; return Task.FromResult("unexpected"); }, CancellationToken.None);
        Assert.ThrowsAsync<IOException>(async () => await refresh());
        string pending = state.pendingToken;
        Assert.That(pending, Is.Not.Empty);
        Assert.ThrowsAsync<IOException>(async () => await refresh());
        Assert.That(state.pendingToken, Is.EqualTo(pending));
        Assert.That(exchanges, Is.Zero);
    }

    [Test]
    public async Task LostResponseReplaysThePersistedRotationInsteadOfInventingAnother()
    {
        var state = new GoogleRefreshSession { playerId = Player, token = "old" };
        GoogleRefreshSession disk = null;
        string firstNext = null;
        int exchanges = 0;
        void Persist(GoogleRefreshSession value) => disk = Copy(value);
        Task<string> Send(string old, string next, CancellationToken cancellation)
        {
            Assert.That(old, Is.EqualTo("old"));
            exchanges++;
            if (exchanges == 1) { firstNext = next; throw new IOException("response lost"); }
            Assert.That(next, Is.EqualTo(firstNext));
            return Task.FromResult("accepted");
        }
        Assert.ThrowsAsync<IOException>(async () => await GoogleRefreshExchange.ExecuteAsync(state, Persist, Send, CancellationToken.None));
        Assert.That(disk.pendingToken, Is.EqualTo(firstNext));
        var restarted = Copy(disk);
        Assert.That(await GoogleRefreshExchange.ExecuteAsync(restarted, Persist, Send, CancellationToken.None), Is.EqualTo("accepted"));
        Assert.That(exchanges, Is.EqualTo(2));
        Assert.That(disk.token, Is.EqualTo("old"));
        Assert.That(disk.pendingToken, Is.EqualTo(firstNext));
    }

    [Test]
    public void CancellationAfterServerResponseKeepsThePendingRotation()
    {
        var state = new GoogleRefreshSession { token = "old" };
        GoogleRefreshSession disk = null;
        using var cancelled = new CancellationTokenSource();
        Assert.CatchAsync<OperationCanceledException>(async () => await GoogleRefreshExchange.ExecuteAsync(state,
            value => disk = Copy(value), (old, next, token) => { cancelled.Cancel(); return Task.FromResult("accepted"); }, cancelled.Token));
        Assert.That(disk.token, Is.EqualTo("old"));
        Assert.That(disk.pendingToken, Is.Not.Empty);
    }

    [Test]
    public async Task ConcurrentRefreshesAreSerializedAndCancelledWaiterNeverRuns()
    {
        var coordinator = new GoogleSessionRefreshCoordinator();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0, inside = 0, maximum = 0;
        async Task<int> First()
        {
            calls++; inside++; maximum = Math.Max(maximum, inside); entered.TrySetResult(true);
            await release.Task; inside--; return 1;
        }
        Task<int> first = coordinator.ExecuteAsync(First, CancellationToken.None);
        await entered.Task;
        using var cancelled = new CancellationTokenSource();
        Task<int> second = coordinator.ExecuteAsync(() => { calls++; inside++; maximum = Math.Max(maximum, inside); inside--; return Task.FromResult(2); }, CancellationToken.None);
        Task<int> third = coordinator.ExecuteAsync(() => { calls++; return Task.FromResult(3); }, cancelled.Token);
        cancelled.Cancel(); release.SetResult(true);
        Assert.That(await first, Is.EqualTo(1));
        Assert.That(await second, Is.EqualTo(2));
        Assert.CatchAsync<OperationCanceledException>(async () => await third);
        Assert.That(calls, Is.EqualTo(2));
        Assert.That(maximum, Is.EqualTo(1));
    }

    static GoogleRefreshSession Copy(GoogleRefreshSession value) => new() {
        playerId = value.playerId, identityId = value.identityId, token = value.token, pendingToken = value.pendingToken };
}
#endif
