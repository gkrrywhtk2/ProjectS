using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class SkillProgressDebugPanel : MonoBehaviour
{
    const float BasePanelWidth = 520f;
    const float PanelMargin = 12f;
    const float SmallButtonHeight = 52f;
    const float ButtonHeight = 60f;
    const float SkillButtonHeight = 50f;
    const float FieldHeight = 52f;
    const float LabelWidth = 96f;
    const int FontSize = 22;
    const int DimmedSortingOrder = 30000;

    [SerializeField] private SkillManager skillManager;
    [SerializeField] private SkillProgressManager skillProgressManager;
    [SerializeField] private SkillPage skillPage;
    [SerializeField] private bool startOpen;
    [SerializeField, Range(0f, 1f)] private float dimmedAlpha = 0.55f;

    readonly List<SkillDefinitionSO> skillDefinitions = new();
    GameObject dimmedBlocker;
    Vector2 scrollPosition;
    bool isOpen;
    int selectedIndex;
    bool ownedInput;
    bool resetConfirmArmed;
    string levelInput = "0";
    string expInput = "0";

    void Awake()
    {
        CacheReferences();
        SetOpen(startOpen);
    }

    void OnDestroy()
    {
        if (dimmedBlocker != null)
        {
            Destroy(dimmedBlocker);
        }
    }

    public void OpenPanel()
    {
        SetOpen(true);
    }

    public void ClosePanel()
    {
        SetOpen(false);
    }

    public void TogglePanel()
    {
        SetOpen(!isOpen);
    }

    void OnGUI()
    {
        if (!IsPanelAllowed())
        {
            return;
        }

        if (!isOpen)
        {
            return;
        }

        DrawDimmedBackground();

        float scale = Mathf.Clamp(Screen.width / 520f, 1f, 1.6f);
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        float width = Mathf.Min(BasePanelWidth, Screen.width / scale - PanelMargin * 2f);
        GUILayout.BeginArea(new Rect(PanelMargin, PanelMargin, width, Screen.height / scale - PanelMargin * 2f));

        ApplyLargeGuiStyle();
        DrawPanel();

        GUILayout.EndArea();
        GUI.matrix = Matrix4x4.identity;
    }

    void DrawPanel()
    {
        if (skillManager == null || skillProgressManager == null)
        {
            GUILayout.Label("Missing SkillManager or SkillProgressManager.");
            if (GUILayout.Button("Find References", GUILayout.Height(SmallButtonHeight)))
            {
                CacheReferences();
                RefreshSkillDefinitions();
            }

            return;
        }

        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUI.skin.box);

        if (GUILayout.Button("Close", GUILayout.Height(SmallButtonHeight)))
        {
            ClosePanel();
            GUILayout.EndScrollView();
            return;
        }

        GUILayout.Label("Permanent Growth Test");
        DrawSkillSelector();

        SkillDefinitionSO selectedSkill = GetSelectedSkill();
        if (selectedSkill != null)
        {
            GUILayout.Space(8f);
            GUILayout.Label($"{selectedSkill.SkillId}: {selectedSkill.name}");

            ownedInput = GUILayout.Toggle(ownedInput, "Owned");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Level", GUILayout.Width(LabelWidth));
            levelInput = GUILayout.TextField(levelInput, GUILayout.Height(FieldHeight));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("EXP", GUILayout.Width(LabelWidth));
            expInput = GUILayout.TextField(expInput, GUILayout.Height(FieldHeight));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Apply", GUILayout.Height(ButtonHeight)))
            {
                ApplySelectedProgress();
            }

            if (GUILayout.Button("Max", GUILayout.Height(ButtonHeight)))
            {
                ownedInput = true;
                levelInput = Mathf.Max(1, selectedSkill.MaxPermanentLevel).ToString();
                expInput = "999999";
                ApplySelectedProgress();
            }

            GUILayout.EndHorizontal();
        }

        GUILayout.Space(8f);
        if (GUILayout.Button("Unlock All", GUILayout.Height(ButtonHeight)))
        {
            resetConfirmArmed = false;
            skillProgressManager.UnlockAllSkillsForTest();
            LoadSelectedProgress();
        }

        DrawResetControls();

        if (GUILayout.Button("Reload Values", GUILayout.Height(SmallButtonHeight)))
        {
            resetConfirmArmed = false;
            RefreshSkillDefinitions();
            LoadSelectedProgress();
        }

        GUILayout.EndScrollView();
    }

    void DrawSkillSelector()
    {
        if (skillDefinitions.Count == 0)
        {
            GUILayout.Label("No skill definitions.");
            return;
        }

        for (int index = 0; index < skillDefinitions.Count; index++)
        {
            SkillDefinitionSO skillDefinition = skillDefinitions[index];
            if (skillDefinition == null)
            {
                continue;
            }

            string prefix = index == selectedIndex ? "> " : "";
            if (GUILayout.Button($"{prefix}{skillDefinition.SkillId}: {skillDefinition.name}", GUILayout.Height(SkillButtonHeight)))
            {
                selectedIndex = index;
                resetConfirmArmed = false;
                LoadSelectedProgress();
            }
        }
    }

    void ApplySelectedProgress()
    {
        SkillDefinitionSO selectedSkill = GetSelectedSkill();
        if (selectedSkill == null)
        {
            return;
        }

        int.TryParse(levelInput, out int level);
        int.TryParse(expInput, out int exp);

        bool didSet = skillProgressManager.TrySetProgress(
            skillDefinitions,
            selectedSkill.SkillId,
            ownedInput,
            level,
            exp);
        if (!didSet)
        {
            Debug.LogWarning($"[SkillProgressDebugPanel] Failed to set skill progress. SkillId: {selectedSkill.SkillId}", this);
            return;
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Skills);
        UserSkillCollectionData userSkillData = skillProgressManager.EnsureLoaded(skillDefinitions);
        skillManager.ApplyUserProgressOwnership(userSkillData);
        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        skillPage?.Refresh();

        Debug.Log(
            $"[SkillProgressDebugPanel] Applied skill progress. SkillId: {selectedSkill.SkillId}, Owned: {ownedInput}, Level: {level}, EXP: {exp}",
            this);
    }

    void DrawResetControls()
    {
        if (!resetConfirmArmed)
        {
            if (GUILayout.Button("Reset To First Launch", GUILayout.Height(ButtonHeight)))
            {
                resetConfirmArmed = true;
            }

            return;
        }

        GUILayout.Label("Reset all skill progress?");
        GUILayout.BeginHorizontal();

        if (GUILayout.Button("Confirm Reset", GUILayout.Height(ButtonHeight)))
        {
            ResetToInitialState();
        }

        if (GUILayout.Button("Cancel", GUILayout.Height(ButtonHeight)))
        {
            resetConfirmArmed = false;
        }

        GUILayout.EndHorizontal();
    }

    void ResetToInitialState()
    {
        resetConfirmArmed = false;
        UserSkillCollectionData userSkillData = skillProgressManager.ResetToInitialState(skillDefinitions);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Skills);
        skillManager.ApplyUserProgressOwnership(userSkillData);
        skillProgressManager.ApplyUnlockedMilestoneEffects(skillDefinitions, skillManager);
        skillPage?.Refresh();
        LoadSelectedProgress();

        Debug.Log("[SkillProgressDebugPanel] Reset skill progress to first launch state.", this);
    }

    void LoadSelectedProgress()
    {
        SkillDefinitionSO selectedSkill = GetSelectedSkill();
        if (selectedSkill == null || skillProgressManager == null)
        {
            return;
        }

        SkillProgressData progressData = skillProgressManager.GetProgress(skillDefinitions, selectedSkill.SkillId);
        ownedInput = progressData != null && progressData.isOwned;
        levelInput = progressData != null ? Mathf.Max(0, progressData.level).ToString() : "0";
        expInput = progressData != null ? Mathf.Max(0, progressData.exp).ToString() : "0";
    }

    SkillDefinitionSO GetSelectedSkill()
    {
        if (skillDefinitions.Count == 0)
        {
            return null;
        }

        selectedIndex = Mathf.Clamp(selectedIndex, 0, skillDefinitions.Count - 1);
        return skillDefinitions[selectedIndex];
    }

    void RefreshSkillDefinitions()
    {
        skillDefinitions.Clear();
        if (skillManager == null)
        {
            return;
        }

        skillDefinitions.AddRange(skillManager.GetSkillDefinitions());
        selectedIndex = Mathf.Clamp(selectedIndex, 0, Mathf.Max(0, skillDefinitions.Count - 1));
    }

    void CacheReferences()
    {
        skillManager ??= FindFirstObjectByType<SkillManager>(FindObjectsInactive.Include);
        skillProgressManager ??= FindFirstObjectByType<SkillProgressManager>(FindObjectsInactive.Include);
        skillPage ??= FindFirstObjectByType<SkillPage>(FindObjectsInactive.Include);
    }

    void SetOpen(bool value)
    {
        if (value && !IsPanelAllowed())
        {
            value = false;
        }

        isOpen = value;
        SetDimmedBlockerActive(isOpen);
        if (!isOpen)
        {
            return;
        }

        CacheReferences();
        RefreshSkillDefinitions();
        LoadSelectedProgress();
    }

    static void ApplyLargeGuiStyle()
    {
        GUI.skin.button.fontSize = FontSize;
        GUI.skin.label.fontSize = FontSize;
        GUI.skin.textField.fontSize = FontSize;
        GUI.skin.toggle.fontSize = FontSize;
        GUI.skin.box.fontSize = FontSize;
    }

    void SetDimmedBlockerActive(bool value)
    {
        if (value)
        {
            EnsureDimmedBlocker();
        }

        if (dimmedBlocker != null)
        {
            dimmedBlocker.SetActive(value);
        }
    }

    void EnsureDimmedBlocker()
    {
        if (dimmedBlocker != null)
        {
            return;
        }

        dimmedBlocker = new GameObject("SkillProgressDebugPanel_DimmedBlocker");
        DontDestroyOnLoad(dimmedBlocker);

        Canvas canvas = dimmedBlocker.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = DimmedSortingOrder;

        dimmedBlocker.AddComponent<GraphicRaycaster>();

        Image image = dimmedBlocker.AddComponent<Image>();
        image.color = Color.clear;
        image.raycastTarget = true;

        RectTransform rectTransform = dimmedBlocker.GetComponent<RectTransform>();
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;
    }

    void DrawDimmedBackground()
    {
        Color previousColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, dimmedAlpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = previousColor;
    }

    static bool IsPanelAllowed()
    {
        return Application.isEditor || Debug.isDebugBuild;
    }
}
