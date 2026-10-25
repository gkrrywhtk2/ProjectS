using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>Short-lived, account-scoped public reads. Never applies data to gameplay managers.</summary>
public sealed class PlayerPublicProfileClient : IDisposable
{
    sealed class Cached
    {
        public PlayerPublicProfileResponse response;
        public double at;
        public int ownRevision;
    }

    static int savedRevision;
    readonly Dictionary<string, Cached> cache = new(StringComparer.Ordinal);
    readonly Dictionary<string, Task<PlayerPublicProfileResponse>> pending = new(StringComparer.Ordinal);
    IRemotePublicProfileReader store;
    readonly IRemotePublicProfileReader injectedReader;
    readonly Func<string> injectedIdentity;
    readonly Func<double> now;
    CancellationTokenSource requests = new();
    string scope;
    string viewerId;
    bool disposed;

    public static void NotifySaved() => savedRevision++;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRevision() => savedRevision = 0;

    public PlayerPublicProfileClient() : this(null, null, null) { }

    // The read boundary, identity and clock can be supplied by deterministic tests.
    public PlayerPublicProfileClient(IRemotePublicProfileReader reader, Func<string> identity, Func<double> clock)
    {
        injectedReader = reader;
        injectedIdentity = identity;
        now = clock ?? (() => Time.realtimeSinceStartupAsDouble);
        BackendSession.StateChanged += OnSessionChanged;
    }

    void OnSessionChanged(BackendSessionState _) => Reset();

    void EnsureSession()
    {
        if (disposed) throw new ObjectDisposedException(nameof(PlayerPublicProfileClient));
        if (injectedReader != null)
        {
            string identityKey = injectedIdentity?.Invoke();
            if (string.IsNullOrEmpty(identityKey)) throw new InvalidOperationException("The player session ended.");
            if (scope != identityKey)
            {
                Reset();
                scope = viewerId = identityKey;
                store = injectedReader;
            }
            return;
        }
        var settings = ProjectSBackendSettings.LoadFromResources();
        string identity = BackendSession.HandshakeResult?.Bootstrap?.state?.playerId;
        if (BackendSession.State != BackendSessionState.Ready || string.IsNullOrEmpty(identity)
            || settings == null || !settings.IsConfigured)
            throw new InvalidOperationException("Public profiles require a connected player session.");
        string next = settings.Environment + ":" + identity;
        if (scope != next)
        {
            Reset();
            scope = next;
            viewerId = identity;
            store = new RemotePlayerDataStore(settings);
        }
    }

    public bool TryGetCached(string playerId, out PlayerPublicProfileResponse response)
    {
        response = null;
        if (disposed || (injectedReader == null && BackendSession.State != BackendSessionState.Ready)) return false;
        try { EnsureSession(); } catch (InvalidOperationException) { return false; }
        if (!cache.TryGetValue(playerId, out Cached item)) return false;
        response = item.response;
        return true;
    }

    public Task<PlayerPublicProfileResponse> LoadAsync(string playerId, bool force = false)
    {
        EnsureSession();
        if (!Guid.TryParseExact(playerId, "D", out _))
            throw new ArgumentException("A valid player ID is required.", nameof(playerId));
        if (!force && cache.TryGetValue(playerId, out Cached item)
            && now() - item.at < 30
            && (playerId != viewerId || item.ownRevision == savedRevision))
            return Task.FromResult(item.response);
        if (pending.TryGetValue(playerId, out var existing)) return existing;
        Task<PlayerPublicProfileResponse> task = FetchAsync(playerId, scope, requests.Token);
        pending[playerId] = task;
        return task;
    }

    async Task<PlayerPublicProfileResponse> FetchAsync(string playerId, string requestedScope, CancellationToken token)
    {
        // Always yield before completion so LoadAsync can register the shared request.
        int requestedRevision = savedRevision;
        await Task.Yield();
        try
        {
            token.ThrowIfCancellationRequested();
            PlayerPublicProfileResponse response;
            using (PlayLoading.SuppressBackendRequestOverlay())
                response = await store.LoadPublicProfileAsync(playerId, token);
            token.ThrowIfCancellationRequested();
            if (scope != requestedScope) throw new OperationCanceledException();
            if (response?.schemaVersion != 1 || response.profile?.playerId != playerId || response.loadout == null)
                throw new InvalidOperationException("The public profile response is incomplete.");
            if (cache.Count >= 50 && !cache.ContainsKey(playerId))
            {
                string oldest = null;
                double at = double.MaxValue;
                foreach (var pair in cache)
                    if (pair.Value.at < at) { at = pair.Value.at; oldest = pair.Key; }
                if (oldest != null) cache.Remove(oldest);
            }
            cache[playerId] = new Cached { response = response, at = now(), ownRevision = requestedRevision };
            return response;
        }
        finally
        {
            if (scope == requestedScope && !token.IsCancellationRequested) pending.Remove(playerId);
        }
    }

    public void CancelPending()
    {
        requests.Cancel();
        requests.Dispose();
        requests = new CancellationTokenSource();
        pending.Clear();
    }

    void Reset()
    {
        CancelPending();
        cache.Clear();
        if (injectedReader == null) (store as IDisposable)?.Dispose();
        store = null;
        scope = null;
        viewerId = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        BackendSession.StateChanged -= OnSessionChanged;
        Reset();
        requests.Dispose();
    }
}
