using ProjectS.Audio;
using UnityEngine;

/// <summary>Profile-driven music. Only boundary operations scan registered banks.</summary>
public static class StageMusicRouting
{
    static GameAudioService owner;
    static SoundId selected, active, pending, lookupTarget;
    static AudioBankLease activeLease, pendingLease, retiringLease;
    static SoundBankSO activeBank, pendingBank;
    static bool recoveryPending;
    static AudioHandle handle, retiringHandle;
    static uint session;
    static bool lookupAttempted;
    static Behaviour menuOwner;
    static SoundId menuMusic;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        owner = null; selected = active = pending = lookupTarget = SoundId.None;
        activeLease = pendingLease = retiringLease = null;
        handle = retiringHandle = default; session = 0; lookupAttempted = false;
        activeBank = pendingBank = null; recoveryPending = false;
        menuOwner = null; menuMusic = SoundId.None;
    }

    public static void Select(StageSpawnProfile profile) => SelectMusic(profile != null ? profile.BackgroundMusic : SoundId.None);
    public static void SelectMusic(SoundId id)
    {
        if (selected == id) return;
        selected = id; pendingLease?.Dispose(); pendingLease = null;
        pending = SoundId.None; lookupAttempted = false;
    }

    public static void SetMenuMusic(Behaviour requester, SoundId id)
    {
        if (requester == null) return;
        menuOwner = requester; menuMusic = id;
    }

    public static void ClearMenuMusic(Behaviour requester)
    {
        if (menuOwner != requester) return;
        menuOwner = null; menuMusic = SoundId.None;
    }

    public static void Release(GameAudioService service)
    {
        if (owner != service) return;
        if (owner != null) { owner.Stop(handle); owner.Stop(retiringHandle); }
        activeLease?.Dispose(); pendingLease?.Dispose(); retiringLease?.Dispose();
        activeLease = pendingLease = retiringLease = null;
        active = pending = lookupTarget = SoundId.None; handle = retiringHandle = default;
        lookupAttempted = false; activeBank = pendingBank = null; recoveryPending = false;
    }

    public static void Refresh(GameAudioService service)
    {
        if (service == null || !service.IsInitialized || GameAudioService.Instance != service) return;
        if (owner != service)
        {
            Release(owner);
            owner = service; session = service.SessionVersion; lookupAttempted = false;
        }
        if (session != service.SessionVersion)
        {
            Release(service); session = service.SessionVersion;
        }
        if (service.IsLobbyMusicPaused) return;
        var context = service.Context;
        if (context == AudioContext.None || context == AudioContext.Result)
        {
            Release(service);
            if (context == AudioContext.None)
            {
                selected = SoundId.None;
                menuOwner = null; menuMusic = SoundId.None;
            }
            return;
        }
        if (retiringLease != null && !service.IsAlive(retiringHandle))
        { retiringLease.Dispose(); retiringLease = null; }
        if (menuOwner == null || !menuOwner.isActiveAndEnabled)
        { menuOwner = null; menuMusic = SoundId.None; }
        SoundId desired = context == AudioContext.Title ? SoundId.TitleMusic
            : context == AudioContext.Lobby ? menuMusic != SoundId.None ? menuMusic : SoundId.LobbyMusic : selected;
        if (desired == SoundId.None) { Release(service); return; }
        if (desired == active)
        {
            // Closing a menu before its song is ready must release the canceled preload.
            if (pendingLease != null)
            {
                pendingLease.Dispose(); pendingLease = null; pendingBank = null;
                pending = SoundId.None; lookupTarget = desired; lookupAttempted = false;
            }
            if (service.Settings.MusicGain <= 0 || service.IsSuspended) { recoveryPending = false; return; }
            if (service.IsAlive(handle)) { recoveryPending = false; return; }
            // Settings/device recovery may already have restarted the same song with a new handle.
            if (activeLease != null && activeLease.IsReady && service.TryPlay(desired, out var resumed))
            { handle = resumed; recoveryPending = false; return; }
            // Streaming data can become unavailable when stopped. Reprepare once per recovery.
            if (!recoveryPending && activeBank != null)
            { activeLease?.Dispose(); activeLease = service.AcquireBank(activeBank); recoveryPending = true; }
            return;
        }
        if (lookupTarget != desired)
        {
            pendingLease?.Dispose(); pendingLease = null; pending = SoundId.None;
            lookupAttempted = false; lookupTarget = desired;
        }
        if (!lookupAttempted)
        {
            lookupAttempted = true;
            // A rapid third selection releases the oldest fading bank first.
            retiringLease?.Dispose(); retiringLease = null;
            for (int i = 0; i < service.BankCount; i++)
            {
                var bank = service.GetBank(i);
                foreach (var cue in bank.cues)
                    if (cue.id == desired && cue.group == SoundGroup.Music)
                    { pendingLease = service.AcquireBank(bank); pending = desired; pendingBank = bank; break; }
                if (pendingLease != null) break;
            }
        }
        if ((context != AudioContext.Playing && context != AudioContext.Lobby && context != AudioContext.Title) || service.IsSuspended || service.Settings.MusicGain <= 0
            || pendingLease == null || !pendingLease.IsReady) return;
        if (!service.TryPlay(pending, out var next)) return;
        retiringLease = activeLease; retiringHandle = handle;
        activeLease = pendingLease; pendingLease = null; activeBank = pendingBank; pendingBank = null; recoveryPending = false;
        active = pending; pending = SoundId.None; handle = next;
    }
}
