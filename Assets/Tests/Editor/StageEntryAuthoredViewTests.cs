#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public sealed class StageEntryAuthoredViewTests
{
    [Test]
    public void MainContainsOneInactiveAuthoredLoadingViewWithAllBindings()
    {
        var scene = EditorSceneManager.OpenPreviewScene(ProjectSStageEntryLoadingInstaller.ScenePath);
        try
        {
            var views = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<HeroLoadingTransition>(true)).ToArray();
            Assert.That(views, Has.Length.EqualTo(1));
            Assert.That(views[0].gameObject.activeSelf, Is.True);
            var serialized = new SerializedObject(views[0]);
            Assert.That(serialized.FindProperty("view").objectReferenceValue, Is.Not.Null);
            Assert.That(serialized.FindProperty("minimumDisplaySeconds").floatValue, Is.EqualTo(2f));
            Assert.That(views[0].View.gameObject.activeSelf, Is.False);
            Assert.That(views[0].GetComponentsInChildren<TMPro.TMP_Text>(true), Has.Length.EqualTo(1));
            Assert.That(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StageEntryLoading>(true)), Is.Empty);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
