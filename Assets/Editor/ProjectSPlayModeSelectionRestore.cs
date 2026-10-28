using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Reveals the last Play Mode selection in the restored editing scene.</summary>
[InitializeOnLoad]
public static class ProjectSPlayModeSelectionRestore
{
    const string PendingSelectionKey = "ProjectS.PlayModeSelectionRestore.Pending";
    const string MenuPath = "Tools/ProjectS/Editor/Restore Play Mode Selection";
    static string EnabledKey => "ProjectS.PlayModeSelectionRestore.Enabled." + Application.dataPath;
    static bool Enabled => EditorPrefs.GetBool(EnabledKey, true);

    [Serializable]
    sealed class SavedSelection
    {
        public string scenePath;
        public PathSegment[] path;
    }

    [Serializable]
    sealed class PathSegment
    {
        public string name;
        public int sameNameIndex;
    }

    static ProjectSPlayModeSelectionRestore()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    [MenuItem(MenuPath)]
    static void Toggle()
    {
        EditorPrefs.SetBool(EnabledKey, !Enabled);
        SessionState.EraseString(PendingSelectionKey);
    }

    [MenuItem(MenuPath, true)]
    static bool ValidateToggle()
    {
        Menu.SetChecked(MenuPath, Enabled);
        return true;
    }

    static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
            SessionState.EraseString(PendingSelectionKey);
        else if (state == PlayModeStateChange.ExitingPlayMode)
            RememberSelection();
        else if (state == PlayModeStateChange.EnteredEditMode)
            // Wait until Unity has restored the edit-time scene and Hierarchy state.
            EditorApplication.delayCall += RestoreSelection;
    }

    static void RememberSelection()
    {
        SessionState.EraseString(PendingSelectionKey);
        GameObject selected = Selection.activeGameObject;
        if (!Enabled || selected == null || EditorUtility.IsPersistent(selected)) return;

        Scene scene = selected.scene;
        if (!scene.IsValid() || string.IsNullOrEmpty(scene.path)
            || EditorSceneManager.IsPreviewScene(scene)) return;

        // Instance IDs change when BackendStartup reloads Main. Store the scene
        // and hierarchy path instead; names are separate so '/' is unambiguous.
        var path = new List<PathSegment>();
        GameObject[] roots = scene.GetRootGameObjects();
        for (Transform current = selected.transform; current != null; current = current.parent)
        {
            int sameNameIndex = 0;
            if (current.parent != null)
            {
                for (int i = 0; i < current.GetSiblingIndex(); i++)
                    if (current.parent.GetChild(i).name == current.name) sameNameIndex++;
            }
            else
            {
                foreach (GameObject root in roots)
                    if (root.name == current.name && root.transform.GetSiblingIndex() < current.GetSiblingIndex())
                        sameNameIndex++;
            }
            path.Add(new PathSegment { name = current.name, sameNameIndex = sameNameIndex });
        }
        path.Reverse();

        // SessionState survives the domain reload when leaving Play Mode.
        SessionState.SetString(PendingSelectionKey,
            JsonUtility.ToJson(new SavedSelection { scenePath = scene.path, path = path.ToArray() }));
    }

    static void RestoreSelection()
    {
        string json = SessionState.GetString(PendingSelectionKey, "");
        SessionState.EraseString(PendingSelectionKey);
        if (!Enabled || string.IsNullOrEmpty(json) || EditorApplication.isPlayingOrWillChangePlaymode) return;

        SavedSelection saved = JsonUtility.FromJson<SavedSelection>(json);
        if (saved?.path == null || saved.path.Length == 0) return;

        // Never open another scene or change any scene contents to recover a selection.
        Scene scene = SceneManager.GetSceneByPath(saved.scenePath);
        if (!scene.IsValid() || !scene.isLoaded) return;

        GameObject[] roots = scene.GetRootGameObjects();
        Array.Sort(roots, (a, b) => a.transform.GetSiblingIndex().CompareTo(b.transform.GetSiblingIndex()));
        Transform match = null;
        foreach (PathSegment segment in saved.path)
        {
            Transform next = FindChild(match, roots, segment);
            if (next == null) break;
            match = next;
        }

        // A runtime-created child has no edit-time counterpart. Reveal its nearest
        // surviving ancestor instead (for example, SkillFrame(Clone) -> Content).
        if (match == null) return;
        Selection.activeGameObject = match.gameObject;
        EditorGUIUtility.PingObject(match.gameObject);
        EditorApplication.RepaintHierarchyWindow();
    }

    static Transform FindChild(Transform parent, GameObject[] roots, PathSegment segment)
    {
        int sameNameIndex = 0;
        int count = parent != null ? parent.childCount : roots.Length;
        for (int i = 0; i < count; i++)
        {
            Transform child = parent != null ? parent.GetChild(i) : roots[i].transform;
            if (child.name != segment.name) continue;
            if (sameNameIndex == segment.sameNameIndex) return child;
            sameNameIndex++;
        }
        return null;
    }
}
