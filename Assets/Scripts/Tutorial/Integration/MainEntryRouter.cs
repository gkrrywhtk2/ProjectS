using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-20000)]
public sealed class MainEntryRouter : MonoBehaviour
{
    [SerializeField] MainTutorialHost host;
    [SerializeField] GameRuntimeResetter resetter;
    [SerializeField] GameObject[] lobbyPresentationRoots;
    [SerializeField] string titleScene = "BackendStartup";
    public static MainEntryRouter Current { get; private set; }
    readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    ITutorialSession session;
    bool prepared, revealed, holdEntry;
    public bool EntryHeld => holdEntry;
    public bool HasPreparedFirstRun => prepared && session != null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { Current = null; }
    void Awake()
    {
        Current = this;
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        holdEntry = BackendStartupLoadingView.Current != null
            || state != null && state.tutorialEligibleVersion > 0 && !state.profile.tutorialComplete;
        CombatSessionContext.EntryPending = holdEntry;
        if (holdEntry) SetLobby(false);
        host.ExitRequested += Stop;
    }
    public async Task PrepareEntryAsync(CancellationToken token)
    {
        if (prepared) return;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        var state = BackendSession.HandshakeResult?.Bootstrap?.state;
        // Only persisted server eligibility starts mandatory onboarding; bootstrap.created is not used.
        if (state != null && state.tutorialEligibleVersion > 0 && !state.profile.tutorialComplete)
        {
            if (BackendSession.HandshakeResult.Bootstrap.capabilities?.tutorialVersion != TutorialCatalog.Version)
                throw new InvalidOperationException("The server tutorial version is unavailable.");
            session = await new FirstRunAdapter(host).PrepareAsync(linked.Token);
        }
        else
        {
            holdEntry = false; CombatSessionContext.EntryPending = false;
            resetter.EnterLobbyMode();
        }
        prepared = true;
    }
    public void RevealPreparedEntry()
    {
        if (!prepared || revealed) return;
        revealed = true;
        holdEntry = false;
        CombatSessionContext.EntryPending = false;
        if (session != null) _ = RunFirstAsync();
    }
    async Task RunFirstAsync()
    {
        try
        {
            TutorialResult result = await session.RunAsync(lifetime.Token);
            if (this == null || lifetime.IsCancellationRequested) return;
            if (result == TutorialResult.ExitedByUser || result == TutorialResult.Failed)
                SceneManager.LoadScene(titleScene);
        }
        catch (Exception error)
        {
            Debug.LogException(error, this);
            if (this != null && !lifetime.IsCancellationRequested) SceneManager.LoadScene(titleScene);
        }
        finally { session?.Dispose(); session = null; }
    }
    void SetLobby(bool active)
    { if (lobbyPresentationRoots != null) foreach (var root in lobbyPresentationRoots) if (root != null) root.SetActive(active); }
    void Stop() { session?.Stop(); }
    void OnDestroy()
    {
        lifetime.Cancel(); session?.Stop(); session?.Dispose(); lifetime.Dispose();
        if (host != null) host.ExitRequested -= Stop;
        if (Current == this) { Current = null; CombatSessionContext.EntryPending = false; }
    }
}

public sealed class FirstRunAdapter
{
    readonly MainTutorialHost host;
    public FirstRunAdapter(MainTutorialHost host) { this.host = host; }
    public Task<ITutorialSession> PrepareAsync(CancellationToken token) =>
        host.Module.PrepareAsync(new TutorialLaunchRequest(TutorialMode.FirstRun), host,
            ServerTutorialProgressStore.Create(), token);
}
