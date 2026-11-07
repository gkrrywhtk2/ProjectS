#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class SkillChoiceRewardedRerollSceneTests
{
    [Test]
    public void MainUsesScopedAdAdapterAndKeepsTheExistingChoiceButtonAndStageOwner()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var owner = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<ChoiceSkillManager>(true)).Single();
            var ad = owner.GetComponent<SkillChoiceRewardedReroll>();
            Assert.That(ad, Is.Not.Null);
            Assert.That(new SerializedObject(owner).FindProperty("rerollAd").objectReferenceValue, Is.SameAs(ad));
            Assert.That(new SerializedObject(ad).FindProperty("choice").objectReferenceValue, Is.SameAs(owner));
            var monsters = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<MonsterManager>(true)).Single();
            Assert.That(new SerializedObject(owner).FindProperty("monsterManager").objectReferenceValue, Is.SameAs(monsters));
            Assert.That(owner.resetButton_advertise, Is.Not.Null);
            Assert.That(owner.resetButton_advertise.onClick.GetPersistentEventCount(), Is.Zero,
                "ChoiceSkillManager registers one runtime listener; a persistent free reroll would duplicate it.");
            Assert.That(owner.reset_Text, Is.Not.Null);
            Assert.That(owner.resetButton_advertise.GetComponent<RewardedAdButton>(), Is.Null,
                "Stage/run quotas must not also consume a wallet daily-reward placement.");
            var settings = new SerializedObject(ad);
            Assert.That(settings.FindProperty("iosAdUnitId"), Is.Null);
            Assert.That(settings.FindProperty("androidAdUnitId"), Is.Null);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
