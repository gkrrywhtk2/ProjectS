using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Explicit offline diagnostics/tests in the original Editor; never loads a gameplay scene.</summary>
[InitializeOnLoad]
public static class ProjectSRegressionFailureValidation
{
    const string RequestPath = "Library/RegressionFailure.request";
    public const string Output = "Logs/LocalizationRegressionFix";
    const string Active = "ProjectS.RegressionFailure.Active";
    static double nextPoll;
    static List<(TMP_FontAsset font, AtlasPopulationMode mode)> frozenEditFonts;
    [Serializable] public sealed class Request { public string mode, name; public string[] testNames; public bool play; }
    [Serializable] sealed class Manifest { public Binding[] bindings; }
    [Serializable] sealed class Binding { public string path, table, key; }
    [Serializable] sealed class Audit
    {
        public List<BindingResult> bindings = new();
        public List<RewardResult> rewards = new();
        public List<string> rewardOwners = new();
    }
    [Serializable] sealed class BindingResult
    {
        public string path, table, key;
        public bool targetExists;
        public int directMatches, liveTargetedMatches;
        public string[] candidates;
    }
    [Serializable] sealed class RewardResult
    {
        public string locale, value, font;
        public float size;
        public Rect card;
        public Vector3 metricMinimum, metricMaximum, drawingMinimum, drawingMaximum;
        public bool metricFitsCard, drawingFitsCard, textOverflow;
    }

