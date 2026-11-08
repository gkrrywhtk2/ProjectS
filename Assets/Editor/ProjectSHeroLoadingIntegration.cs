using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Authors reusable loading instances and references; never builds UI during a transition.</summary>
public static class ProjectSHeroLoadingIntegration
{
    public const string StartupPath = "Assets/Scenes/BackendStartup.unity";
    public const string MainPath = "Assets/Scenes/Main.unity";

    [MenuItem("Tools/ProjectS/UI/Hero Loading/Install Startup and Stage Transitions")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Install loading transitions outside Play Mode.");
        ConfigurePrefab();
        InstallMain();
        EditScene(StartupPath, InstallStartup);
    }

    static void ConfigurePrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath).GetComponent<HeroLoadingTransition>();
        if (existing != null && existing.View != null
            && new SerializedObject(existing).FindProperty("minimumDisplaySeconds").floatValue == 2f) return;
        var root = PrefabUtility.LoadPrefabContents(ProjectSHeroLoadingTools.OverlayPath);
        try
        {
            var transition = root.GetComponent<HeroLoadingTransition>();
            if (transition == null) transition = root.AddComponent<HeroLoadingTransition>();
            Bind(transition, "view", root.GetComponentInChildren<HeroLoadingView>(true));
            var data = new SerializedObject(transition);
            data.FindProperty("minimumDisplaySeconds").floatValue = 2f;
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ProjectSHeroLoadingTools.OverlayPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    public static void InstallMain()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Install loading transitions outside Play Mode.");
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath)
            .GetComponent<HeroLoadingTransition>() == null) ConfigurePrefab();
        EditScene(MainPath, scene =>
        {
            var transition = All<HeroLoadingTransition>(scene).SingleOrDefault();
            var existingStarts = All<GameStartSetupManager>(scene);
            var existingExits = All<GameOverUIController>(scene);
            if (transition != null && existingStarts.Length == 1 && existingExits.Length == 1
                && All<StageEntryLoading>(scene).Length == 0
                && IsBound(existingStarts[0], "loadingTransition", transition)
                && IsBound(existingExits[0], "loadingTransition", transition)
                && All<StageManager>(scene).All(s => IsBound(s, "gameStartSetupManager", existingStarts[0]))
                && All<SelectLevel_DailyDungeon>(scene).All(s => IsBound(s, "gameStartSetupManager", existingStarts[0]))
                && All<PauseController>(scene).All(s => IsBound(s, "lobbyReturn", existingExits[0]))) return false;
            if (transition == null)
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath), scene);
                transition = root.GetComponent<HeroLoadingTransition>();
            }
            var hero = All<HeroManager>(scene).Single();
            Bind(transition.View, "heroSource", hero);
            var starts = All<GameStartSetupManager>(scene);
            if (starts.Length == 0)
                starts = new[] { All<GameRuntimeResetter>(scene).Single().gameObject.AddComponent<GameStartSetupManager>() };
            var start = starts.Single();
            Bind(start, "loadingTransition", transition);
            Bind(start, "heroManager", hero);
            Bind(start, "skillManager", All<SkillManager>(scene).Single());
            Bind(start, "skillProgressManager", All<SkillProgressManager>(scene).Single());
            Bind(start, "gameStateManager", All<GameStateManager>(scene).Single());
            Bind(start, "gameRuntimeResetter", All<GameRuntimeResetter>(scene).Single());
            Bind(start, "monsterManager", All<MonsterManager>(scene).Single());
            Bind(start, "heroInGameLevel", All<HeroInGameLevel>(scene).Single());
            foreach (var stages in All<StageManager>(scene)) Bind(stages, "gameStartSetupManager", start);
            foreach (var daily in All<SelectLevel_DailyDungeon>(scene)) Bind(daily, "gameStartSetupManager", start);
            var exit = All<GameOverUIController>(scene).Single();
            Bind(exit, "loadingTransition", transition);
            foreach (var pause in All<PauseController>(scene)) Bind(pause, "lobbyReturn", exit);
            foreach (var legacy in All<StageEntryLoading>(scene))
            {
                if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(legacy.gameObject)
                    != ProjectSStageEntryLoadingInstaller.PrefabPath)
                    throw new InvalidOperationException("Inspect the custom legacy stage loading object before replacing it.");
                UnityEngine.Object.DestroyImmediate(legacy.gameObject);
            }
            return true;
        });
    }

    static bool InstallStartup(Scene scene)
    {
        var title = All<BackendStartupLoadingView>(scene).Single();
        var canvas = title.GetComponentInParent<Canvas>().rootCanvas;
        var transition = canvas.GetComponentInChildren<HeroLoadingTransition>(true);
        if (transition != null && IsBound(title, "heroLoading", transition)
            && transition.GetComponent<Canvas>().overrideSorting && transition.GetComponent<Canvas>().sortingOrder == 32766)
            return false; // Overlay Canvas drives its RectTransform when the scene opens.
        if (transition == null)
        {
            var root = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSHeroLoadingTools.OverlayPath), canvas.transform);
            transition = root.GetComponent<HeroLoadingTransition>();
        }
        var overlayCanvas = transition.GetComponent<Canvas>();
        overlayCanvas.overrideSorting = true;
        overlayCanvas.sortingOrder = 32766;
        PrefabUtility.RecordPrefabInstancePropertyModifications(overlayCanvas);
        var rect = (RectTransform)transition.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.pivot = Vector2.one * .5f;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
        PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
        transition.transform.SetAsLastSibling();
        Bind(title, "heroLoading", transition);
        return true;
    }

    static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    static void Bind(UnityEngine.Object target, string field, UnityEngine.Object value)
    {
        if (value == null) throw new InvalidOperationException(target.name + ": missing " + field);
        var data = new SerializedObject(target);
        data.FindProperty(field).objectReferenceValue = value;
        data.ApplyModifiedPropertiesWithoutUndo();
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }

    static bool IsBound(UnityEngine.Object target, string field, UnityEngine.Object value) =>
        new SerializedObject(target).FindProperty(field).objectReferenceValue == value;

    static void EditScene(string path, Func<Scene, bool> edit)
    {
        Scene scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            if (!edit(scene)) return;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + path);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
}
