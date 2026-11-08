using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Spine.Unity;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Creates missing loading assets only; never installs them into gameplay scenes.</summary>
[InitializeOnLoad]
public static class ProjectSHeroLoadingTools
{
    public const string ViewPath = "Assets/Prefabs/UI/HeroLoadingView.prefab";
    public const string OverlayPath = "Assets/Prefabs/UI/HeroLoadingOverlay.prefab";
    public const string PatternPath = "Assets/Layer Lab/2D Characters-Casual/ResourcesData/Sprites/Demo/bg_pattern.png";
    public const string Output = "Logs/HeroLoading";
    const string Request = "Library/HeroLoading.request";
    static double nextPoll;

    static ProjectSHeroLoadingTools() => EditorApplication.update += Poll;

    static void Poll()
    {
        if (EditorApplication.timeSinceStartup < nextPoll) return;
        nextPoll = EditorApplication.timeSinceStartup + .5;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Request)) return;
        string request = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        Directory.CreateDirectory(Output);
        try
        {
            if (request == "install") CreateMissingAssets();
            else if (request == "integrate") ProjectSHeroLoadingIntegration.Install();
            else if (request == "integration-edit-tests") ProjectSHeroLoadingValidation.RunTests(false, true);
            else if (request == "integration-play-tests") ProjectSHeroLoadingValidation.RunTests(true, true);
            else if (request == "capture") ProjectSHeroLoadingValidation.Capture();
            else if (request == "edit-tests") ProjectSHeroLoadingValidation.RunTests(false);
            else if (request == "play-tests") ProjectSHeroLoadingValidation.RunTests(true);
            else throw new ArgumentException("Unknown hero loading request: " + request);
            File.WriteAllText(Output + "/" + request + ".txt", "Completed " + DateTime.UtcNow.ToString("O"));
        }
        catch (Exception error)
        {
            File.WriteAllText(Output + "/" + request + "-error.txt", error.ToString());
            Debug.LogException(error);
        }
    }

    [MenuItem("Tools/ProjectS/UI/Hero Loading/Create Missing Prefabs")]
    public static void CreateMissingAssets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Create authored prefabs outside Play Mode.");
        EnsureCopy();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath) == null) CreateView();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(OverlayPath) == null) CreateOverlay();
        Debug.Log("[HeroLoading] Prefabs ready. Existing prefab customizations and gameplay scenes were preserved.");
    }

    static void EnsureCopy()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(SystemUiCopy.Table);
        if (collection == null) throw new InvalidOperationException("ButtomUI String Tables are missing.");
        var values = new Dictionary<string, string> {
            { "ko", "로딩중..." }, { "en", "Loading..." }, { "ja", "読み込み中..." },
            { "pt-BR", "Carregando..." }, { "pt-PT", "A carregar..." }
        };
        foreach (var pair in values)
        {
            var table = collection.GetTable(pair.Key) as UnityEngine.Localization.Tables.StringTable;
            if (table == null) throw new InvalidOperationException("Missing loading copy table: " + pair.Key);
            if (table.GetEntry(HeroLoadingView.LoadingKey) != null) continue;
            table.AddEntry(HeroLoadingView.LoadingKey, pair.Value);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssetIfDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
        AssetDatabase.SaveAssetIfDirty(collection.SharedData);
        // This snapshot is derived from the actual tables, never a second source of translations.
        var snapshot = ProjectSLocalizationContentBuilder.CreateSnapshot(ProjectSLanguageCatalog.Load());
        File.WriteAllText(ProjectSLocalizationContentBuilder.SnapshotPath, JsonUtility.ToJson(snapshot, true) + "\n");
        AssetDatabase.ImportAsset(ProjectSLocalizationContentBuilder.SnapshotPath);
        ProjectSLocalization.ReloadLocalSnapshot();
    }

    static HeroLoadingView.HeroVisual[] ReadHeroVisuals(out HeroData defaultHero)
    {
        Scene source = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main.unity");
        try
        {
            var home = source.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Home_HeroIdleAnim>(true)).Single();
            var manager = new SerializedObject(home).FindProperty("heroManager").objectReferenceValue as HeroManager;
            if (manager == null || manager.HeroDataSO.Length != home.skeletonAnimations.Length)
                throw new InvalidOperationException("Main's hero-to-Spine mapping is incomplete.");
            defaultHero = manager.GetSelectedHeroData() ?? manager.HeroDataSO[0];
            var visuals = new List<HeroLoadingView.HeroVisual>();
            for (int i = 0; i < manager.HeroDataSO.Length; ++i)
            {
                var original = home.skeletonAnimations[i];
                if (original == null) throw new InvalidOperationException("Missing lobby Spine hero at " + i);
                var visual = new HeroLoadingView.HeroVisual {
                    hero = manager.HeroDataSO[i], skeleton = original.skeletonDataAsset,
                    skin = original.initialSkinName, animation = "Run"
                };
                FitRunCycle(visual);
                visuals.Add(visual);
            }
            return visuals.ToArray();
        }
        finally { EditorSceneManager.ClosePreviewScene(source); }
    }

    static void FitRunCycle(HeroLoadingView.HeroVisual visual)
    {
        var data = visual.skeleton.GetSkeletonData(false);
        var run = data.FindAnimation(visual.animation)
            ?? throw new InvalidOperationException(visual.hero.name + " is missing Run.");
        var skeleton = new Spine.Skeleton(data);
        if (!string.IsNullOrEmpty(visual.skin)) skeleton.SetSkin(visual.skin);
        var state = new Spine.AnimationState(visual.skeleton.GetAnimationStateData());
        state.SetAnimation(0, run, true);
        Vector2 minimum = Vector2.positiveInfinity, maximum = Vector2.negativeInfinity;
        float[] vertices = null;
        for (int frame = 0; frame < 32; ++frame)
        {
            state.Apply(skeleton);
            skeleton.UpdateWorldTransform(Spine.Skeleton.Physics.Update);
            skeleton.GetBounds(out float x, out float y, out float width, out float height, ref vertices);
            minimum = Vector2.Min(minimum, new Vector2(x, y));
            maximum = Vector2.Max(maximum, new Vector2(x + width, y + height));
            state.Update(run.Duration / 32f);
        }
        Vector2 size = (maximum - minimum) * 100f;
        visual.scale = Mathf.Min(240f / size.x, 190f / size.y);
        visual.offset = new Vector2(-(minimum.x + maximum.x) * .5f, -minimum.y) * (100f * visual.scale);
    }

    static void CreateView()
    {
        var visuals = ReadHeroVisuals(out HeroData defaultHero);
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            RectTransform root = Rect("HeroLoadingView", null);
            SceneManager.MoveGameObjectToScene(root.gameObject, preview);
            root.gameObject.SetActive(false);
            Stretch(root);
            var background = root.gameObject.AddComponent<Image>();
            background.color = new Color32(27, 101, 190, 255);
            background.raycastTarget = true;
            background.canvasRenderer.cullTransparentMesh = false; // Block taps even at the transparent fade endpoint.
            root.gameObject.AddComponent<RectMask2D>();
            root.gameObject.AddComponent<CanvasGroup>();

            RectTransform pattern = Rect("Pattern", root);
            Stretch(pattern);
            var raw = pattern.gameObject.AddComponent<RawImage>();
            raw.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(PatternPath);
            raw.color = Color.white; // The source artwork already has 12% opacity.
            raw.raycastTarget = false;
            pattern.gameObject.AddComponent<DiagonalPatternScroll>();

            RectTransform content = Rect("Content", root);
            content.sizeDelta = new Vector2(600, 320);
            RectTransform heroAnchor = Rect("HeroAnchor", content);
            heroAnchor.anchoredPosition = new Vector2(0, -42);
            heroAnchor.sizeDelta = new Vector2(280, 220);
            heroAnchor.localScale = Vector3.one * 1.5f;
            RectTransform hero = Rect("Hero", heroAnchor);
            hero.sizeDelta = new Vector2(600, 700);
            var graphic = hero.gameObject.AddComponent<SkeletonGraphic>();
            var initial = visuals.Single(v => v.hero == defaultHero);
            graphic.skeletonDataAsset = initial.skeleton;
            graphic.initialSkinName = initial.skin;
            graphic.startingAnimation = initial.animation;
            graphic.startingLoop = true;
            graphic.UnscaledTime = true;
            graphic.raycastTarget = false;
            graphic.MeshGenerator.settings.canvasGroupCompatible = true;
            graphic.MeshGenerator.settings.pmaVertexColors = false;
            var texture = initial.skeleton.atlasAssets[0].PrimaryMaterial.mainTexture;
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture)) as TextureImporter;
            bool pma = importer != null && !importer.alphaIsTransparency && !importer.sRGBTexture;
            string materialPath = pma
                ? "Assets/Spine/Runtime/spine-unity/Materials/UI-PMATexture/CanvasGroup/SkeletonGraphicDefault-CanvasGroup.mat"
                : "Assets/Spine/Runtime/spine-unity/Materials/UI-StraightAlphaTex/CanvasGroup/SkeletonGraphicDefault-CanvasGroupStraight.mat";
            graphic.material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            hero.localScale = Vector3.one * initial.scale;
            hero.anchoredPosition = initial.offset;

            RectTransform portraitRect = Rect("FallbackPortrait", content);
            portraitRect.sizeDelta = new Vector2(190, 190);
            portraitRect.localScale = Vector3.one * 1.5f;
            portraitRect.anchoredPosition = new Vector2(0, 100.5f); // Keep the same baseline as the running hero.
            var portrait = portraitRect.gameObject.AddComponent<Image>();
            portrait.raycastTarget = false;
            portrait.preserveAspect = true;
            portraitRect.gameObject.SetActive(false);

            RectTransform labelRect = Rect("LoadingLabel", content);
            labelRect.sizeDelta = new Vector2(600, 84);
            labelRect.anchoredPosition = new Vector2(0, -102);
            labelRect.localScale = Vector3.one * 1.5f;
            var text = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = UiTypographyTheme.Current.GetFont(UiTextRole.Label, "ko");
            text.fontSharedMaterial = text.font.material;
            text.text = ProjectSLocalization.GetForLocale(SystemUiCopy.Table, HeroLoadingView.LoadingKey, "ko");
            text.fontSize = 36;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            var style = labelRect.gameObject.AddComponent<UiTextStyle>();
            var styleData = new SerializedObject(style);
            styleData.FindProperty("role").intValue = (int)UiTextRole.Label;
            styleData.FindProperty("koreanAlignment").intValue = (int)TextAlignmentOptions.Center;
            styleData.ApplyModifiedPropertiesWithoutUndo();
            var label = labelRect.gameObject.AddComponent<SystemUiLocalizedLabel>();
            var labelData = new SerializedObject(label);
            labelData.FindProperty("key").stringValue = HeroLoadingView.LoadingKey;
            labelData.ApplyModifiedPropertiesWithoutUndo();

            var view = root.gameObject.AddComponent<HeroLoadingView>();
            var data = new SerializedObject(view);
            data.FindProperty("defaultHero").objectReferenceValue = defaultHero;
            data.FindProperty("heroGraphic").objectReferenceValue = graphic;
            data.FindProperty("fallbackPortrait").objectReferenceValue = portrait;
            data.FindProperty("loadingLabel").objectReferenceValue = label;
            var entries = data.FindProperty("heroes");
            entries.arraySize = visuals.Length;
            for (int i = 0; i < visuals.Length; ++i)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("hero").objectReferenceValue = visuals[i].hero;
                entry.FindPropertyRelative("skeleton").objectReferenceValue = visuals[i].skeleton;
                entry.FindPropertyRelative("animation").stringValue = visuals[i].animation;
                entry.FindPropertyRelative("skin").stringValue = visuals[i].skin;
                entry.FindPropertyRelative("scale").floatValue = visuals[i].scale;
                entry.FindPropertyRelative("offset").vector2Value = visuals[i].offset;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, ViewPath);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }

    static void CreateOverlay()
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            RectTransform root = Rect("HeroLoadingOverlay", null);
            SceneManager.MoveGameObjectToScene(root.gameObject, preview);
            var canvas = root.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32760;
            var scaler = root.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1170, 2532);
            scaler.matchWidthOrHeight = 0f;
            root.gameObject.AddComponent<GraphicRaycaster>();
            root.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            var silhouette = CreateStageSilhouette(root);
            var view = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ViewPath), root);
            Stretch((RectTransform)view.transform);
            var transition = root.gameObject.AddComponent<HeroLoadingTransition>();
            var data = new SerializedObject(transition);
            data.FindProperty("view").objectReferenceValue = view.GetComponent<HeroLoadingView>();
            data.FindProperty("stageEntrySilhouette").objectReferenceValue = silhouette;
            data.ApplyModifiedPropertiesWithoutUndo();
            // A PreviewScene has no display; avoid serializing its zero-sized driven canvas transform.
            root.localScale = Vector3.one;
            root.sizeDelta = scaler.referenceResolution;
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, OverlayPath);
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }

    static StageEntrySilhouetteView CreateStageSilhouette(RectTransform parent)
    {
        var style = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
        if (style == null) throw new InvalidOperationException("The original stage silhouette settings are missing.");
        RectTransform root = Rect("StageEntrySilhouette", parent);
        Stretch(root);
        root.gameObject.SetActive(false);
        var blocker = Rect("InputBlocker", root).gameObject.AddComponent<Image>();
        Stretch(blocker.rectTransform);
        blocker.color = Color.clear;
        blocker.raycastTarget = true;
        blocker.canvasRenderer.cullTransparentMesh = false;
        var shape = Rect("HeroSilhouette", root).gameObject.AddComponent<Image>();
        shape.sprite = style.silhouetteHero != null ? style.silhouetteHero : style.fallbackHero;
        Vector2 size = shape.sprite != null ? shape.sprite.rect.size : Vector2.one;
        shape.rectTransform.sizeDelta = size * (340f / Mathf.Max(size.x, size.y));
        shape.rectTransform.localScale = Vector3.zero;
        shape.color = Color.black;
        shape.preserveAspect = true;
        shape.raycastTarget = false;
        var view = root.gameObject.AddComponent<StageEntrySilhouetteView>();
        var data = new SerializedObject(view);
        data.FindProperty("blackout").objectReferenceValue = blocker;
        data.FindProperty("silhouette").objectReferenceValue = shape;
        data.FindProperty("coverSeconds").floatValue = style.coverSeconds;
        data.FindProperty("revealSeconds").floatValue = style.revealSeconds * .8f;
        data.ApplyModifiedPropertiesWithoutUndo();
        return view;
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        if (parent != null) rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        return rect;
    }

    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.sizeDelta = rect.anchoredPosition = Vector2.zero;
    }
}
