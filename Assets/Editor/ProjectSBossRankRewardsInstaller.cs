using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class ProjectSBossRankRewardsInstaller
{
    public const string PrefabPath = "Assets/Prefabs/UI/BossRankRewardsUI.prefab";
    public const string TablePath = "Assets/Scripts/Stage/Boss/Rewards/BossRankRewards_Season01.asset";
    public const string SourcePath = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/Prefabs/Prefabs_DemoScene_Panels/Popup_Leaderboard_Reward.prefab";

    [MenuItem("Tools/ProjectS/Boss/Place Reward Table UI in Main")]
    public static void Install()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity" || scene.isDirty || Application.isPlaying)
            throw new InvalidOperationException("Open the saved Main scene outside Play Mode first.");
        var table = AssetDatabase.LoadAssetAtPath<BossRankRewardTable>(TablePath);
        if (!BossRankRewardWorkbookImporter.Import(table)) throw new InvalidOperationException("Reward workbook import failed.");
        var prefab = AssetDatabase.LoadAssetAtPath<BossRankRewardPopup>(PrefabPath) ?? Build(table);
        RefreshPreview(table);
        var roots = scene.GetRootGameObjects();
        var controller = roots.SelectMany(r => r.GetComponentsInChildren<BossContentController>(true)).Single();
        var ranking = roots.SelectMany(r => r.GetComponentsInChildren<BossRankingPopup>(true)).Single();
        var popup = roots.SelectMany(r => r.GetComponentsInChildren<BossRankRewardPopup>(true)).SingleOrDefault();
        if (popup == null)
        {
            popup = ((GameObject)PrefabUtility.InstantiatePrefab(prefab.gameObject, ranking.transform.parent)).GetComponent<BossRankRewardPopup>();
            popup.name = "BossRankRewardsUI";
            popup.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(popup.gameObject);
        }
        var serialized = new SerializedObject(controller);
        serialized.FindProperty("rankRewardsPage").objectReferenceValue = popup;
        serialized.FindProperty("rankRewardsPopupPrefab").objectReferenceValue = prefab.gameObject;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save Main.");
    }

    static BossRankRewardPopup Build(BossRankRewardTable table)
    {
        var holder = new GameObject("Reward UI authoring"); holder.SetActive(false);
        try
        {
            var root = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath), holder.transform, false);
            root.name = "BossRankRewardsUI";
            root.SetActive(false);
            var view = root.AddComponent<BossRankRewardPopup>(); view.rewardTable = table;
            var panel = (RectTransform)root.transform.Find("Popup04_TopBar");
            panel.sizeDelta = new Vector2(1020, 1560);
            var top = (RectTransform)panel.Find("Top");
            top.anchorMin = new Vector2(0, 1); top.anchorMax = Vector2.one; top.pivot = new Vector2(.5f, 1);
            top.anchoredPosition = Vector2.zero; top.sizeDelta = new Vector2(0, 160);
            view.title = top.Find("Text_Title").GetComponent<TMP_Text>();
            view.title.rectTransform.sizeDelta = new Vector2(800, 136);
            ConfigureStyle(view.title, UiTextRole.Title, 56);
            var titleStyle = view.title.GetComponent<UiTextStyle>();
            titleStyle.EditLocale("ja").pointSize = 60;
            foreach (string code in new[] { "pt-PT", "pt-BR" })
            {
                var profile = titleStyle.EditLocale(code);
                profile.pointSize = 58; profile.multiline = true; profile.maximumLines = 2;
            }
            ConfigureFixedSingleLineFallback(titleStyle);
            view.closeButton = root.transform.Find("Button_Close03").GetComponent<Button>();
            var scroll = (RectTransform)panel.Find("ScrollView");
            scroll.offsetMin = new Vector2(24, 42); scroll.offsetMax = new Vector2(-24, -174);
            var viewport = (RectTransform)scroll.Find("Viewport");
            viewport.offsetMin = viewport.offsetMax = Vector2.zero;
            view.rows = (RectTransform)viewport.Find("Content");
            view.rows.anchorMin = new Vector2(0, 1); view.rows.anchorMax = Vector2.one;
            view.rows.pivot = new Vector2(.5f, 1); view.rows.anchoredPosition = Vector2.zero; view.rows.sizeDelta = Vector2.zero;
            var fitter = view.rows.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            ((RectTransform)top.Find("Icon_Deco_Leaf")).anchoredPosition = new Vector2(-440, 0);
            ((RectTransform)top.Find("Icon_Deco_Right")).anchoredPosition = new Vector2(440, 0);
            var layout = view.rows.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(40, 40, 24, 24); layout.spacing = 14;
            layout.childControlWidth = layout.childForceExpandWidth = layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            while (view.rows.childCount > table.Tiers.Count) Object.DestroyImmediate(view.rows.GetChild(view.rows.childCount - 1).gameObject);
            for (int i = 0; i < view.rows.childCount; i++)
            {
                var row = view.rows.GetChild(i);
                var binding = row.gameObject.AddComponent<BossRankRewardRow>();
                binding.rankLabel = row.Find("Text").GetComponent<TMP_Text>();
                var oldStyle = binding.rankLabel.GetComponent<UiTextStyle>();
                // The source TMP is the user's authored appearance. A style's historical
                // baseline can predate it, so removing the style must not restore that baseline.
                if (oldStyle != null) Object.DestroyImmediate(oldStyle);
                if (binding.rankLabel.GetComponent<LocalizedFontIgnore>() == null)
                    binding.rankLabel.gameObject.AddComponent<LocalizedFontIgnore>();
                // Keep every rank label's original typeface, material and sizing settings.
                var height = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
                height.minHeight = height.preferredHeight = 160;
                binding.secondIcon = row.Find("Icon_Gem").GetComponent<Image>();
                var left = row.Find("Icon_Star") ?? row.Find("Icon_RewardExtra");
                if (left == null) { left = Object.Instantiate(binding.secondIcon.transform, row, false); left.name = "Icon_RewardExtra"; }
                binding.firstIcon = left.GetComponent<Image>();
                binding.firstQuantity = left.Find("Text_Num").GetComponent<TMP_Text>();
                binding.secondQuantity = binding.secondIcon.transform.Find("Text_Num").GetComponent<TMP_Text>();
                ConfigureSlot(binding.firstIcon, binding.firstQuantity, -210);
                ConfigureSlot(binding.secondIcon, binding.secondQuantity, -70);
                view.rowViews.Add(binding);
            }
            PopulatePreview(view, table);
            return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath).GetComponent<BossRankRewardPopup>();
        }
        finally { Object.DestroyImmediate(holder); }
    }

    static void ConfigureSlot(Image image, TMP_Text quantity, float x)
    {
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1, .5f); rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(x, 0); rect.sizeDelta = new Vector2(104, 104);
        image.preserveAspect = true; image.raycastTarget = false;
        // Reserve space between long quantities while keeping the old right edge.
        quantity.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 120);
        quantity.rectTransform.anchoredPosition += new Vector2(8, 0);
        ConfigureStyle(quantity, UiTextRole.Numeric, 40);
        ConfigureFixedSingleLineFallback(quantity.GetComponent<UiTextStyle>());
    }

    static void ConfigureFixedSingleLineFallback(UiTextStyle style)
    {
        // Keep each locale's calibrated size unless the actual content needs to shrink.
        // Configure the authoring component without applying runtime text state.
        var settings = new SerializedObject(style);
        settings.FindProperty("autoSizeInFixedRect").boolValue = true;
        settings.FindProperty("minimumSizeRatio").floatValue = .5f;
        settings.FindProperty("preserveLocaleSizeInFixedRect").boolValue = true;
        settings.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ConfigureStyle(TMP_Text text, UiTextRole role, float size)
    {
        var old = text.GetComponent<UiTextStyle>();
        if (old != null)
        {
            var font = old.AuthoredFont; var material = old.AuthoredMaterial;
            Object.DestroyImmediate(old); text.font = font; text.fontSharedMaterial = material;
        }
        text.fontSize = size; text.enableAutoSizing = false;
        text.textWrappingMode = TextWrappingModes.NoWrap; text.raycastTarget = false;
        var style = text.gameObject.AddComponent<UiTextStyle>();
        var serialized = new SerializedObject(style);
        serialized.FindProperty("role").enumValueIndex = (int)role;
        serialized.FindProperty("koreanPointSize").floatValue = size;
        serialized.ApplyModifiedPropertiesWithoutUndo(); style.MigratePresentation();
        foreach (string locale in new[] { "en", "ja", "pt-PT", "pt-BR" }) style.EditLocale(locale).pointSize = size;
    }

    public static void RefreshPreview(BossRankRewardTable table)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) return;
        var root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            var view = root.GetComponent<BossRankRewardPopup>();
            if (view.rewardTable != table) return;
            PopulatePreview(view, table);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void PopulatePreview(BossRankRewardPopup view, BossRankRewardTable table)
    {
        view.Initialize(table, null);
        view.title.text = ProjectSLocalization.RuntimeForLocale("boss.rewards_title", "en");
        for (int i = 0; i < table.Tiers.Count; i++)
            view.rowViews[i].Bind(table.Tiers[i], CultureInfo.InvariantCulture);
    }
}
