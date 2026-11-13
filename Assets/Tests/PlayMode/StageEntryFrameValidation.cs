#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;

public static class StageEntryFrameValidation
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    const string Output = "Logs/AdditionalLanguages/playerloop-original";
    static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
    static List<(TMP_FontAsset font, AtlasPopulationMode mode)> FreezeFonts()
    {
        var fonts = new HashSet<TMP_FontAsset>();
        var queue = new Queue<TMP_FontAsset>(UiTypographyTheme.Current.localeProfiles
            .Where(p => p != null).SelectMany(p => p.Fonts).Where(f => f != null));
        if (TMP_Settings.defaultFontAsset != null) queue.Enqueue(TMP_Settings.defaultFontAsset);
        foreach (var fallback in TMP_Settings.fallbackFontAssets ?? new List<TMP_FontAsset>())
            if (fallback != null) queue.Enqueue(fallback);
        while (queue.Count > 0)
        {
            var font = queue.Dequeue();
            if (font == null || !fonts.Add(font)) continue;
            foreach (var fallback in font.fallbackFontAssetTable ?? new List<TMP_FontAsset>())
                if (fallback != null) queue.Enqueue(fallback);
        }
        var modes = fonts.Select(f => (font: f, mode: f.atlasPopulationMode)).ToList();
        foreach (var (font, _) in modes) font.atlasPopulationMode = AtlasPopulationMode.Static;
        return modes;
    }
    public static IEnumerator Run()
    {
        var previousCatalog = ProjectSLanguageCatalog.Load();
        var newCodes = new[] { "fr", "de", "ru", "es-419", "th", "vi" };
        bool actualReleased = newCodes.All(code => previousCatalog.Find(code)?.State == ProjectSLanguageState.Released);
        var testCatalog = actualReleased ? previousCatalog : ScriptableObject.CreateInstance<ProjectSLanguageCatalog>();
        if (!actualReleased)
        {
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(previousCatalog), testCatalog);
            var serialized = new SerializedObject(testCatalog);
            var rows = serialized.FindProperty("languages");
            for (int i = 0; i < rows.arraySize; i++)
            {
                var row = rows.GetArrayElementAtIndex(i);
                if (newCodes.Contains(row.FindPropertyRelative("code").stringValue))
                    row.FindPropertyRelative("state").enumValueIndex = 1;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        var catalogCache = typeof(ProjectSLanguageCatalog).GetField("cached", BindingFlags.Static | BindingFlags.NonPublic);
        var backend = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
        object previousBackend = backend.GetValue(null);
        float previousScale = Time.timeScale;
        var fontModes = FreezeFonts();
        var locale = new KoreanTypographyLifecyclePlayModeTests();
        bool localeReady = false;
        GameObject host = null, viewRoot = null;
        var missing = new HashSet<string>();
        TMP_Text.MissingCharacterEventCallback missingCallback = (unicode, _, __, font, text) => {
            if (text != null && viewRoot != null && text.transform.IsChildOf(viewRoot.transform))
                missing.Add((LocalizationSettings.SelectedLocale?.Identifier.Code ?? "none") + ": " + font?.name + " U+" + unicode.ToString("X4") + " " + text.name);
        };
        TMP_Text.OnMissingCharacter += missingCallback;
        try
        {
            catalogCache.SetValue(null, testCatalog);
            locale.SetUp(); localeReady = true;
            backend.SetValue(null, BackendSessionState.Bypassed);
            host = new GameObject("Stage entry frame validation"); host.SetActive(false);
            var game = host.AddComponent<GameStateManager>();
            var service = host.AddComponent<RewardNotificationService>();
            Set(service, "gameState", game); Set(service, "installed", true); Set(service, "dirty", true);
            int refreshes = 0; service.Changed += () => refreshes++;
            host.SetActive(true);
            viewRoot = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/StageEntryLoading.prefab"));
            int viewId = viewRoot.GetInstanceID(); Transform[] authoredObjects = viewRoot.GetComponentsInChildren<Transform>(true);
            Directory.CreateDirectory(Output);
            var codes = testCatalog.Languages.Where(l => l.State == ProjectSLanguageState.Released).Select(l => l.Code).ToArray();
            Assert.That(codes.Length, Is.EqualTo(11));
            var loadingSettings = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
            int checkedTips = 0;
            var safeAreas = new List<string>();
            foreach (string code in codes)
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                var view = StageEntryLoading.Create(); int before = refreshes;
                Assert.That(view.gameObject.GetInstanceID(), Is.EqualTo(viewId));
                var cover = view.CoverAsync();
                while (!cover.IsCompleted) { Assert.That(refreshes, Is.EqualTo(before)); yield return null; }
                cover.GetAwaiter().GetResult();
                TMP_Text tip = view.transform.Find("TipLoadingScreen/SafeArea/Tip").GetComponent<TMP_Text>();
                var safe = (RectTransform)view.transform.Find("TipLoadingScreen/SafeArea");
                var screen = UnityEngine.Device.Screen.safeArea;
                var expectedMin = new Vector2(screen.xMin / UnityEngine.Device.Screen.width, screen.yMin / UnityEngine.Device.Screen.height);
                var expectedMax = new Vector2(screen.xMax / UnityEngine.Device.Screen.width, screen.yMax / UnityEngine.Device.Screen.height);
                Assert.That(Vector2.Distance(safe.anchorMin, expectedMin), Is.LessThan(.001f), code + " safe-area minimum");
                Assert.That(Vector2.Distance(safe.anchorMax, expectedMax), Is.LessThan(.001f), code + " safe-area maximum");
                safeAreas.Add(code + "; screen=" + UnityEngine.Device.Screen.width + "x" + UnityEngine.Device.Screen.height + "; safe=" + screen);
                foreach (var item in loadingSettings.tips)
                {
                    tip.text = item.GetText(code); tip.GetComponent<UiTextStyle>().Apply(code);
                    Canvas.ForceUpdateCanvases(); tip.ForceMeshUpdate(true, true);
                    Assert.That(tip.font, Is.SameAs(UiTypographyTheme.Current.GetFont(UiTextRole.Body, code)), code);
                    Assert.That(tip.isTextOverflowing, Is.False, code + ": " + tip.text);
                    Assert.That(tip.isTextTruncated, Is.False, code + ": " + tip.text);
                    checkedTips++;
                }
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Output + "/tip-" + code + ".png");
                yield return null;
                Assert.That(refreshes, Is.EqualTo(before), "Ready with a visible tip must defer lobby recalculation.");
                var complete = view.CompleteAsync();
                while (!complete.IsCompleted) yield return null;
                complete.GetAwaiter().GetResult();
                yield return new WaitForEndOfFrame();
                Assert.That(StageEntryLoading.IsVisible, Is.False);
                Assert.That(refreshes, Is.GreaterThan(before));
                foreach (Transform authored in authoredObjects) Assert.That(authored != null, Is.True, "Authored view objects must survive reuse.");
                foreach (Transform child in viewRoot.GetComponentsInChildren<Transform>(true))
                    if (!authoredObjects.Contains(child)) Assert.That(child.GetComponent<TMP_SubMeshUI>(), Is.Not.Null, child.name);
            }
            int duringCombat = refreshes;
            foreach (GameState state in new[] { GameState.Playing, GameState.Paused, GameState.Clear, GameState.GameOver })
            {
                Set(game, "currentState", state); Set(service, "dirty", true);
                for (int frame = 0; frame < 120; frame++) yield return null;
                Assert.That(refreshes, Is.EqualTo(duringCombat), "Hidden lobby recalculated during " + state);
            }
            Set(game, "currentState", GameState.Ready);
            yield return new WaitForEndOfFrame();
            Assert.That(refreshes, Is.EqualTo(duringCombat + 1));
            File.WriteAllLines(Output + "/missing-glyphs.txt", missing);
            File.WriteAllLines(Output + "/safe-areas.txt", safeAreas);
            File.WriteAllText(Output + "/catalog-source.txt", actualReleased ? "Project catalog\n" : "In-memory release candidate\n");
            Assert.That(missing, Is.Empty, string.Join("; ", missing.Take(5)));
            File.WriteAllText(Output + "/frame-validation.txt", "PASS: 11 locales; " + checkedTips + " actual localized tips; real-frame cover/reveal and reused authored hierarchy; zero hidden lobby recalculations in 120 frames each of Playing/Paused/Clear/GameOver and Ready+tip; one refresh on Ready return. Editor fixture, not iOS or full combat FPS.");
        }
        finally
        {
            TMP_Text.OnMissingCharacter -= missingCallback;
            if (viewRoot != null) Object.DestroyImmediate(viewRoot);
            if (host != null) Object.DestroyImmediate(host);
            backend.SetValue(null, previousBackend); Time.timeScale = previousScale;
            if (localeReady) locale.TearDown();
            foreach (var (font, mode) in fontModes) if (font != null) font.atlasPopulationMode = mode;
            catalogCache.SetValue(null, previousCatalog); if (!actualReleased) Object.DestroyImmediate(testCatalog);
        }
    }
}
#endif
