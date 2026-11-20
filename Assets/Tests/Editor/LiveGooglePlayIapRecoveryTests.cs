#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class LiveGooglePlayIapRecoveryTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string Other = "12345678-1234-4234-8234-123456789abd";
    string directory;
    RemoteLiveGooglePlayIapOutbox journal;

    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "projects-live-iap-" + Guid.NewGuid().ToString("N"));
        journal = new RemoteLiveGooglePlayIapOutbox(directory);
    }
    [TearDown] public void Cleanup() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    [Test]
    public void JournalIsAccountScopedAndDoesNotUseTokenInFilename()
    {
        journal.GetOrCreate(Player, "private-token");
        var restored = new RemoteLiveGooglePlayIapOutbox(directory);
        Assert.That(restored.LoadAll(Player).Count, Is.EqualTo(1));
        Assert.That(restored.LoadAll(Other), Is.Empty);
        Assert.That(Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories)[0], Does.Not.Contain("private-token"));
        Assert.That(RemoteLiveGooglePlayIapOutbox.AccountIdForPlayer(Player),
            Is.EqualTo("e3df56ab3a700815a5db8bea510ef09ccd482aa4f6e5e44a94824d785ff6959d"));
    }

    [Test]
    public void MonotonicWalletNeverRollsBackAndRejectsConflictingRevision()
    {
        var wallet = new RemoteLiveGemWalletProjection(Player, 120, 2);
        int runtime = 120;
        wallet.Apply(Player, 20, 1, value => runtime = value);
        Assert.That(runtime, Is.EqualTo(120));
        wallet.Apply(Player, -20, 3, value => runtime = value);
        Assert.That(runtime, Is.EqualTo(-20));
        wallet.Apply(Player, -20, 3, value => Assert.Fail("same revision should not project twice"));
        Assert.Throws<InvalidOperationException>(() => wallet.Apply(Player, -10, 3, _ => { }));
        Assert.Throws<InvalidOperationException>(() => wallet.Apply(Other, 0, 4, _ => { }));
    }

    [Test]
    public async Task LostResponseRestoresExactlyOnceAndRetainsJournalUntilConsumed()
    {
        var store = new FakeStore { LoseReply = true, Pending = true };
        var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
        var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
        int runtime = 0, projections = 0;
        Func<Task<RemoteLiveGooglePlayClaimResponse>> claim = () => recovery.ClaimAsync(Player, "lost-token", store, wallet,
            () => true, value => { runtime = value; projections++; });
        Assert.ThrowsAsync<IOException>(async () => await claim());
        Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
        Assert.That(runtime, Is.Zero);
        var first = await claim();
        Assert.That(store.LastPackage, Is.EqualTo("com.komopirates.shootshoothero"));
        Assert.That(first.consumePending, Is.True);
        Assert.That(runtime, Is.EqualTo(120));
        Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
        store.Pending = false;
        await claim();
        Assert.That(runtime, Is.EqualTo(120));
        Assert.That(projections, Is.EqualTo(1));
        Assert.That(journal.LoadAll(Player), Is.Empty);
    }

    [Test]
    public void AccountChangeDuringResponseKeepsJournalAndDoesNotProject()
    {
        var store = new FakeStore { OnClaim = () => active = false };
        var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
        var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
        active = true;
        int runtime = 0;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await recovery.ClaimAsync(Player, "account-change", store,
            wallet, () => active, value => runtime = value));
        Assert.That(runtime, Is.Zero);
        Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
    }
    bool active;

    [Test]
    public void BadReceiptIsNeverProjectedOrDiscarded()
    {
        var store = new FakeStore { Product = "different" };
        var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
        var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await recovery.ClaimAsync(Player, "wrong-product", store,
            wallet, () => true, _ => Assert.Fail("unexpected projection")));
        Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
    }

    [Test]
    public void MissingConsumeStateCannotBeMistakenForSuccessfulConsumption()
    {
        var store = new FakeStore { OmitConsumeState = true };
        var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
        var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
        Assert.ThrowsAsync<InvalidOperationException>(async () => await recovery.ClaimAsync(Player, "missing-state", store,
            wallet, () => true, _ => Assert.Fail("unexpected projection")));
        Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
    }

    sealed class FakeStore : IRemoteLiveGooglePlayIapStore
    {
        public bool LoseReply, Pending, OmitConsumeState;
        public string Product = RemoteLiveGooglePlayIapOutbox.ProductId;
        public string LastPackage;
        public Action OnClaim;
        public Task<RemoteLiveGooglePlayClaimResponse> ClaimLiveGooglePlayIapAsync(
            RemoteLiveGooglePlayClaimRequest request, CancellationToken cancellationToken = default)
        {
            LastPackage = request.packageName;
            OnClaim?.Invoke();
            if (LoseReply) { LoseReply = false; throw new IOException("lost response"); }
            return Task.FromResult(new RemoteLiveGooglePlayClaimResponse { replayed = true, productId = Product,
                gems = 120, gem = 120, gemVersion = 2, consumePending = Pending,
                consumeState = OmitConsumeState ? null : Pending ? "PENDING" : "SETTLED" });
        }
    }
}
#endif
