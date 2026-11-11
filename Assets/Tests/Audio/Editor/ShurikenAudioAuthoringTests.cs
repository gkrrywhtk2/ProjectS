using System;
using System.Linq;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEditor;

public sealed class ShurikenAudioAuthoringTests
{
    const string CombatPath = "Assets/Audio/Catalogs/Combat.asset";
    static void EditorCall(string type, string method) =>
        Type.GetType(type + ", Assembly-CSharp-Editor", true).GetMethod(method).Invoke(null, null);

    [Test]
    public void ShippedShurikenCuesHaveShortMonoVariantsAndBoundedCombatPolicies()
    {
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>(CombatPath);
        foreach (var id in new[] { SoundId.ShurikenCast, SoundId.ShurikenHit })
        {
            var cue = bank.cues.Single(item => item.id == id);
            Assert.That(cue.group, Is.EqualTo(SoundGroup.Combat));
            Assert.That(cue.allowedContexts, Is.EqualTo(AudioContext.Playing));
            Assert.That(cue.loop, Is.False);
            Assert.That(cue.clips.Length, Is.EqualTo(2));
            Assert.That(cue.clips.Distinct().Count(), Is.EqualTo(2));
            Assert.That(cue.cooldownSeconds, Is.GreaterThanOrEqualTo(.10f));
            Assert.That(cue.maxConcurrent, Is.InRange(1, 3));
            foreach (var clip in cue.clips)
            {
                Assert.That(clip.channels, Is.EqualTo(1));
                Assert.That(clip.frequency, Is.EqualTo(44100));
                Assert.That(clip.length, Is.InRange(.04f, .31f));
                StringAssert.StartsWith("Assets/Sounds/Generated/Shuriken/", AssetDatabase.GetAssetPath(clip));
                var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(clip));
                Assert.That(importer.defaultSampleSettings.compressionFormat, Is.EqualTo(UnityEngine.AudioCompressionFormat.PCM));
                Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(UnityEngine.AudioClipLoadType.DecompressOnLoad));
                Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.False);
                Assert.That(importer.loadInBackground, Is.True);
            }
        }
        EditorCall("ProjectSAudioValidation", "ValidateOrThrow");
    }

    [Test]
    public void ReinstallKeepsExistingReplacementClipsAndPlaybackPolicy()
    {
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>(CombatPath);
        var originals = bank.cues;
        var edited = originals.Select(cue => cue.Snapshot()).ToArray();
        var cast = edited.Single(cue => cue.id == SoundId.ShurikenCast);
        cast.gain = .17f; cast.cooldownSeconds = .37f;
        cast.clips = cast.clips.Reverse().ToArray();
        try
        {
            bank.cues = edited;
            EditorCall("ProjectSShurikenAudioInstaller", "Install");
            Assert.That(bank.cues, Is.SameAs(edited));
            Assert.That(cast.gain, Is.EqualTo(.17f));
            Assert.That(cast.cooldownSeconds, Is.EqualTo(.37f));
            Assert.That(cast.clips[0], Is.SameAs(originals.Single(cue => cue.id == SoundId.ShurikenCast).clips[1]));
        }
        finally
        {
            bank.cues = originals;
            EditorUtility.SetDirty(bank); AssetDatabase.SaveAssetIfDirty(bank);
        }
    }
}
