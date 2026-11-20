using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

/// <summary>Device-encrypted Google session; pending rotation is persisted before network I/O.</summary>
[Serializable]
public sealed class GoogleRefreshSession
{
    public string playerId, identityId, token, pendingToken;
}

public static class GoogleRefreshExchange
{
    public static async Task<T> ExecuteAsync<T>(GoogleRefreshSession session, Action<GoogleRefreshSession> persist,
        Func<string, string, CancellationToken, Task<T>> exchange, CancellationToken cancellation)
    {
        if (session == null || string.IsNullOrEmpty(session.token) || persist == null || exchange == null)
            throw new ArgumentException("A valid Google refresh session is required.");
        cancellation.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(session.pendingToken))
        {
            var bytes = new byte[32];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            session.pendingToken = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
        // Repeat this even for an existing pending token. A previous storage
        // failure must not allow a later retry to send an unjournaled rotation.
        persist(session);
        T response = await exchange(session.token, session.pendingToken, cancellation);
        cancellation.ThrowIfCancellationRequested();
        return response;
    }
}

/// <summary>Serializes startup restoration and credential refresh requests.</summary>
public sealed class GoogleSessionRefreshCoordinator
{
    readonly SemaphoreSlim gate = new(1, 1);
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellation)
    {
        if (operation == null) throw new ArgumentNullException(nameof(operation));
        await gate.WaitAsync(cancellation);
        try { return await operation(); }
        finally { gate.Release(); }
    }
}
