using System.Threading;
using System.Threading.Tasks;

public interface IStageProgressDataStore : IAsyncPlayerDataStore<UserStageProgressData>
{
    Task<bool> ExistsAsync(CancellationToken cancellationToken = default);
}