    static ProjectSRegressionFailureValidation()
    {
        EditorApplication.update += Poll;
        // The test runner can finish while exiting Play Mode. A domain reload
        // drops delayCall callbacks, so resume a saved scene restoration after
        // the editor domain has been rebuilt as well.
        EditorApplication.delayCall += RestorePendingValidationScenes;
#if UNITY_INCLUDE_TESTS
        ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>().RegisterCallbacks(new Results());
#endif
    }

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        RestorePendingValidationScenes();
        if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string source = File.ReadAllText(RequestPath); File.Delete(RequestPath);
        Directory.CreateDirectory(Output);
        try
        {
            var request = JsonUtility.FromJson<Request>(source);
            if (string.IsNullOrEmpty(request.name) || request.name.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
                throw new ArgumentException("A validation name may only contain letters, digits or hyphens.");
            if (request.mode == "audit") AuditFailures(request.name);
            else if (request.mode == "refresh") UnityEditor.AssetDatabase.Refresh();
            else if (request.mode == "additional-capture") ProjectSAdditionalLanguageCapture.Capture();
            else if (request.mode == "additional-capture-applied") ProjectSAdditionalLanguageCapture.CaptureApplied();
            else if (request.mode == "additional-capture-pause-pilot") ProjectSAdditionalLanguageCapture.CaptureReviewedPausePilot();
            else if (request.mode == "additional-capture-pause-applied") ProjectSAdditionalLanguageCapture.CaptureReviewedPauseApplied();
            else if (request.mode == "additional-capture-skill-pilot") ProjectSAdditionalLanguageCapture.CaptureReviewedSkillPilot();
            else if (request.mode == "additional-capture-skill-applied") ProjectSAdditionalLanguageCapture.CaptureReviewedSkillApplied();
            else if (request.mode == "additional-capture-skill-locked") ProjectSAdditionalLanguageCapture.CaptureLockedSkills();
            else if (request.mode == "additional-capture-skills") ProjectSAdditionalLanguageCapture.CaptureSkills();
            else if (request.mode == "additional-capture-choices") ProjectSAdditionalLanguageCapture.CaptureChoices();
            else if (request.mode == "additional-capture-expanded") ProjectSAdditionalLanguageCapture.CaptureExpanded();
            else if (request.mode == "additional-capture-expanded-applied") ProjectSAdditionalLanguageCapture.CaptureExpandedApplied();
            else if (request.mode == "additional-capture-expanded-compact") ProjectSAdditionalLanguageCapture.CaptureExpandedCompact();
            else if (request.mode == "additional-capture-core-compact") ProjectSAdditionalLanguageCapture.CaptureCoreCompact();
            else if (request.mode == "capture-language-flags") ProjectSAdditionalLanguageCapture.CaptureLanguageFlags();
            else if (request.mode == "additional-capture-focused") ProjectSAdditionalLanguageCapture.CaptureFocused();
            else if (request.mode == "additional-capture-focused-applied") ProjectSAdditionalLanguageCapture.CaptureFocusedApplied();
            else if (request.mode == "additional-capture-drop-detail") ProjectSAdditionalLanguageCapture.CaptureDropDetail();
            else if (request.mode == "additional-reviewed-corrections") ProjectSAdditionalLanguagesOnboarding.ApplyReviewedCorrections();
            else if (request.mode == "additional-font-diagnostics") ProjectSAdditionalFontSetup.DiagnoseCharacters();
            else if (request.mode == "inspect-typography-variant")
                File.WriteAllLines(Output + "/" + request.name + ".txt", AssetDatabase.LoadAllAssetsAtPath(ProjectSGlobalTypographyAudit.VariantsPath)
                    .Where(a => a != null).Select(a => a.name + "; dirty=" + EditorUtility.IsDirty(a)));
            else if (request.mode == "inspect-dirty-assets")
                File.WriteAllLines(Output + "/" + request.name + ".txt", Resources.FindObjectsOfTypeAll<Object>()
                    .Where(item => item != null && EditorUtility.IsPersistent(item) && EditorUtility.IsDirty(item))
                    .Select(item => AssetDatabase.GetAssetPath(item) + "; " + item.GetType().Name + "; " + item.name)
                    .Distinct().OrderBy(line => line));
            else if (request.mode == "additional-font-prepare") ProjectSAdditionalFontSetup.Prepare();
            else if (request.mode == "additional-font-prepare-locale") ProjectSTypographyFontBuilder.PrepareLocale(request.name);
            else if (request.mode == "additional-capture-hero-pilot") ProjectSAdditionalLanguageCapture.CaptureHeroCardsPilot();
            else if (request.mode == "additional-capture-hero-applied") ProjectSAdditionalLanguageCapture.CaptureHeroCardsApplied();
            else if (request.mode == "additional-capture-reward-fusion") ProjectSAdditionalLanguageCapture.CaptureRewardAndFusion();
            else if (request.mode == "additional-capture-ability-pilot") ProjectSAdditionalLanguageCapture.CaptureAbilityPilot();
            else if (request.mode == "additional-capture-ability-applied") ProjectSAdditionalLanguageCapture.CaptureAbilityApplied();
            else if (request.mode == "additional-capture-result-final-pilot") ProjectSAdditionalLanguageCapture.CaptureResultFinalPilot();
            else if (request.mode == "additional-capture-result-final-applied") ProjectSAdditionalLanguageCapture.CaptureResultFinalApplied();
            else if (request.mode == "additional-capture-actual-hud") ProjectSAdditionalLanguageCapture.CaptureActualStageHud();
            else if (request.mode == "additional-capture-hud-pilot") ProjectSAdditionalLanguageCapture.CaptureActualStageHudPilot();
            else if (request.mode == "additional-capture-hud-applied") ProjectSAdditionalLanguageCapture.CaptureActualStageHudApplied();
            else if (request.mode == "inspect-open-scenes")
                File.WriteAllLines(Output + "/" + request.name + ".txt", Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                    .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt).SelectMany(s => new[] {
                        "scene=" + s.path + "; dirty=" + s.isDirty + "; roots=" + s.rootCount }
                        .Concat(s.GetRootGameObjects().Select(g => "root=" + g.name + "; hideFlags=" + g.hideFlags))));
            else if (request.mode == "tests") RunTests(request);
            else if (request.mode == "tests-in-place" || request.mode == "tests-in-place-frozen") RunEditTestsInPlace(request);
            else if (request.mode == "validate") File.WriteAllText(Output + "/" + request.name + ".json",
                ProjectSLocalizationBuildProcessor.CreateReportJson(ProjectSLocalizationValidator.Validate()));
            else if (request.mode == "reload-main")
            {
                var active = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (active.isDirty || (string.IsNullOrEmpty(active.path) && active.rootCount != 0))
                    throw new InvalidOperationException("Preserve the current scene before restoring Main.");
                EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            }
            else if (request.mode == "reload-main-after-validation")
            {
                if (!IsCleanValidationScene())
                    throw new InvalidOperationException("The test scene changed; preserve it before restoring Main.");
                EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            }
            else throw new ArgumentException("Unknown regression request mode.");
        }
        catch (Exception e) { File.WriteAllText(Output + "/request.error.txt", e.ToString()); Debug.LogException(e); }
    }

    static bool Targets(LocalizeStringEvent localizer, TMP_Text text) =>
        Enumerable.Range(0, localizer.OnUpdateString.GetPersistentEventCount()).Any(i =>
            localizer.OnUpdateString.GetPersistentTarget(i) == text
            && localizer.OnUpdateString.GetPersistentMethodName(i) == "SetText"
            && localizer.OnUpdateString.GetPersistentListenerState(i) != UnityEngine.Events.UnityEventCallState.Off);

    static void AuditFailures(string name)
    {
        Directory.CreateDirectory(Output + "/" + name);
        var report = new Audit();
        var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText("Docs/TypographyReferences/Implementation/coverage-static-bindings.json"));
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var previous = LocalizationSettings.SelectedLocale;
        try
        {
            var ui = scene.GetRootGameObjects().Single(g => g.name == "UIRoot").transform;
            var events = ui.GetComponentsInChildren<LocalizeStringEvent>(true);
            foreach (var binding in manifest.bindings)
            {
                var text = ui.Find(binding.path.Substring("UIRoot/".Length))?.GetComponent<TMP_Text>();
                var matching = events.Where(e => e.StringReference.TableReference.TableCollectionName == binding.table
                    && e.StringReference.TableEntryReference.Key == binding.key).ToArray();
                report.bindings.Add(new BindingResult { path = binding.path, table = binding.table, key = binding.key,
                    targetExists = text != null,
                    directMatches = matching.Count(e => text != null && e.gameObject == text.gameObject),
                    liveTargetedMatches = matching.Count(e => text != null && e.enabled && Targets(e, text)),
                    candidates = matching.Select(e => PathOf(e.transform) + " => " + string.Join(", ",
                        Enumerable.Range(0, e.OnUpdateString.GetPersistentEventCount()).Select(i =>
                            (e.OnUpdateString.GetPersistentTarget(i) is Component component ? PathOf(component.transform) : "null")
                            + "." + e.OnUpdateString.GetPersistentMethodName(i)))).ToArray() });
            }
            foreach (var frame in ui.GetComponentsInChildren<ItemFrameData>(true))
            {
                var grid = frame.GetComponentInParent<GridLayoutGroup>(true);
                report.rewardOwners.Add(PathOf(frame.transform) + ": " + frame.count?.font?.name
                    + "; grid=" + (grid == null ? "none" : PathOf(grid.transform) + " cells=" + grid.cellSize + " spacing=" + grid.spacing)
                    + "; masks=" + string.Join(",", frame.GetComponentsInParent<RectMask2D>(true).Select(m => PathOf(m.transform))));
            }
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                var root = new GameObject("Reward geometry", typeof(RectTransform), typeof(Canvas));
                try
                {
                    root.SetActive(false);
                    var gridObject = new GameObject("Reward grid", typeof(RectTransform), typeof(GridLayoutGroup));
                    gridObject.transform.SetParent(root.transform, false);
                    ((RectTransform)gridObject.transform).sizeDelta = new Vector2(660, 260);
                    var grid = gridObject.GetComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(200, 214); grid.spacing = new Vector2(15, 0);
                    var prefab = AssetDatabase.LoadAssetAtPath<ItemFrameData>("Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab");
                    var reward = AssetDatabase.LoadAssetAtPath<RewardItemData>("Assets/Scripts/Stage/Result/RewardsItem/Gold/RewardItem_Gold.asset");
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                    foreach (int value in new[] { 1000, 50, 9999999 })
                    {
                        var frame = Object.Instantiate(prefab, grid.transform); frame.showAnim.enabled = false; frame.Bind(reward, value);
                    }
                    root.SetActive(true); Canvas.ForceUpdateCanvases();
                    foreach (var frame in grid.GetComponentsInChildren<ItemFrameData>())
                    {
                        var text = frame.count; text.ForceMeshUpdate(true, true);
                        ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out var drawing);
                        Vector3 ToCard(Vector3 point) => frame.transform.InverseTransformPoint(text.transform.TransformPoint(point));
                        var card = ((RectTransform)frame.transform).rect;
                        var metricMin = ToCard(text.textBounds.min); var metricMax = ToCard(text.textBounds.max);
                        var drawMin = ToCard(drawing.min); var drawMax = ToCard(drawing.max);
                        bool Fits(Vector3 min, Vector3 max) => min.x >= card.xMin && max.x <= card.xMax && min.y >= card.yMin && max.y <= card.yMax;
                        report.rewards.Add(new RewardResult { locale = code, value = text.text, font = text.font.name, size = text.fontSize,
                            card = card, metricMinimum = metricMin, metricMaximum = metricMax, drawingMinimum = drawMin, drawingMaximum = drawMax,
                            metricFitsCard = Fits(metricMin, metricMax), drawingFitsCard = Fits(drawMin, drawMax), textOverflow = text.isTextOverflowing });
                    }
                    ProjectSKoreanTypographyValidation.Render(gridObject, "reward-grid", code, name, 900, 500,
                        imageDirectory: Output + "/" + name);
                }
                finally { Object.DestroyImmediate(root); }
                ProjectSKoreanTypographyValidation.Render(ui.Find("Canvas/Settings").gameObject, "Settings", code,
                    name, 1170, 2532, imageDirectory: Output + "/" + name);
            }
            File.WriteAllText(Output + "/" + name + ".json", JsonUtility.ToJson(report, true));
        }
        finally { LocalizationSettings.SelectedLocale = previous; EditorSceneManager.ClosePreviewScene(scene); }
    }

    static string PathOf(Transform value) => value.parent == null ? value.name : PathOf(value.parent) + "/" + value.name;

