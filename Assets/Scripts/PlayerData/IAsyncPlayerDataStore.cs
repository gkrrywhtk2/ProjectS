using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Player-state persistence boundary. Implementations may use local JSON, a mock, or a remote API.
/// </summary>
public interface IAsyncPlayerDataStore<TData>
{
    Task<TData> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(TData data, CancellationToken cancellationToken = default);
}

/// <summary>
/// Compatibility helpers for legacy synchronous game logic. New UI and command paths must use
/// PlayerDataCoordinator and the Task-based APIs instead of calling these helpers directly.
/// </summary>
public static class AsyncPlayerDataStoreSyncExtensions
{
    public static TData LoadBlocking<TData>(
        this IAsyncPlayerDataStore<TData> dataStore,
        CancellationToken cancellationToken = default)
    {
        return dataStore != null
            ? dataStore.LoadAsync(cancellationToken).GetAwaiter().GetResult()
            : default;
    }

    public static void SaveBlocking<TData>(
        this IAsyncPlayerDataStore<TData> dataStore,
        TData data,
        CancellationToken cancellationToken = default)
    {
        dataStore?.SaveAsync(data, cancellationToken).GetAwaiter().GetResult();
    }
}
