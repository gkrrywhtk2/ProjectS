#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class HeroLoadingPrefabTests
{
    [Test]
    public void EveryLobbyHeroHasTheSameSkeletonAndARealRunAnimation()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.ViewPath);
        Assert.That(prefab, Is.Not.Null);
        var entries = new SerializedObject(prefab.GetComponent<HeroLoadingView>()).FindProperty("heroes");
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var home = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Home_HeroIdleAnim>(true)).Single();
            var manager = (HeroManager)new SerializedObject(home).FindProperty("heroManager").objectReferenceValue;
            Assert.That(entries.arraySize, Is.EqualTo(manager.HeroDataSO.Length));
            for (int i = 0; i < entries.arraySize; ++i)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                Assert.That(entry.FindPropertyRelative("hero").objectReferenceValue, Is.SameAs(manager.HeroDataSO[i]));
                var skeleton = (Spine.Unity.SkeletonDataAsset)entry.FindPropertyRelative("skeleton").objectReferenceValue;
                Assert.That(skeleton, Is.SameAs(home.skeletonAnimations[i].skeletonDataAsset));
                Assert.That(skeleton.GetSkeletonData(false).FindAnimation(entry.FindPropertyRelative("animation").stringValue), Is.Not.Null);
                Assert.That(entry.FindPropertyRelative("scale").floatValue, Is.GreaterThan(0));
                Assert.That(skeleton.atlasAssets[0].MaterialCount, Is.EqualTo(1));
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    [Test]
    public void InactivePrefabContainsAuthoredUiAndRequestedRepeatingPattern()
    {
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.ViewPath);
        Assert.That(root.activeSelf, Is.False);
        Assert.That(root.GetComponent<Canvas>(), Is.Null, "The panel must fit an arbitrary parent Canvas.");
        Assert.That(root.GetComponent<Image>().raycastTarget, Is.True);
        Assert.That(root.GetComponent<RectMask2D>(), Is.Not.Null);
        Assert.That(root.GetComponentInChildren<Spine.Unity.SkeletonGraphic>(true).UnscaledTime, Is.True);
        var pattern = root.GetComponentInChildren<RawImage>(true);
        Assert.That(AssetDatabase.GetAssetPath(pattern.texture), Is.EqualTo(ProjectSHeroLoadingTools.PatternPath));
        Assert.That(pattern.texture.wrapMode, Is.EqualTo(TextureWrapMode.Repeat));
        Assert.That(pattern.raycastTarget, Is.False);
        var text = root.GetComponentInChildren<TMP_Text>(true);
        Assert.That(text.GetComponent<UiTextStyle>().Role, Is.EqualTo(UiTextRole.Label));
        Assert.That(text.GetComponent<SystemUiLocalizedLabel>().Key, Is.EqualTo(HeroLoadingView.LoadingKey));
        Assert.That(text.enableAutoSizing, Is.False);
        var wrapper = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath);
        Assert.That(wrapper.GetComponent<Canvas>().renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
        Assert.That(wrapper.GetComponent<GraphicRaycaster>(), Is.Not.Null);
        Assert.That(wrapper.GetComponentInChildren<HeroLoadingView>(true).gameObject.activeSelf, Is.False);
    }

    [TestCase("ko", "로딩중...")]
    [TestCase("en", "Loading...")]
    [TestCase("ja", "読み込み中...")]
    [TestCase("pt-BR", "Carregando...")]
    [TestCase("pt-PT", "A carregar...")]
    public void RealTableAndBootstrapSnapshotContainLoadingCopy(string locale, string expected)
    {
        var collection = UnityEditor.Localization.LocalizationEditorSettings.GetStringTableCollection(SystemUiCopy.Table);
        var table = (UnityEngine.Localization.Tables.StringTable)collection.GetTable(locale);
        Assert.That(table.GetEntry(HeroLoadingView.LoadingKey).LocalizedValue, Is.EqualTo(expected));
        var snapshot = JsonUtility.FromJson<ProjectSLocalization.Snapshot>(System.IO.File.ReadAllText(ProjectSLocalizationContentBuilder.SnapshotPath));
        Assert.That(snapshot.entries.Single(e => e.table == SystemUiCopy.Table && e.key == HeroLoadingView.LoadingKey)
            .values.Single(v => v.locale == locale).text, Is.EqualTo(expected));
    }
}
#endif
