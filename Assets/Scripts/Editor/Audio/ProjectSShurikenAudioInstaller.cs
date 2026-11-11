using System;
using System.Collections.Generic;
using System.IO;
using ProjectS.Audio;
using UnityEditor;
using UnityEngine;

/// <summary>Adds missing Shuriken cues without replacing user-edited clips or policies.</summary>
public static class ProjectSShurikenAudioInstaller
{
    const string Root = "Assets/Sounds/Generated/Shuriken/";

    public static void InstallInBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated batch project.");
        Install();
    }

    [MenuItem("Tools/ProjectS/Audio/Create Missing Shuriken SFX")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Install outside Play Mode.");
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ProjectSAudioInstaller.ConfigPath);
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>(ProjectSAudioInstaller.CombatPath);
        if (config == null || bank == null) throw new InvalidOperationException("Install the common audio foundation first.");
        var cues = new List<SoundCueDefinition>(bank.cues);
        Add(SoundId.ShurikenCast, "Shuriken / volley", "Cast", SoundFamily.Cast, .32f, .12f, 2, 160, .98f, 1.02f);
        Add(SoundId.ShurikenHit, "Shuriken / applied hit", "Hit", SoundFamily.Impact, .24f, .10f, 3, 176, .97f, 1.03f);
        if (cues.Count != bank.cues.Length)
        {
            Undo.RecordObject(bank, "Add missing Shuriken SFX");
            bank.cues = cues.ToArray();
            bank.notes = "Short Agent Audio Shuriken cast/hit variants. Technical QA completed; listening/mix review remains separate. Only selected combat clips are referenced.";
            EditorUtility.SetDirty(bank);
            AssetDatabase.SaveAssetIfDirty(bank);
        }
        var banks = new List<SoundBankSO>(config.banks);
        if (!banks.Contains(bank))
        {
            Undo.RecordObject(config, "Register combat sound bank");
            banks.Add(bank); config.banks = banks.ToArray();
            EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config);
        }
        ProjectSAudioValidation.ValidateOrThrow();

        void Add(SoundId id, string label, string role, SoundFamily family, float gain, float cooldown,
            int concurrent, int priority, float pitchMin, float pitchMax)
        {
            foreach (var existingBank in config.banks)
                foreach (var cue in existingBank.cues) if (cue.id == id) return;
            foreach (var cue in cues) if (cue.id == id) return;
            var clips = new AudioClip[2];
            for (int i = 0; i < clips.Length; i++)
            {
                string path = Root + "Shuriken_" + role + "_" + (i + 1).ToString("00") + ".wav";
                clips[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clips[i] == null) throw new FileNotFoundException(path);
                ProjectSAudioInstaller.ApplyShortSfxPreset(clips[i]);
            }
            cues.Add(new SoundCueDefinition
            {
                id = id, displayName = label, clips = clips, group = SoundGroup.Combat, family = family,
                allowedContexts = AudioContext.Playing, gain = gain, cooldownSeconds = cooldown,
                maxConcurrent = concurrent, priority = priority, pitchMin = pitchMin, pitchMax = pitchMax,
                notes = role == "Cast" ? "One request per successfully spawned volley; no projectile flight loop."
                    : "Positive committed damage only; frame-coalesced, including lethal hits and score bosses."
            });
        }
    }
}
