using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Creates the editable scene score row without replacing an existing design.</summary>
public static class ProjectSSeasonBossHudInstaller
{
    const string RowName = "SeasonBossScoreRow";
    const string MenuPath = "Tools/ProjectS/Season Boss/Install Score Row in Active Scene";

    [MenuItem(MenuPath)]
    public static void InstallInActiveScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        foreach (InGameTopSlider hud in Object.FindObjectsByType<InGameTopSlider>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (hud.gameObject.scene == activeScene)
                InstallScoreRow(hud);
        }
    }

    [MenuItem(MenuPath, true)]
    static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode;

    public static TMP_Text InstallScoreRow(InGameTopSlider hud)
    {
        if (hud == null)
            return null;

        SerializedObject serializedHud = new(hud);
        SerializedProperty binding = serializedHud.FindProperty("bossScoreText");
        if (binding == null)
            return null;

        SerializedProperty rootBinding = serializedHud.FindProperty("bossScoreRoot");
        GameObject scoreRoot = rootBinding?.objectReferenceValue as GameObject;
        if (scoreRoot == null && hud.transform.parent != null)
            scoreRoot = hud.transform.parent.Find("BossScore")?.gameObject;
        TMP_Text row = scoreRoot != null ? scoreRoot.GetComponentInChildren<TMP_Text>(true)
            : binding.objectReferenceValue as TMP_Text;
        if (scoreRoot != null && row != null)
        {
            Undo.RecordObject(hud, "Bind authored boss score panel");
            binding.objectReferenceValue = row;
            rootBinding.objectReferenceValue = scoreRoot;
            serializedHud.ApplyModifiedProperties();
            Transform legacyRow = hud.transform.Find(RowName);
            if (legacyRow != null && legacyRow.gameObject.activeSelf)
            {
                Undo.RecordObject(legacyRow.gameObject, "Hide replaced season boss score row");
                legacyRow.gameObject.SetActive(false);
            }
            EditorUtility.SetDirty(hud);
            EditorSceneManager.MarkSceneDirty(hud.gameObject.scene);
            return row;
        }
        if (row == null)
            row = hud.transform.Find(RowName)?.GetComponent<TMP_Text>();

        if (row == null)
        {
            if (hud.stage_Name == null)
            {
                Debug.LogWarning("[SeasonBossHUD] Assign the stage title before installing the score row.", hud);
                return null;
            }

            row = Object.Instantiate(hud.stage_Name, hud.transform, false);
            row.name = RowName;
            Undo.RegisterCreatedObjectUndo(row.gameObject, "Create season boss score row");
            row.gameObject.SetActive(true);
            row.text = "현재 점수  0";
            row.alignment = TextAlignmentOptions.Center;
            row.fontSize = 40f;
            row.enableAutoSizing = true;
            row.fontSizeMin = 22f;
            row.fontSizeMax = 40f;
            row.textWrappingMode = TextWrappingModes.NoWrap;
            row.overflowMode = TextOverflowModes.Overflow;
            row.characterSpacing = 0f;
            row.margin = Vector4.zero;
            row.color = Color.white;
            row.raycastTarget = false;
            RectTransform rect = row.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -12f);
            rect.sizeDelta = new Vector2(-32f, 64f);
            rect.SetAsLastSibling();
        }

        if (binding.objectReferenceValue != row)
        {
            Undo.RecordObject(hud, "Bind season boss score row");
            binding.objectReferenceValue = row;
            serializedHud.ApplyModifiedProperties();
            EditorUtility.SetDirty(hud);
            EditorSceneManager.MarkSceneDirty(hud.gameObject.scene);
        }
        return row;
    }
}
