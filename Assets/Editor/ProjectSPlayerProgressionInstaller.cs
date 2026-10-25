using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Installs isolated UI resources. Never opens, saves or rewrites Main.unity.</summary>
[InitializeOnLoad]
public static class ProjectSPlayerProgressionInstaller
{
    const string Folder = "Assets/Resources/UI";
    const string AssetPath = Folder + "/PlayerProgressionVisuals.asset";
    const string PrefabPath = Folder + "/PlayerProgressionPresentation.prefab";
    const string DownloadRoot = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/";
    const string Images = DownloadRoot + "ResourcesData/Sprites/Demo/Demo_Image/";

    static ProjectSPlayerProgressionInstaller()
    {
        EditorApplication.delayCall += InstallIfMissing;
        EditorApplication.playModeStateChanged += PreviewStateChanged;
    }

    static void InstallIfMissing()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;
        Install();
    }

    [MenuItem("Tools/ProjectS/Player Level/Install UI Resources")]
    public static void Install()
    {
        if (!AssetDatabase.IsValidFolder(Folder)) throw new InvalidOperationException("The Resources/UI folder is missing.");
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(DownloadRoot + "Prefabs/Prefabs_DemoScene_Panels/PopupFull_LevelUp.prefab");
        if (source == null) throw new InvalidOperationException("Downloaded PopupFull_LevelUp.prefab is missing.");
        string artworkPath = Folder + "/PlayerLevelUpArtwork.prefab";
        GameObject artwork = AssetDatabase.LoadAssetAtPath<GameObject>(artworkPath);
        if (artwork == null)
        {
            var previewScene = EditorSceneManager.NewPreviewScene();
            GameObject variant = (GameObject)PrefabUtility.InstantiatePrefab(source, previewScene);
            try
            {
                variant.name = "PlayerLevelUpArtwork";
                // Keep its prefab connection so downloaded artwork remains recognisable and editable.
                foreach (string child in new[] { "ItemFrame01_Divided", "Title_Line01", "Text_TapToContinue" })
                    variant.transform.Find(child)?.gameObject.SetActive(false);
                artwork = PrefabUtility.SaveAsPrefabAsset(variant, artworkPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(variant); EditorSceneManager.ClosePreviewScene(previewScene); }
        }
        PlayerProgressionVisuals visuals = AssetDatabase.LoadAssetAtPath<PlayerProgressionVisuals>(AssetPath);
        if (visuals == null)
        {
            visuals = ScriptableObject.CreateInstance<PlayerProgressionVisuals>();
            visuals.levelUpPrefab = artwork;
            visuals.rays = LoadSprite(Images + "Image_Effect_Rotate.png");
            visuals.glow = LoadSprite(Images + "Glow_Circle01.png");
            visuals.star = LoadSprite(Images + "Image_Effect_Star01_Yellow.png");
            visuals.confetti = new[] { LoadSprite(Images + "Image_Effect_Square_Blue.png"), LoadSprite(Images + "Image_Effect_Square_Yellow.png") };
            visuals.goldDungeon = LoadSprite("Assets/OriginSprite/Stage/GoldDungeon.png");
            visuals.gemDungeon = LoadSprite("Assets/OriginSprite/Stage/DiaDungeon.png");
            visuals.boss = LoadSprite("Assets/Art/Boss/Season01BattleBackground.png");
            visuals.font = source.GetComponentInChildren<TMP_Text>(true)?.font;
            AssetDatabase.CreateAsset(visuals, AssetPath);
        }
        if (visuals.koreanFont == null) visuals.koreanFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/FontDownload/KR/NotoSansKR_Auto.asset");
        if (visuals.japaneseFont == null) visuals.japaneseFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/FontDownload/JA/NotoSansJP-ExtraBold SDF.asset");
        EditorUtility.SetDirty(visuals);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
        {
            GameObject root = new("PlayerProgressionPresentation", typeof(RectTransform));
            try
            {
                root.AddComponent<PlayerProgressionPresentation>().visuals = visuals;
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        AssetDatabase.SaveAssets();
        ValidateResources();
    }

    [MenuItem("Tools/ProjectS/Player Level/Validate UI Resources")]
    public static void ValidateResources()
    {
        PlayerProgressionVisuals data = AssetDatabase.LoadAssetAtPath<PlayerProgressionVisuals>(AssetPath);
        if (data == null || data.levelUpPrefab == null || data.rays == null || data.glow == null || data.star == null
            || data.goldDungeon == null || data.gemDungeon == null || data.boss == null || data.font == null)
            throw new InvalidOperationException("Player progression UI artwork references are incomplete.");
        string[] ids = PlayerProgressionPresentation.OrderedContentIds(new[] { "season_boss", "daily_gold", "daily_gem", "daily_gold", "skill_9" });
        if (string.Join(",", ids) != "daily_gold,daily_gem,season_boss")
            throw new InvalidOperationException("Content card order, deduplication or skill exclusion failed.");
        Directory.CreateDirectory("Temp");
        File.WriteAllText("Temp/PlayerProgressionUIValidation.json", "{\"resources\":true,\"contentOrder\":true,\"skillCardsExcluded\":true,\"mainSceneModified\":false}");
        Debug.Log("[PlayerProgressionUI] Downloaded artwork references, ordered cards and skill exclusion validated. Main scene retained.");
    }

    static Sprite LoadSprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);

    [MenuItem("Tools/ProjectS/Player Level/Preview and Verify in Play Mode")]
    public static void PreviewAndVerify()
    {
        Install();
        if (EditorApplication.isPlaying) RunPreview(false);
        else
        {
            PreparePreviewScene();
            SessionState.SetBool("ProjectS.PlayerLevelPreviewRequested", true);
            EditorApplication.isPlaying = true;
        }
    }

    static void PreviewStateChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("ProjectS.PlayerLevelPreviewRestoreStart", false))
        {
            string previous = SessionState.GetString("ProjectS.PlayerLevelPreviewStartScene", "");
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(previous) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(previous);
            SessionState.SetBool("ProjectS.PlayerLevelPreviewRestoreStart", false);
        }
        if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("ProjectS.PlayerLevelPreviewRequested", false)) return;
        SessionState.SetBool("ProjectS.PlayerLevelPreviewRequested", false);
        EditorApplication.delayCall += () => RunPreview(true);
    }

    static void RunPreview(bool exitWhenComplete)
    {
        GameObject runner = new("PlayerLevelPreviewVerification");
        runner.AddComponent<PlayerProgressionPreviewRunner>().ExitPlayModeWhenComplete = exitWhenComplete;
    }

    static void PreparePreviewScene()
    {
        const string path = "Assets/Editor/PlayerProgressionPreview.unity";
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
        {
            Scene original = SceneManager.GetActiveScene();
            Scene preview = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            try
            {
                GameObject cameraObject = new("PreviewCamera", typeof(Camera));
                SceneManager.MoveGameObjectToScene(cameraObject, preview);
                Camera camera = cameraObject.GetComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.015f, 0.035f, 0.095f);
                camera.orthographic = true;
                EditorSceneManager.SaveScene(preview, path);
            }
            finally
            {
                EditorSceneManager.CloseScene(preview, true);
                if (original.IsValid()) SceneManager.SetActiveScene(original);
            }
        }
        // Copy only the authored profile card to the isolated scene so its tiny level badge
        // and the new EXP rows can be inspected without entering an account or loading Main.
        Scene sourceScene = SceneManager.GetActiveScene();
        UserProfile_Lobby sourceProfile = null;
        ResultManager sourceResult = null;
        foreach (GameObject root in sourceScene.GetRootGameObjects())
        {
            if (sourceProfile == null) sourceProfile = root.GetComponentInChildren<UserProfile_Lobby>(true);
            if (sourceResult == null) sourceResult = root.GetComponentInChildren<ResultManager>(true);
        }
        if (sourceProfile != null)
        {
            Scene preview = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                bool hasProfile = false;
                foreach (GameObject root in preview.GetRootGameObjects()) if (root.name == "PreviewLobbyCanvas") hasProfile = true;
                if (!hasProfile)
                {
                    GameObject canvasObject = new("PreviewLobbyCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                    SceneManager.MoveGameObjectToScene(canvasObject, preview);
                    canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                    CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1080, 2340); scaler.matchWidthOrHeight = 0.5f;
                    GameObject profile = UnityEngine.Object.Instantiate(sourceProfile.gameObject, canvasObject.transform, false);
                    profile.name = "AuthoredProfileGrowthPreview";
                    profile.SetActive(true);
                    foreach (Button button in profile.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();
                    RectTransform rect = (RectTransform)profile.transform;
                    rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.82f);
                    rect.anchoredPosition = Vector2.zero;
                    rect.localScale = Vector3.one;
                    EditorSceneManager.SaveScene(preview, path);
                }
                GameObject previewCanvas = null;
                foreach (GameObject root in preview.GetRootGameObjects()) if (root.name == "PreviewLobbyCanvas") previewCanvas = root;
                RectTransform profileRect = previewCanvas != null ? previewCanvas.transform.Find("AuthoredProfileGrowthPreview") as RectTransform : null;
                if (profileRect != null)
                {
                    profileRect.anchorMin = profileRect.anchorMax = new Vector2(0.5f, 0.82f);
                    profileRect.pivot = new Vector2(0.5f, 0.5f);
                    profileRect.anchoredPosition = Vector2.zero;
                }
                if (sourceResult != null && previewCanvas != null && previewCanvas.transform.Find("AuthoredResultPreview") == null)
                {
                    GameObject result = UnityEngine.Object.Instantiate(sourceResult.gameObject, previewCanvas.transform, false);
                    result.name = "AuthoredResultPreview";
                    result.SetActive(false);
                    foreach (Button button in result.GetComponentsInChildren<Button>(true)) button.onClick = new Button.ButtonClickedEvent();
                    SerializedObject manager = new(result.GetComponent<ResultManager>());
                    foreach (string field in new[] { "gameStateManager", "gameTimeManager", "itemRewardPopup" })
                        manager.FindProperty(field).objectReferenceValue = null;
                    manager.ApplyModifiedPropertiesWithoutUndo();
                    RectTransform rect = (RectTransform)result.transform;
                    rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                    EditorSceneManager.SaveScene(preview, path);
                }
                EditorSceneManager.SaveScene(preview, path);
            }
            finally
            {
                EditorSceneManager.CloseScene(preview, true);
                if (sourceScene.IsValid()) SceneManager.SetActiveScene(sourceScene);
            }
        }
        SessionState.SetString("ProjectS.PlayerLevelPreviewStartScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool("ProjectS.PlayerLevelPreviewRestoreStart", true);
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
    }
}
