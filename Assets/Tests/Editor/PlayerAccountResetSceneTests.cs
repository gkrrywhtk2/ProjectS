#if UNITY_INCLUDE_TESTS
using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class PlayerAccountResetSceneTests
{
    [Test]
    public void MainUsesAuthoredPopupCopiesAndAllButtonsTargetTheResetController()
    {
        Scene scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            var controller = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<PlayerAccountResetUI>(true)).Single();
            var serialized = new SerializedObject(controller);
            GameObject confirm = (GameObject)serialized.FindProperty("confirmRoot").objectReferenceValue;
            GameObject result = (GameObject)serialized.FindProperty("resultRoot").objectReferenceValue;
            Assert.That(confirm.name, Is.EqualTo("DataResetConfirmUI"));
            Assert.That(result.name, Is.EqualTo("DataResetCompleteUI"));
            Assert.That(confirm.activeSelf || result.activeSelf, Is.False);
            Assert.That(confirm.transform.parent, Is.EqualTo(controller.transform));
            Assert.That(result.transform.parent, Is.EqualTo(controller.transform));
            Assert.That(confirm.GetComponentsInChildren<LocalizeStringEvent>(true), Is.Empty,
                "The copied battle-abandon localization must not overwrite reset text.");
            foreach (var pair in new[] { ("confirmButton", "ConfirmReset"), ("cancelButton", "CancelConfirmation"), ("resultButton", "ConfirmResult") })
            {
                Button button = (Button)serialized.FindProperty(pair.Item1).objectReferenceValue;
                Assert.That(button.onClick.GetPersistentEventCount(), Is.EqualTo(1));
                Assert.That(button.onClick.GetPersistentTarget(0), Is.SameAs(controller));
                Assert.That(button.onClick.GetPersistentMethodName(0), Is.EqualTo(pair.Item2));
            }
            Assert.That(result.transform.Find("Popup04_TopBar/HorizatialLayout/Cancel").gameObject.activeSelf, Is.False);
            Button[] resets = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<Button>(true))
                .Where(x => x.name == "Button_DeleteAccount").ToArray();
            Assert.That(resets.Length, Is.EqualTo(2), "Lobby and in-battle settings both need the reset action.");
            Assert.That(serialized.FindProperty("resetButtons").arraySize, Is.EqualTo(2));
            foreach (Button reset in resets)
            {
                Assert.That(reset.onClick.GetPersistentTarget(0), Is.SameAs(controller));
                Assert.That(reset.onClick.GetPersistentMethodName(0), Is.EqualTo("OpenConfirmation"));
            }
            Transform loading = controller.transform.Find("Common_Loading");
            Assert.That(loading.GetSiblingIndex(), Is.GreaterThan(result.transform.GetSiblingIndex()));
            Canvas confirmCanvas = confirm.GetComponent<Canvas>(), resultCanvas = result.GetComponent<Canvas>();
            Assert.That(confirmCanvas.overrideSorting && resultCanvas.overrideSorting, Is.True);
            Assert.That(confirmCanvas.sortingOrder, Is.GreaterThan(100), "The reset must cover existing popup canvases.");
            Canvas loadingCanvas = loading.GetComponent<Canvas>();
            Assert.That(loadingCanvas.overrideSorting, Is.True);
            Assert.That(loadingCanvas.sortingOrder, Is.GreaterThan(resultCanvas.sortingOrder));
            Assert.That(loading.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            Assert.That(confirm.transform.Find("Popup04_TopBar"), Is.Not.Null);
            Assert.That(confirm.transform.Find("Dimed").GetComponent<Image>().raycastTarget, Is.True);
        }
        finally { EditorSceneManager.CloseScene(scene, true); }
    }
}
#endif
