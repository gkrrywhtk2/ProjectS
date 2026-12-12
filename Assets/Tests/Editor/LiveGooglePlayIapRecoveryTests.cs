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
    public async Task DevelopmentJournalIsSeparatedAndUsesDevelopmentPackage()
    {
        journal.GetOrCreate(Player, "live-token");
        var devJournal = new RemoteLiveGooglePlayIapOutbox(directory, "dev");
        Assert.That(devJournal.LoadAll(Player), Is.Empty);
        var store = new FakeStore { Pending = true };
        var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
        var recovery = new RemoteLiveGooglePlayIapRecovery(devJournal);
        await recovery.ClaimAsync(Player, "dev-token", store, wallet, () => true, _ => { });
        Assert.That(store.LastPackage, Is.EqualTo("com.ninedragonsgames.shootshoothero.dev"));
        Assert.That(devJournal.LoadAll(Player)[0].environment, Is.EqualTo("dev"));
        Assert.That(journal.LoadAll(Player)[0].purchaseToken, Is.EqualTo("live-token"));
        Assert.Throws<ArgumentException>(() => new RemoteLiveGooglePlayIapOutbox(directory, "other"));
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

    static readonly (string Product, int Gems)[] Packs =
    {
        ("projects.gems.handful", 120), ("projects.gems.pouch", 330), ("projects.gems.basket", 720),
        ("projects.gems.chest", 1560), ("projects.gems.vault", 4200),
    };

    [Test]
    public async Task EveryPackSettlesItsOwnAmountExactlyOnceAndClearsItsJournal()
    {
        foreach (var (product, gems) in Packs)
        {
            string token = "token-" + product;
            var store = new FakeStore { Product = product, Gems = gems, Pending = true };
            var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
            var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
            int runtime = 0, projections = 0;
            var first = await recovery.ClaimAsync(Player, token, store, wallet, () => true,
                value => { runtime = value; projections++; }, default, product);
            Assert.That(first.consumePending, Is.True, product);
            Assert.That(runtime, Is.EqualTo(gems), product);
            Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1), product);
            Assert.That(journal.LoadAll(Player)[0].productId, Is.EqualTo(product));
            store.Pending = false;
            await recovery.ClaimAsync(Player, token, store, wallet, () => true,
                value => { runtime = value; projections++; }, default, product);
            Assert.That(runtime, Is.EqualTo(gems), product);
            Assert.That(projections, Is.EqualTo(1), product);
            Assert.That(journal.LoadAll(Player), Is.Empty, product);
        }
    }

    [Test]
    public void ReceiptForAnotherPackOrAmountIsNeverProjectedOrDiscarded()
    {
        foreach (var (product, gems) in Packs)
        {
            foreach (var (otherProduct, otherGems) in Packs)
            {
                if (otherProduct == product) continue;
                string token = "mismatch-" + product + "-" + otherProduct;
                // The server named a different pack, or the right pack with a wrong amount.
                foreach (var store in new[] { new FakeStore { Product = otherProduct, Gems = otherGems },
                                              new FakeStore { Product = product, Gems = otherGems } })
                {
                    var recovery = new RemoteLiveGooglePlayIapRecovery(journal);
                    var wallet = new RemoteLiveGemWalletProjection(Player, 0, 1);
                    Assert.ThrowsAsync<InvalidOperationException>(async () => await recovery.ClaimAsync(Player, token,
                        store, wallet, () => true, _ => Assert.Fail("unexpected projection"), default, product));
                    Assert.That(journal.LoadAll(Player).Count, Is.EqualTo(1));
                    journal.RemoveAfterSettlement(Player, token);
                }
            }
        }
    }

    [Test]
    public void JournalKeepsItsProductAndOnlyOnePurchaseAwaitsRecovery()
    {
        journal.GetOrCreate(Player, "pouch-token", "projects.gems.pouch");
        Assert.That(journal.GetOrCreate(Player, "pouch-token", "projects.gems.pouch").productId, Is.EqualTo("projects.gems.pouch"));
        Assert.Throws<InvalidOperationException>(() => journal.GetOrCreate(Player, "pouch-token", "projects.gems.vault"));
        Assert.Throws<InvalidOperationException>(() => journal.GetOrCreate(Player, "other-token", "projects.gems.vault"));
        Assert.Throws<ArgumentException>(() => new RemoteLiveGooglePlayIapOutbox(directory + "-x").GetOrCreate(Player, "t", "projects.gems.unknown"));
        Assert.That(RemoteLiveGooglePlayIapOutbox.IsSupportedProduct("projects.gems.vault"), Is.True);
        Assert.That(RemoteLiveGooglePlayIapOutbox.IsSupportedProduct("projects.gems.unknown"), Is.False);
        Assert.That(RemoteLiveGooglePlayIapOutbox.IsSupportedProduct(null), Is.False);
    }

    [Test]
    public void JournalWrittenBeforeTheOtherPacksExistedIsStillRecoverable()
    {
        // The earlier build stored exactly these fields with the first pack.
        string playerDirectory = Path.Combine(directory, "live", Sha256Hex(Player));
        Directory.CreateDirectory(playerDirectory);
        string json = "{\"schemaVersion\":1,\"environment\":\"live\",\"playerId\":\"" + Player
            + "\",\"purchaseToken\":\"legacy-token\",\"productId\":\"projects.gems.handful\"}";
        File.WriteAllText(Path.Combine(playerDirectory, Sha256Hex("legacy-token") + ".json"), json);
        var entries = journal.LoadAll(Player);
        Assert.That(entries.Count, Is.EqualTo(1));
        Assert.That(entries[0].productId, Is.EqualTo("projects.gems.handful"));
    }

    static string Sha256Hex(string value)
    {
        using var hash = System.Security.Cryptography.SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value))).Replace("-", string.Empty).ToLowerInvariant();
    }

    sealed class FakeStore : IRemoteLiveGooglePlayIapStore
    {
        public bool LoseReply, Pending, OmitConsumeState;
        public int Gems = 120;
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
                gems = Gems, gem = Gems, gemVersion = 2, consumePending = Pending,
                consumeState = OmitConsumeState ? null : Pending ? "PENDING" : "SETTLED" });
        }

        public Task<RemoteLiveGoogleNoAdsEntitlementResponse> GetLiveGoogleNoAdsEntitlementAsync(
            RemoteLiveGoogleNoAdsStatusRequest request, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException("This fake only supports gem-purchase recovery tests.");
        }

        public Task<RemoteLiveGoogleNoAdsClaimResponse> ClaimLiveGoogleNoAdsAsync(
            RemoteLiveGoogleNoAdsClaimRequest request, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException("This fake only supports gem-purchase recovery tests.");
        }
    }
}
#endif
