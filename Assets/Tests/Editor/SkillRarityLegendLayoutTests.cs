#if UNITY_INCLUDE_TESTS
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public sealed class SkillRarityLegendLayoutTests
{
    [TestCase(1170, 2532)]
    [TestCase(1170, 2080)]
    [TestCase(1080, 2400)]
    public void SceneLegendKeepsMarginsAndVisibleTranslationsAcrossReopeningAndCloning(int width, int height)
    {
        var previous = LocalizationSettings.SelectedLocale;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var canvas = new GameObject("Rarity legend fixture", typeof(RectTransform), typeof(Canvas));
        try
        {
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            // Match the production CanvasScaler (1170x2532, match width/height .5).
            float scale = Mathf.Sqrt((width / 1170f) * (height / 2532f));
            var bounds = (RectTransform)canvas.transform;
            bounds.sizeDelta = new Vector2(width / scale, height / scale);
            var owner = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ChoiceSkillManager>(true)).Single();
            var source = owner.transform.Find("LabelLayer");
            Assert.That(source, Is.Not.Null, "Legend must be owned by the screen-width panel, independently of its title.");
            var legend = Object.Instantiate(source.gameObject, canvas.transform).GetComponent<RectTransform>();
            Assert.That(legend.offsetMin.x, Is.EqualTo(64).Within(.01f));
            Assert.That(legend.offsetMax.x, Is.EqualTo(-64).Within(.01f));

            foreach (string code in new[] { "en", "ja", "ko", "en" })
            {
                LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<Locale>(
                    "Assets/_Locale/" + (code == "ko" ? "Korean (ko)" : code == "ja" ? "Japanese (ja)" : "English (en)") + ".asset");
                LocalizationSettings.InitializationOperation.WaitForCompletion();
                Bind(legend);
                Check(legend);
                legend.gameObject.SetActive(false);
                legend.gameObject.SetActive(true);
                Bind(legend);
                Check(legend);
                var clone = Object.Instantiate(legend, canvas.transform);
                Bind(clone);
                Check(clone);
                Object.DestroyImmediate(clone.gameObject);
            }
        }
        finally
        {
            Object.DestroyImmediate(canvas);
            EditorSceneManager.ClosePreviewScene(scene);
            LocalizationSettings.SelectedLocale = previous;
        }
    }

    static void Bind(RectTransform legend)
    {
        // Invoke the actual scene binding with actual table translations in Edit Mode.
        foreach (var binding in legend.GetComponentsInChildren<LocalizeStringEvent>(true))
        {
            for (int i = 0; i < binding.OnUpdateString.GetPersistentEventCount(); i++)
                binding.OnUpdateString.SetPersistentListenerState(i, UnityEventCallState.EditorAndRuntime);
            binding.OnUpdateString.Invoke(binding.StringReference.GetLocalizedString());
        }
        foreach (var style in legend.GetComponentsInChildren<UiTextStyle>(true)) style.Apply();
        LayoutRebuilder.ForceRebuildLayoutImmediate(legend);
    }

    static void Check(RectTransform legend)
    {
        var corners = new Vector3[4];
        foreach (RectTransform child in legend)
        {
            child.GetWorldCorners(corners);
            foreach (var corner in corners)
            {
                var p = legend.InverseTransformPoint(corner);
                Assert.That(p.x, Is.InRange(legend.rect.xMin - 1, legend.rect.xMax + 1), child.name);
                Assert.That(p.y, Is.InRange(legend.rect.yMin - 1, legend.rect.yMax + 1), child.name);
            }
        }
        foreach (var text in legend.GetComponentsInChildren<TMP_Text>(true))
        {
            text.ForceMeshUpdate();
            Assert.That(text.text, Is.Not.Empty);
            Assert.That(text.isTextOverflowing, Is.False, text.text);
            Assert.That(text.enableAutoSizing, Is.False, "Wrapping must preserve the locale's type size.");
            Assert.That(text.textWrappingMode, Is.EqualTo(TextWrappingModes.Normal));
            foreach (var c in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(c => c.isVisible))
            {
                Assert.That(c.bottomLeft.x, Is.GreaterThanOrEqualTo(text.rectTransform.rect.xMin - 1), text.text);
                Assert.That(c.topRight.x, Is.LessThanOrEqualTo(text.rectTransform.rect.xMax + 1), text.text);
                Assert.That(c.bottomLeft.y, Is.GreaterThanOrEqualTo(text.rectTransform.rect.yMin - 1), text.text);
                Assert.That(c.topRight.y, Is.LessThanOrEqualTo(text.rectTransform.rect.yMax + 1), text.text);
            }
        }
    }
}
#endif
