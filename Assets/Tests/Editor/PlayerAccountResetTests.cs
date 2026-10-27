#if UNITY_INCLUDE_TESTS
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class PlayerAccountResetTests
{
    string directory;
    AccountResetJournalStore storage;
    AccountResetJournal journal;
    sealed class Remote : IRemoteAccountResetDataStore
    {
        public Func<AccountResetRequest, Task<AccountResetResponse>> Handler;
        public int Calls;
        public Task<AccountResetResponse> ResetAccountAsync(AccountResetRequest request, CancellationToken cancellationToken = default)
        { Calls++; return Handler(request); }
    }

    [SetUp]
    public void SetUp()
    {
        directory = Path.Combine(Path.GetTempPath(), "ProjectS-ResetTests-" + Guid.NewGuid().ToString("N"));
        storage = new AccountResetJournalStore(directory, "dev");
        journal = new AccountResetJournal { environment = "dev", identityPoolId = "pool", identityId = "old-identity",
            playerId = Guid.NewGuid().ToString("D"), requestId = Guid.NewGuid().ToString("D") };
        storage.Save(journal);
    }
    [TearDown]
    public void TearDown() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    static AccountResetResponse Reply(AccountResetRequest request, bool completed = true) =>
        new() { requestId = request.requestId, playerId = request.playerId, completed = completed };

    [Test]
    public async Task InterruptedRequestRetainsIdentityAndResumesSameIdBeforeAnyLocalDeletion()
    {
        int cleaned = 0;
        var remote = new Remote { Handler = _ => Task.FromException<AccountResetResponse>(new IOException("offline")) };
        var operation = new AccountResetOperation(remote, storage, _ => cleaned++);
        Assert.ThrowsAsync<IOException>(() => operation.RunAsync(journal));
        Assert.That(cleaned, Is.Zero);
        AccountResetJournal recovered = storage.Load();
        Assert.That(recovered.identityId, Is.EqualTo("old-identity"));
        Assert.That(recovered.requestId, Is.EqualTo(journal.requestId));
        remote.Handler = request => { Assert.That(request.requestId, Is.EqualTo(journal.requestId)); return Task.FromResult(Reply(request)); };
        await operation.RunAsync(recovered);
        Assert.That(cleaned, Is.EqualTo(1));
        Assert.That(storage.Load().serverCompleted, Is.True);
    }

    [Test]
    public async Task PagedServerDeletionKeepsOneRequestAndCleansOnlyAfterCompletion()
    {
        int pages = 0, cleaned = 0;
        var remote = new Remote { Handler = request =>
        {
            Assert.That(cleaned, Is.Zero);
            Assert.That(request.requestId, Is.EqualTo(journal.requestId));
            return Task.FromResult(Reply(request, ++pages == 3));
        }};
        await new AccountResetOperation(remote, storage, _ => cleaned++).RunAsync(journal);
        Assert.That(remote.Calls, Is.EqualTo(3));
        Assert.That(cleaned, Is.EqualTo(1));
    }

    [Test]
    public async Task CleanupFailureRecoversWithoutUsingTheDeletedIdentityAgain()
    {
        var remote = new Remote { Handler = request => Task.FromResult(Reply(request)) };
        Assert.ThrowsAsync<IOException>(() => new AccountResetOperation(remote, storage, _ => throw new IOException("disk")).RunAsync(journal));
        Assert.That(storage.Load().serverCompleted, Is.True);
        remote.Handler = _ => throw new AssertionException("Do not contact the old account after completion.");
        int cleaned = 0;
        await new AccountResetOperation(remote, storage, _ => cleaned++).RunAsync(storage.Load());
        Assert.That(cleaned, Is.EqualTo(1));
        Assert.That(remote.Calls, Is.EqualTo(1));
    }

    [Test]
    public void WrongAcknowledgementDoesNotDeleteTheAccountIdentityOrCaches()
    {
        var remote = new Remote { Handler = request => Task.FromResult(new AccountResetResponse
            { requestId = request.requestId, playerId = Guid.NewGuid().ToString(), completed = true }) };
        Assert.ThrowsAsync<InvalidDataException>(() => new AccountResetOperation(remote, storage,
            _ => Assert.Fail("Unexpected local deletion")).RunAsync(journal));
        Assert.That(storage.Load().serverCompleted, Is.False);
    }

    [Test]
    public void LocalCleanupIsScopedAndNeverDeletesDocsOrOtherPlayers()
    {
        string persistent = Path.Combine(directory, "persistent"), docs = Path.Combine(directory, "Docs");
        string cache = PlayerDataCacheDirectory.GetSaveDirectoryPathForServerPlayer(journal.playerId, persistent);
        string other = PlayerDataCacheDirectory.GetSaveDirectoryPathForServerPlayer("other", persistent);
        Directory.CreateDirectory(cache); Directory.CreateDirectory(other); Directory.CreateDirectory(docs);
        File.WriteAllText(Path.Combine(cache, "currency.json"), "old");
        File.WriteAllText(Path.Combine(other, "currency.json"), "keep");
        File.WriteAllText(Path.Combine(docs, "currency.json"), "legacy");
        File.WriteAllText(Path.Combine(docs, "design.json"), "keep");
        AccountResetLocalFiles.Clear(persistent, docs, "dev", journal.playerId);
        AccountResetLocalFiles.Clear(persistent, docs, "dev", journal.playerId);
        Assert.That(Directory.Exists(cache), Is.False);
        Assert.That(File.Exists(Path.Combine(docs, "currency.json")), Is.False);
        Assert.That(File.ReadAllText(Path.Combine(other, "currency.json")), Is.EqualTo("keep"));
        Assert.That(File.ReadAllText(Path.Combine(docs, "design.json")), Is.EqualTo("keep"));
    }
}
#endif
