using System.Collections.Generic;
using ProjectS.Audio;
using UnityEngine;

/// <summary>One shared wind bed for all live tornadoes; no per-projectile audio sources.</summary>
public static class TornadoWindAudio
{
    static readonly List<Component> owners = new(16);
    static GameAudioService service;
    static AudioHandle handle;
    static float retryAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Reset() { owners.Clear(); service = null; handle = default; retryAt = 0; }

    public static void Register(Component owner)
    {
        if (owner != null && !owners.Contains(owner)) owners.Add(owner);
    }
    public static void Unregister(Component owner)
    {
        owners.Remove(owner);
        if (owners.Count == 0 && service != null) { service.Stop(handle); handle = default; }
    }
    public static void Refresh(GameAudioService current)
    {
        if (service != current)
        {
            if (service != null) service.Stop(handle);
            service = current; handle = default; retryAt = 0;
        }
        for (int i = owners.Count - 1; i >= 0; i--)
            if (owners[i] == null || !owners[i].gameObject.activeInHierarchy) owners.RemoveAt(i);
        if (service == null) return;
        if (owners.Count == 0 || service.Context != AudioContext.Playing && service.Context != AudioContext.Paused)
        { service.Stop(handle); handle = default; return; }
        if (service.IsAlive(handle) || service.Context != AudioContext.Playing || service.IsSuspended
            || service.Settings.SfxGain <= 0 || Time.unscaledTime < retryAt) return;
        retryAt = Time.unscaledTime + .25f;
        handle = service.StartLoop(SoundId.TornadoWind, service);
    }
}
