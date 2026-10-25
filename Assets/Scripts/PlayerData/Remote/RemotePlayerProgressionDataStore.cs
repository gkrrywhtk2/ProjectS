using System;
using System.Threading;
using System.Threading.Tasks;

public interface IRemotePlayerProgressionDataStore
{
    Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default);
    Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
        CancellationToken cancellationToken = default);
}

public sealed partial class RemotePlayerDataStore : IRemotePlayerProgressionDataStore
{
    public Task<RemotePlayerProgressionResponse> LoadPlayerProgressionAsync(CancellationToken cancellationToken = default)
    {
        return SendAsync<RemotePlayerProgressionResponse>("GET", "player-progression", null, cancellationToken);
    }

    public Task<RemotePlayerProgressionResponse> ExecuteBattleRunAsync(RemoteBattleRunRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.action) || string.IsNullOrWhiteSpace(request.requestId))
            throw new ArgumentException("A complete battle run command is required.", nameof(request));
        return SendAsync<RemotePlayerProgressionResponse>("POST", "battle-runs", request, cancellationToken);
    }
}
