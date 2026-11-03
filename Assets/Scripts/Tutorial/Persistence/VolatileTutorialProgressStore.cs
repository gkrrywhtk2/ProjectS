using System.Threading;
using System.Threading.Tasks;

// A fresh instance belongs to one replay. It never holds an HTTP store or writes to disk.
public sealed class VolatileTutorialProgressStore : ITutorialProgressStore
{
    TutorialProgress progress = new TutorialProgress { exempt = true, status = "RUNNING", runId = "replay" };
    public Task<TutorialProgress> LoadAsync(CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult(progress); }
    public Task<TutorialProgress> StartAsync(CancellationToken token) => LoadAsync(token);
    public Task<TutorialProgress> CommitAsync(TutorialCheckpoint checkpoint, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        TutorialCatalog.Validate(checkpoint);
        if (checkpoint.completedWave != progress.checkpoint.completedWave + 1)
            throw new System.InvalidOperationException("Replay checkpoints must be consecutive.");
        progress.checkpoint = checkpoint.Copy();
        progress.revision++;
        if (checkpoint.completedWave == TutorialCatalog.WaveCount) progress.status = "COMPLETED";
        return Task.FromResult(progress);
    }
    public void Dispose() { }
}
