using System;
using System.Collections.Generic;
using ProjectS.Audio;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scene-bound game owners are resolved at scene boundaries, never per sound request.</summary>
[DisallowMultipleComponent, DefaultExecutionOrder(-21000)]
public sealed class AudioStateBridge : MonoBehaviour
{
    GameAudioService audioService;
    GameStateManager gameState;
    UserProfileManager profile;
    readonly List<GameObject> roots = new(32);
    string uid;
    bool entryVisible, hadGameState, hadProfile, rebindPending;
    bool sceneBound;
    bool backendBlocked;
    bool titleScene;
    bool battleStartAnnounced;
    ResultManager resultPresentationOwner;
    int boundSceneHandle;
    Scene pendingScene;
    AudioBankLease[] contextBanks;

    void OnEnable()
    {
        audioService = GetComponent<GameAudioService>();
        backendBlocked = !BackendSession.CanEnterGameplay;
        contextBanks = new AudioBankLease[audioService != null ? audioService.BankCount : 0];
        SceneManager.sceneLoaded += SceneLoaded;
        SceneManager.sceneUnloaded += SceneUnloaded;
        RewardedAdPipeline.Changed += AdChanged;
        BackendSession.StateChanged += BackendChanged;
        BackendStartupLoadingView.AudioPresentationChanged += StartupPresentationChanged;
        AdChanged();
    }
    void Start() { if (!sceneBound) BindScene(SceneManager.GetActiveScene()); }
    void OnDisable()
    {
        SceneManager.sceneLoaded -= SceneLoaded;
        SceneManager.sceneUnloaded -= SceneUnloaded;
        RewardedAdPipeline.Changed -= AdChanged;
        BackendSession.StateChanged -= BackendChanged;
        BackendStartupLoadingView.AudioPresentationChanged -= StartupPresentationChanged;
        Unbind();
        ReleaseBanks();
        StageMusicRouting.Release(audioService);
    }
    void Unbind()
    {
        if (gameState != null) gameState.StateChanged -= StateChanged;
        if (profile != null) profile.ProfileChanged -= ProfileChanged;
        gameState = null; profile = null; uid = null; hadGameState = hadProfile = false;
    }
    void SceneLoaded(Scene scene, LoadSceneMode mode)
    { if (mode == LoadSceneMode.Single || gameState == null || scene == SceneManager.GetActiveScene()) BindScene(scene); }
    void SceneUnloaded(Scene scene)
    {
        if (scene.handle == boundSceneHandle)
        { Unbind(); ReleaseBanks(); sceneBound = false; audioService?.ResetSession(); audioService?.SetContext(AudioContext.None); }
    }
    public void BindScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded || audioService == null) return;
        sceneBound = true;
        boundSceneHandle = scene.handle;
        titleScene = scene.name == "BackendStartup";
        rebindPending = false;
        Unbind();
        ReleaseBanks();
        audioService.ResetSession();
        battleStartAnnounced = false;
        resultPresentationOwner = null;
        roots.Clear(); scene.GetRootGameObjects(roots);
        foreach (var root in roots)
        {
            if (gameState == null) gameState = root.GetComponentInChildren<GameStateManager>(true);
            if (profile == null) profile = root.GetComponentInChildren<UserProfileManager>(true);
        }
        roots.Clear();
        hadGameState = gameState != null;
        hadProfile = profile != null;
        if (gameState != null) gameState.StateChanged += StateChanged;
        if (profile != null) { uid = profile.CurrentProfile?.uid; profile.ProfileChanged += ProfileChanged; }
        entryVisible = StageEntryLoading.IsVisible;
        RefreshContext();
    }
    void Update()
    {
        if (rebindPending) BindScene(pendingScene);
        TornadoWindAudio.Refresh(audioService);
        if (titleScene || gameState != null || audioService != null && audioService.Context != AudioContext.Lobby)
            StageMusicRouting.Refresh(audioService);
        else StageMusicRouting.Release(audioService); // Authentication/bootstrap is not the Main lobby.
        // These are cached/static O(1) reads, including the Ready + tips transition.
        bool visible = StageEntryLoading.IsVisible;
        if (entryVisible != visible) { entryVisible = visible; RefreshContext(); }
        if (hadGameState && gameState == null || hadProfile && profile == null)
        { hadGameState = hadProfile = false; BindScene(SceneManager.GetActiveScene()); }
    }
    public static void NotifyOwnerAvailable(Scene scene)
    {
        if (!Application.isPlaying) return;
        var service = GameAudioService.Instance;
        var bridge = service != null ? service.GetComponent<AudioStateBridge>() : null;
        if (bridge == null || !scene.IsValid() || !scene.isLoaded) return;
        if (bridge.sceneBound && scene.handle != bridge.boundSceneHandle && scene != SceneManager.GetActiveScene()) return;
        if (bridge.hadGameState && bridge.gameState == null || bridge.hadProfile && bridge.profile == null)
        { service.ResetSession(); service.SetContext(AudioContext.None); }
        bridge.pendingScene = scene; bridge.rebindPending = true;
    }
    public static void NotifyResultPresentation(ResultManager presenter)
    {
        var service = GameAudioService.Instance;
        var bridge = service != null ? service.GetComponent<AudioStateBridge>() : null;
        if (presenter == null || bridge == null || !bridge.sceneBound) return;
        bridge.resultPresentationOwner = presenter;
        bridge.RefreshContext();
    }
    public static void NotifyResultClosed(ResultManager presenter)
    {
        var service = GameAudioService.Instance;
        var bridge = service != null ? service.GetComponent<AudioStateBridge>() : null;
        if (bridge == null || bridge.resultPresentationOwner != presenter) return;
        bridge.resultPresentationOwner = null;
        bridge.RefreshContext();
    }
    void StateChanged(GameState state)
    {
        if (state == GameState.Ready || state == GameState.Playing) resultPresentationOwner = null;
        RefreshContext();
    }
    void StartupPresentationChanged() { if (sceneBound) RefreshContext(); }
    void RefreshContext()
    {
        if (audioService == null || !audioService.IsInitialized) return;
        var startup = BackendStartupLoadingView.Current;
        bool startupVisible = startup != null && startup.IsVisible;
        AudioContext next = startupVisible ? startup.IsTitleAudioReady ? AudioContext.Title : AudioContext.None
            : titleScene && gameState == null ? AudioContext.None : backendBlocked ? AudioContext.None : resultPresentationOwner != null ? AudioContext.Result : entryVisible ? AudioContext.Entry : gameState == null ? AudioContext.Lobby
            : gameState.CurrentState == GameState.Playing ? AudioContext.Playing
            : gameState.CurrentState == GameState.Paused ? AudioContext.Paused
            : gameState.CurrentState == GameState.Clear || gameState.CurrentState == GameState.GameOver ? AudioContext.Result : AudioContext.Lobby;
        if (next == AudioContext.Entry && audioService.Context != AudioContext.Entry) audioService.ResetSession();
        audioService.SetContext(next);
        if (next == AudioContext.Lobby || next == AudioContext.Entry || next == AudioContext.None) battleStartAnnounced = false;
        if (contextBanks.Length != audioService.BankCount) { ReleaseBanks(); contextBanks = new AudioBankLease[audioService.BankCount]; }
        for (int i = 0; i < contextBanks.Length; i++)
        {
            var bank = audioService.GetBank(i);
            bool needed = !bank.loadOnStartup && (bank.activeContexts & next) != 0;
            if (needed && contextBanks[i] == null) contextBanks[i] = audioService.AcquireBank(bank);
            else if (!needed && contextBanks[i] != null) { contextBanks[i].Dispose(); contextBanks[i] = null; }
        }
        if (next == AudioContext.Playing && !battleStartAnnounced)
        {
            battleStartAnnounced = true;
            audioService.QueueUiFeedback(SoundId.BattleStart, UiAudioFeedback.NewToken());
        }
    }
    void ProfileChanged(UserProfileData data)
    {
        if (string.Equals(uid, data?.uid, StringComparison.Ordinal)) return;
        uid = data?.uid; audioService?.ResetSession(); ReleaseBanks(); RefreshContext();
    }
    void BackendChanged(BackendSessionState state)
    {
        backendBlocked = state != BackendSessionState.Ready && state != BackendSessionState.Bypassed;
        if (state != BackendSessionState.Ready && state != BackendSessionState.Bypassed)
        { audioService?.ResetSession(); ReleaseBanks(); audioService?.SetContext(AudioContext.None); }
        RefreshContext();
    }
    void AdChanged() => audioService?.SetExternalSuspended(RewardedAdPipeline.IsShowing);
    void ReleaseBanks()
    {
        if (contextBanks == null) return;
        for (int i = 0; i < contextBanks.Length; i++) { contextBanks[i]?.Dispose(); contextBanks[i] = null; }
    }
}
