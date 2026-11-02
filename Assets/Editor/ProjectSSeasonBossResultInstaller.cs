#if UNITY_EDITOR
using System;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Assembles existing downloaded sprites; never generates artwork or rewrites Main.</summary>
public static class ProjectSSeasonBossResultInstaller
{
    const string Theme = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/";
    const string Output = "Assets/Resources/UI/SeasonBossResultScore.prefab";

    [MenuItem("Tools/ProjectS/UI/Build Season Boss Result Score")]
    public static void Install()
    {
        var tables = LocalizationEditorSettings.GetStringTableCollection("Stage");
        string[] codes = { "ko", "en", "ja" };
        string[,] values = { { "이번 점수", "최고 기록", "최고 기록 경신!" },
            { "THIS RUN", "BEST SCORE", "NEW BEST!" }, { "今回のスコア", "ベストスコア", "ベスト更新！" } };
        string[] keys = { "boss.result.current", "boss.result.best", "boss.result.newBest" };
        for (int locale = 0; locale < codes.Length; locale++)
        {
            var table = tables.GetTable(codes[locale]) as UnityEngine.Localization.Tables.StringTable;
            for (int key = 0; key < keys.Length; key++) table.AddEntry(keys[key], values[locale, key]);
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssetIfDirty(table);
        }
        EditorUtility.SetDirty(tables.SharedData);
        AssetDatabase.SaveAssetIfDirty(tables.SharedData);
        var theme = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "Prefabs/Prefabs_DemoScene_Panels/Popup_Leaderboard_Reward.prefab");
        var row = theme.transform.Find("Popup04_TopBar/ScrollView/Viewport/Content/ListFrame02_Blue");
        if (row == null) throw new InvalidOperationException("The downloaded leaderboard frame is required.");
        var root = Rect("SeasonBossResultScore", null, Vector2.zero, new Vector2(860, 300));
        root.gameObject.SetActive(false);
        try
        {
            var view = root.gameObject.AddComponent<SeasonBossResultScoreView>();
            for (int i = 0; i < 2; i++)
            {
                var card = UnityEngine.Object.Instantiate(row.gameObject, root, false).GetComponent<RectTransform>();
                card.name = i == 0 ? "ThisRun" : "Best";
                for (int child = card.childCount - 1; child >= 0; child--)
                    if (card.GetChild(child).name != "Inner" && card.GetChild(child).name != "Obilque")
                        UnityEngine.Object.DestroyImmediate(card.GetChild(child).gameObject);
                card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
                card.localScale = Vector3.one;
                card.anchoredPosition = new Vector2(0, i == 0 ? 48 : -76);
                card.sizeDelta = new Vector2(860, 112);
                Image("Trophy", card, "IconMisc/Icon_Trophy02.png", new Vector2(-362, 0), new Vector2(64, 64));
                var caption = Text("Caption", card, i == 0 ? "이번 점수" : "최고 기록", UiTextRole.Label,
                    new Vector2(-176, 0), new Vector2(278, 78));
                var score = Text("Score", card, "34,828", UiTextRole.Numeric,
                    new Vector2(190, 0), new Vector2(432, 90), TextAlignmentOptions.MidlineRight);
                if (i == 0) { view.currentCaption = caption; view.currentScore = score; }
                else { view.bestCaption = caption; view.bestScore = score; }
            }
            var badge = Image("NewBest", root, "Label/Title_Ribbon01_Yellow.png", new Vector2(0, 142), new Vector2(500, 76));
            var ribbon = badge.GetComponent<Image>();
            ribbon.type = UnityEngine.UI.Image.Type.Sliced;
            ribbon.preserveAspect = false;
            ribbon.pixelsPerUnitMultiplier = 2f;
            view.newBestBadge = badge.gameObject;
            view.newBestCaption = Text("Caption", badge, "최고 기록 경신!", UiTextRole.Label, Vector2.zero, new Vector2(320, 62), TextAlignmentOptions.Center, UiTextSurface.Light);
            foreach (Graphic graphic in root.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            PrefabUtility.SaveAsPrefabAsset(root.gameObject, Output);
        }
        finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
    }

    static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position; rect.sizeDelta = size;
        return rect;
    }
    static RectTransform Image(string name, Transform parent, string path, Vector2 position, Vector2 size)
    {
        var rect = Rect(name, parent, position, size);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Theme + "ResourcesData/Sprites/Components/" + path);
        if (image.sprite == null) throw new InvalidOperationException("Missing downloaded sprite " + path);
        image.preserveAspect = true;
        return rect;
    }
    static TMP_Text Text(string name, Transform parent, string value, UiTextRole role, Vector2 position, Vector2 size,
        TextAlignmentOptions alignment = TextAlignmentOptions.MidlineLeft, UiTextSurface surface = UiTextSurface.Default)
    {
        var rect = Rect(name, parent, position, size);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = UiTypographyTheme.Current.GetFont(role, "ko");
        text.text = value; text.color = surface == UiTextSurface.Light ? UiTypographyTheme.Current.koreanInkColor : Color.white;
        text.fontSize = text.fontSizeMax = role == UiTextRole.Numeric ? 60 : 36;
        text.enableAutoSizing = false;
        text.alignment = alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.richText = false;
        var style = UiTextStyle.SetRole(text, role);
        style.Configure(surface, true);
        style.SetAlignment(alignment);
        // Each locale uses its existing role profile; no copied Korean font-size override.
        style.Apply("ko");
        return text;
    }
}
#endif
