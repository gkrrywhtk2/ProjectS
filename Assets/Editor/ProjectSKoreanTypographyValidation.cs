#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;
using UnityEngine.Localization.Pseudo;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Offline captures of real UI copies. Never runs gameplay or saves the open scene / generated font caches.</summary>
[InitializeOnLoad]
public static class ProjectSKoreanTypographyValidation
{
    const string Request = "Library/KoreanTypography.request";
    public const string Output = "Docs/TypographyReferences/Implementation";
    [Serializable] public sealed class CaptureReport { public string phase, error; public List<Frame> frames = new(); public List<string> unresolvedControls = new(); }
    [Serializable] public sealed class Frame { public string name, locale, image; public List<TextResult> texts = new(); }
    [Serializable] public sealed class TextResult
    {
        public string path, text, role, font, horizontalAlignment, alignment;
        public string controlPath;
        public int lineCount;
        public float size, minimum, width, height, glyphWidth, glyphHeight;
        public float centerX, centerY, parentWidth, parentHeight;
        public bool overflow, truncated, boundsOverflow, metricBoundsOverflow, culled, rendered;
        public bool controlBoundsOverflow;
        public float controlWidth, controlHeight;
    }
    static double nextPoll;
    internal static bool Outside(Bounds bounds, Rect area) => bounds.min.x < area.xMin - 1
        || bounds.max.x > area.xMax + 1 || bounds.min.y < area.yMin - 1 || bounds.max.y > area.yMax + 1;

    internal static bool TryControlBounds(TMP_Text text, Bounds ink, out RectTransform control, out Bounds bounds)
    {
        var button = text.GetComponentInParent<Button>();
        control = button != null ? button.transform as RectTransform : null;
        bounds = default;
        if (control == null) return false;
        bool first = true;
        foreach (var corner in new[] { new Vector3(ink.min.x, ink.min.y), new Vector3(ink.min.x, ink.max.y),
            new Vector3(ink.max.x, ink.min.y), new Vector3(ink.max.x, ink.max.y) })
        {
            var point = control.InverseTransformPoint(text.transform.TransformPoint(corner));
            if (first) { bounds = new Bounds(point, Vector3.zero); first = false; }
            else bounds.Encapsulate(point);
        }
        return true;
    }

