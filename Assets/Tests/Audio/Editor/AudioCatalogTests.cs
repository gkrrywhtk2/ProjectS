using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class AudioCatalogTests
{
    readonly List<Object> owned = new();
    T Own<T>(T value) where T : Object { owned.Add(value); return value; }
    [TearDown] public void Cleanup() { foreach (var value in owned) if (value != null) Object.DestroyImmediate(value); owned.Clear(); }
    AudioRuntimeConfigSO Config(params SoundCueDefinition[] cues)
    {
        var bank = Own(ScriptableObject.CreateInstance<SoundBankSO>()); bank.cues = cues;
        var config = Own(ScriptableObject.CreateInstance<AudioRuntimeConfigSO>()); config.banks = new[] { bank }; return config;
    }
    static List<string> Inspect(AudioRuntimeConfigSO config)
    {
        var type = Type.GetType("ProjectSAudioValidation, Assembly-CSharp-Editor", true);
        return (List<string>)type.GetMethod("Inspect").Invoke(null, new object[] { config, false });
    }
    [Test] public void SettingsClampInvalidInputWithoutWritingPreferences()
    {
        var settings = new AudioSettingsModel(false); int changed = 0; settings.Changed += () => changed++;
        settings.SetSfxVolume(float.NaN); settings.SetMusicVolume(2); settings.SetMusicVolume(-1);
        settings.SetSfxEnabled(false); settings.Save();
        Assert.That(settings.SfxVolume, Is.Zero); Assert.That(settings.MusicVolume, Is.Zero);
        Assert.That(settings.SfxGain, Is.Zero); Assert.That(changed, Is.EqualTo(3));
    }
    [Test] public void DisabledAndIntentionalSilenceDoNotRequirePlaceholderClips()
    {
        var config = Config(new SoundCueDefinition { id = SoundId.UiConfirm, intentionallySilent = true },
            new SoundCueDefinition { id = SoundId.UiBack, enabled = false });
        Assert.That(Inspect(config).Exists(x => x.Contains("no clips")), Is.False);
    }
    [Test] public void MissingClipsAndDuplicateIdsAreRejected()
    {
        var config = Config(new SoundCueDefinition { id = SoundId.UiConfirm }, new SoundCueDefinition { id = SoundId.UiConfirm });
        var errors = Inspect(config);
        Assert.That(errors.Exists(x => x.Contains("duplicate ID")), Is.True);
        Assert.That(errors.Exists(x => x.Contains("no clips")), Is.True);
    }
    [Test] public void InvalidRangesAndUnsupportedEnumValuesAreRejected()
    {
        var config = Config(new SoundCueDefinition { id = (SoundId)127, intentionallySilent = true,
            pitchMin = 2, pitchMax = 1, gain = float.NaN, maxConcurrent = 20, allowedContexts = AudioContext.None });
        var errors = Inspect(config);
        Assert.That(errors.Exists(x => x.Contains("invalid or duplicate ID")), Is.True);
        Assert.That(errors.Exists(x => x.Contains("pitch")), Is.True);
        Assert.That(errors.Exists(x => x.Contains("concurrency")), Is.True);
        Assert.That(errors.Exists(x => x.Contains("contexts")), Is.True);
    }
    [Test] public void MusicRequiresLoopAndValidRegisteredBank()
    {
        var config = Config(new SoundCueDefinition { id = SoundId.LobbyMusic, group = SoundGroup.Music, intentionallySilent = true });
        Assert.That(Inspect(config).Exists(x => x.Contains("music must loop")), Is.True);
        config.banks = new[] { config.banks[0], config.banks[0] };
        Assert.That(Inspect(config).Exists(x => x.Contains("repeated sound bank")), Is.True);
    }
    [Test] public void InstalledRootAndCatalogAreValidAndInstallerPreservesCustomizations()
    {
        var installer = Type.GetType("ProjectSAudioInstaller, Assembly-CSharp-Editor", true);
        var validate = Type.GetType("ProjectSAudioValidation, Assembly-CSharp-Editor", true);
        validate.GetMethod("ValidateOrThrow").Invoke(null, null);
        string[] paths = { "Assets/Audio/Catalogs/Common.asset", "Assets/Audio/Catalogs/Combat.asset", "Assets/Audio/Catalogs/AudioRuntimeConfig.asset",
            "Assets/Audio/Mixers/ProjectS.mixer", "Assets/Resources/Audio/GameAudioRoot.prefab" };
        var before = Array.ConvertAll(paths, File.ReadAllBytes);
        installer.GetMethod("Install").Invoke(null, null);
        for (int i = 0; i < paths.Length; i++) CollectionAssert.AreEqual(before[i], File.ReadAllBytes(paths[i]), paths[i]);
    }
    [Test] public void RuntimeCatalogReferencesOnlySelectedLibraryClips()
    {
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>("Assets/Audio/Catalogs/AudioRuntimeConfig.asset");
        Assert.That(config, Is.Not.Null);
        var clips = new HashSet<AudioClip>();
        foreach (var bank in config.banks) foreach (var cue in bank.cues) foreach (var clip in cue.clips) clips.Add(clip);
        int libraryCount = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Sounds" }).Length;
        Assert.That(clips.Count, Is.InRange(1, libraryCount - 1), "Only selected clips belong in runtime data.");
        long floatPcmBytes = 0;
        var resident = new HashSet<AudioClip>();
        foreach (var bank in config.banks) foreach (var cue in bank.cues) foreach (var clip in cue.clips)
        {
            if (cue.group == SoundGroup.Music)
                Assert.That(((AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip))).defaultSampleSettings.loadType,
                    Is.EqualTo(AudioClipLoadType.Streaming));
            else if (resident.Add(clip)) floatPcmBytes += (long)clip.samples * clip.channels * sizeof(float);
        }
        Assert.That(floatPcmBytes, Is.LessThanOrEqualTo(12L * 1024 * 1024), "Selected sample data must fit the 12 MiB planning budget.");
    }
}
