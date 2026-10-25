#if UNITY_INCLUDE_TESTS
using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

public sealed class PlayerPublicProfileClientTests
{
    const string Target = "1e4ec1f8-c74a-4506-bf9c-fb11354e3e70";
    sealed class Reader : IRemotePublicProfileReader
    {
        public int calls;
        public Func<string, CancellationToken, Task<PlayerPublicProfileResponse>> handler;
        public Task<PlayerPublicProfileResponse> LoadPublicProfileAsync(string id, CancellationToken token = default)
        {
            calls++;
            return handler != null ? handler(id, token) : Task.FromResult(Response(id));
        }
    }
    static PlayerPublicProfileResponse Response(string id) => new()
    {
        schemaVersion = 1, profile = new PublicPlayerIdentity { playerId = id },
        loadout = new PublicPlayerLoadout { status = "NO_SELECTED_HERO" }
    };

    [Test]
    public async Task RepeatedClicksShareOneRequestAndCacheExpiresAfterThirtySeconds()
    {
        var reader = new Reader(); double now = 0;
        using var client = new PlayerPublicProfileClient(reader, () => "viewer", () => now);
        var first = client.LoadAsync(Target); var second = client.LoadAsync(Target);
        Assert.That(second, Is.SameAs(first)); await first;
        now = 29; await client.LoadAsync(Target); Assert.That(reader.calls, Is.EqualTo(1));
        now = 30; await client.LoadAsync(Target); Assert.That(reader.calls, Is.EqualTo(2));
    }

    [Test]
    public async Task CancelledPopupRejectsLateResponseEvenIfTransportCompletes()
    {
        var response = new TaskCompletionSource<PlayerPublicProfileResponse>();
        var reader = new Reader { handler = (_, _) => response.Task };
        using var client = new PlayerPublicProfileClient(reader, () => "viewer", () => 0);
        var request = client.LoadAsync(Target); await Task.Yield();
        client.CancelPending(); response.SetResult(Response(Target));
        try { await request; Assert.Fail("Expected cancellation"); } catch (OperationCanceledException) { }
        Assert.That(client.TryGetCached(Target, out _), Is.False);
    }

    [Test]
    public async Task AccountSwitchClearsCacheAndRejectsAnEarlierAccountResponse()
    {
        string identity = "viewer-a";
        var delayed = new TaskCompletionSource<PlayerPublicProfileResponse>();
        var reader = new Reader { handler = (_, _) => delayed.Task };
        using var client = new PlayerPublicProfileClient(reader, () => identity, () => 0);
        var old = client.LoadAsync(Target); await Task.Yield();
        identity = "viewer-b"; reader.handler = (id, _) => Task.FromResult(Response(id));
        var current = await client.LoadAsync(Target);
        delayed.SetResult(Response(Target));
        try { await old; Assert.Fail("Expected cancellation"); } catch (OperationCanceledException) { }
        Assert.That(client.TryGetCached(Target, out var cached), Is.True);
        Assert.That(cached, Is.SameAs(current));
    }

    [Test]
    public async Task SavingWhileOwnProfileIsLoadingDoesNotMakeAnOlderResponseFresh()
    {
        var delayed = new TaskCompletionSource<PlayerPublicProfileResponse>();
        var reader = new Reader { handler = (_, _) => delayed.Task };
        using var client = new PlayerPublicProfileClient(reader, () => Target, () => 0);
        var pending = client.LoadAsync(Target); await Task.Yield();
        PlayerPublicProfileClient.NotifySaved(); delayed.SetResult(Response(Target)); await pending;
        reader.handler = null;
        await client.LoadAsync(Target);
        Assert.That(reader.calls, Is.EqualTo(2));
    }

    [Test]
    public async Task WrongTargetResponseIsRejectedAndNeverCached()
    {
        var reader = new Reader { handler = (_, _) => Task.FromResult(Response("another-player")) };
        using var client = new PlayerPublicProfileClient(reader, () => "viewer", () => 0);
        try { await client.LoadAsync(Target); Assert.Fail("Expected validation failure"); } catch (InvalidOperationException) { }
        Assert.That(client.TryGetCached(Target, out _), Is.False);
    }

    [Test]
    public async Task FailedRefreshKeepsLastSuccessfulDataForAnExplicitStaleDisplay()
    {
        double now = 0; var reader = new Reader();
        using var client = new PlayerPublicProfileClient(reader, () => "viewer", () => now);
        var saved = await client.LoadAsync(Target); now = 31;
        reader.handler = (_, _) => Task.FromException<PlayerPublicProfileResponse>(new Exception("offline"));
        try { await client.LoadAsync(Target); Assert.Fail("Expected request failure"); } catch (Exception error) { Assert.That(error.Message, Is.EqualTo("offline")); }
        Assert.That(client.TryGetCached(Target, out var cached), Is.True);
        Assert.That(cached, Is.SameAs(saved));
    }
}
#endif