    [Serializable] sealed class SourceAuditInputs { public AssetInput[] assets; }
    [Serializable] sealed class AssetInput { public string path; }
    [MenuItem("Tools/ProjectS/Typography/Audit Button Label Containment")]
    public static void AuditButtonLabels() => AuditControls("control-audit-current");
    static void AuditControls(string phase)
    {
        var report = new CaptureReport { phase = phase };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var roots = scene.GetRootGameObjects().Select(r => (source: "Assets/Scenes/Main.unity", root: r)).ToList();
            var inputs = JsonUtility.FromJson<SourceAuditInputs>(File.ReadAllText(Output + "/source-audit-after.json"));
            foreach (var asset in inputs.assets.Where(a => a.path.EndsWith(".prefab", StringComparison.Ordinal)))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset.path);
                if (prefab != null) roots.Add((asset.path, prefab));
            }
            foreach (var entry in roots)
                foreach (var button in entry.root.GetComponentsInChildren<Button>(true))
                {
                    if (!button.GetComponentsInChildren<TMP_Text>(true).Any(t => t.GetComponent<UiTextStyle>() != null)) continue;
                    string path = entry.source + "::" + PathOf(button.transform);
                    var rect = (RectTransform)button.transform;
                    if (rect.rect.width < 1 || rect.rect.height < 1)
                    { report.unresolvedControls.Add(path); continue; }
                    foreach (string locale in new[] { "ko", "en", "ja" })
                        report.frames.Add(Render(button.gameObject, path, locale, phase, 1170, 600, false));
                }
        }
        catch (Exception e) { report.error = e.ToString(); throw; }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            const string directory = "Docs/TypographyReferences/MultilingualImplementation/ButtonContainment";
            Directory.CreateDirectory(directory);
            File.WriteAllText(directory + "/" + phase + ".json", JsonUtility.ToJson(report, true));
        }
        Debug.Log($"[Typography] Control containment: {report.frames.Count} localized control fixtures; {report.unresolvedControls.Count} unresolved source rectangles.");
    }
    static ProjectSKoreanTypographyValidation() => EditorApplication.update += Poll;
    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (!File.Exists(Request)) return;
        if (EditorApplication.isUpdating || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        string mode = File.ReadAllText(Request).Trim(); File.Delete(Request);
        try
        {
            if (mode == "refresh") AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            else if (mode == "cleanup-validation")
            {
                var scenes = Resources.FindObjectsOfTypeAll<Transform>().Select(t => t.gameObject.scene)
                    .Where(s => s.IsValid() && s.path == "Assets/Scenes/Main.unity" && EditorSceneManager.IsPreviewScene(s)).Distinct().ToArray();
                foreach (var scene in scenes) EditorSceneManager.ClosePreviewScene(scene);
                var active = SceneManager.GetActiveScene();
                if (active.path == "Assets/Tests/Editor/__TypographyFrameFixture.unity" || active.path.Length == 0 && (!active.isLoaded || active.rootCount == 0 || active.GetRootGameObjects().Any(g => g.name == "Rune inventory simulator")))
                    EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Single);
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Tests/Editor/__TypographyFrameFixture.unity") != null)
                    AssetDatabase.DeleteAsset("Assets/Tests/Editor/__TypographyFrameFixture.unity");
                LocalizationSettings.Instance = AssetDatabase.LoadAssetAtPath<LocalizationSettings>("Assets/_Locale/Localization Settings.asset");
                LocalizationSettings.Instance.ResetState();
                LocalizationSettings.SelectedLocale = AssetDatabase.LoadAssetAtPath<UnityEngine.Localization.Locale>("Assets/_Locale/English (en).asset");
                SessionState.SetBool("ProjectS.Typography.FrameTests.Prepared", false);
                SessionState.EraseString("ProjectS.Typography.FrameTests.Scenes");
                File.WriteAllText("Library/TypographySceneCleanup.txt", "Closed Main preview scenes owned by validation: " + scenes.Length);
            }
            else if (mode.StartsWith("control-audit-", StringComparison.Ordinal)) AuditControls(mode);
            else if (mode == "multi-final-validation")
            {
                Capture("multi-final"); Capture("multi-final-compact"); AuditInternational();
                File.WriteAllText(Output + "/localization-validation.json", JsonUtility.ToJson(ProjectSLocalizationValidator.Validate(), true));
                ProjectSKoreanTypographyTestRunner.Run();
            }
            else if (mode == "shield-copy")
            { ProjectSStageLocalizationInstaller.InstallShieldEggCopy(); ProjectSTypographyFontBuilder.Build(); }
            else if (mode == "build-fonts") ProjectSTypographyFontBuilder.Build();
            else if (mode == "setup")
            {
                ProjectSTypographyFontBuilder.PrepareKorean(UiTypographyTheme.Current);
                Capture("after");
            }
            else if (mode == "multi-setup") { ProjectSTypographyFontBuilder.PrepareInternational(UiTypographyTheme.Current); Capture("multi-pilot"); }
            else if (mode == "font-check")
            {
                var lines = new List<string>();
                lines.Add("Initialize=" + UnityEngine.TextCore.LowLevel.FontEngine.InitializeFontEngine());
                foreach (var font in new[] { UiTypographyTheme.Current.english.title, UiTypographyTheme.Current.english.body, UiTypographyTheme.Current.japanese.body })
                {
                    var path = AssetDatabase.GetAssetPath(font.sourceFontFile);
                    var importer = AssetImporter.GetAtPath(path) as TrueTypeFontImporter;
                    lines.Add(font.name + " source=" + path + " mode=" + font.atlasPopulationMode + " point=" + font.faceInfo.pointSize + " dynamic=" + font.sourceFontFile?.dynamic + " include=" + importer?.includeFontData
                        + " obj=" + UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(font.sourceFontFile, 40)
                        + " path=" + UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(Path.GetFullPath(path), 40));
                }
                foreach (var font in new[] { UiTypographyTheme.Current.english.title, UiTypographyTheme.Current.japanese.body })
                {
                    var loaded = typeof(TMP_FontAsset).GetMethod("LoadFontFace", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(font, null);
                    bool added = font.TryAddCharacters("ABC", out string missing);
                    lines.Add(font.name + " internalLoad=" + loaded + " tryAdd=" + added + " missing=" + missing
                        + " atlasID=" + font.atlasTexture.GetInstanceID() + " presetID=" + UiTypographyTheme.Current.GetMaterial(font, UiTextRole.Body, font.name.StartsWith("Sen") ? "en" : "ja").GetTexture(ShaderUtilities.ID_MainTex).GetInstanceID());
                }
                File.WriteAllLines("Docs/TypographyReferences/MultilingualImplementation/font-engine-check.txt", lines);
            }
            else if (mode == "pseudo") CapturePseudo();
            else if (mode == "global-audit") ProjectSGlobalTypographyAudit.Run();
            else if (mode == "multi-audit") AuditInternational();
            else if (mode == "tests") ProjectSKoreanTypographyTestRunner.Run();
            else if (mode == "play-tests") ProjectSKoreanTypographyTestRunner.RunPlayMode();
            else if (mode == "final")
            {
                Capture("after"); Capture("compact"); AuditResolved();
                ProjectSKoreanTypographyTestRunner.Run();
            }
            else if (mode == "audit") AuditResolved();
            else if (mode == "polish") { CapturePolish("polish-after"); CapturePolish("polish-compact"); }
            else if (mode == "polish2") { CaptureSecondPolish("polish2-after"); CaptureSecondPolish("polish2-compact"); }
            else if (mode == "dungeon-entry") { CaptureDungeonEntry("dungeon-entry"); CaptureDungeonEntry("dungeon-entry-compact"); }
            else if (mode == "sweep") { AuditLocalization(); Capture("sweep"); Capture("sweep-compact"); }
            else if (mode == "sweep-final")
            {
                AuditLocalization(); Capture("sweep"); Capture("sweep-compact");
                File.WriteAllText(Output + "/localization-validation.json", JsonUtility.ToJson(ProjectSLocalizationValidator.Validate(), true));
                ProjectSKoreanTypographyTestRunner.Run();
            }
            else if (mode == "coverage") AuditLocalization();
            else if (mode == "resource-bar-fit") CaptureResourceBarFit();
            else if (mode == "skill-frame-font") CaptureSkillFrameOriginalFont();
            else if (mode == "hero-purchase-sorting") CaptureHeroPurchaseSorting();
            else if (mode.StartsWith("hero-purchase-sorting-", StringComparison.Ordinal)) CaptureHeroPurchaseSorting(int.Parse(mode.Split('-').Last()));
            else if (mode == "validate-localization") File.WriteAllText(Output + "/localization-validation.json", JsonUtility.ToJson(ProjectSLocalizationValidator.Validate(), true));
            else Capture(mode);
        }
        catch (Exception e) { File.WriteAllText(Output + "/failure.txt", e.ToString()); Debug.LogException(e); }
    }
    static void CaptureHeroPurchaseSorting(int onlyHero = -1)
    {
        const string directory = "Logs/HeroPurchasePopupSorting/captures";
        Directory.CreateDirectory(directory);
        var sourceScene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var report = new CaptureReport { phase = "hero-purchase-sorting" };
        try
        {
            var source = sourceScene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HeroDetail>(true)).Single();
            for (int index = 0; index < source.skeletonAnimations.Length; index++)
            foreach (bool before in new[] { true, false })
            {
                if (onlyHero >= 0 && index != onlyHero) continue;
                int hero = index;
                report.frames.Add(Render(source.gameObject, "hero-" + hero + (before ? "-before" : "-after"), "en",
                    report.phase, 1170, 2532, imageDirectory: directory, preserveCanvasSorting: true, bind: copy =>
                    {
                        var detail = copy.GetComponent<HeroDetail>();
                        int purchases = 0;
                        detail.Open(new HeroDetailViewData { heroId = "sorting-preview", heroIndex = hero, displayName = "Hero",
                            hasEnoughPurchaseGem = true, level = 1, purchasePrice = 1000, progressText = "0/100",
                            attackSpeed = 110, criticalChance = 5, criticalDamage = 150 }, null, null, _ => purchases++);
                        detail.OpenPurchaseFinalCheck();
                        detail.ClosePurchaseFinalCheck();
                        if (detail.finalCheckUI.activeSelf) throw new InvalidOperationException("Close did not dismiss the purchase popup.");
                        detail.OpenPurchaseFinalCheck();
                        detail.ConfirmPurchaseCurrentHero();
                        if (purchases != 1 || detail.finalCheckUI.activeSelf)
                            throw new InvalidOperationException("Purchase callback / dismissal changed.");
                        detail.OpenPurchaseFinalCheck();
                        var popup = detail.finalCheckUI.GetComponent<Canvas>();
                        if (popup == null || !popup.overrideSorting || popup.sortingOrder != 100
                            || detail.finalCheckUI.GetComponent<GraphicRaycaster>() == null)
                            throw new InvalidOperationException("The authored final-check Canvas / raycaster is missing.");
                        foreach (var renderer in detail.skeletonAnimations.SelectMany(skeleton => skeleton.GetComponentsInChildren<Renderer>(true)))
                            if (renderer.sortingLayerID != popup.sortingLayerID || renderer.sortingOrder >= popup.sortingOrder)
                                throw new InvalidOperationException("A hero renderer is above the purchase popup.");
                        var skeleton = detail.skeletonAnimations[hero];
                        skeleton.Initialize(true); skeleton.Update(0); skeleton.LateUpdate();
                        if (!skeleton.gameObject.activeInHierarchy || skeleton.GetComponent<MeshFilter>().sharedMesh == null)
                            throw new InvalidOperationException("The character must render during the sorting comparison.");
                        if (before)
                        {
                            Object.DestroyImmediate(detail.finalCheckUI.GetComponent<GraphicRaycaster>());
                            Object.DestroyImmediate(popup);
                        }
                    }, afterRender: copy =>
                    {
                        if (before) return;
                        var detail = copy.GetComponent<HeroDetail>();
                        var popup = detail.finalCheckUI.GetComponent<Canvas>();
                        // Graphic.depth is available after the preview camera has rendered.
                        var events = new GameObject("Purchase raycast fixture", typeof(UnityEngine.EventSystems.EventSystem));
                        SceneManager.MoveGameObjectToScene(events, copy.scene);
                        try
                        {
                            foreach (var button in detail.finalCheckUI.GetComponentsInChildren<Button>(true)
                                .Where(button => button.gameObject.activeInHierarchy))
                            {
                                var rect = (RectTransform)button.transform;
                                var pointer = new UnityEngine.EventSystems.PointerEventData(events.GetComponent<UnityEngine.EventSystems.EventSystem>()) {
                                    position = RectTransformUtility.WorldToScreenPoint(popup.worldCamera, rect.TransformPoint(rect.rect.center)) };
                                var hits = new List<UnityEngine.EventSystems.RaycastResult>();
                                detail.finalCheckUI.GetComponent<GraphicRaycaster>().Raycast(pointer, hits);
                                if (!hits.Any(hit => hit.gameObject.transform.IsChildOf(button.transform)))
                                    throw new InvalidOperationException("Purchase popup button cannot receive raycasts: " + button.name);
                            }
                        }
                        finally { Object.DestroyImmediate(events); }
                    }));
            }
        }
        catch (Exception error) { report.error = error.ToString(); throw; }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sourceScene);
            File.WriteAllText("Logs/HeroPurchasePopupSorting/captures" + (onlyHero >= 0 ? "-" + onlyHero : "") + ".json", JsonUtility.ToJson(report, true));
        }
    }
    static void CaptureSkillFrameOriginalFont()
    {
        const string directory = "Logs/SkillFrameOriginalFont/captures";
        Directory.CreateDirectory(directory);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Skill/SkillPage/SkillFrame.prefab");
        var authored = source.GetComponent<SkillFrame>();
        var main = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var report = new CaptureReport { phase = "skill-frame-font" };
        try
        {
            var manager = main.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LocalizedFontManager>(true)).First();
            var definition = AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>("Assets/Scripts/Skill/SkillDatas/Shuriken/Skill0_Defintion.asset");
            foreach (string locale in new[] { "ko", "en", "ja", "pt-PT", "pt-BR" })
                foreach (var sample in new[] { (level: 1, exp: 0), (level: 12, exp: 101), (level: 100, exp: 0) })
                    report.frames.Add(Render(source, "skill-" + sample.level, locale, report.phase, 260, 360,
                        imageDirectory: directory, bind: copy =>
                        {
                            var frame = copy.GetComponent<SkillFrame>();
                            foreach (string code in new[] { "ko", "en", "ja", "pt-PT", "pt-BR", locale })
                            {
                                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                                copy.SetActive(false);
                                frame.Refresh(new SkillFrameViewData(definition,
                                    new SkillProgressData { isOwned = true, level = sample.level, exp = sample.exp }, null, 100, 0, 100));
                                copy.SetActive(true);
                                manager.ApplyFonts(copy.transform);
                                Check(frame);
                                var clone = Object.Instantiate(copy, copy.transform.parent, false);
                                try { manager.ApplyFonts(clone.transform); Check(clone.GetComponent<SkillFrame>()); }
                                finally { Object.DestroyImmediate(clone); }
                            }

                            void Check(SkillFrame actual)
                            {
                                if (actual.lv_Text.text != "LV." + sample.level
                                    || actual.slider_Text.text != (sample.level == 100 ? "MAX" : sample.exp + "/100"))
                                    throw new InvalidOperationException("SkillFrame numeric binding changed.");
                                CheckText(actual.lv_Text, authored.lv_Text);
                                CheckText(actual.slider_Text, authored.slider_Text);
                                if (actual.locked_Text.GetComponent<UiTextStyle>()?.Role != UiTextRole.Label)
                                    throw new InvalidOperationException("Skill unlock text must retain its localized role.");
                            }
                        }));
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(main);
            File.WriteAllText("Logs/SkillFrameOriginalFont/captures.json", JsonUtility.ToJson(report, true));
        }

        void CheckText(TMP_Text actual, TMP_Text original)
        {
            if (!IsLanguageIndependentSkillFrameValue(actual) || actual.GetComponent<LocalizeStringEvent>() != null
                || actual.font != original.font || actual.fontSharedMaterial != original.fontSharedMaterial
                || actual.enableAutoSizing != original.enableAutoSizing || actual.fontSizeMin != original.fontSizeMin
                || actual.fontSizeMax != original.fontSizeMax || actual.alignment != original.alignment
                || actual.characterSpacing != original.characterSpacing || actual.lineSpacing != original.lineSpacing
                || actual.rectTransform.anchorMin != original.rectTransform.anchorMin
                || actual.rectTransform.anchorMax != original.rectTransform.anchorMax
                || actual.rectTransform.anchoredPosition != original.rectTransform.anchoredPosition
                || actual.rectTransform.sizeDelta != original.rectTransform.sizeDelta)
                throw new InvalidOperationException("SkillFrame authored text changed: " + PathOf(actual.transform));
        }
        Debug.Log("[Typography] SkillFrame authored fonts: five locales, binding, reactivation and cloning verified.");
    }
    static void CaptureResourceBarFit()
    {
        const string directory = "Logs/ResourceBarAutoSize/captures";
        Directory.CreateDirectory(directory);
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var groups = main.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<RectTransform>(true))
            .Where(rect => rect.name == "Group_ResourceBar")
            .Where(rect => rect.GetComponentsInChildren<TMP_Text>(true).All(IsLanguageIndependentResourceBar)).ToArray();
        if (groups.Length != 5 || groups.Sum(group => group.GetComponentsInChildren<TMP_Text>(true).Length) != 14)
            throw new InvalidOperationException("The approved resource-bar scope must contain five groups and fourteen authored-font texts.");
        var manager = main.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<LocalizedFontManager>(true)).First();
        var recoveryText = main.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CurrencyManager>(true))
            .Single().topbar_Energe_RecoveryTime;
        var report = new CaptureReport { phase = "resource-bar-fit" };
        for (int i = 0; i < groups.Length; i++)
        {
            var group = groups[i];
            var originals = group.GetComponentsInChildren<TMP_Text>(true);
            foreach (string locale in new[] { "ko", "en", "ja", "pt-PT", "pt-BR" })
            foreach (bool longValue in new[] { false, true })
                report.frames.Add(Render(group.gameObject, "resource-" + i + (longValue ? "-long" : "-short"), locale,
                    "resource-bar-fit", 1170, 220, imageDirectory: directory, bind: copy =>
                    {
                        foreach (var original in originals)
                        {
                            var label = copy.transform.Find(AnimationUtility.CalculateTransformPath(original.transform, group)).GetComponent<TMP_Text>();
                            for (var node = label.transform; node != copy.transform; node = node.parent) node.gameObject.SetActive(true);
                            manager.ApplyFonts(label.transform);
                            if (label.font != original.font || label.fontSharedMaterial != original.fontSharedMaterial
                                || label.GetComponent<UiTextStyle>() != null || label.GetComponent<LocalizedFontIgnore>() == null)
                                throw new InvalidOperationException("Resource font ownership changed: " + PathOf(original.transform));
                            bool energy = original.text.Contains("/");
                            bool timer = original == recoveryText;
                            string shortSample = timer ? "00:35" : energy ? "19/30" : "2501";
                            string[] samples = timer ? new[] { "00:00", "00:35", "59:59", "99999999:59" }
                                : energy ? new[] { "0/30", "19/30", "9999999/30", "2147483647/30", "2147483647/2147483647" }
                                : new[] { "0", "2501", "9999999", "2147483647" };
                            float shortSize = 0;
                            foreach (string sample in samples.Concat(new[] { shortSample }))
                            {
                                label.text = sample; label.ForceMeshUpdate(true, true);
                                if (sample == shortSample && shortSize == 0) shortSize = label.fontSize;
                                if (label.isTextOverflowing || label.isTextTruncated || label.textInfo.lineCount != 1
                                    || !TryDrawingBounds(label, out var ink) || Outside(ink, label.rectTransform.rect))
                                    throw new InvalidOperationException("Resource value does not fit: " + PathOf(original.transform) + " = " + sample);
                                foreach (Transform sibling in label.transform.parent)
                                {
                                    if (original == recoveryText) continue; // This caption is authored below the value/icon row.
                                    if (!sibling.name.StartsWith("Icon_", StringComparison.Ordinal) || !sibling.TryGetComponent<Image>(out var icon)) continue;
                                    var corners = new Vector3[4]; icon.rectTransform.GetWorldCorners(corners);
                                    var minimum = new Vector2(float.MaxValue, float.MaxValue);
                                    var maximum = new Vector2(float.MinValue, float.MinValue);
                                    foreach (var corner in corners)
                                    {
                                        Vector2 point = label.rectTransform.InverseTransformPoint(corner);
                                        minimum = Vector2.Min(minimum, point); maximum = Vector2.Max(maximum, point);
                                    }
                                    if (ink.min.x < maximum.x && ink.max.x > minimum.x && ink.min.y < maximum.y && ink.max.y > minimum.y)
                                        throw new InvalidOperationException("Resource digits overlap their icon: " + PathOf(original.transform) + " = " + sample);
                                }
                            }
                            if (!Mathf.Approximately(shortSize, label.fontSize))
                                throw new InvalidOperationException("Short resource value did not recover its font size.");
                            label.text = timer ? "00:35" : energy ? (longValue ? "2147483647/30" : "19/30")
                                : longValue ? "2147483647" : "2501";
                        }
                    }));
        }
        File.WriteAllText("Logs/ResourceBarAutoSize/captures.json", JsonUtility.ToJson(report, true));
        Debug.Log("[ResourceBar] Validated " + groups.Length + " authored groups across five locales, integer/energy/timer extremes and short-value recovery.");
    }
    // Called only by the dedicated Play Mode test assembly on Unity's player loop.
    public static System.Collections.IEnumerator CaptureRuneInventoryPlayerScreens()
    {
        var previous = LocalizationSettings.SelectedLocale;
        var canvasObject = new GameObject("Rune inventory simulator", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.SetActive(false);
        try
        {
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532);
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
            try
            {
                var source = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                    .Single(t => PathOf(t) == "UIRoot/Canvas/Hero_HomeAndRune");
                foreach (string code in new[] { "ko", "en", "ja" })
                {
                    LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                    var copy = Object.Instantiate(source.gameObject, canvasObject.transform, false); copy.name = "Rune snapshot " + code;
                    foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                        if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)) behaviour.enabled = false;
                    Localize(copy, code); Samples(copy, "rune-inventory", code);
                    foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                    foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                        if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)
                            && !(behaviour is LocalizeStringEvent)) Object.DestroyImmediate(behaviour);
                    copy.SetActive(false);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
            canvasObject.SetActive(true);
            const string directory = "Docs/TypographyReferences/MultilingualImplementation/ButtonContainment";
            Directory.CreateDirectory(directory);
            foreach (string code in new[] { "ko", "en", "ja" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(code);
                foreach (Transform child in canvasObject.transform) child.gameObject.SetActive(false);
                var copy = canvasObject.transform.Find("Rune snapshot " + code).gameObject; copy.SetActive(true);
                Localize(copy, code);
                foreach (var style in copy.GetComponentsInChildren<UiTextStyle>(true)) style.Apply(code);
                yield return null; yield return null;
                Canvas.ForceUpdateCanvases();
                var text = copy.GetComponentsInChildren<TMP_Text>(true).Single(t => t.name == "Text_Fusion");
                text.ForceMeshUpdate(true, true);
                if (!TryDrawingBounds(text, out var ink) || !TryControlBounds(text, ink, out var control, out var controlInk) || Outside(controlInk, control.rect))
                    throw new InvalidOperationException("Rune inventory control overflow: " + code);
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (shot == null) throw new InvalidOperationException("No Simulator backbuffer: " + code);
                try { File.WriteAllBytes(directory + "/rune-inventory-simulator-" + code + ".png", shot.EncodeToPNG()); }
                finally { Object.DestroyImmediate(shot); }
            }
        }
        finally { Object.DestroyImmediate(canvasObject); LocalizationSettings.SelectedLocale = previous; }
    }

    [MenuItem("Tools/ProjectS/Typography/Capture Expanded English UI")]
    public static void CapturePseudo()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var report = new CaptureReport { phase = "pseudo-en" };
        Directory.CreateDirectory(Output + "/pseudo-en");
        try
        {
            var objects = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
            foreach (string name in new[] { "Home_Basic", "ContentsPage", "Settings" })
                report.frames.Add(Render(objects.First(t => t.name == name).gameObject, name, "en", "pseudo-en", 1170, 2532));
            report.frames.Add(Render(objects.Select(t => t.GetComponent<SelectLevel_DailyDungeon>()).First(t => t != null).gameObject, "dungeon-entry", "en", "pseudo-en", 1170, 2532));
            File.WriteAllText(Output + "/pseudo-en-captures.json", JsonUtility.ToJson(report, true));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
    [MenuItem("Tools/ProjectS/Typography/Capture Korean UI")]
    public static void CaptureAfter() => Capture("after");

    static void CaptureDungeonEntry(string phase)
    {
        Directory.CreateDirectory(Output + "/" + phase);
        var report = new CaptureReport { phase = phase };
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var source = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<SelectLevel_DailyDungeon>(true)).Single();
        var binding = source.selectLevel.playbuttonvisual.start.GetComponent<LocalizeStringEvent>();
        if (binding == null || binding.StringReference.TableEntryReference.Key != "stage.enter")
            throw new InvalidOperationException("Daily dungeon action must bind the Stage/stage.enter table entry.");
        int height = phase.EndsWith("compact", StringComparison.Ordinal) ? 2080 : 2532;
        foreach (string locale in phase.EndsWith("compact", StringComparison.Ordinal) ? new[] { "ko" } : new[] { "ko", "en", "ja" })
            report.frames.Add(Render(source.gameObject, "dungeon-entry", locale, phase, 1170, height));
        File.WriteAllText(Output + "/" + phase + "-captures.json", JsonUtility.ToJson(report, true));
    }

    static void CaptureSecondPolish(string phase)
    {
        Directory.CreateDirectory(Output + "/" + phase);
        var report = new CaptureReport { phase = phase };
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var all = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        int height = phase.EndsWith("compact", StringComparison.Ordinal) ? 2080 : 2532;
        foreach (var item in new[] {
            ("Popup_Mailbox_List", "mailbox-empty"), ("Mission_List", "quest-remaining"),
            ("Mission_List", "quest-remaining-long"), ("ContentsPage", "dungeons"),
            ("Reward_Open", "reward-page"), ("TOP_Slider", "battle-hud") })
        {
            var source = all.First(t => t.name == item.Item1);
            report.frames.Add(Render(source.gameObject, item.Item2, "ko", phase, 1170, height));
        }
        File.WriteAllText(Output + "/" + phase + "-captures.json", JsonUtility.ToJson(report, true));
    }

    static void CapturePolish(string phase)
    {
        Directory.CreateDirectory(Output + "/" + phase);
        var report = new CaptureReport { phase = phase };
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var all = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        int height = phase.EndsWith("compact", StringComparison.Ordinal) ? 2080 : 2532;
        foreach (var item in new[] {
            ("UIRoot/Canvas/AbilityPage/SkillInfoUI", "skill-detail"),
            ("UIRoot/Canvas/AbilityPage/SkillInfoUI", "skill-detail-upgrade"),
            ("UIRoot/Canvas/ContentsPage", "dungeons"),
            ("UIRoot/Canvas/Shop/Scroll View/Viewport/Content/Box", "shop-boxes"),
            ("UIRoot/Canvas/InGameCanvas/TOP_Slider", "battle-hud") })
        {
            var source = all.First(t => PathOf(t) == item.Item1);
            report.frames.Add(Render(source.gameObject, item.Item2, "ko", phase, 1170, item.Item2 == "shop-boxes" ? 1200 : height));
        }
        var popup = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Stage/Result/Popup_SkillInfo.prefab");
        report.frames.Add(Render(popup, "skill-popup", "ko", phase, 1170, 1500));
        File.WriteAllText(Output + "/" + phase + "-captures.json", JsonUtility.ToJson(report, true));
    }

    public static void Capture(string phase)
    {
        bool isolated = phase.StartsWith("multi-", StringComparison.Ordinal);
        var sourceScene = isolated ? EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity")
            : SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        try { CaptureScene(phase, sourceScene); }
        finally { if (isolated && sourceScene.IsValid()) EditorSceneManager.ClosePreviewScene(sourceScene); }
    }

    static void CaptureScene(string phase, Scene main)
    {
        Directory.CreateDirectory(Output + "/" + phase);
        var report = new CaptureReport { phase = phase };
        if (!main.isLoaded) throw new InvalidOperationException("Open Main for captures.");
        var all = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).ToArray();
        File.WriteAllLines(Output + "/hierarchy.txt", all.Select(PathOf));
        foreach (string locale in phase.StartsWith("multi-", StringComparison.Ordinal) ? new[] { "ko", "en", "ja" }
            : phase == "regression" ? new[] { "en", "ja" } : new[] { "ko" })
        {
            foreach (string name in new[] { "Home_Basic", "Shop", "PauseSafeArea", "Play_Result", "Hero_HomeAndRune", "Popup_Mailbox_List", "TOP_Slider", "BossStageEntry", "Settings", "Daily_Bonus_7Day", "Mission_List", "Popup_EnergyPurchase", "Popup_ShopBoxDropInfo", "AbilityPage", "Hero_Detail", "Inventory_Fusion", "Equipment", "World_Dungeon_List", "Stages", "ContentsPage", "BossRanking", "Reward_Open", "Reward_NormalBox", "Reward_Chest_Special", "DataResetConfirmUI", "DataResetCompleteUI", "SellUI", "GlobalStat_PopUp", "Popup_Toast", "Character_Skill", "SkillInfoUI" })
            {
                var source = all.FirstOrDefault(t => PathOf(t) == "UIRoot/Canvas/" + name)
                    ?? all.FirstOrDefault(t => t.name == name);
                if (source == null) continue;
                report.frames.Add(Render(source.gameObject, name, locale, phase, 1170, phase.EndsWith("compact", StringComparison.Ordinal) ? 2080 : 2532));
            }
            foreach (var item in new[] {
                ("Assets/Prefabs/ConfirmUI.prefab", "confirm", 1170, 1500),
                ("Assets/Scripts/UI/SelectEvent/RandomSkillFrame.prefab", "skill-choice", 1170, 900),
                ("Assets/Resources/UI/PlayerPublicProfilePopup.prefab", "profile", 1170, 2532),
                ("Assets/Scripts/Hero/CardUI/List_Blue(Clone).prefab", "hero-card-stress", 1170, 700),
                ("Assets/Scripts/UI/Mail/ListFrame03_Yellow.prefab", "mail-row-stress", 1170, 600),
                ("Assets/Scripts/Rune/RuneInfo_Inven.prefab", "rune-detail", 1170, 1600),
                ("Assets/Scripts/Skill/SkillPage/SkillInfo/SkillStat.prefab", "skill-stat-stress", 1170, 400),
                ("Assets/Scripts/Stage/Result/ItemFrame02_Basic_OffWhite.prefab", "reward-stress", 500, 500),
                ("Assets/Prefabs/UI/DamageFont_Root.prefab", "combat-world", 800, 400),
                ("Assets/Scripts/UI/BoxDamage/BoxDamageText.prefab", "combat-hud", 600, 400),
                ("Assets/Scripts/Shop/ShopBox/ShopBoxDropInfoPopup.prefab", "drop-info", 1170, 2532) })
            {
                var source = AssetDatabase.LoadAssetAtPath<GameObject>(item.Item1);
                if (source != null) report.frames.Add(Render(source, item.Item2, locale, phase, item.Item3, item.Item4));
            }
            if (phase.StartsWith("sweep", StringComparison.Ordinal) || phase.StartsWith("multi-", StringComparison.Ordinal))
            {
                var reward = all.Select(t => t.GetComponent<ItemReward_Popup>()).First(t => t != null);
                var monster = all.Select(t => t.GetComponent<MonsterPopupUI>()).First(t => t != null);
                int height = phase.EndsWith("compact", StringComparison.Ordinal) ? 2080 : 2532;
                report.frames.Add(Render(reward.gameObject, "reward-key-info", locale, phase, 1170, height));
                report.frames.Add(Render(monster.gameObject, "boss-name-info", locale, phase, 1170, height));
                if (phase.StartsWith("multi-", StringComparison.Ordinal))
                {
                    report.frames.Add(Render(monster.gameObject, "shield-monster-info", locale, phase, 1170, height));
                    var skillView = all.First(t => PathOf(t) == "UIRoot/Canvas/AbilityPage/SkillInfoUI");
                    foreach (var skill in AssetDatabase.FindAssets("t:SkillDefinitionSO")
                        .Select(g => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g))))
                        report.frames.Add(Render(skillView.gameObject, "skill-actual-" + skill.SkillId, locale, phase, 1170, height));
                    var dungeon = all.Select(t => t.GetComponent<SelectLevel_DailyDungeon>()).First(t => t != null);
                    report.frames.Add(Render(dungeon.gameObject, "dungeon-entry", locale, phase, 1170, height));
                    report.frames.Add(Render(all.First(t => PathOf(t) == "UIRoot/Canvas/Hero_HomeAndRune").gameObject, "rune-inventory", locale, phase, 1170, height));
                    var fusionResult = all.Select(t => t.GetComponent<RuneFusion_ResultPage>()).First(t => t != null);
                    report.frames.Add(Render(fusionResult.gameObject, "rune-fusion-result", locale, phase, 1170, height));
                    foreach (var item in new[] { ("Reward_Open", "reward-page"), ("Mission_List", "quest-remaining-long"), ("Popup_Mailbox_List", "mailbox-empty"), ("TOP_Slider", "battle-hud") })
                        report.frames.Add(Render(all.First(t => t.name == item.Item1).gameObject, item.Item2, locale, phase, 1170, height));
                }
            }
        }
        File.WriteAllText(Output + "/" + phase + "-captures.json", JsonUtility.ToJson(report, true));
        Debug.Log("[KoreanTypography] Captured " + report.frames.Count + " real UI copies: " + phase);
    }

    internal static Frame Render(GameObject source, string name, string locale, string phase, int width, int height,
        bool saveImage = true, Action<GameObject> bind = null, string imageDirectory = null, bool preserveCanvasSorting = false,
        Action<GameObject> afterRender = null)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        var previousLocale = LocalizationSettings.SelectedLocale;
        var pseudo = phase == "pseudo-en" ? ProjectSGlobalTypographyAudit.CreateLayoutPseudoLocale() : null;
        LocalizationSettings.SelectedLocale = pseudo != null ? pseudo : LocalizationSettings.AvailableLocales.GetLocale(locale);
        RenderTexture target = null; Texture2D image = null; var previous = RenderTexture.active;
        var result = new Frame { name = name, locale = locale, image = (imageDirectory ?? Output + "/" + phase) + "/" + name + "-" + locale + ".png" };
        try
        {
            var cameraObject = new GameObject("Typography camera", typeof(Camera));
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            var camera = cameraObject.GetComponent<Camera>(); camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.08f, .09f, .14f);
            camera.orthographic = true; camera.orthographicSize = height / 2f;
            if (name == "combat-world") camera.orthographicSize = 5;
            camera.transform.position = new Vector3(0, 0, -100);
            camera.nearClipPlane = .1f; camera.farClipPlane = 1000;
            if (saveImage) { target = new RenderTexture(width, height, 24); camera.targetTexture = target; }
            var canvasObject = new GameObject("Typography canvas", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvasObject, preview);
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
            if (preserveCanvasSorting) canvas.sortingLayerID = source.GetComponentInParent<Canvas>(true).rootCanvas.sortingLayerID;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            canvasObject.SetActive(false);
            var copy = Object.Instantiate(source, canvas.transform, false);
            foreach (var behaviour in copy.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is UnityEngine.EventSystems.UIBehaviour) && !(behaviour is UiTextStyle)) behaviour.enabled = false;
            foreach (var animator in copy.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
            foreach (var nested in copy.GetComponentsInChildren<Canvas>(true))
            {
                nested.renderMode = RenderMode.WorldSpace;
                if (preserveCanvasSorting) nested.worldCamera = camera;
                else nested.overrideSorting = false;
            }
            if (copy.transform is RectTransform rect && source.transform is RectTransform original)
            {
                Vector2 size = original.rect.size;
                // A preview scene has no live screen canvas to resolve a stretch root.
                // Supply the same viewport that owns it in the actual game.
                if (size.x < 1) size.x = width;
                if (size.y < 1) size.y = height;
                // Layout-driven prefabs receive these bounds from their actual grid/row parent.
                if (name == "hero-card-stress") size = new Vector2(214, 294);
                if (name == "skill-stat-stress") size = new Vector2(397, 120);
                if (name == "reward-stress") size = new Vector2(185, 192);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                if ((phase.EndsWith("compact", StringComparison.Ordinal) || phase.StartsWith("sweep", StringComparison.Ordinal)) && size.y > 2000 && size.x > 1000) size = new Vector2(width, height);
                rect.sizeDelta = size; rect.anchoredPosition = Vector2.zero;
            }
            copy.SetActive(true); canvasObject.SetActive(true);
            foreach (var cg in copy.GetComponents<CanvasGroup>()) cg.alpha = 1f;
            Localize(copy, locale);
            Samples(copy, name, locale);
            bind?.Invoke(copy);
            foreach (var style in copy.GetComponentsInChildren<UiTextStyle>(true))
            {
                // Preserve the actual OnEnable -> grid sizing order for newly generated reward cards.
                if (name == "reward-page" && style.GetComponentInParent<ItemFrameData>() != null) continue;
                if (phase == "before") ApplyBefore(style, locale);
                else style.Apply(locale);
            }
            Canvas.ForceUpdateCanvases();
            foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true))
            {
                if (!text.gameObject.activeInHierarchy) continue;
                text.ForceMeshUpdate(true, true);
                var metricBounds = text.textBounds; var area = text.rectTransform.rect;
                bool rendered = TryDrawingBounds(text, out var bounds) && text.color.a > .001f
                    && (text.canvasRenderer == null || text.canvasRenderer.GetInheritedAlpha() > .001f);
                bool hasControl = TryControlBounds(text, bounds, out var control, out var controlBounds);
                var controlRect = control != null ? control.rect : default;
                var center = canvas.transform.InverseTransformPoint(text.transform.TransformPoint(bounds.center));
                var parentArea = (text.transform.parent as RectTransform)?.rect ?? default;
                result.texts.Add(new TextResult {
                    path = PathOf(text.transform), text = text.text, role = text.GetComponent<UiTextStyle>()?.Role.ToString() ?? "Unassigned",
                    font = text.font != null ? text.font.name : "null", horizontalAlignment = text.horizontalAlignment.ToString(),
                    alignment = text.alignment.ToString(), lineCount = text.textInfo.lineCount,
                    size = text.fontSize, minimum = text.fontSizeMin,
                    width = text.rectTransform.rect.width, height = text.rectTransform.rect.height,
                    glyphWidth = bounds.size.x, glyphHeight = bounds.size.y,
                    centerX = center.x, centerY = center.y, parentWidth = parentArea.width, parentHeight = parentArea.height,
                    culled = text.canvasRenderer != null && text.canvasRenderer.cull,
                    rendered = rendered,
                    controlPath = control != null ? PathOf(control) : null,
                    controlWidth = controlRect.width, controlHeight = controlRect.height,
                    controlBoundsOverflow = rendered && hasControl && Outside(controlBounds, controlRect),
                    metricBoundsOverflow = text.textInfo.characterCount > 0 && metricBounds.size.x >= 0 && (metricBounds.min.x < area.xMin - 1 || metricBounds.max.x > area.xMax + 1 || metricBounds.min.y < area.yMin - 1 || metricBounds.max.y > area.yMax + 1),
                    boundsOverflow = rendered && (bounds.min.x < area.xMin - 1 || bounds.max.x > area.xMax + 1 || bounds.min.y < area.yMin - 1 || bounds.max.y > area.yMax + 1),
                    overflow = text.isTextOverflowing, truncated = text.isTextTruncated });
            }
            if (saveImage)
            {
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                File.WriteAllBytes(result.image, image.EncodeToPNG());
            }
            else result.image = null;
            afterRender?.Invoke(copy);
        }
        finally
        {
            RenderTexture.active = previous; EditorSceneManager.ClosePreviewScene(preview);
            LocalizationSettings.SelectedLocale = previousLocale;
            if (target != null) { target.Release(); Object.DestroyImmediate(target); }
            if (image != null) Object.DestroyImmediate(image);
            if (pseudo != null) Object.DestroyImmediate(pseudo);
        }
        return result;
    }

    // TMP textBounds uses each face's ascender/descender, including empty line space.
    // Measure visible glyph metrics plus the actual SDF effect separately; retain the
    // metric result above so a font's generous line box is not confused with clipped ink.
    internal static bool TryDrawingBounds(TMP_Text text, out Bounds bounds)
    {
        bounds = default; bool any = false;
        for (int i = 0; i < text.textInfo.characterCount; i++)
        {
            var ch = text.textInfo.characterInfo[i];
            if (!ch.isVisible || ch.textElement?.glyph == null) continue;
            var metrics = ch.textElement.glyph.metrics;
            var material = text.textInfo.meshInfo[ch.materialReferenceIndex].material;
            float padding = 0;
            if (material != null && material.HasProperty(ShaderUtilities.ID_GradientScale))
                padding = (Mathf.Max(0, material.GetFloat(ShaderUtilities.ID_FaceDilate))
                    + material.GetFloat(ShaderUtilities.ID_OutlineWidth))
                    * material.GetFloat(ShaderUtilities.ID_GradientScale) * ch.scale * .5f
                    * (material.HasProperty(ShaderUtilities.ID_ScaleRatio_A) ? material.GetFloat(ShaderUtilities.ID_ScaleRatio_A) : 1);
            var min = new Vector3(ch.origin + metrics.horizontalBearingX * ch.scale - padding,
                ch.baseLine + (metrics.horizontalBearingY - metrics.height) * ch.scale - padding, 0);
            var max = new Vector3(ch.origin + (metrics.horizontalBearingX + metrics.width) * ch.scale + padding,
                ch.baseLine + metrics.horizontalBearingY * ch.scale + padding, 0);
            if (!any) { bounds = new Bounds(min, Vector3.zero); any = true; }
            bounds.Encapsulate(min); bounds.Encapsulate(max);
        }
        return any;
    }

    internal static void Localize(GameObject root, string locale)
    {
        var selected = LocalizationSettings.SelectedLocale is PseudoLocale ? LocalizationSettings.SelectedLocale : LocalizationSettings.AvailableLocales.GetLocale(locale);
        foreach (var entry in root.GetComponentsInChildren<LocalizeStringEvent>(true))
        {
            if (entry.StringReference.IsEmpty) continue;
            try
            {
                // These are isolated copies: runtime-only persistent callbacks must also run in this editor capture.
                for (int i = 0; i < entry.OnUpdateString.GetPersistentEventCount(); i++)
                    if (entry.OnUpdateString.GetPersistentListenerState(i) != UnityEngine.Events.UnityEventCallState.Off)
                        entry.OnUpdateString.SetPersistentListenerState(i, UnityEngine.Events.UnityEventCallState.EditorAndRuntime);
                entry.StringReference.LocaleOverride = selected;
                entry.OnUpdateString.Invoke(entry.StringReference.GetLocalizedString());
            }
            catch { /* Smart strings with runtime arguments are populated by their owning view. */ }
        }
    }
    internal static void Samples(GameObject root, string name, string locale)
    {
        bool ko = locale == "ko", ja = locale == "ja";
        if (name == "rune-inventory")
        {
            var runePage = root.GetComponentInChildren<RunePage>(true);
            runePage.gameObject.SetActive(true);
            foreach (Transform sibling in runePage.transform.parent)
                if (sibling != runePage.transform && sibling.name != "MenuBar") sibling.gameObject.SetActive(false);
            typeof(RunePage).GetMethod("RefreshSortButtonText", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(runePage, null);
        }
        if (name == "rune-fusion-result")
            root.GetComponent<RuneFusion_ResultPage>().Open(AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:RuneData").First())), null);
        if (name == "Popup_ShopBoxDropInfo" || name == "drop-info")
            root.GetComponent<ShopBoxDropInfoPopup>()?.Refresh();
        if (name == "reward-key-info") root.GetComponent<ItemReward_Popup>().Open(AssetDatabase.LoadAssetAtPath<RewardItemData>("Assets/Scripts/Stage/Result/RewardsItem/Gold/RewardItem_DungeonKey.asset"));
        if (name == "shield-monster-info") root.GetComponent<MonsterPopupUI>().Open(AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/Boss_SD.asset"));
        if (name == "boss-name-info") root.GetComponent<MonsterPopupUI>().Open(AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/BossSeason01_Bos04.asset"));
        if (name == "Daily_Bonus_7Day")
        {
            var daily = root.GetComponentInChildren<DailyLoginBonus>(true);
            if (daily != null) typeof(DailyLoginBonus).GetMethod("RefreshView", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(daily, null);
        }
        if (name == "Settings") root.GetComponentInChildren<SettingUI>(true)?.RefreshLanguage(LocalizationSettings.SelectedLocale);
        if (name == "dungeon-entry")
        {
            var dungeon = root.GetComponent<SelectLevel_DailyDungeon>();
            var profile = AssetDatabase.LoadAssetAtPath<StageSpawnProfile>(AssetDatabase.GUIDToAssetPath("8b73491e93234d8489fb9e67677e475a"));
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(SelectLEVEL).GetMethod("RefreshLevelName", flags).Invoke(dungeon.selectLevel, new object[] { profile });
            typeof(SelectLEVEL).GetMethod("RefreshDifficultyLabel", flags).Invoke(dungeon.selectLevel, new object[] { profile });
            typeof(SelectLevel_DailyDungeon).GetMethod("RefreshExpectedRewards", flags).Invoke(dungeon, new object[] { profile });
            dungeon.keyCost.text = "1"; dungeon.recommendedCP.text = "100";
            dungeon.selectLevel.playbuttonvisual.Refresh(true);
            foreach (var animator in root.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        }
        if (name == "mailbox-empty")
        {
            var mail = root.GetComponentInChildren<MailUI>(true);
            var previous = LocalizationSettings.SelectedLocale;
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            try
            {
                typeof(MailUI).GetMethod("ShowStatus", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(mail, new object[] { "mail.empty", "No mail yet." });
            }
            finally { LocalizationSettings.SelectedLocale = previous; }
        }
        if (name.StartsWith("quest-remaining", StringComparison.Ordinal))
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                if (PathOf(text.transform).Contains("BorderFrame_Oval46_Timer"))
                {
                    if (text.GetComponent<UiTextStyle>()?.Role == UiTextRole.Numeric)
                        text.text = name.EndsWith("long", StringComparison.Ordinal) ? "23h 59m 59s" : "7h 48m 44s";
                    else text.gameObject.SetActive(false);
                }
        if (name == "reward-page")
        {
            var catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
            var data = AssetDatabase.FindAssets("t:RewardItemData").Select(g => AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
            var gold = data.First(t => t.ItemType == RewardItemType.Gold);
            var piece = data.First(t => t.ItemType == RewardItemType.SkillPiece && t.SkillDefinition != null && t.SkillDefinition.SkillId == 0);
            root.SetActive(false);
            var view = root.AddComponent<MailRewardOpenView>(); view.enabled = false;
            var previous = LocalizationSettings.SelectedLocale;
            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
            try { view.Show(new[] { new RewardItemStack(gold, 1000), new RewardItemStack(piece, 50) }, catalog.RewardItemFramePrefab); }
            finally { LocalizationSettings.SelectedLocale = previous; }
            foreach (var animator in root.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        }
        if (ko && name.StartsWith("skill-detail", StringComparison.Ordinal))
        {
            var skill = root.GetComponentInChildren<SkillInfo>(true);
            if (skill != null)
            {
                skill.gameObject.SetActive(true);
                skill.skill_Name.text = "수리검"; skill.skill_LV.text = "LV.1";
                skill.skill_Desc.text = "수리검으로 대상을 공격합니다.";
                foreach (var stat in skill.skillStats) stat.Hide();
                skill.skillStats[0].Refresh("피해량", "143", name.EndsWith("upgrade", StringComparison.Ordinal) ? "+25" : null);
                skill.skillStats[1].Refresh("관통력", "0회");
                skill.skillStats[2].Refresh("쿨타임", "2.0초");
            }
        }
        if (ko && name == "skill-popup")
        {
            Set(root, "Text_Title", "수리검"); Set(root, "Text_Info", "수리검으로 대상을 공격합니다.");
            var source = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity").GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<SkillInfo>(true)).FirstOrDefault();
            var icon = root.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name == "Image");
            if (source != null && icon != null) icon.sprite = source.skillIcon.sprite;
            var border = root.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.name == "Border");
            if (source != null && border != null) border.color = source.skillBorder.color;
        }
        if (name == "battle-hud" || name == "TOP_Slider")
        {
            var hud = root.GetComponent<InGameTopSlider>();
            if (hud != null) { hud.stage_Name.text = (ko ? "시작의 숲" : ja ? "始まりの森" : "Forest of Beginnings") + " Lv1"; hud.lv.text = "0/20"; hud.game_Timer.text = "00:21"; }
            var speed = root.GetComponentInChildren<GameSpeedButton>(true);
            if (speed != null && speed.value != null) speed.value.text = "1.0";
        }
        if (ko && name == "shop-boxes")
        {
            var manager = root.GetComponentInChildren<ShopBoxManager>(true);
            if (manager != null) { manager.normalBox_ButtonText.text = "x80"; manager.epicBox_ButtonText.text = "x300"; }
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                if (text.text == "FREE" || text.text == "Free") text.text = "무료";
            int index = 0;
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                if (text.GetComponentInParent<Button>() != null && text.text.StartsWith("x", StringComparison.Ordinal))
                {
                    text.text = index++ == 0 ? "x80" : "x300";
                    foreach (Transform child in text.transform.parent)
                        if (child != text.transform && child.TryGetComponent<Image>(out var icon))
                            icon.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("e0940f4e599044730b69eb2f0af6617d"));
                }
        }
        if (name.StartsWith("combat-", StringComparison.Ordinal))
            foreach (var text in root.GetComponentsInChildren<TMP_Text>(true)) { text.text = "9,999"; text.color = Color.yellow; }
        if (name == "Hero_HomeAndRune")
        {
            var parent = root.transform.Find("ScrollRect/Viewport/Content");
            var prefab = AssetDatabase.LoadAssetAtPath<HeroHome_HeroCard>("Assets/Scripts/Hero/CardUI/List_Blue(Clone).prefab");
            if (prefab != null && parent != null)
            {
                var previous = LocalizationSettings.SelectedLocale;
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
                try
                {
                    if (prefab != null && parent != null)
                        foreach (string guid in AssetDatabase.FindAssets("t:HeroData").Take(8))
                        {
                            var data = AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(guid));
                            var card = Object.Instantiate(prefab, parent, false);
                            card.enabled = false;
                            foreach (var animator in card.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
                            card.Init(data, new HeroProgressData { heroId = data.HeroId, isOwned = true, level = 99, exp = 99999 }, 100000, 100);
                        }
                }
                finally { LocalizationSettings.SelectedLocale = previous; }
            }
        }
        if (name == "confirm")
        {
            Set(root, "Top/Text_Title", ko ? "종료" : ja ? "終了" : "QUIT");
            Set(root, "Text_Info", ko ? "이 전투의 보상을 받을 수 없습니다. 그래도 로비로 돌아가시겠습니까?" : ja ? "このバトルの報酬は獲得できません。ロビーに戻りますか？" : "You will not receive rewards for this battle. Return to the lobby?");
            Set(root, "Confirm/Text (TMP)", ko ? "확인" : ja ? "確認" : "CONFIRM");
            Set(root, "Cancel/Text (TMP)", ko ? "취소" : ja ? "キャンセル" : "CANCEL");
        }
        if (name == "skill-choice")
        {
            Set(root, "Text_Title", ko ? "물리 관통 III" : ja ? "物理貫通 III" : "PHYSICAL PIERCE III");
            Set(root, "Text_Info", ko ? "모든 영웅의 물리 관통이 20% 증가합니다." : ja ? "すべての英雄の物理貫通が20%増加します。" : "All heroes gain 20% physical pierce.");
        }
        if (name == "Inventory_Fusion")
        {
            var popup = root.GetComponentInChildren<RuneFusion_Popup>(true);
            var runes = AssetDatabase.FindAssets("t:RuneData").Select(g => AssetDatabase.LoadAssetAtPath<RuneData>(AssetDatabase.GUIDToAssetPath(g))).Where(r => r != null).OrderBy(r => r.RuneId).ToArray();
            if (popup != null && runes.Length > 0)
                popup.RefreshIngredients(runes[0], runes.Skip(1).FirstOrDefault(), null);
        }
        if (name.StartsWith("skill-actual-", StringComparison.Ordinal))
        {
            int id = int.Parse(name.Substring("skill-actual-".Length));
            var definition = AssetDatabase.FindAssets("t:SkillDefinitionSO").Select(g => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(g))).First(s => s.SkillId == id);
            var view = root.GetComponentInChildren<SkillInfo>(true); view.gameObject.SetActive(true);
            view.Refresh(new SkillFrameViewData(definition, new SkillProgressData { isOwned = true, level = 1, exp = 250 }, null, 300, 3000, 100));
        }
        if (name == "SkillInfoUI")
        {
            var skill = root.GetComponentInChildren<SkillInfo>(true);
            if (skill != null)
            {
                skill.gameObject.SetActive(true);
                skill.skill_Name.text = ko ? "강화된 폭발 화염구" : ja ? "強化された爆発火球" : "Enhanced Explosive Fireball";
                skill.skill_Desc.text = ko ? "거대한 화염구를 발사하여 범위 안의 모든 적에게 피해를 줍니다. 폭발 범위와 공격력이 증가합니다." : ja ? "巨大な火球を発射し、範囲内の敵すべてにダメージを与えます。爆発範囲と攻撃力が増加します。" : "Launches a giant fireball that damages all enemies in range. Explosion radius and attack power increase.";
                foreach (var stat in skill.skillStats) stat.Refresh(ko ? "치명타 피해량" : ja ? "クリティカルダメージ増加" : "Critical Damage Increase", "999.9%", "+999.9%");
            }
        }
        if (name.EndsWith("-stress", StringComparison.Ordinal))
        {
            if (name == "hero-card-stress")
            {
                var data = AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:HeroData").First()));
                root.GetComponent<HeroHome_HeroCard>()?.Init(data, new HeroProgressData { isOwned = true, level = 99, exp = 99999 }, 100000, 100);
            }
            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
            {
                var role = text.GetComponent<UiTextStyle>()?.Role;
                if (role == UiTextRole.Numeric) text.text = name == "hero-card-stress" ? "99" : "9,999,999";
                if (role == UiTextRole.SectionTitle) text.text = ko ? "전설의 수리검 영웅" : ja ? "伝説の手裏剣の英雄" : "Legendary Shuriken Hero";
                if (role == UiTextRole.Action) text.text = ko ? "받기" : ja ? "受け取る" : "Claim";
            }
        }
        if (name == "skill-stat-stress")
            root.GetComponent<SkillStat>()?.Refresh(ko ? "치명타 피해량" : ja ? "クリティカルダメージ増加" : "Critical Damage Increase", "999.9%", "+999.9%");
        if (name == "mail-row-stress")
        {
            var mail = root.GetComponent<MailList>();
            if (mail != null)
            {
                mail.dim.gameObject.SetActive(false);
                mail.adFree.gameObject.SetActive(false);
                mail.claim.gameObject.SetActive(true);
            }
            Set(root, "Text_Info", ko ? "점검 완료 및 업데이트 기념 보상" : ja ? "メンテナンス完了とアップデート記念報酬" : "Maintenance and update rewards");
            Set(root, "Text_Day", ko ? "6일 23시간 남음" : ja ? "残り6日23時間" : "6 days 23 hours left");
        }
        if (name == "profile")
        {
            var profile = root.GetComponent<PlayerPublicProfilePopup>();
            if (profile != null)
            {
                var previous = LocalizationSettings.SelectedLocale;
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(locale);
                try { profile.Render(new PlayerPublicProfileResponse {
                    profile = new PublicPlayerIdentity { displayName = "김승기Player日本語123", countryCode = "KR", playerLevel = 999, profileIconId = "3" },
                    loadout = new PublicPlayerLoadout { status = "READY", selectedHero = new PublicSelectedHero { heroId = "hero_shuri", heroLevel = 99 },
                        slots = Enumerable.Range(0, 6).Select(i => new PublicRuneSlot { slotIndex = i, status = i == 0 ? "EQUIPPED" : "EMPTY", runeDefinitionId = "100101", grade = 1,
                            effects = new[] { new PublicRuneEffect { effectType = "AttackFlat", value = 9999 } } }).ToArray() }
                }); }
                finally { LocalizationSettings.SelectedLocale = previous; }
            }
        }
    }
    static void ApplyBefore(UiTextStyle style, string locale)
    {
        // Reproduce the recorded old policy on isolated copies; never revert production assets.
        if (locale != "ko") { style.Apply(locale); return; }
        var serialized = new SerializedObject(style);
        int previous = serialized.FindProperty("legacyRole").enumValueIndex;
        UiTextRole role = previous != 0 ? (UiTextRole)previous : style.Role;
        if (UiTypographyTheme.IsNumeric(role)) return;
        style.Apply("en");
        var text = style.GetComponent<TMP_Text>();
        string path = role is UiTextRole.Title or UiTextRole.SectionTitle or UiTextRole.Action
            ? "Assets/FontDownload/KR/Cafe24Ssurround-v2.asset" : "Assets/Resources/UI/Typography/NotoSansKR-Bold SDF.asset";
        text.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
        text.fontSharedMaterial = UiTypographyTheme.Current.GetMaterial(text.font, role);
    }
    static void Set(GameObject root, string suffix, string value)
    { foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true)) if (PathOf(text.transform).EndsWith("/" + suffix, StringComparison.Ordinal)) text.text = value; }
    public static string PathOf(Transform t) => t.parent == null ? t.name : PathOf(t.parent) + "/" + t.name;

    [Serializable] public sealed class ResolvedAudit
    {
        public int instances, styles, missingRoles, wrongFonts;
        public List<string> languageIndependentDamage = new();
        public List<string> languageIndependentRuntimeLevel = new();
        public List<string> languageIndependentWaveCount = new();
        public List<string> languageIndependentRewardCount = new();
        public List<string> languageIndependentResourceBar = new();
        public List<string> languageIndependentHealth = new();
        public List<string> languageIndependentBossRewardRank = new();
        public List<string> languageIndependentSkillFrameValue = new();
        public List<string> languageIndependentHeroPurchasePrice = new();
        public List<string> errors = new();
    }

    public static bool IsLanguageIndependentDamage(TMP_Text text)
    {
        return text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null
            && (text.GetComponent<DamageText>() != null || text.GetComponent<HpDamageText>() != null);
    }
    public static bool IsLanguageIndependentRuntimeLevel(TMP_Text text)
    {
        var owner = text.GetComponentInParent<InGameTopSlider>(true);
        return owner != null && owner.lv == text
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentWaveCount(TMP_Text text)
    {
        var owner = text.GetComponentInParent<WaveSliderUI>(true);
        return owner != null && owner.count == text
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentRewardCount(TMP_Text text)
    {
        var owner = text.GetComponentInParent<ItemFrameData>(true);
        return owner != null && owner.count == text
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentBossRewardRank(TMP_Text text)
    {
        var owner = text.GetComponentInParent<BossRankRewardRow>(true);
        return owner != null && owner.rankLabel == text
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentSkillFrameValue(TMP_Text text)
    {
        var owner = text.GetComponentInParent<SkillFrame>(true);
        return owner != null && (owner.lv_Text == text || owner.slider_Text == text)
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentHeroPurchasePrice(TMP_Text text)
    {
        var owner = text.GetComponentInParent<HeroDetail>(true);
        return owner != null && owner.priceText_purchaseButton == text
            && text.GetComponent<LocalizedFontIgnore>() != null
            && text.GetComponent<UiTextStyle>() == null;
    }
    public static bool IsLanguageIndependentResourceBar(TMP_Text text)
    {
        if (text.GetComponent<LocalizedFontIgnore>() == null || text.GetComponent<UiTextStyle>() != null)
            return false;
        // User-requested hierarchy scope; no inferred Numeric/Timer-wide exclusion.
        for (var parent = text.transform.parent; parent != null; parent = parent.parent)
            if (parent.name == "Group_ResourceBar") return true;
        return false;
    }
    public static bool IsLanguageIndependentHealth(TMP_Text text, ICollection<TMP_Text> ownedHealthTexts) =>
        ownedHealthTexts.Contains(text) && text.GetComponent<LocalizedFontIgnore>() != null
        && text.GetComponent<UiTextStyle>() == null;

    static TMP_Text[] HealthTexts(Scene scene) => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<Box_Health>(true))
        .Select(owner => owner.healthText).Where(text => text != null).Distinct().ToArray();

    static TMP_Text[] CloneHealthTexts(TMP_Text[] ownedTexts, Transform source, Transform clone) => ownedTexts
        .Where(text => text.transform.IsChildOf(source))
        .Select(text => clone.Find(AnimationUtility.CalculateTransformPath(text.transform, source))?.GetComponent<TMP_Text>())
        .Where(text => text != null).ToArray();
    [Serializable] public sealed class LocalizationCoverage { public int texts; public List<LocalizationText> entries = new(); }
    [Serializable] public sealed class LocalizationText
    {
        public string path, text, role, objectId, prefab, sourceTextId, sourceGameObjectId;
        public bool active;
        public List<string> hiddenBy = new(), bindings = new(), owners = new();
    }
    static void AuditLocalization()
    {
        var report = new LocalizationCoverage();
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var texts = main.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TMP_Text>(true)).ToArray();
        var rows = texts.ToDictionary(t => t, t => new LocalizationText {
            path = PathOf(t.transform), text = t.text, role = t.GetComponent<UiTextStyle>()?.Role.ToString(),
            objectId = GlobalObjectId.GetGlobalObjectIdSlow(t).ToString(),
            prefab = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(PrefabUtility.GetOutermostPrefabInstanceRoot(t) ?? t.gameObject), active = t.gameObject.activeInHierarchy
        });
        foreach (var text in texts)
            if (!string.IsNullOrEmpty(rows[text].prefab))
            {
                var source = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(text, rows[text].prefab);
                if (source != null)
                {
                    rows[text].sourceTextId = GlobalObjectId.GetGlobalObjectIdSlow(source).targetObjectId.ToString();
                    rows[text].sourceGameObjectId = GlobalObjectId.GetGlobalObjectIdSlow(source.gameObject).targetObjectId.ToString();
                }
            }
        foreach (var text in texts)
            for (var parent = text.transform; parent != null; parent = parent.parent)
                if (!parent.gameObject.activeSelf) rows[text].hiddenBy.Add(parent.name);
        foreach (var root in main.GetRootGameObjects())
            foreach (var owner in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (owner == null || owner is UiTextStyle) continue;
                if (owner is LocalizeStringEvent localizer)
                    for (int i = 0; i < localizer.OnUpdateString.GetPersistentEventCount(); i++)
                        if (localizer.OnUpdateString.GetPersistentTarget(i) is TMP_Text target && rows.TryGetValue(target, out var row))
                            row.bindings.Add(localizer.StringReference.TableReference + ":" + localizer.StringReference.TableEntryReference);
                var property = new SerializedObject(owner).GetIterator();
                while (property.NextVisible(true))
                    if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue is TMP_Text target && rows.TryGetValue(target, out var row))
                        row.owners.Add(owner.GetType().Name + "." + property.propertyPath + " @ " + PathOf(owner.transform));
            }
        report.texts = texts.Length; report.entries = rows.Values.OrderBy(t => t.path).ToList();
        File.WriteAllText(Output + "/localization-resolved-coverage.json", JsonUtility.ToJson(report, true));
    }
    public static void AuditInternational()
    {
        var source = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        var preview = EditorSceneManager.NewPreviewScene();
        var reports = new List<string>();
        var healthTexts = HealthTexts(source);
        try
        {
            foreach (string locale in new[] { "ko", "en", "ja" })
            {
                var report = new ResolvedAudit();
                var holder = new GameObject("Audit", typeof(RectTransform));
                SceneManager.MoveGameObjectToScene(holder, preview); holder.SetActive(false);
                foreach (var original in source.GetRootGameObjects())
                {
                    var copy = Object.Instantiate(original, holder.transform, false);
                    var clonedHealthTexts = CloneHealthTexts(healthTexts, original.transform, copy.transform);
                    foreach (var text in copy.GetComponentsInChildren<TMP_Text>(true))
                    {
                        report.instances++;
                        if (IsLanguageIndependentDamage(text))
                        { report.languageIndependentDamage.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentRuntimeLevel(text))
                        { report.languageIndependentRuntimeLevel.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentWaveCount(text))
                        { report.languageIndependentWaveCount.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentRewardCount(text))
                        { report.languageIndependentRewardCount.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentBossRewardRank(text))
                        { report.languageIndependentBossRewardRank.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentSkillFrameValue(text))
                        { report.languageIndependentSkillFrameValue.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentHeroPurchasePrice(text))
                        { report.languageIndependentHeroPurchasePrice.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentResourceBar(text))
                        { report.languageIndependentResourceBar.Add(PathOf(text.transform)); continue; }
                        if (IsLanguageIndependentHealth(text, clonedHealthTexts))
                        { report.languageIndependentHealth.Add(PathOf(text.transform)); continue; }
                        var style = text.GetComponent<UiTextStyle>();
                        if (style == null || style.Role == UiTextRole.Unassigned)
                        { report.missingRoles++; report.errors.Add("Missing role: " + PathOf(text.transform)); continue; }
                        report.styles++; style.Apply(locale);
                        if (text.font != UiTypographyTheme.Current.GetFont(style.Role, locale))
                        { report.wrongFonts++; report.errors.Add("Wrong font: " + PathOf(text.transform)); }
                    }
                    Object.DestroyImmediate(copy);
                }
                Object.DestroyImmediate(holder);
                File.WriteAllText("Docs/TypographyReferences/MultilingualImplementation/resolved-" + locale + ".json", JsonUtility.ToJson(report, true));
                Debug.Log($"[Typography] {locale}: {report.instances} texts, {report.missingRoles} missing roles, {report.wrongFonts} wrong fonts.");
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); EditorSceneManager.ClosePreviewScene(source); }
    }
    public static void AuditResolved()
    {
        var report = new ResolvedAudit();
        var main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        var scene = EditorSceneManager.NewPreviewScene();
        var healthTexts = HealthTexts(main);
        try
        {
            var canvas = new GameObject("Audit", typeof(RectTransform), typeof(Canvas));
            SceneManager.MoveGameObjectToScene(canvas, scene); canvas.SetActive(false);
            foreach (GameObject original in main.GetRootGameObjects())
            {
                var copy = Object.Instantiate(original, canvas.transform, false);
                var clonedHealthTexts = CloneHealthTexts(healthTexts, original.transform, copy.transform);
                foreach (TMP_Text text in copy.GetComponentsInChildren<TMP_Text>(true))
                {
                    report.instances++;
                    if (IsLanguageIndependentDamage(text))
                    { report.languageIndependentDamage.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentRuntimeLevel(text))
                    { report.languageIndependentRuntimeLevel.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentWaveCount(text))
                    { report.languageIndependentWaveCount.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentRewardCount(text))
                    { report.languageIndependentRewardCount.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentBossRewardRank(text))
                    { report.languageIndependentBossRewardRank.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentSkillFrameValue(text))
                    { report.languageIndependentSkillFrameValue.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentHeroPurchasePrice(text))
                    { report.languageIndependentHeroPurchasePrice.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentResourceBar(text))
                    { report.languageIndependentResourceBar.Add(PathOf(text.transform)); continue; }
                    if (IsLanguageIndependentHealth(text, clonedHealthTexts))
                    { report.languageIndependentHealth.Add(PathOf(text.transform)); continue; }
                    var style = text.GetComponent<UiTextStyle>();
                    if (style == null || style.Role == UiTextRole.Unassigned)
                    { report.missingRoles++; report.errors.Add("Missing role: " + PathOf(text.transform)); continue; }
                    report.styles++; style.Apply("ko");
                    if (text.font != UiTypographyTheme.Current.GetFont(style.Role, "ko"))
                    { report.wrongFonts++; report.errors.Add("Wrong font: " + PathOf(text.transform)); }
                }
                Object.DestroyImmediate(copy);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        File.WriteAllText(Output + "/resolved-audit.json", JsonUtility.ToJson(report, true));
        Debug.Log($"[KoreanTypography] Resolved Main: {report.instances} texts; missing roles {report.missingRoles}; wrong fonts {report.wrongFonts}.");
    }
}
#endif
