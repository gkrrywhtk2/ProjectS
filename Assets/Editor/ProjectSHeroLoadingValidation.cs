using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
#if UNITY_INCLUDE_TESTS
using UnityEditor.TestTools.TestRunner.Api;
#endif

[InitializeOnLoad]
public static class ProjectSHeroLoadingValidation
{
    const string Active = "ProjectS.HeroLoading.Tests";
#if UNITY_INCLUDE_TESTS
    static TestRunnerApi api;
#endif
    static ProjectSHeroLoadingValidation()
    {
#if UNITY_INCLUDE_TESTS
        api = ScriptableObject.CreateInstance<TestRunnerApi>();
        api.RegisterCallbacks(new Results());
#endif
    }

    [MenuItem("Tools/ProjectS/UI/Hero Loading/Run Edit Mode Tests")]
    public static void RunEditTests() => RunTests(false);
    [MenuItem("Tools/ProjectS/UI/Hero Loading/Run Play Mode Tests")]
    public static void RunPlayTests() => RunTests(true);
    public static void RunTests(bool playMode, bool integration = false)
    {
#if UNITY_INCLUDE_TESTS
        SessionState.SetBool(Active, true);
        SessionState.SetString(Active + ".Output", (integration ? "Logs/HeroLoadingIntegration" : ProjectSHeroLoadingTools.Output)
            + (playMode ? "/PlayModeTests.xml" : "/EditModeTests.xml"));
        api.Execute(new ExecutionSettings(new Filter {
            testMode = playMode ? TestMode.PlayMode : TestMode.EditMode,
            testNames = integration
                ? playMode ? new[] { "HeroLoadingIntegrationFrameTests", "HeroLoadingFramePlayModeTests" }
                    : new[] { "HeroLoadingIntegrationTests", "StageEntryAuthoredViewTests", "HeroLoadingPrefabTests",
                        "BossCombatPreparationTests", "BackendStartupGateTests", "EditorFirstLaunchTestTests", "RewardNotificationCombatPerformanceTests" }
                : playMode ? new[] { "HeroLoadingFramePlayModeTests" } : new[] { "HeroLoadingPrefabTests" }
        }));
#else
        throw new InvalidOperationException("Enable tests for the project assemblies in Unity Test Runner.");
#endif
    }

#if UNITY_INCLUDE_TESTS
    sealed class Results : ICallbacks
    {
        public void RunStarted(ITestAdaptor tests) { }
        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }
        public void RunFinished(ITestResultAdaptor result)
        {
            if (!SessionState.GetBool(Active, false)) return;
            SessionState.SetBool(Active, false);
            string path = SessionState.GetString(Active + ".Output", "");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            TestRunnerApi.SaveResultToFile(result, path);
            File.WriteAllText(path + ".summary.txt", $"Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}.");
        }
    }
#endif

    [Serializable] public sealed class CaptureReport { public List<Frame> frames = new(); }
    [Serializable] public sealed class Frame
    {
        public string file, hero, locale, text, font;
        public float fontSize, glyphWidth, glyphHeight;
        public bool overflow, truncated, directGlyphsPresent;
    }

    [MenuItem("Tools/ProjectS/UI/Hero Loading/Capture Authored Prefab")]
    public static void Capture()
    {
        string output = ProjectSHeroLoadingTools.Output + "/Captures";
        Directory.CreateDirectory(output);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.ViewPath);
        if (prefab == null) throw new InvalidOperationException("Create the loading prefab first.");
        var data = new SerializedObject(prefab.GetComponent<HeroLoadingView>()).FindProperty("heroes");
        var heroes = Enumerable.Range(0, data.arraySize).Select(i =>
            (HeroData)data.GetArrayElementAtIndex(i).FindPropertyRelative("hero").objectReferenceValue).ToArray();
        var report = new CaptureReport();
        foreach (string locale in new[] { "ko", "en", "ja", "pt-BR", "pt-PT" })
        foreach (int height in new[] { 2532, 2080 })
            report.frames.Add(Render(prefab, null, locale, 1170, height, .22f,
                output + "/loading-" + locale + "-" + height + ".png"));
        foreach (var hero in heroes)
            report.frames.Add(Render(prefab, hero, "ko", 1170, 1000, .15f,
                output + "/" + hero.HeroId + ".png"));
        // Two animation phases provide a reproducible check of pattern direction and run pose.
        report.frames.Add(Render(prefab, null, "ko", 1170, 2532, 1.39f, output + "/loading-motion.png"));
        File.WriteAllText(ProjectSHeroLoadingTools.Output + "/captures.json", JsonUtility.ToJson(report, true));
    }

    static Frame Render(GameObject prefab, HeroData hero, string locale, int width, int height, float seconds, string file)
    {
        var previousLocale = LocalizationSettings.SelectedLocale;
        RenderTexture previousTarget = RenderTexture.active;
        Scene scene = EditorSceneManager.NewPreviewScene();
        RenderTexture target = null;
        Texture2D image = null;
        try
        {
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            var cameraObject = new GameObject("Hero loading capture camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            var camera = cameraObject.GetComponent<Camera>();
            camera.scene = scene;
            camera.orthographic = true;
            camera.orthographicSize = height * .5f;
            camera.transform.position = new Vector3(0, 0, -100);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.magenta; // Any uncovered edge is immediately visible.
            target = new RenderTexture(width, height, 24);
            camera.targetTexture = target;
            var canvasObject = new GameObject("Hero loading capture canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasObject, scene);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            var root = UnityEngine.Object.Instantiate(prefab, canvas.transform, false);
            var view = root.GetComponent<HeroLoadingView>();
            var viewData = new SerializedObject(view);
            viewData.FindProperty("autoFindHeroSource").boolValue = false;
            viewData.ApplyModifiedPropertiesWithoutUndo();
            view.ShowHero(hero);
            // Non-ExecuteAlways lifecycle is explicit in this Edit Mode render fixture.
            view.RefreshSelectedHero();
            root.GetComponentInChildren<SystemUiLocalizedLabel>(true).Refresh();
            var pattern = root.GetComponentInChildren<DiagonalPatternScroll>(true);
            pattern.SendMessage("OnEnable");
            pattern.Advance(seconds);
            view.HeroGraphic.Update(seconds);
            view.HeroGraphic.UpdateMesh();
            Canvas.ForceUpdateCanvases();
            var label = root.GetComponentInChildren<TMP_Text>(true);
            label.ForceMeshUpdate(true, true);
            camera.Render();
            RenderTexture.active = target;
            image = new Texture2D(width, height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            image.Apply();
            File.WriteAllBytes(file, image.EncodeToPNG());
            return new Frame {
                file = file, hero = view.DisplayedHero.HeroId, locale = locale, text = label.text,
                font = label.font.name, fontSize = label.fontSize,
                glyphWidth = label.textBounds.size.x, glyphHeight = label.textBounds.size.y,
                overflow = label.isTextOverflowing, truncated = label.isTextTruncated,
                directGlyphsPresent = label.text.All(c => label.font.HasCharacter(c))
            };
        }
        finally
        {
            RenderTexture.active = previousTarget;
            EditorSceneManager.ClosePreviewScene(scene);
            LocalizationSettings.SelectedLocale = previousLocale;
            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
            if (image != null) UnityEngine.Object.DestroyImmediate(image);
        }
    }
}
