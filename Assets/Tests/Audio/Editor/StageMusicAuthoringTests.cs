using System;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEditor;
using UnityEngine;

public sealed class StageMusicAuthoringTests
{
    [Test]
    public void AllFortyFiveMapProfilesUseTheSharedCombatTrack()
    {
        int count = 0;
        for (int region = 1; region <= 5; region++)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:StageSpawnProfile", new[] { "Assets/Scripts/Stage/StageProfile/Stage" + region }))
            {
                var profile = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                var data = new SerializedObject(profile);
                Assert.That(data.FindProperty("stageNumber").intValue, Is.EqualTo(region));
                Assert.That(data.FindProperty("backgroundMusic").intValue, Is.EqualTo((int)SoundId.CombatMusic)); count++;
            }
        }
        Assert.That(count, Is.EqualTo(45));
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>("Assets/Audio/Catalogs/CombatMusic.asset");
        Assert.That(bank.loadOnStartup, Is.False); Assert.That(bank.activeContexts, Is.EqualTo(AudioContext.None));
        Assert.That(bank.cues.Length, Is.EqualTo(1)); var cue = bank.cues[0];
        Assert.That(cue.id, Is.EqualTo(SoundId.CombatMusic)); Assert.That(cue.loop, Is.True);
        Assert.That(cue.allowedContexts, Is.EqualTo(AudioContext.Lobby | AudioContext.Playing | AudioContext.Paused));
        Assert.That(cue.clips[0].length, Is.EqualTo(96).Within(.001)); Assert.That(cue.clips[0].channels, Is.EqualTo(2));
        StringAssert.EndsWith("/BGMer/HardHit_Loop.wav", AssetDatabase.GetAssetPath(cue.clips[0]));
        var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(cue.clips[0]));
        Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
        Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.False);
        var config = AssetDatabase.LoadAssetAtPath<AudioRuntimeConfigSO>("Assets/Audio/Catalogs/AudioRuntimeConfig.asset");
        Assert.That(config.banks, Does.Contain(bank));
        foreach (var registered in config.banks)
            Assert.That(registered.name.StartsWith("StageMusic") || registered.name == "GoldDungeonMusic" || registered.name == "GemDungeonMusic", Is.False);

    }
    [Test]
    public void LobbyIsOneStreamingLoopWithAnExplicitLease()
    {
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>("Assets/Audio/Catalogs/LobbyMusic.asset");
        Assert.That(bank.loadOnStartup, Is.False); Assert.That(bank.activeContexts, Is.EqualTo(AudioContext.None));
        Assert.That(bank.cues.Length, Is.EqualTo(1)); var cue = bank.cues[0];
        Assert.That(cue.id, Is.EqualTo(SoundId.LobbyMusic)); Assert.That(cue.loop, Is.True);
        Assert.That(cue.allowedContexts, Is.EqualTo(AudioContext.Lobby));
        Assert.That(cue.clips[0].length, Is.GreaterThan(600));
        var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(cue.clips[0]));
        Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
        Assert.That(importer.defaultSampleSettings.preloadAudioData, Is.False);
    }
    [Test]
    public void DungeonProfilesShareCombatMusicAndBossCombatKeepsItsTrack()
    {
        int count = 0;
        foreach (var pair in new[] { ("Gold", SoundId.CombatMusic), ("Gem", SoundId.CombatMusic) })
        {
            foreach (var guid in AssetDatabase.FindAssets("t:StageSpawnProfile", new[] { "Assets/Scripts/Stage/DailyDungeon/" + pair.Item1 }))
            {
                var data = new SerializedObject(AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid)));
                Assert.That(data.FindProperty("backgroundMusic").intValue, Is.EqualTo((int)pair.Item2)); count++;
            }
        }
        Assert.That(count, Is.EqualTo(18));
        var boss = new SerializedObject(AssetDatabase.LoadMainAssetAtPath("Assets/Scripts/Stage/Boss/BossSpawnProfile_Season01.asset"));
        Assert.That(boss.FindProperty("backgroundMusic").intValue, Is.EqualTo((int)SoundId.BossMusic));
        foreach (var name in new[] { "BossMusic", "CombatMusic" })
        {
            var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>("Assets/Audio/Catalogs/" + name + ".asset");
            Assert.That(bank.loadOnStartup, Is.False); Assert.That(bank.activeContexts, Is.EqualTo(AudioContext.None));
            Assert.That(bank.cues[0].loop, Is.True); Assert.That(bank.cues[0].clips[0].length, Is.EqualTo(name == "BossMusic" ? 120 : 96).Within(.001));
            Assert.That(bank.cues[0].allowedContexts & AudioContext.Result, Is.EqualTo(AudioContext.None));
            var importer = (AudioImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(bank.cues[0].clips[0]));
            Assert.That(importer.defaultSampleSettings.loadType, Is.EqualTo(AudioClipLoadType.Streaming));
        }
    }
}
