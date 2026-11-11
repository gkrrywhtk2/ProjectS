using System;
using System.Collections.Generic;
using System.IO;
using ProjectS.Audio;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit installation of short UI-derived gameplay signals; preserves existing sound replacements.</summary>
public static class ProjectSGameplaySignalInstaller
{
    public const string BankPath = "Assets/Audio/Catalogs/GameplaySignals.asset";
    const string Root = "Assets/Sounds/CompleteUISFX/";

    public static void InstallInBatch()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use an isolated batch project.");
        Install();
    }

    [MenuItem("Tools/ProjectS/Audio/Create Missing Gameplay Signals")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Install outside Play Mode.");
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ProjectSAudioInstaller.ConfigPath);
        if (config == null) throw new InvalidOperationException("Install the common audio foundation first.");
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>(BankPath);
        if (bank == null)
        {
            bank = ScriptableObject.CreateInstance<SoundBankSO>(); bank.loadOnStartup = true;
            bank.notes = "UI-derived signals. Selection uses asset labels and measured duration/loudness/spectrum; listening review pending. Skill and physical hit/destruction SFX deferred by user.";
            AssetDatabase.CreateAsset(bank, BankPath);
        }
        var cues = new List<SoundCueDefinition>(bank.cues);
        Add(SoundId.StageClear, "Stage clear", "positive_feedback_and_success/mission_success_04.wav", .38f, .2f, 16, AudioContext.Result);
        Add(SoundId.StageDefeat, "Stage defeat / give up", "negative_feedback_and_warnings/action_failed_01.wav", .48f, .2f, 16, AudioContext.Result);
        Add(SoundId.BoxDanger, "Box HP below 25%", "negative_feedback_and_warnings/warning_pop_up_03.wav", .35f, 8, 24, AudioContext.Playing);
        Add(SoundId.BossWarning, "Boss / elite arrival", "negative_feedback_and_warnings/warning_pop_up_01.wav", .4f, 3, 32, AudioContext.Playing);
        Add(SoundId.BossAttackWarning, "Boss attack windup", "negative_feedback_and_warnings/warning_pop_up_02.wav", .4f, 4, 40, AudioContext.Playing);
        Add(SoundId.BattleStart, "Battle begins", "positive_feedback_and_success/objective_reached_02.wav", .45f, .3f, 48, AudioContext.Playing);
        bank.cues = cues.ToArray();
        EditorUtility.SetDirty(bank); AssetDatabase.SaveAssetIfDirty(bank);
        var banks = new List<SoundBankSO>(config.banks);
        if (!banks.Contains(bank)) { banks.Add(bank); config.banks = banks.ToArray(); EditorUtility.SetDirty(config); AssetDatabase.SaveAssetIfDirty(config); }
        ProjectSAudioValidation.ValidateOrThrow();

        void Add(SoundId id, string label, string relative, float gain, float cooldown, int priority, AudioContext contexts)
        {
            foreach (var existingBank in config.banks)
                foreach (var cue in existingBank.cues) if (cue.id == id) return;
            foreach (var cue in cues) if (cue.id == id) return;
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + relative);
            if (clip == null) throw new FileNotFoundException(relative);
            ProjectSAudioInstaller.ApplyShortSfxPreset(clip);
            cues.Add(new SoundCueDefinition { id = id, displayName = label, clips = new[] { clip }, gain = gain,
                cooldownSeconds = cooldown, maxConcurrent = 1, priority = priority, allowedContexts = contexts,
                group = id == SoundId.BattleStart ? SoundGroup.UI : SoundGroup.Important,
                notes = "Semantic asset label and offline waveform measurements; no listening quality claim. Replace via the audio manager." });
        }
    }
}