#if UNITY_INCLUDE_TESTS
    public static IEnumerator VerifySettingsHelpRuntimeCallbacks()
    {
        NUnit.Framework.Assert.That(Application.isPlaying, NUnit.Framework.Is.True);
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var root = new GameObject("Settings callback fixture", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.SetActive(false);
        try
        {
            var source = scene.GetRootGameObjects().Single(g => g.name == "UIRoot").transform.Find("Canvas/Settings");
            var copy = Object.Instantiate(source.gameObject, root.transform);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                    && !(behaviour is LocalizeStringEvent)) behaviour.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            // The real settings opener makes this root visible; unrelated gameplay handlers stay disabled in the fixture.
            foreach (var group in copy.GetComponents<CanvasGroup>()) group.alpha = 1;
            var rect = (RectTransform)copy.transform;
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532); scaler.matchWidthOrHeight = .5f;
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
            root.SetActive(true); copy.SetActive(true);
            const string path = "Popup08_Topbar_Divided/Button_Help/Text (TMP)";
            var text = copy.transform.Find(path).GetComponent<TMP_Text>();
            foreach (var sample in new[] { ("en", "Customer Support"), ("ko", "고객지원"), ("ja", "カスタマーサポート"), ("en", "Customer Support") })
            {
                // No manual text assignment or callback invocation: use the real locale and activation events.
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(sample.Item1);
                yield return null;
                NUnit.Framework.Assert.That(text.text, NUnit.Framework.Is.EqualTo(sample.Item2));
                copy.SetActive(false); copy.SetActive(true); yield return null;
                NUnit.Framework.Assert.That(text.text, NUnit.Framework.Is.EqualTo(sample.Item2));
                var clone = Object.Instantiate(copy, root.transform);
                try
                {
                    yield return null;
                    var clonedText = clone.transform.Find(path).GetComponent<TMP_Text>();
                    NUnit.Framework.Assert.That(clonedText.text, NUnit.Framework.Is.EqualTo(sample.Item2));
                    NUnit.Framework.Assert.That(Targets(clonedText.GetComponent<LocalizeStringEvent>(), clonedText), NUnit.Framework.Is.True);
                }
                finally { Object.DestroyImmediate(clone); }
                Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true, true);
                NUnit.Framework.Assert.That(text.canvasRenderer.GetInheritedAlpha(), NUnit.Framework.Is.GreaterThan(.001f));
                NUnit.Framework.Assert.That(text.transform.lossyScale.x, NUnit.Framework.Is.GreaterThan(0));
                NUnit.Framework.Assert.That(text.canvasRenderer.cull, NUnit.Framework.Is.False);
                NUnit.Framework.Assert.That(ProjectSKoreanTypographyValidation.TryDrawingBounds(text, out Bounds drawing), NUnit.Framework.Is.True);
                var button = (RectTransform)text.transform.parent;
                var min = button.InverseTransformPoint(text.transform.TransformPoint(drawing.min));
                var max = button.InverseTransformPoint(text.transform.TransformPoint(drawing.max));
                NUnit.Framework.Assert.That(min.x, NUnit.Framework.Is.GreaterThanOrEqualTo(button.rect.xMin));
                NUnit.Framework.Assert.That(max.x, NUnit.Framework.Is.LessThanOrEqualTo(button.rect.xMax));
                NUnit.Framework.Assert.That(min.y, NUnit.Framework.Is.GreaterThanOrEqualTo(button.rect.yMin));
                NUnit.Framework.Assert.That(max.y, NUnit.Framework.Is.LessThanOrEqualTo(button.rect.yMax));
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                try { File.WriteAllBytes(Output + "/runtime-settings-" + sample.Item1 + ".png", image.EncodeToPNG()); }
                finally { Object.DestroyImmediate(image); }
            }
        }
        finally { Object.DestroyImmediate(root); EditorSceneManager.ClosePreviewScene(scene); }
    }
