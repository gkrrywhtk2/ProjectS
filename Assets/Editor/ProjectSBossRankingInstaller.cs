using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Places the seasonal ranking as an editable Main scene prefab instance.</summary>
public static class ProjectSBossRankingInstaller
{
    const string MainScenePath = "Assets/Scenes/Main.unity";
    const string RankingPrefabPath =
        "Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/Prefabs/Prefabs_DemoScene_Panels/Ranking_All.prefab";

    [MenuItem("Tools/ProjectS/Boss/Place BossRanking in Main Scene")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != MainScenePath)
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Open Assets/Scenes/Main.unity first.");
            scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        }

        BossContentController controller = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BossContentController>(true))
            .SingleOrDefault();
        BossStageEntryView entry = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BossStageEntryView>(true))
            .SingleOrDefault();
        if (controller == null || entry == null || entry.transform.parent == null)
            throw new InvalidOperationException("Boss controller or scene entry is missing.");

        BossRankingPopup ranking = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BossRankingPopup>(true))
            .SingleOrDefault();
        if (ranking == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RankingPrefabPath);
            if (prefab == null)
                throw new InvalidOperationException($"Ranking prefab is missing: {RankingPrefabPath}");

            GameObject page = (GameObject)PrefabUtility.InstantiatePrefab(prefab, entry.transform.parent);
            page.name = "BossRanking";
            page.transform.SetAsLastSibling();
            page.SetActive(true);
            ranking = page.AddComponent<BossRankingPopup>();
            AddEditableStatus(page.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(page);
        }

        UserIcon profilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UserIcon.prefab")
            .GetComponent<UserIcon>();
        SerializedObject rankingSerialized = new SerializedObject(ranking);
        rankingSerialized.FindProperty("profileIconPrefab").objectReferenceValue = profilePrefab;
        rankingSerialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(ranking);

        SerializedObject serialized = new SerializedObject(controller);
        SerializedProperty pageReference = serialized.FindProperty("rankingPage");
        if (pageReference == null)
            throw new InvalidOperationException("BossContentController.rankingPage is missing.");
        pageReference.objectReferenceValue = ranking;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save Main.unity with BossRanking.");
        Debug.Log("[BossRanking] Editable scene page placed and connected.");
    }

    static void AddEditableStatus(Transform page)
    {
        Transform content = page.Find("ScrollRect/Viewport/Content");
        TMP_Text source = content?.Find("List (1)/Text_Name")?.GetComponent<TMP_Text>();
        if (source == null)
            throw new InvalidOperationException("Ranking prefab has no status text source.");
        if (content.Find("BossRankingStatus") != null)
            return;

        TMP_Text status = UnityEngine.Object.Instantiate(source, content);
        status.name = "BossRankingStatus";
        status.text = "Loading ranking...";
        status.alignment = TextAlignmentOptions.Center;
        status.textWrappingMode = TextWrappingModes.Normal;
        RectTransform rect = status.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(-40f, 140f);
        LayoutElement layout = status.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 140f;
        status.gameObject.SetActive(false);
    }
}
