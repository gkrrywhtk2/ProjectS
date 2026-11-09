using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEditor.Localization;
using UnityEngine.Localization.Tables;

/// <summary>Places the seasonal ranking as an editable Main scene prefab instance.</summary>
public static class ProjectSBossRankingInstaller
{
    const string MainScenePath = "Assets/Scenes/Main.unity";
    const string RankingPrefabPath =
        "Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/Prefabs/Prefabs_DemoScene_Panels/Ranking_All.prefab";
    public const string SkillFrameSourcePath = "Assets/Scripts/Skill/SkillPage/SkillFrame.prefab";
    public const string SkillIconPath = "Assets/Prefabs/UI/BossRankingSkillIcon.prefab";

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
        var definitions = AssetDatabase.FindAssets("t:SkillDefinitionSO")
            .Select(guid => AssetDatabase.LoadAssetAtPath<SkillDefinitionSO>(AssetDatabase.GUIDToAssetPath(guid)))
            .OrderBy(skill => skill.SkillId).ToArray();
        var catalog = rankingSerialized.FindProperty("recordSkillDefinitions");
        catalog.arraySize = definitions.Length;
        for (int i = 0; i < definitions.Length; i++) catalog.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
        rankingSerialized.ApplyModifiedPropertiesWithoutUndo();
        InstallSkillLabels();
        var skillIcon = EnsureSkillIconPrefab();
        Transform rows = ranking.transform.Find("ScrollRect/Viewport/Content");
        ConfigureRow(rows.Find("List_Focus"), skillIcon);
        for (int i = 1; i <= 9; i++) ConfigureRow(rows.Find($"List ({i})"), skillIcon);
        var attribution = rows.Find("CountryAttribution");
        if (attribution != null) attribution.gameObject.SetActive(false);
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

