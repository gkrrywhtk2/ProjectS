using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

// Button entry point for the shared tutorial replay module.
public sealed class MenuReplayAdapter : MonoBehaviour
{
    [SerializeField] MainTutorialHost host;
    [SerializeField] BottomFlushMenuControl menu;
    [SerializeField] GameObject returnPanel;
    [SerializeField] ScrollRect returnScroll;
    readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    ITutorialSession session;
    bool launching;

    /// <summary>Assign to a UI Button's On Click to enter the tutorial from wave 1.</summary>
    public void EnterTutorial() => StartReplay();

    public async void StartReplay()
    {
        try { await StartReplayAsync(lifetime.Token); }
        catch (OperationCanceledException) { }
        catch (Exception error) { Debug.LogException(error, this); }
    }
    public async Task<TutorialResult> StartReplayAsync(CancellationToken token)
    {
        if (launching || host.Module.IsBusy || !host.CanBegin) return TutorialResult.Busy;
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        if (state != null && state.tutorialEligibleVersion > 0 && !state.profile.tutorialComplete)
            return TutorialResult.ResumeRequired;
        launching = true;
        var route = new TutorialReturnRoute(menu, returnPanel, returnScroll);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            await PlayLoading.WaitUntilHiddenAsync(linked.Token);
            session = await host.Module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.Replay, route),
                host, new VolatileTutorialProgressStore(), linked.Token);
            if (returnPanel != null) returnPanel.SetActive(false);
            host.ExitRequested += Stop;
            return await session.RunAsync(linked.Token);
        }
        catch (TutorialAdmissionException error) { return error.Result; }
        finally { host.ExitRequested -= Stop; session?.Dispose(); session = null; launching = false; }
    }
    void Stop() { session?.Stop(); }
    void OnDestroy() { lifetime.Cancel(); session?.Stop(); session?.Dispose(); lifetime.Dispose(); }
}
