using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>One-time migration from a runtime clone to an editable Main scene object.</summary>
public static class ProjectSBossStageEntryInstaller
{
    const string MainScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Tools/ProjectS/Boss/Place BossStageEntry in Main Scene")]
    public static void Install()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != MainScenePath)
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Open Assets/Scenes/Main.unity before placing BossStageEntry.");
            scene = EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        }

        BossContentController controller = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BossContentController>(true))
            .SingleOrDefault();
        StageScript source = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<StageScript>(true))
            .SingleOrDefault(stage => stage.gameObject.name == "Stages");
        if (controller == null || source == null)
            throw new InvalidOperationException("Main scene boss controller or Stages UI is missing.");

        BossStageEntryView existing = scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BossStageEntryView>(true))
            .SingleOrDefault(view => view.gameObject.name == "BossStageEntry");
        if (existing != null)
        {
            AssignReference(controller, existing);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BossStageEntry] Existing scene object retained and controller reference checked.");
            return;
        }

        BossRunSession session = controller.GetComponent<BossRunSession>();
        if (session == null || session.Content == null || session.Content.BossData == null)
            throw new InvalidOperationException("Boss season content is missing from Main scene.");

        GameObject root = UnityEngine.Object.Instantiate(source.gameObject, source.transform.parent);
        root.name = "BossStageEntry";
        root.SetActive(false);
        root.transform.SetAsLastSibling();
        StageScript stage = root.GetComponent<StageScript>();
        if (stage == null || stage.stageVisuals == null || stage.stageVisuals.Length == 0)
            throw new InvalidOperationException("The copied stage artwork has no stage visuals.");

        StageVisualUI activeVisual = stage.stageVisuals[stage.stageVisuals.Length - 1];
        if (activeVisual == null || !activeVisual.transform.IsChildOf(root.transform))
            throw new InvalidOperationException("Stage visual references were not copied into BossStageEntry.");
        foreach (StageVisualUI visual in stage.stageVisuals)
            if (visual != null) visual.gameObject.SetActive(visual == activeVisual);

        Transform background = Require(activeVisual.transform, "Background_05");
        Image backgroundImage = Require(background, "BgColor (4)").GetComponent<Image>();
        Sprite bossBackground = ReadReference<Sprite>(controller, "bossBackgroundSprite");
        if (backgroundImage != null && bossBackground != null)
        {
            backgroundImage.sprite = bossBackground;
            backgroundImage.color = Color.white;
            backgroundImage.type = Image.Type.Simple;
            backgroundImage.raycastTarget = false;
            AspectRatioFitter aspect = backgroundImage.GetComponent<AspectRatioFitter>()
                ?? backgroundImage.gameObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspect.aspectRatio = bossBackground.rect.width / bossBackground.rect.height;
        }
        if (background.GetComponent<RectMask2D>() == null)
            background.gameObject.AddComponent<RectMask2D>();
        // The seasonal illustration includes the boss, heroes and environment.
        foreach (Transform layer in background)
            layer.gameObject.SetActive(layer == backgroundImage?.transform);

        TMP_Text title = stage.StageNameText;
        ConfigureText(title, "SEASON BOSS", 70f, 48f);
        SetRect(title.rectTransform, 0f, 864f, 900f, 140f);

        Transform common = Require(root.transform, "commonness");
        TMP_Text season = Require(common, "Text_Info").GetComponent<TMP_Text>();
        LocalizeStringEvent localizer = season.GetComponent<LocalizeStringEvent>();
        if (localizer != null) UnityEngine.Object.DestroyImmediate(localizer);
        int seconds = Mathf.CeilToInt(session.Content.DurationSeconds);
        ConfigureText(season,
            $"{session.Content.SeasonLabel}  ·  {seconds / 60:00}:{seconds % 60:00}", 42f, 32f);
        SetRect(season.rectTransform, 0f, 718f, 900f, 68f);

        Transform scoreFrame = Require(common, "BorderFrame_Line_Hexagon");
        SetRect((RectTransform)scoreFrame, 0f, 600f, 510f, 116f);
        ConfigureFrameIcon(Require(scoreFrame, "Sword"), null, 88f, 61f);
        TMP_Text score = Require(scoreFrame, "Text (TMP)").GetComponent<TMP_Text>();
        ConfigureText(score, "BEST  --", 46f, 30f);
        SetFrameLabelRect(score.rectTransform, 124f, 18f);

        TMP_Text hint = UnityEngine.Object.Instantiate(season, common);
        hint.gameObject.name = "BossDamageHint";
        ConfigureText(hint, "Boss damage is your score", 36f, 28f);
        SetRect(hint.rectTransform, 0f, -300f, 900f, 70f);

        Require(common, "Button_Prev").gameObject.SetActive(false);
        Require(common, "Button_Next").gameObject.SetActive(false);
        SetInactive(root.transform.Find("SELECT LEVEL"));
        SetInactive(root.transform.Find("RuneInfo"));

        GameObject rankingPrefab = ReadReference<GameObject>(controller, "rankingPopupPrefab");
        Sprite rankingIcon = rankingPrefab?.transform.Find(
            "ScrollRect/Viewport/Content/List (1)/Icon_Medal")?.GetComponent<Image>()?.sprite;
        Sprite rewardsIcon = ReadReference<Sprite>(controller, "rankRewardsButtonIcon");
        Button rankingButton = CreateActionButton(common, scoreFrame, "BossRankingButton",
            -205f, rankingIcon, "RANKING", out TMP_Text rankingLabel);
        Button rewardsButton = CreateActionButton(common, scoreFrame, "BossRankRewardsButton",
            205f, rewardsIcon, "REWARDS", out TMP_Text rewardsLabel);

        PlayButtonVisual playVisual = stage.playButtonVisual;
        if (playVisual == null || playVisual.start == null)
            throw new InvalidOperationException("Stage start button is missing.");
        playVisual.Refresh(true);
        ConfigureText(playVisual.start, "START", 88f, 48f);
        Button startButton = playVisual.GetComponent<Button>();
        Button backButton = Require(common, "Button_Back").GetComponent<Button>();
        if (startButton == null || backButton == null)
            throw new InvalidOperationException("Boss entry start or back button is missing.");

        // A second StageScript would interfere with StageManager's stage discovery.
        UnityEngine.Object.DestroyImmediate(stage);
        BossStageEntryView view = root.AddComponent<BossStageEntryView>();
        SerializedObject references = new SerializedObject(view);
        Assign(references, "seasonArtwork", backgroundImage);
        Assign(references, "title", title);
        Assign(references, "season", season);
        Assign(references, "bestScore", score);
        Assign(references, "damageHint", hint);
        Assign(references, "backButton", backButton);
        Assign(references, "startButton", startButton);
        Assign(references, "playButtonVisual", playVisual);
        Assign(references, "rankingButton", rankingButton);
        Assign(references, "rankingLabel", rankingLabel);
        Assign(references, "rewardsButton", rewardsButton);
        Assign(references, "rewardsLabel", rewardsLabel);
        references.ApplyModifiedPropertiesWithoutUndo();
        AssignReference(controller, view);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("Could not save Main.unity with BossStageEntry.");
        Debug.Log("[BossStageEntry] Placed editable BossStageEntry in Main.unity.");
    }

    static Button CreateActionButton(Transform parent, Transform source, string name,
        float x, Sprite iconSprite, string text, out TMP_Text label)
    {
        GameObject instance = UnityEngine.Object.Instantiate(source.gameObject, parent);
        instance.name = name;
        SetRect((RectTransform)instance.transform, x, -430f, 344f, 112f);
        ConfigureFrameIcon(Require(instance.transform, "Sword"), iconSprite, 76f, 52f);
        label = Require(instance.transform, "Text (TMP)").GetComponent<TMP_Text>();
        ConfigureText(label, text, 40f, 30f);
        SetFrameLabelRect(label.rectTransform, 108f, 14f);
        Image image = instance.GetComponent<Image>();
        image.raycastTarget = true;
        Button button = instance.AddComponent<Button>();
        button.targetGraphic = image;
        return button;
    }

    static void ConfigureFrameIcon(Transform target, Sprite sprite, float size, float x)
    {
        Image icon = target.GetComponent<Image>();
        if (sprite != null) icon.sprite = sprite;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        RectTransform rect = icon.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(x, 0f);
        rect.sizeDelta = new Vector2(size, size);
    }

    static void ConfigureText(TMP_Text label, string text, float maxSize, float minSize)
    {
        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.enableAutoSizing = true;
        label.fontSize = maxSize;
        label.fontSizeMax = maxSize;
        label.fontSizeMin = minSize;
    }

    static void SetRect(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    static void SetFrameLabelRect(RectTransform rect, float left, float right)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, 4f);
        rect.offsetMax = new Vector2(-right, -4f);
    }

    static void SetInactive(Transform target)
    {
        if (target != null) target.gameObject.SetActive(false);
    }

    static Transform Require(Transform parent, string path)
    {
        Transform found = parent.Find(path);
        return found != null ? found : throw new InvalidOperationException(
            $"Boss entry source is missing {parent.name}/{path}.");
    }

    static T ReadReference<T>(UnityEngine.Object target, string name) where T : UnityEngine.Object
    {
        return new SerializedObject(target).FindProperty(name)?.objectReferenceValue as T;
    }

    static void Assign(SerializedObject serialized, string name, UnityEngine.Object reference)
    {
        SerializedProperty property = serialized.FindProperty(name);
        if (property == null)
            throw new InvalidOperationException($"Boss entry field {name} is missing.");
        property.objectReferenceValue = reference;
    }

    static void AssignReference(BossContentController controller, BossStageEntryView view)
    {
        SerializedObject serialized = new SerializedObject(controller);
        Assign(serialized, "bossStageEntry", view);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(controller);
    }
}
