using System;
using System.Collections.Generic;
using System.IO;
using ProjectS.Audio;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ProjectSAudioValidation
{
    public static List<string> Inspect(AudioRuntimeConfigSO config, bool checkImporters = true)
    {
        var errors = new List<string>();
        if (config == null) { errors.Add("Runtime configuration is missing."); return errors; }
        if (config.mixer == null) errors.Add("Audio mixer is missing.");
        for (int group = 0; group < 4; group++)
            if (config.Output((SoundGroup)group) == null || config.Output((SoundGroup)group).audioMixer != config.mixer)
                errors.Add("Mixer output is missing or belongs to another mixer: " + (SoundGroup)group);
        if (!Finite(config.combatStartsPerSecond) || config.combatStartsPerSecond < 1 || config.combatBurst < 1 || config.combatBurst > 3
            || !Finite(config.musicCrossfadeSeconds) || config.musicCrossfadeSeconds <= 0) errors.Add("Invalid runtime rate or fade configuration.");
        var ids = new HashSet<SoundId>(); var bankSet = new HashSet<SoundBankSO>();
        if (config.banks == null || config.banks.Length == 0) { errors.Add("No sound banks are registered."); return errors; }
        foreach (var bank in config.banks)
        {
            if (bank == null || !bankSet.Add(bank)) { errors.Add("Missing or repeated sound bank."); continue; }
            if (bank.cues == null) { errors.Add(bank.name + ": cue array is missing."); continue; }
            foreach (var cue in bank.cues)
            {
                if (cue == null) { errors.Add(bank.name + ": null cue."); continue; }
                string label = bank.name + "/" + cue.id;
                if (!AudioLimits.Valid(cue.id) || !Enum.IsDefined(typeof(SoundId), cue.id) || !ids.Add(cue.id)) errors.Add(label + ": invalid or duplicate ID.");
                if (!Enum.IsDefined(typeof(SoundGroup), cue.group) || !Enum.IsDefined(typeof(SoundFamily), cue.family)) errors.Add(label + ": invalid routing.");
                if (cue.allowedContexts == AudioContext.None || (cue.allowedContexts & ~AudioContext.All) != 0) errors.Add(label + ": invalid allowed contexts.");
                if (!Finite(cue.gain) || cue.gain < 0 || cue.gain > 1 || !Finite(cue.pitchMin) || !Finite(cue.pitchMax)
                    || cue.pitchMin < .25f || cue.pitchMax > 2 || cue.pitchMin > cue.pitchMax || !Finite(cue.cooldownSeconds) || cue.cooldownSeconds < 0)
                    errors.Add(label + ": invalid gain, pitch or cooldown.");
                if (cue.maxConcurrent < 1 || cue.maxConcurrent > AudioLimits.Count(cue.group) || cue.priority < 0 || cue.priority > 256)
                    errors.Add(label + ": invalid concurrency or priority.");
                if (cue.group == SoundGroup.Music && !cue.loop) errors.Add(label + ": music must loop.");
                if (!cue.enabled || cue.intentionallySilent) continue;
                if (cue.clips == null || cue.clips.Length == 0) { errors.Add(label + ": no clips (use Intentionally Silent for deliberate silence)."); continue; }
                var uniqueClips = new HashSet<AudioClip>();
                foreach (var clip in cue.clips)
                {
                    if (clip == null) { errors.Add(label + ": missing clip."); continue; }
                    if (!uniqueClips.Add(clip)) errors.Add(label + ": repeated variant.");
                    if (!checkImporters) continue;
                    var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip)) as AudioImporter;
                    if (importer == null) continue;
                    if (!importer.loadInBackground && !importer.defaultSampleSettings.preloadAudioData)
                        errors.Add(label + "/" + clip.name + ": enable Load In Background or Preload Audio Data before shipping.");
                    if (cue.group != SoundGroup.Music && clip.length < 1 && importer.defaultSampleSettings.loadType == AudioClipLoadType.Streaming)
                        errors.Add(label + "/" + clip.name + ": short SFX should not use Streaming.");
                }
            }
        }
        return errors;
    }
    static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    [MenuItem("Tools/ProjectS/Audio/Validate Catalog and Root")]
    public static void ValidateOrThrow()
    {
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>(ProjectSAudioInstaller.ConfigPath);
        var errors = Inspect(config);
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSAudioInstaller.RootPath);
        if (root == null) errors.Add("Audio root prefab is missing.");
        else
        {
            var service = root.GetComponent<GameAudioService>();
            if (service == null || root.GetComponent<AudioStateBridge>() == null || root.GetComponent<UiAudioFeedbackFlush>() == null)
                errors.Add("Root service, game state bridge or UI feedback flush is missing.");
            if (!File.ReadAllText(ProjectSAudioInstaller.RootPath).Contains(AssetDatabase.AssetPathToGUID("Assets/Scripts/Audio/Runtime/UiAudioFeedbackFlush.cs")))
                errors.Add("UI feedback flush must be saved in the root prefab.");
            if (root.GetComponentsInChildren<AudioSource>(true).Length != AudioLimits.VoiceCount) errors.Add("The audio root must have exactly 16 authored sources.");
            if (root.GetComponentsInChildren<AudioListener>(true).Length != 0) errors.Add("The audio root must use the scene's listener.");
            if (service != null)
            {
                var serialized = new SerializedObject(service);
                if (serialized.FindProperty("configuration").objectReferenceValue != config) errors.Add("Audio root points at a different runtime configuration.");
                var sources = serialized.FindProperty("sources"); var unique = new HashSet<UnityEngine.Object>();
                if (sources.arraySize != AudioLimits.VoiceCount) errors.Add("Invalid authored source array length.");
                for (int i = 0; i < sources.arraySize; i++)
                {
                    var source = sources.GetArrayElementAtIndex(i).objectReferenceValue as AudioSource;
                    if (source == null || !source.transform.IsChildOf(root.transform) || !unique.Add(source)) errors.Add("Missing, external or duplicate authored source at " + i);
                    else if (source.playOnAwake || source.spatialBlend != 0) errors.Add("Authored source must be 2D with Play On Awake disabled.");
                }
            }
        }
        Directory.CreateDirectory("Logs/Audio");
        File.WriteAllText("Logs/Audio/catalog-validation.txt", errors.Count == 0 ? "PASS\n" : string.Join("\n", errors) + "\n");
        if (errors.Count != 0) throw new InvalidOperationException(string.Join("\n", errors));
        Debug.Log("[ProjectS Audio] Catalog and 16-source root validated.");
    }
}

public sealed class ProjectSAudioBuildValidation : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;
    public void OnPreprocessBuild(BuildReport report)
    {
        try { ProjectSAudioValidation.ValidateOrThrow(); }
        catch (Exception error) { throw new BuildFailedException("ProjectS audio validation failed: " + error.Message); }
    }
}
