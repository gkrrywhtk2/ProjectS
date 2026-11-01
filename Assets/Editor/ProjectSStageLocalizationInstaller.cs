using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;

/// <summary>Authors the lobby, stage entry and level-selection copy using the shared typography theme.</summary>
public static class ProjectSStageLocalizationInstaller
{
    public static readonly (string key, string en, string ko, string ja)[] Translations =
    {
        ("stage.menu", "STAGE", "스테이지", "ステージ"),
        ("stage.start", "START", "시작", "スタート"),
        ("stage.play", "PLAY", "시작", "プレイ"),
        ("stage.level.title", "LEVEL {0}", "레벨 {0}", "レベル {0}"),
        ("stage.difficulty.normal", "NORMAL", "보통", "ノーマル"),
        ("stage.difficulty.hard", "HARD", "어려움", "ハード"),
        ("stage.difficulty.very_hard", "VERY HARD", "매우 어려움", "ベリーハード")
    };

    [MenuItem("Tools/ProjectS/Localization/Install Shield Egg Copy")]
    public static void InstallShieldEggCopy()
    {
        var monster = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Scripts/Monster/SO/Boss_SD.asset");
        var data = new SerializedObject(monster);
        var collection = LocalizationEditorSettings.GetStringTableCollection("Monster");
        foreach (StringTable table in collection.StringTables)
        {
            string code = table.LocaleIdentifier.Code;
            string name = code == "ko" ? data.FindProperty("monsterName").stringValue : code == "ja" ? "シールドエッグ" : "Shield Egg";
            string description = code == "ko" ? data.FindProperty("description").stringValue
                : code == "ja" ? "手に持った盾で攻撃を[5]回まで防ぎます。" : "Blocks up to [5] attacks with its shield.";
            if (table.GetEntry("monster.shield_egg.name") == null) table.AddEntry("monster.shield_egg.name", name);
            if (table.GetEntry("monster.shield_egg.description") == null) table.AddEntry("monster.shield_egg.description", description);
            EditorUtility.SetDirty(table); AssetDatabase.SaveAssetIfDirty(table);
        }
        data.FindProperty("localizedName.tableKey").stringValue = "Monster";
        data.FindProperty("localizedName.key").stringValue = "monster.shield_egg.name";
        data.FindProperty("localizedDescription.tableKey").stringValue = "Monster";
        data.FindProperty("localizedDescription.key").stringValue = "monster.shield_egg.description";
        data.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssetIfDirty(monster);
        EditorUtility.SetDirty(collection.SharedData); AssetDatabase.SaveAssetIfDirty(collection.SharedData);
    }

    [MenuItem("Tools/ProjectS/Localization/Install Stage Selection Localization")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity")
            throw new InvalidOperationException("Open Main.unity first.");
        Transform canvas = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");
        StageScript stage = canvas.Find("Stages").GetComponent<StageScript>();
        SelectLEVEL level = canvas.Find("Stages/SELECT LEVEL").GetComponent<SelectLEVEL>();
        var collection = LocalizationEditorSettings.GetStringTableCollection("Stage");
        foreach (StringTable table in collection.StringTables)
        {
            foreach (var row in Translations)
            {
                string value = table.LocaleIdentifier.Code == "ko" ? row.ko
                    : table.LocaleIdentifier.Code == "ja" ? row.ja : row.en;
                var entry = table.GetEntry(row.key) ?? table.AddEntry(row.key, value);
                if (row.key == "stage.level.title") entry.IsSmart = true;
            }
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);

        var menu = canvas.Find("Home_Basic/MiddleLayout/Button_Stage/Text_Stage").GetComponent<TMP_Text>();
        Bind(menu, "stage.menu", 52);
        Undo.RecordObject(menu.rectTransform, "Fit Stage Button Label");
        menu.rectTransform.sizeDelta = new Vector2(234, 68);
        Persist(menu.rectTransform);

        Bind(stage.playButtonVisual.start, "stage.start", 88);
        Bind(level.playbuttonvisual.start, "stage.play", 60);
        // Keep the action label above the energy cost, with contrast against the yellow button.
        var playRect = level.playbuttonvisual.start.rectTransform;
        Undo.RecordObject(playRect, "Fit Level Play Label");
        playRect.anchorMin = new Vector2(0, 1);
        playRect.anchorMax = new Vector2(1, 1);
        playRect.pivot = new Vector2(.5f, 1);
        playRect.anchoredPosition = new Vector2(0, -8);
        playRect.sizeDelta = new Vector2(-40, 90);
        Persist(playRect);

        Configure(level.levelName, UiTextRole.Title, 64, Color.white);
        Configure(level.defficultyLevel, UiTextRole.Label, 34, Color.white);
        Undo.RecordObject(level.defficultyLevel.rectTransform, "Fit Difficulty Label");
        level.defficultyLevel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 224);
        Persist(level.defficultyLevel.rectTransform);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        foreach (StringTable table in collection.StringTables) AssetDatabase.SaveAssetIfDirty(table);
        AssetDatabase.SaveAssetIfDirty(collection.SharedData);
        Debug.Log("[StageLocalization] Installed en/ko/ja copy and typography for the five stage-selection labels.");
    }

    static void Bind(TMP_Text text, string key, float size)
    {
        if (text == null) throw new InvalidOperationException("Missing stage label: " + key);
        var localizer = text.GetComponent<LocalizeStringEvent>() ?? Undo.AddComponent<LocalizeStringEvent>(text.gameObject);
        Undo.RecordObject(localizer, "Localize Stage Label");
        localizer.StringReference = new LocalizedString("Stage", key);
        localizer.OnUpdateString = new UnityEngine.Localization.Events.UnityEventString();
        UnityEventTools.AddPersistentListener(localizer.OnUpdateString, text.SetText);
        Undo.RecordObject(text, "Localize Stage Label");
        text.text = Translations.Single(x => x.key == key).en;
        Configure(text, UiTextRole.Action, size, new Color32(13, 30, 48, 255));
        Persist(localizer);
    }

    static void Configure(TMP_Text text, UiTextRole role, float size, Color color)
    {
        Undo.RecordObject(text, "Style Stage Label");
        text.enableAutoSizing = true;
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = size * .85f;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.color = color;
        text.raycastTarget = false;
        var style = text.GetComponent<UiTextStyle>() ?? Undo.AddComponent<UiTextStyle>(text.gameObject);
        Undo.RecordObject(style, "Style Stage Label");
        var serialized = new SerializedObject(style);
        serialized.FindProperty("role").enumValueIndex = (int)role;
        serialized.FindProperty("pointSize").floatValue = size;
        serialized.FindProperty("minimumSizeRatio").floatValue = .85f;
        serialized.FindProperty("overrideColor").boolValue = true;
        serialized.FindProperty("textColor").colorValue = color;
        serialized.ApplyModifiedProperties();
        style.Apply();
        Persist(style);
        Persist(text);
    }

    static void Persist(UnityEngine.Object target)
    {
        EditorUtility.SetDirty(target);
        PrefabUtility.RecordPrefabInstancePropertyModifications(target);
    }
}
