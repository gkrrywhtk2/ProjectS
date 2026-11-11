using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Audio;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class AudioGameplayAuthoringTests
{
    [Test] public void GameplaySignalsUseAssignedAssetsAndBoundedWarnings()
    {
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>("Assets/Audio/Catalogs/GameplaySignals.asset");
        Assert.That(bank, Is.Not.Null); Assert.That(bank.loadOnStartup, Is.True);
        CollectionAssert.AreEquivalent(new[] { SoundId.StageClear, SoundId.StageDefeat, SoundId.BoxDanger,
            SoundId.BossWarning, SoundId.BossAttackWarning, SoundId.BattleStart }, bank.cues.Select(cue => cue.id));
        foreach (var cue in bank.cues)
        {
            Assert.That(cue.maxConcurrent, Is.EqualTo(1)); Assert.That(cue.loop, Is.False);
            Assert.That(cue.clips.Length, Is.EqualTo(1));
            StringAssert.StartsWith(cue.id == SoundId.StageClear ? "Assets/Sounds/Generated/" : "Assets/Sounds/CompleteUISFX/", AssetDatabase.GetAssetPath(cue.clips[0]));
            if (cue.id == SoundId.BoxDanger) Assert.That(cue.cooldownSeconds, Is.GreaterThanOrEqualTo(8));
            if (cue.id == SoundId.BossAttackWarning) Assert.That(cue.cooldownSeconds, Is.GreaterThanOrEqualTo(4));
        }
    }
    [Test] public void CommonCatalogKeepsThirteenIdsAndSharesNavigationClip()
    {
        var bank = AssetDatabase.LoadAssetAtPath<SoundBankSO>("Assets/Audio/Catalogs/Common.asset");
        SoundId[] expected = { SoundId.UiConfirm, SoundId.UiBack, SoundId.UiTab, SoundId.UiPopupOpen, SoundId.UiPopupClose,
            SoundId.UiToggle, SoundId.UiDenied, SoundId.RewardClaim, SoundId.ItemAcquired, SoundId.RewardCrateOpen,
            SoundId.PurchaseSuccess, SoundId.UpgradeSuccess, SoundId.PlayerLevelUp };
        CollectionAssert.AreEquivalent(expected, bank.cues.Select(cue => cue.id));
        Assert.That(bank.loadOnStartup, Is.True);
        Assert.That(bank.cues.SelectMany(cue => cue.clips).Distinct().Count(), Is.EqualTo(10));
        var navigation = bank.cues.Single(cue => cue.id == SoundId.UiTab).clips[0];
        Assert.That(bank.cues.Single(cue => cue.id == SoundId.UiConfirm).clips[0], Is.SameAs(navigation));
        Assert.That(bank.cues.Single(cue => cue.id == SoundId.UiPopupOpen).clips[0], Is.SameAs(navigation));
        var back = bank.cues.Single(cue => cue.id == SoundId.UiBack);
        var close = bank.cues.Single(cue => cue.id == SoundId.UiPopupClose);
        foreach (var cue in new[] { back, close })
            if (cue.clips.Any(clip => AssetDatabase.GetAssetPath(clip).EndsWith("/menu_close_01.wav")))
                Assert.That(cue.intentionallySilent, Is.True, cue.id + " still uses the muted clip");
        foreach (var cue in bank.cues)
        {
            Assert.That(cue.gain, Is.EqualTo(.4f), cue.id.ToString());
            Assert.That(cue.pitchMin, Is.EqualTo(1)); Assert.That(cue.pitchMax, Is.EqualTo(1));
        }
    }
    [TestCase("Assets/Scenes/Main.unity")]
    [TestCase("Assets/Scenes/BackendStartup.unity")]
    public void EveryAuthoredSceneButtonHasOneEmitterAndSettingsUseTheirSliders(string path)
    {
        var scene = EditorSceneManager.OpenPreviewScene(path);
        try
        {
            var emitterType = Type.GetType("UiSoundEmitter, Assembly-CSharp", true);
            var binderType = Type.GetType("AudioSettingsBinder, Assembly-CSharp", true);
            var missing = new List<string>(); int count = 0, binders = 0, listeners = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                listeners += root.GetComponentsInChildren<AudioListener>(true).Length;
                foreach (var button in root.GetComponentsInChildren<Button>(true))
                { count++; if (button.GetComponents(emitterType).Length != 1) missing.Add(button.name); }
                foreach (var binder in root.GetComponentsInChildren(binderType, true))
                {
                    binders++; var serialized = new SerializedObject(binder);
                    var music = serialized.FindProperty("musicVolume").objectReferenceValue as Slider;
                    var sfx = serialized.FindProperty("sfxVolume").objectReferenceValue as Slider;
                    Assert.That(music, Is.Not.Null); Assert.That(sfx, Is.Not.Null); Assert.That(music, Is.Not.EqualTo(sfx));
                    Assert.That(music.GetComponent(Type.GetType("UiSliderSoundEmitter, Assembly-CSharp", true)), Is.Not.Null);
                    Assert.That(sfx.GetComponent(Type.GetType("UiSliderSoundEmitter, Assembly-CSharp", true)), Is.Not.Null);
                }
            }
            Assert.That(listeners, Is.EqualTo(1), "Each scene owns exactly one listener; the audio root owns none.");
            Assert.That(count, Is.GreaterThan(0)); CollectionAssert.IsEmpty(missing);
            if (path.EndsWith("/Main.unity")) Assert.That(binders, Is.EqualTo(1));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
    [Test] public void RuntimeUiPrefabsKeepTheirBindingsWhenCloned()
    {
        var emitterType = Type.GetType("UiSoundEmitter, Assembly-CSharp", true);
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/Resources", "Assets/Scripts" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            foreach (var button in prefab.GetComponentsInChildren<Button>(true))
                Assert.That(button.GetComponents(emitterType).Length, Is.EqualTo(1), path + "/" + button.name);
        }
    }
}