    public static BossRankingSkillIcon EnsureSkillIconPrefab()
    {
        var existing = AssetDatabase.LoadAssetAtPath<BossRankingSkillIcon>(SkillIconPath);
        if (existing != null) return existing;
        var holder = new GameObject("Ranking frame authoring");
        holder.SetActive(false);
        try
        {
            var source = AssetDatabase.LoadAssetAtPath<SkillFrame>(SkillFrameSourcePath);
            var copy = UnityEngine.Object.Instantiate(source, holder.transform, false);
            copy.name = "Frame";
            var view = copy.gameObject.AddComponent<BossRankingSkillIcon>();
            view.icon = copy.icon; view.border = copy.border; view.levelLabel = copy.lv_Text;
            foreach (var item in new[] { copy.slider.gameObject, copy.upArrow.gameObject,
                copy.locked_Icon.gameObject, copy.locked_Text.gameObject }) UnityEngine.Object.DestroyImmediate(item);
            UnityEngine.Object.DestroyImmediate(copy.GetComponent<Button>());
            UnityEngine.Object.DestroyImmediate(copy);
            view.icon.type = Image.Type.Simple; view.icon.preserveAspect = true;
            // Keep the original Frame's dimensions, nine-sliced artwork and icon rectangle.
            // Rows scale this whole prefab uniformly instead of stretching its fixed-size icon.
            ConfigureText(view.levelLabel, UiTextRole.Numeric, 52f, TextAlignmentOptions.TopLeft);
            var levelStyle = view.levelLabel.GetComponent<UiTextStyle>();
            levelStyle.EditLocale("en").pointSize = 58;
            levelStyle.EditLocale("ja").pointSize = 58;
            levelStyle.EditLocale("pt-PT").pointSize = 54;
            levelStyle.EditLocale("pt-BR").pointSize = 54;
            var labelRect = view.levelLabel.rectTransform;
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(10, 8); labelRect.offsetMax = new Vector2(-6, -8);
            view.levelLabel.text = "Lv.0";
            foreach (var graphic in view.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            var prefab = PrefabUtility.SaveAsPrefabAsset(view.gameObject, SkillIconPath);
            return prefab.GetComponent<BossRankingSkillIcon>();
        }
        finally { UnityEngine.Object.DestroyImmediate(holder); }
    }

    public static void ConfigureRow(Transform row, BossRankingSkillIcon skillPrefab)
    {
        if (row == null) throw new InvalidOperationException("A ranking row is missing.");
        if (row.GetComponent<BossRankingRecordSkills>() != null) return; // Preserve subsequent scene edits.
        var view = row.gameObject.AddComponent<BossRankingRecordSkills>();
        var flag = row.Find("Icon_Flag");
        if (flag != null) flag.gameObject.SetActive(false);
        var oldClick = row.GetComponent<BossRankingRowProfileButton>();
        if (oldClick != null) UnityEngine.Object.DestroyImmediate(oldClick);
        var height = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
        height.minHeight = height.preferredHeight = 144;
        foreach (Transform child in row)
            if (child.name.StartsWith("Profile_", StringComparison.Ordinal))
                Place((RectTransform)child, new Vector2(0, .5f), new Vector2(.5f, .5f), new Vector2(152, 0), new Vector2(88, 88));
        var nickname = row.Find("Text_Name").GetComponent<TMP_Text>();
        ConfigureText(nickname, UiTextRole.Label, 32, TextAlignmentOptions.MidlineLeft);
        nickname.overflowMode = TextOverflowModes.Ellipsis;
        nickname.richText = false;
        nickname.rectTransform.anchorMin = new Vector2(0, .5f);
        nickname.rectTransform.anchorMax = new Vector2(1, .5f);
        nickname.rectTransform.offsetMin = new Vector2(216, -34);
        nickname.rectTransform.offsetMax = new Vector2(-720, 34);
        view.scoreLabel = row.Find("Text_Score").GetComponent<TMP_Text>();
        ConfigureText(view.scoreLabel, UiTextRole.Numeric, 32, TextAlignmentOptions.MidlineRight);
        Place(view.scoreLabel.rectTransform, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-16, 0), new Vector2(280, 68));
        var group = new GameObject("RecordSkills", typeof(RectTransform)).GetComponent<RectTransform>();
        group.SetParent(row, false);
        Place(group, new Vector2(1, .5f), new Vector2(1, .5f), new Vector2(-312, 0), new Vector2(392, 94));
        view.slots = new BossRankingSkillIcon[BossRankingRecordSkills.MaximumSkills];
        for (int i = 0; i < view.slots.Length; i++)
        {
            var icon = ((GameObject)PrefabUtility.InstantiatePrefab(skillPrefab.gameObject, group)).GetComponent<BossRankingSkillIcon>();
            icon.name = "Skill_" + i;
            var rect = (RectTransform)icon.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(36 + i * 80, 0);
            rect.localScale = Vector3.one * (72f / 185f);
            icon.gameObject.SetActive(false);
            view.slots[i] = icon;
        }
        var missing = new GameObject("RecordUnavailable", typeof(RectTransform), typeof(TextMeshProUGUI));
        missing.transform.SetParent(group, false);
        view.unavailableLabel = missing.GetComponent<TMP_Text>();
        view.unavailableLabel.font = nickname.GetComponent<UiTextStyle>().AuthoredFont ?? nickname.font;
        view.unavailableLabel.fontSharedMaterial = nickname.GetComponent<UiTextStyle>().AuthoredMaterial ?? nickname.fontSharedMaterial;
        view.unavailableLabel.color = Color.white;
        ConfigureText(view.unavailableLabel, UiTextRole.Label, 28, TextAlignmentOptions.MidlineLeft);
        view.unavailableLabel.text = "No data";
        view.unavailableLabel.rectTransform.anchorMin = Vector2.zero;
        view.unavailableLabel.rectTransform.anchorMax = Vector2.one;
        view.unavailableLabel.rectTransform.offsetMin = view.unavailableLabel.rectTransform.offsetMax = Vector2.zero;
        foreach (Transform child in group.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = row.gameObject.layer;
        PrefabUtility.RecordPrefabInstancePropertyModifications(row);
        foreach (var component in row.GetComponentsInChildren<Component>(true))
            if (component != null) { EditorUtility.SetDirty(component); PrefabUtility.RecordPrefabInstancePropertyModifications(component); }
    }

    static void ConfigureText(TMP_Text text, UiTextRole role, float size, TextAlignmentOptions alignment)
    {
        var old = text.GetComponent<UiTextStyle>();
        if (old != null)
        {
            var font = old.AuthoredFont; var material = old.AuthoredMaterial;
            UnityEngine.Object.DestroyImmediate(old);
            if (font != null) text.font = font;
            if (material != null) text.fontSharedMaterial = material;
        }
        text.fontSize = size; text.enableAutoSizing = false;
        text.alignment = alignment; text.textWrappingMode = TextWrappingModes.NoWrap;
        text.margin = new Vector4(3, 0, 3, 0); text.raycastTarget = false;
        var style = text.gameObject.AddComponent<UiTextStyle>();
        var serialized = new SerializedObject(style);
        serialized.FindProperty("role").enumValueIndex = (int)role;
        serialized.FindProperty("koreanPointSize").floatValue = size;
        serialized.FindProperty("koreanAlignment").intValue = (int)alignment;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        style.MigratePresentation();
        foreach (string locale in new[] { "en", "ja", "pt-PT", "pt-BR" }) style.EditLocale(locale).pointSize = size;
        EditorUtility.SetDirty(style);
    }

    static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = anchor; rect.pivot = pivot;
        rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one;
    }

    static void InstallSkillLabels()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection("PublicProfile");
        foreach (StringTable table in collection.StringTables)
        {
            string value = table.LocaleIdentifier.Code switch {
                "ko" => "정보 없음", "ja" => "情報なし", "pt-PT" or "pt-BR" => "Sem dados", _ => "No data" };
            if (table.GetEntry("profile.recordMissingShort") != null) continue;
            table.AddEntry("profile.recordMissingShort", value);
            EditorUtility.SetDirty(table); AssetDatabase.SaveAssetIfDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData); AssetDatabase.SaveAssetIfDirty(collection.SharedData);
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
