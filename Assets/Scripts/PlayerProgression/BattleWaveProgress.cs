using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Tracks actual kills per spawn wave, including split descendants.</summary>
public static class BattleWaveProgress
{
    static readonly Dictionary<Monster_Health, int> living = new();
    static readonly Dictionary<int, int> counts = new();
    static readonly HashSet<int> spawnedWaves = new();
    // Keep event ordering and wave bookkeeping unchanged when reusing a living instance.
    static readonly Action<Monster_Health> deathHandler = OnDied;
    static StageSpawnProfile profile;
    static int currentWave;
    static int inheritedWave;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Reset(null);

    public static void Reset(StageSpawnProfile nextProfile)
    {
        foreach (Monster_Health monster in living.Keys)
            if (monster != null) monster.Died -= deathHandler;
        living.Clear();
        counts.Clear();
        spawnedWaves.Clear();
        currentWave = inheritedWave = 0;
        profile = nextProfile;
    }

    public static void BeginWave(int wave) => currentWave = Math.Max(1, wave);
    public static void CompleteSpawningWave(int wave) => spawnedWaves.Add(wave);

    /// <summary>Explicit stage-skip shortcut; ordinary combat still requires actual wave kills.</summary>
    public static void CompleteAllWavesForImmediateClear(StageSpawnProfile stageProfile)
    {
        // Detach living monsters before despawning so late death/split events
        // cannot alter the completed-wave report sent by the normal result flow.
        Reset(stageProfile);
        if (profile == null || profile.PlayMode != StagePlayMode.WaveSurvival) return;
        currentWave = profile.TargetWaveCount;
        for (int wave = 1; wave <= profile.TargetWaveCount; wave++)
            spawnedWaves.Add(wave);
    }

    public static void RecordSpawn(GameObject instance)
    {
        if (profile == null || profile.LocalOnlyResult || profile.PlayMode != StagePlayMode.WaveSurvival || instance == null)
            return;
        Monster_Health monster = instance.GetComponentInChildren<Monster_Health>();
        if (monster == null || monster.IsDead) return;
        if (living.TryGetValue(monster, out int previous)) Decrement(previous);
        monster.Died -= deathHandler;
        int wave = inheritedWave > 0 ? inheritedWave : Math.Max(1, currentWave);
        living[monster] = wave;
        counts.TryGetValue(wave, out int count);
        counts[wave] = count + 1;
        monster.Died += deathHandler;
    }

    public static int GetCompletedWaves(float combatSeconds)
    {
        if (profile == null || profile.PlayMode != StagePlayMode.WaveSurvival) return 0;
        int closed = Mathf.Clamp(Mathf.FloorToInt(combatSeconds / Mathf.Max(0.1f, profile.WaveDurationSeconds)),
            0, profile.TargetWaveCount);
        int completed = 0;
        for (int wave = 1; wave <= closed; wave++)
            if (spawnedWaves.Contains(wave) && (!counts.TryGetValue(wave, out int count) || count == 0)) completed++;
        return completed;
    }

    public static IDisposable InheritWave(Monster_Health parent)
    {
        int previous = inheritedWave;
        inheritedWave = parent != null && living.TryGetValue(parent, out int wave) ? wave : currentWave;
        return new WaveScope(previous);
    }

    static void OnDied(Monster_Health monster)
    {
        monster.Died -= deathHandler;
        if (!living.TryGetValue(monster, out int wave)) return;
        living.Remove(monster);
        Decrement(wave);
    }

    static void Decrement(int wave)
    {
        if (counts.TryGetValue(wave, out int count)) counts[wave] = Math.Max(0, count - 1);
    }

    sealed class WaveScope : IDisposable
    {
        readonly int previous;
        public WaveScope(int value) => previous = value;
        public void Dispose() => inheritedWave = previous;
    }
}
