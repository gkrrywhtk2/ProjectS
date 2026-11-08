using System;
using System.Threading;
using System.Threading.Tasks;

public sealed class TutorialModule
{
    bool busy;
    public bool IsBusy => busy;

    public async Task<ITutorialSession> PrepareAsync(TutorialLaunchRequest request,
        ITutorialHost host, ITutorialProgressStore store, CancellationToken token)
    {
        if (busy || !host.CanBegin) { store.Dispose(); throw new TutorialAdmissionException(TutorialResult.Busy); }
        if (request.TutorialId != TutorialCatalog.Id || request.ContentVersion != TutorialCatalog.Version)
        { store.Dispose(); throw new InvalidOperationException("Unsupported tutorial content."); }
        busy = true;
        Session session = new Session(this, request, host, store);
        try { await session.PrepareAsync(token); return session; }
        catch { session.Dispose(); throw; }
    }

    sealed class Session : ITutorialSession
    {
        readonly TutorialModule owner;
        readonly TutorialLaunchRequest request;
        readonly ITutorialHost host;
        readonly ITutorialProgressStore store;
        readonly TutorialDirector director = new TutorialDirector();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        TutorialProgress progress;
        TutorialResult result = TutorialResult.Failed;
        bool disposed, running, prepared;
        public Session(TutorialModule owner, TutorialLaunchRequest request, ITutorialHost host, ITutorialProgressStore store)
        { this.owner = owner; this.request = request; this.host = host; this.store = store; }

        public async Task PrepareAsync(CancellationToken token)
        {
            progress = await store.LoadAsync(token);
            if (request.Mode == TutorialMode.Replay && progress.RequiresFirstRun)
                throw new TutorialAdmissionException(TutorialResult.ResumeRequired);
            if (request.Mode == TutorialMode.FirstRun && progress.exempt)
                throw new InvalidOperationException("Exempt accounts do not enter first-run training.");
            CheckAccount(token);
            if (!progress.Completed) progress = await store.StartAsync(token);
            TutorialCatalog.Validate(progress.checkpoint);
            CheckAccount(token);
            // Restore is required even when host preparation throws halfway through.
            prepared = true;
            await host.PrepareAsync(request, token);
            PrepareWave();
        }

        void PrepareWave()
        {
            if (progress.Completed) return;
            director.BeginWave(progress.checkpoint.completedWave + 1);
            host.PrepareWave(director, progress.checkpoint.Copy());
        }

        public async Task<TutorialResult> RunAsync(CancellationToken token)
        {
            if (running || disposed) throw new InvalidOperationException("Tutorial session is already running or disposed.");
            running = true;
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            try
            {
                while (!progress.Completed)
                {
                    CheckAccount(linked.Token);
                    TutorialCheckpoint checkpoint = await host.PlayWaveAsync(director, linked.Token);
                    CheckAccount(linked.Token);
                    if (checkpoint == null)
                    {
                        await host.WaitForRetryAsync(false, linked.Token);
                        PrepareWave();
                        continue;
                    }
                    TutorialCatalog.Validate(checkpoint);
                    bool saved = false;
                    while (!saved)
                    {
                        CheckAccount(linked.Token);
                        if (request.Mode == TutorialMode.FirstRun && checkpoint.completedWave == TutorialCatalog.WaveCount)
                            host.ShowSaving();
                        try { progress = await store.CommitAsync(checkpoint, linked.Token); saved = true; }
                        catch (OperationCanceledException) { throw; }
                        catch (TutorialPersistenceException)
                        {
                            CheckAccount(linked.Token);
                            await host.WaitForRetryAsync(true, linked.Token);
                        }
                    }
                    CheckAccount(linked.Token);
                    PrepareWave();
                }
                await host.ShowCompletedAsync(request.Mode, linked.Token);
                CheckAccount(linked.Token);
                result = TutorialResult.Completed;
            }
            catch (OperationCanceledException)
            { result = host.IsAccountCurrent ? TutorialResult.ExitedByUser : TutorialResult.CanceledByAccountChange; }
            finally { Dispose(); }
            return result;
        }

        void CheckAccount(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!host.IsAccountCurrent) throw new OperationCanceledException("Tutorial account changed.");
        }
        public void Stop() { if (!disposed) lifetime.Cancel(); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            lifetime.Cancel();
            try { if (prepared) host.Restore(request, host.IsAccountCurrent ? result : TutorialResult.CanceledByAccountChange); }
            finally { store.Dispose(); lifetime.Dispose(); owner.busy = false; }
        }
    }
}