#endif

    static void RunTests(Request request)
    {
#if UNITY_INCLUDE_TESTS
        CleanupValidationPreviews();
        // UI fixtures open Main in preview scenes. Keep its live global 2D light out of
        // the test environment rather than suppressing duplicate-light errors.
        var setup = EditorSceneManager.GetSceneManagerSetup();
        if (Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
            .Select(UnityEngine.SceneManagement.SceneManager.GetSceneAt)
            .Any(s => s.isDirty || (string.IsNullOrEmpty(s.path) && s.rootCount != 0)))
            throw new InvalidOperationException("Preserve unsaved scenes before starting isolated validation.");
        var saved = new SavedScenes { runInBackground = PlayerSettings.runInBackground, scenes = setup.Select(s => new SavedScene {
            path = s.path, loaded = s.isLoaded, active = s.isActive }).ToArray() };
        SessionState.SetString(Active + ".scenes", JsonUtility.ToJson(saved));
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetString(Active, request.name);
        var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
        api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
            testMode = request.play ? UnityEditor.TestTools.TestRunner.Api.TestMode.PlayMode : UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode,
            testNames = request.testNames
        }));
#else
        throw new InvalidOperationException("Enable test assemblies before validation.");
#endif
    }

    // Selected Edit Mode fixtures can run without closing the current scene.
    // This is intentionally separate from the isolated Play Mode workflow.
    static void RunEditTestsInPlace(Request request)
    {
#if UNITY_INCLUDE_TESTS
        if (request.play || request.testNames == null || request.testNames.Length == 0)
            throw new InvalidOperationException("In-place validation requires explicit Edit Mode tests.");
        try
        {
            if (request.mode == "tests-in-place-frozen")
                frozenEditFonts = ProjectSAdditionalLanguageCapture.FreezeFontPopulation();
            SessionState.SetString(Active, request.name);
            var api = ScriptableObject.CreateInstance<UnityEditor.TestTools.TestRunner.Api.TestRunnerApi>();
            api.Execute(new UnityEditor.TestTools.TestRunner.Api.ExecutionSettings(new UnityEditor.TestTools.TestRunner.Api.Filter {
                testMode = UnityEditor.TestTools.TestRunner.Api.TestMode.EditMode, testNames = request.testNames
            }));
        }
        catch { RestoreEditFonts(); throw; }
#else
        throw new InvalidOperationException("Enable test assemblies before validation.");
#endif
    }

    static void RestoreEditFonts()
    {
        if (frozenEditFonts == null) return;
        foreach (var (font, mode) in frozenEditFonts) if (font != null) font.atlasPopulationMode = mode;
        frozenEditFonts = null;
    }

    [Serializable] sealed class SavedScenes { public SavedScene[] scenes; public bool runInBackground; }
    [Serializable] sealed class SavedScene { public string path; public bool loaded, active; }
    static void RestorePendingValidationScenes()
    {
        if (!string.IsNullOrEmpty(SessionState.GetString(Active, ""))) return;
        if (string.IsNullOrEmpty(SessionState.GetString(Active + ".scenes", ""))) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode
            || EditorApplication.timeSinceStartup < SessionState.GetFloat(Active + ".restoreAfter", 0)) return;
        if (IsCleanValidationScene()) RestoreValidationScenes();
    }
    static bool IsCleanValidationScene()
    {
        if (UnityEngine.SceneManagement.SceneManager.sceneCount != 1) return false;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.isDirty || !string.IsNullOrEmpty(scene.path)) return false;
        var roots = scene.GetRootGameObjects();
        return roots.Length == 0 || (roots.Length == 1 && roots[0].name == "Main Camera"
            && roots[0].GetComponent<Camera>() != null && roots[0].transform.childCount == 0);
    }
    public static void CleanupValidationPreviews()
    {
        var scenes = Resources.FindObjectsOfTypeAll<UnityEngine.Rendering.Universal.Light2D>()
            .Select(l => l.gameObject.scene).Where(s => s.IsValid() && s.path == "Assets/Scenes/Main.unity"
                && EditorSceneManager.IsPreviewScene(s)).Distinct().ToArray();
        Directory.CreateDirectory(Output);
        File.AppendAllLines(Output + "/closed-validation-previews.txt", new[] { DateTime.UtcNow.ToString("O") + " count=" + scenes.Length }
            .Concat(scenes.Select(s => s.path + " | " + s.handle)));
        foreach (var scene in scenes) EditorSceneManager.ClosePreviewScene(scene);
    }
    static void RestoreValidationScenes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        { EditorApplication.delayCall += RestoreValidationScenes; return; }
        string json = SessionState.GetString(Active + ".scenes", "");
        SessionState.EraseString(Active + ".scenes");
        if (json.Length == 0) return;
        var saved = JsonUtility.FromJson<SavedScenes>(json);
        PlayerSettings.runInBackground = saved.runInBackground;
        var scenes = saved.scenes;
        if (scenes.All(s => !string.IsNullOrEmpty(s.path)))
            EditorSceneManager.RestoreSceneManagerSetup(scenes.Select(s => new SceneSetup {
                path = s.path, isLoaded = s.loaded, isActive = s.active }).ToArray());
    }
#if UNITY_INCLUDE_TESTS
    sealed class Results : UnityEditor.TestTools.TestRunner.Api.ICallbacks
    {
        public void RunStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor tests) { }
        public void TestStarted(UnityEditor.TestTools.TestRunner.Api.ITestAdaptor test) { }
        public void TestFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result) { }
        public void RunFinished(UnityEditor.TestTools.TestRunner.Api.ITestResultAdaptor result)
        {
            string name = SessionState.GetString(Active, ""); if (name.Length == 0) return;
            RestoreEditFonts();
            UnityEditor.TestTools.TestRunner.Api.TestRunnerApi.SaveResultToFile(result, Output + "/" + name + ".xml");
            File.WriteAllText(Output + "/" + name + ".done", $"Passed {result.PassCount}; failed {result.FailCount}; skipped {result.SkipCount}; " + DateTime.UtcNow.ToString("O"));
            SessionState.EraseString(Active);
            // The test runner restores its own temporary scene after this
            // callback. Restore the user's scene only after that cleanup.
            SessionState.SetFloat(Active + ".restoreAfter", (float)EditorApplication.timeSinceStartup + 3f);
        }
    }
#endif
}
