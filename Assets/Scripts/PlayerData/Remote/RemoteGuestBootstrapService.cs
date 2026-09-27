using System;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// A completed server handshake plus the read-only local-cache comparison used
/// during the current migration phase.
/// </summary>
public sealed class RemoteGuestBootstrapResult
{
    public RemotePlayerBootstrapResponse Bootstrap { get; }
    public LocalPlayerCacheSnapshot LocalCache { get; }
    public RemoteBootstrapCacheComparison CacheComparison { get; }

    public RemoteGuestBootstrapResult(
        RemotePlayerBootstrapResponse bootstrap,
        LocalPlayerCacheSnapshot localCache,
        RemoteBootstrapCacheComparison cacheComparison)
    {
        Bootstrap = bootstrap ?? throw new ArgumentNullException(nameof(bootstrap));
        LocalCache = localCache ?? throw new ArgumentNullException(nameof(localCache));
        CacheComparison = cacheComparison ?? throw new ArgumentNullException(nameof(cacheComparison));
    }
}

/// <summary>
/// Owns one guest data-store instance for a handshake attempt. It deliberately
/// performs no migration or local-cache mutation; a successful bootstrap only
/// establishes that this install can enter the server-backed game session.
/// </summary>
public sealed class RemoteGuestBootstrapService : IDisposable
{
    readonly ProjectSBackendSettings settings;
    readonly RemotePlayerDataStore remoteDataStore;

    public RemoteGuestBootstrapService(ProjectSBackendSettings settings)
    {
        this.settings = settings ?? throw new ArgumentNullException(nameof(settings));
        remoteDataStore = new RemotePlayerDataStore(settings);
    }

    public async Task<RemoteGuestBootstrapResult> HandshakeAsync(
        CancellationToken cancellationToken = default)
    {
        RemotePlayerBootstrapResponse remoteBootstrap = await remoteDataStore.LoadBootstrapAsync(cancellationToken);
        LocalPlayerCacheSnapshot localCache = LocalPlayerCacheSnapshot.Capture();
        RemoteBootstrapCacheComparison comparison = settings.CompareLocalJsonCache
            ? RemoteBootstrapCacheComparator.Compare(localCache, remoteBootstrap)
            : new RemoteBootstrapCacheComparison(
                RemoteBootstrapCacheComparisonStatus.ComparisonDisabled,
                localCache.ExistingFileCount,
                remoteBootstrap.state?.version ?? 0,
                remoteBootstrap.created,
                false);

        return new RemoteGuestBootstrapResult(remoteBootstrap, localCache, comparison);
    }

    public void Dispose()
    {
        remoteDataStore.Dispose();
    }
}
