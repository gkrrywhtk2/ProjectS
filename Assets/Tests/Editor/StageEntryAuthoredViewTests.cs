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
            var views = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StageEntryLoading>(true)).ToArray();
            Assert.That(views, Has.Length.EqualTo(1));
            Assert.That(views[0].gameObject.activeSelf, Is.False);
            var serialized = new SerializedObject(views[0]);
            foreach (string field in new[] { "style", "safeArea", "blackout", "silhouette", "indicator", "selectedHero", "loadingGroup", "tipText", "statusText", "energySpend" })
                Assert.That(serialized.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
            Assert.That(views[0].transform.Find("EnergySpend").gameObject.activeSelf, Is.False);
            Assert.That(views[0].GetComponentsInChildren<TMPro.TMP_Text>(true), Has.Length.EqualTo(4));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
#endif
