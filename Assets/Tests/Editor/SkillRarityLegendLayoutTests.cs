#if UNITY_INCLUDE_TESTS
using System.IO;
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
    [Test]
    public void CaptureFiveLocaleRarityLegendWithFixedProportions()
    {
        const string output = "Logs/SkillRarityLegendFixedHeight/after";
        Directory.CreateDirectory(output);
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var owner = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<ChoiceSkillManager>(true)).Single();
            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR" })
            foreach (int height in new[] { 2532, 2080 })
            {
                string folder = output + "/" + height;
                Directory.CreateDirectory(folder);
                var frame = ProjectSKoreanTypographyValidation.Render(owner.gameObject, "skill-selection", code,
                    "rarity-legend-compact", 1170, height, imageDirectory: folder);
                File.WriteAllText(folder + "/" + code + ".json", JsonUtility.ToJson(frame, true));
                var labels = frame.texts.Where(t => t.path.Contains("/LabelLayer/")).ToArray();
                Assert.That(labels.Length, Is.EqualTo(4));
                foreach (var text in labels)
                {
                    Assert.That(text.parentHeight, Is.EqualTo(26.01f).Within(.01f), text.text);
                    Assert.That(text.lineCount, Is.EqualTo(1), text.text);
                    Assert.That(text.overflow || text.truncated || text.boundsOverflow, Is.False, text.text);
                }
            }
            ProjectSKoreanTypographyValidation.Render(owner.transform.Find("LabelLayer").gameObject, "rarity-legend", "ko",
                "rarity-legend", 1170, 160, imageDirectory: output);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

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

            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR", "ko", "en" })
            {
                LocalizationSettings.SelectedLocale = ProjectSLanguageCatalog.Load().Find(code).Locale;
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
            Assert.That(text.enableAutoSizing, Is.True, "Long translations must fit the fixed badge, without growing it vertically.");
            Assert.That(text.textWrappingMode, Is.EqualTo(TextWrappingModes.NoWrap));
            Assert.That(text.textInfo.lineCount, Is.EqualTo(1), text.text);
            var badge = (RectTransform)text.transform.parent;
            Assert.That(badge.rect.height, Is.EqualTo(26.01f).Within(.01f), text.text);
            float expectedWidth = badge.GetSiblingIndex() == 6 ? 139.58f : 89.55f;
            Assert.That(badge.rect.width, Is.EqualTo(expectedWidth).Within(.01f), text.text);
            Assert.That(badge.rect.width, Is.GreaterThan(badge.rect.height * 3), text.text);
            Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var ink), Is.True, text.text);
            Assert.That(ProjectSKoreanTypographyValidation.Outside(ink, text.rectTransform.rect), Is.False, text.text);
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
