using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ProjectSStageEntryLoadingInstaller
{
    public const string PrefabPath = "Assets/Prefabs/UI/StageEntryLoading.prefab";
    public const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Tools/ProjectS/UI/Place Stage Entry Loading in Main")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Install the authored loading screen outside Play Mode.");
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            var root = new GameObject("StageEntryLoading", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.SetActive(false);
            try
            {
                var settings = Resources.Load<StageEntryLoadingStyle>(StageEntryLoadingStyle.ResourcePath);
                if (settings == null) throw new InvalidOperationException("StageEntryLoadingStyle is missing.");
                root.AddComponent<StageEntryLoading>().BuildAuthoredView(settings);
                prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var existing = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StageEntryLoading>(true)).ToArray();
            if (existing.Length > 1) throw new InvalidOperationException("Main contains multiple stage entry loading views.");
            if (existing.Length == 0)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                instance.SetActive(false);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save the stage entry loading scene placement.");
            }
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
}
