using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Tables;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>One-time authoring using Main's existing popup shell and reward frame.</summary>
public static class ProjectSShopBoxDropInfoInstaller
{
    const string Main = "Assets/Scenes/Main.unity";
    public const string BoxCards = "Shop/Scroll View/Viewport/Content/Box/Group_CardFrame03 (1)/";
    const string Theme = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/ResourcesData/Sprites/Components/";
    static TMP_Text textTemplate;

    [MenuItem("Tools/ProjectS/UI/Install Shop Box Drop Info")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != Main) throw new InvalidOperationException("Open Main.unity first.");
        Transform canvas = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");
        if (canvas.Find("Popup_ShopBoxDropInfo") is Transform existing)
        {
            AssignCardIcons(existing.GetComponent<ShopBoxDropInfoPopup>(), canvas);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[ShopBoxDropInfo] Already installed; authored layout preserved.");
            return;
        }
        Transform source = canvas.Find("Popup_EnergyPurchase/Panel");
        if (source == null) throw new InvalidOperationException("Main's popup shell is missing.");
        ShopBoxManager manager = canvas.Find("Shop").GetComponent<ShopBoxManager>();
        if (manager == null || manager.itemFramePrefab == null) throw new InvalidOperationException("Shop reward references are missing.");

        InstallTranslations();
        RectTransform root = Rect("Popup_ShopBoxDropInfo", canvas);
        root.gameObject.SetActive(false);
        Stretch(root);
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Shop Box Drop Info");
        var view = root.gameObject.AddComponent<ShopBoxDropInfoPopup>();
        view.boxManager = manager;
        Image dim = Image("Dimed", root, canvas.Find("Popup_EnergyPurchase/Dimed").GetComponent<Image>().sprite,
            new Color(0, 0, 0, .7f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        Button backdrop = dim.gameObject.AddComponent<Button>();
        backdrop.transition = Selectable.Transition.None;
        backdrop.navigation = new Navigation { mode = Navigation.Mode.None };
        UnityEventTools.AddPersistentListener(backdrop.onClick, view.Close);

        view.panel = UnityEngine.Object.Instantiate(source.gameObject, root).GetComponent<RectTransform>();
        view.panel.name = "Panel";
        if (PrefabUtility.IsPartOfPrefabInstance(view.panel))
            PrefabUtility.UnpackPrefabInstance(view.panel.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (Transform child in view.panel.Cast<Transform>().ToArray())
            if (child.name != "Bg" && child.name != "Top" && child.name != "Button_Close")
                UnityEngine.Object.DestroyImmediate(child.gameObject);
        foreach (LocalizeStringEvent component in view.panel.GetComponentsInChildren<LocalizeStringEvent>(true))
            UnityEngine.Object.DestroyImmediate(component);
        Place(view.panel, Vector2.zero, new Vector2(980, 1320));
        view.panel.GetComponentInChildren<Image>().raycastTarget = true;
        view.title = view.panel.Find("Top/Text_Title").GetComponent<TMP_Text>();
        textTemplate = view.title;
        view.title.text = "획득 아이템 정보";
        view.title.fontSize = view.title.fontSizeMax = 56;
        view.title.fontSizeMin = 38;
        UiTextStyle.SetRole(view.title, UiTextRole.Title);
        view.closeButton = view.panel.Find("Button_Close").GetComponent<Button>();
        view.closeButton.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(view.closeButton.onClick, view.Close);

        view.boxIcon = Image("BoxIcon", view.panel, manager.normalBoxData.Icon, Color.white);
        Place(view.boxIcon.rectTransform, new Vector2(-307, 430), new Vector2(220, 210));
        view.boxIcon.preserveAspect = true;
        AssignCardIcons(view, canvas);
        view.boxName = Text("BoxName", view.panel, "일반 상자", 50, UiTextRole.Title);
        Place(view.boxName.rectTransform, new Vector2(115, 474), new Vector2(550, 80));
        view.description = Text("Description", view.panel, "상자 1개당 보상 1종을 획득합니다.", 30, UiTextRole.Body);
        Place(view.description.rectTransform, new Vector2(115, 390), new Vector2(550, 105));
        view.itemHeading = Text("ItemHeading", view.panel, "아이템 / 획득 수량", 30, UiTextRole.Label);
        Place(view.itemHeading.rectTransform, new Vector2(-170, 275), new Vector2(490, 60));
        view.probabilityHeading = Text("ProbabilityHeading", view.panel, "획득 확률", 30, UiTextRole.Label);
        Place(view.probabilityHeading.rectTransform, new Vector2(302, 275), new Vector2(220, 60));
        view.probabilityHeading.alignment = TextAlignmentOptions.Right;

        RectTransform scroll = Rect("Scroll View", view.panel);
        Place(scroll, new Vector2(0, -112), new Vector2(870, 704));
        var hit = scroll.gameObject.AddComponent<Image>();
        hit.color = Color.clear;
        view.scrollRect = scroll.gameObject.AddComponent<ScrollRect>();
        view.scrollRect.horizontal = false;
        view.scrollRect.movementType = ScrollRect.MovementType.Clamped;
        view.scrollRect.scrollSensitivity = 40;
        RectTransform viewport = Rect("Viewport", scroll);
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        RectTransform content = Rect("Content", viewport);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(.5f, 1);
        content.sizeDelta = Vector2.zero;
        var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 14;
        layout.padding = new RectOffset(4, 4, 4, 4);
        layout.childControlHeight = layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        var fit = content.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        view.scrollRect.viewport = viewport;
        view.scrollRect.content = content;
        view.rowTemplate = BuildRow(content, manager.itemFramePrefab);

        view.emptyMessage = Text("EmptyMessage", view.panel, "현재 획득 가능한 아이템이 없습니다.", 34, UiTextRole.Body);
        Place(view.emptyMessage.rectTransform, new Vector2(0, -80), new Vector2(790, 160));
        view.emptyMessage.alignment = TextAlignmentOptions.Center;
        view.emptyMessage.gameObject.SetActive(false);
        view.note = Text("Note", view.panel, "상자 1개 기준 · 각 상자는 독립 추첨\n표시 확률은 반올림되어 합계가 100%와 다를 수 있습니다.", 27, UiTextRole.Body);
        Place(view.note.rectTransform, new Vector2(0, -548), new Vector2(858, 120));
        view.note.alignment = TextAlignmentOptions.Center;
        view.note.color = new Color(.32f, .38f, .47f);

        Polish(view);
        Connect(canvas.Find(BoxCards + "NormalBox/Button_Info"), view, false);
        Connect(canvas.Find(BoxCards + "EpicBox/Button_Info"), view, true);
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = LayerMask.NameToLayer("UI");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[ShopBoxDropInfo] Installed editable popup and both shop information buttons.");
    }

    [MenuItem("Tools/ProjectS/UI/Polish Shop Box Drop Info")]
    public static void PolishMain()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != Main) throw new InvalidOperationException("Open Main.unity first.");
        var view = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopBoxDropInfoPopup>(true)).Single();
        Undo.RegisterFullObjectHierarchyUndo(view.gameObject, "Polish Shop Box Drop Info");
        Polish(view);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[ShopBoxDropInfo] Polished typography, centered skill frames and enabled drag scrolling.");
    }

    static void Polish(ShopBoxDropInfoPopup view)
    {
        Place(view.panel, Vector2.zero, new Vector2(980, 1160));
        Place(view.boxIcon.rectTransform, new Vector2(-325, 332), new Vector2(180, 180));
        Place(view.boxName.rectTransform, new Vector2(115, 370), new Vector2(590, 76));
        Place(view.description.rectTransform, new Vector2(135, 291), new Vector2(630, 96));
        Place(view.itemHeading.rectTransform, new Vector2(-170, 207), new Vector2(490, 50));
        Place(view.probabilityHeading.rectTransform, new Vector2(282, 207), new Vector2(220, 50));
        CleanText(view.boxName, 50, true);
        CleanText(view.description, 31, false);
        CleanText(view.itemHeading, 29, true);
        CleanText(view.probabilityHeading, 29, true);
        view.description.color = new Color32(94, 110, 132, 255);
        view.itemHeading.color = view.probabilityHeading.color = new Color32(94, 110, 132, 255);
        Place(view.note.rectTransform, new Vector2(0, -480), new Vector2(858, 114));
        CleanText(view.note, 28, false);
        view.note.lineSpacing = 12;
        view.note.color = new Color32(105, 120, 142, 255);
        CleanText(view.emptyMessage, 34, false);

        ScrollRect scroll = view.scrollRect;
        Place((RectTransform)scroll.transform, new Vector2(0, -98), new Vector2(870, 548));
        scroll.vertical = true;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Elastic;
        scroll.elasticity = .12f;
        scroll.inertia = true;
        scroll.decelerationRate = .12f;
        scroll.scrollSensitivity = 45;
        scroll.GetComponent<Image>().raycastTarget = true;
        Stretch(scroll.viewport);
        scroll.viewport.offsetMax = new Vector2(-24, 0);
        var layout = scroll.content.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 12;
        layout.padding = new RectOffset(0, 0, 4, 4);
        var row = view.rowTemplate;
        row.GetComponent<LayoutElement>().preferredHeight = 148;
        row.GetComponent<Image>().color = new Color32(237, 243, 251, 255);
        var frame = (RectTransform)row.itemFrame.transform;
        frame.anchoredPosition = new Vector2(78, 0);
        frame.localScale = Vector3.one * .49f;
        // The in-game skill prefab uses a top-left origin for both its wrapper and its visual.
        // Center both levels only in this popup's template, retaining the shared asset elsewhere.
        var skill = row.itemFrame.skillframe_s;
        Place((RectTransform)skill.transform, Vector2.zero, new Vector2(150, 150));
        ((RectTransform)skill.transform).localScale = Vector3.one * 1.4f;
        foreach (Transform child in skill.transform)
        {
            var rect = (RectTransform)child;
            Place(rect, Vector2.zero, rect.sizeDelta);
        }
        AnchorLeft(row.itemName.rectTransform, new Vector2(158, 25), new Vector2(414, 62));
        AnchorLeft(row.quantity.rectTransform, new Vector2(158, -30), new Vector2(414, 46));
        CleanText(row.itemName, 36, true);
        CleanText(row.quantity, 30, false);
        CleanText(row.probability, 42, true);
        row.probability.rectTransform.anchoredPosition = new Vector2(-24, 0);
        row.probability.color = new Color32(34, 99, 182, 255);
        row.quantity.color = new Color32(107, 123, 146, 255);
        // All row surfaces pass their drag to the enclosing ScrollRect.
        foreach (Graphic graphic in row.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;

        Transform oldBar = scroll.transform.Find("Scrollbar");
        if (oldBar != null) UnityEngine.Object.DestroyImmediate(oldBar.gameObject);
        Sprite rounded = row.GetComponent<Image>().sprite;
        Image track = Image("Scrollbar", scroll.transform, rounded, new Color32(232, 239, 248, 255));
        track.type = UnityEngine.UI.Image.Type.Sliced;
        RectTransform trackRect = track.rectTransform;
        trackRect.anchorMin = new Vector2(1, 0); trackRect.anchorMax = Vector2.one;
        trackRect.pivot = new Vector2(1, .5f);
        trackRect.sizeDelta = new Vector2(10, -8);
        trackRect.anchoredPosition = Vector2.zero;
        Image handle = Image("Handle", trackRect, rounded, new Color32(141, 174, 216, 255));
        handle.type = UnityEngine.UI.Image.Type.Sliced;
        Stretch(handle.rectTransform);
        handle.raycastTarget = true;
        var bar = track.gameObject.AddComponent<Scrollbar>();
        bar.direction = Scrollbar.Direction.BottomToTop;
        bar.handleRect = handle.rectTransform;
        bar.targetGraphic = handle;
        bar.transition = Selectable.Transition.None;
        bar.navigation = new Navigation { mode = Navigation.Mode.None };
        scroll.verticalScrollbar = bar;
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        Transform oldDivider = view.panel.Find("FooterDivider");
        if (oldDivider != null) UnityEngine.Object.DestroyImmediate(oldDivider.gameObject);
        Image divider = Image("FooterDivider", view.panel, null, new Color32(226, 233, 243, 255));
        Place(divider.rectTransform, new Vector2(0, -413), new Vector2(844, 2));
        foreach (Transform child in view.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = LayerMask.NameToLayer("UI");
    }

    static void CleanText(TMP_Text text, float size, bool bold)
    {
        var sharedStyle = text.GetComponent<UiTextStyle>() ?? UiTextStyle.SetRole(text, UiTextRole.Label);
        sharedStyle.ConfigureKorean(UiTextSurface.Light, true, true);
        var style = text.GetComponent<ShopBoxDropInfoTypography>() ?? text.gameObject.AddComponent<ShopBoxDropInfoTypography>();
        string weight = bold ? "Bold" : "Medium";
        const string fonts = "Assets/Resources/UI/Typography/";
        style.korean = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + $"NotoSansKR-{weight} SDF.asset");
        style.english = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + $"Sen-{weight} SDF.asset");
        style.japanese = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fonts + $"NotoSansJP-{weight} SDF.asset");
        text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = size * .85f;
        text.lineSpacing = 0;
        style.Apply();
    }

    static ShopBoxDropInfoRow BuildRow(RectTransform content, ItemFrameData prefab)
    {
        RectTransform rect = Rect("RowTemplate", content);
        rect.gameObject.SetActive(false);
        var row = rect.gameObject.AddComponent<ShopBoxDropInfoRow>();
        var layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.preferredHeight = 160;
        var bg = rect.gameObject.AddComponent<Image>();
        bg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Theme + "Frame/ItemFrame00~03_Bg.png");
        bg.type = UnityEngine.UI.Image.Type.Sliced;
        bg.color = new Color(.86f, .92f, .98f);
        bg.raycastTarget = false;
        row.itemFrame = UnityEngine.Object.Instantiate(prefab, rect);
        row.itemFrame.name = "ItemFrame";
        RectTransform frameRect = (RectTransform)row.itemFrame.transform;
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(0, .5f);
        frameRect.pivot = new Vector2(.5f, .5f);
        frameRect.anchoredPosition = new Vector2(90, 0);
        frameRect.sizeDelta = new Vector2(236, 236);
        frameRect.localScale = Vector3.one * .54f;
        foreach (Animator animator in row.itemFrame.GetComponentsInChildren<Animator>(true)) animator.enabled = false;
        foreach (Button button in row.itemFrame.GetComponentsInChildren<Button>(true))
        {
            button.onClick = new Button.ButtonClickedEvent();
            button.enabled = false;
        }
        foreach (Graphic graphic in row.itemFrame.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        foreach (CanvasGroup group in row.itemFrame.GetComponentsInChildren<CanvasGroup>(true)) group.alpha = 1;
        row.itemName = Text("ItemName", rect, "아이템", 35, UiTextRole.Label);
        AnchorLeft(row.itemName.rectTransform, new Vector2(178, 29), new Vector2(428, 70));
        row.quantity = Text("Quantity", rect, "x100", 30, UiTextRole.Label);
        AnchorLeft(row.quantity.rectTransform, new Vector2(178, -38), new Vector2(428, 50));
        row.quantity.color = new Color(.35f, .40f, .50f);
        row.probability = Text("Probability", rect, "15.63%", 43, UiTextRole.Label);
        row.probability.alignment = TextAlignmentOptions.Right;
        row.probability.rectTransform.anchorMin = row.probability.rectTransform.anchorMax = new Vector2(1, .5f);
        row.probability.rectTransform.pivot = new Vector2(1, .5f);
        row.probability.rectTransform.anchoredPosition = new Vector2(-24, 0);
        row.probability.rectTransform.sizeDelta = new Vector2(220, 94);
        row.probability.color = new Color(.12f, .35f, .64f);
        return row;
    }

    static void Connect(Transform target, ShopBoxDropInfoPopup view, bool epic)
    {
        if (target == null) throw new InvalidOperationException("Shop info button is missing.");
        Undo.RegisterFullObjectHierarchyUndo(target.gameObject, "Connect Shop Box Information");
        var button = target.GetComponent<Button>() ?? Undo.AddComponent<Button>(target.gameObject);
        // The supplied info icons had no callbacks. Preserve any unrelated listeners on later setups.
        if (epic) UnityEventTools.AddPersistentListener(button.onClick, view.OpenEpic);
        else UnityEventTools.AddPersistentListener(button.onClick, view.OpenNormal);
        var hit = target.GetComponent<Image>() ?? Undo.AddComponent<Image>(target.gameObject);
        hit.color = Color.clear; hit.raycastTarget = true;
        button.targetGraphic = hit;
        button.transition = Selectable.Transition.None;
        PrefabUtility.RecordPrefabInstancePropertyModifications(button);
    }

    static void AssignCardIcons(ShopBoxDropInfoPopup view, Transform canvas)
    {
        Undo.RecordObject(view, "Connect Shop Box Icons");
        if (view.normalBoxCardIcon == null) view.normalBoxCardIcon = canvas.Find(BoxCards + "NormalBox/ItemIcon").GetComponent<Image>();
        if (view.epicBoxCardIcon == null) view.epicBoxCardIcon = canvas.Find(BoxCards + "EpicBox/ItemIcon").GetComponent<Image>();
        if (view.boxIcon.sprite == null) view.boxIcon.sprite = view.normalBoxCardIcon.sprite;
        EditorUtility.SetDirty(view);
    }

    static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }
    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position; rect.sizeDelta = size; rect.localScale = Vector3.one;
    }
    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    static void AnchorLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, .5f);
        rect.anchoredPosition = position; rect.sizeDelta = size;
    }
    static Image Image(string name, Transform parent, Sprite sprite, Color color)
    {
        var image = Rect(name, parent).gameObject.AddComponent<Image>();
        image.sprite = sprite; image.color = color; image.raycastTarget = false;
        return image;
    }
    static TMP_Text Text(string name, Transform parent, string value, float size, UiTextRole role)
    {
        var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = textTemplate.font; text.fontSharedMaterial = textTemplate.fontSharedMaterial;
        text.text = value; text.fontSize = text.fontSizeMax = size;
        text.fontSizeMin = size * .8f; text.enableAutoSizing = true;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.color = new Color(.12f, .18f, .28f); text.raycastTarget = false;
        UiTextStyle.SetRole(text, role);
        return text;
    }

    static void InstallTranslations()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection("Shop");
        var entries = new[]
        {
            ("title", "획득 아이템 정보", "Possible Rewards", "獲得アイテム情報"),
            ("description", "상자 1개당 보상 1종을 획득합니다.", "Each box grants one reward from this list.", "ボックス1個につき報酬を1種類獲得します。"),
            ("item", "아이템 / 획득 수량", "Item / Quantity", "アイテム / 獲得数"),
            ("probability", "획득 확률", "Drop Rate", "獲得確率"),
            ("note", "상자 1개 기준 · 각 상자는 독립 추첨\n표시 확률은 반올림되어 합계가 100%와 다를 수 있습니다.", "Per box · Each box is drawn independently.\nRounded percentages may not add up to 100%.", "ボックス1個あたり・各抽選は独立しています。\n四捨五入により合計が100%にならない場合があります。"),
            ("empty", "현재 획득 가능한 아이템이 없습니다.", "No rewards are currently available.", "現在獲得できるアイテムはありません。")
        };
        foreach (StringTable table in collection.StringTables)
        {
            foreach (var (key, ko, en, ja) in entries)
                if (table.GetEntry("shop.drop_info." + key) == null)
                    table.AddEntry("shop.drop_info." + key, table.LocaleIdentifier.Code switch { "ko" => ko, "ja" => ja, _ => en });
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
    }
}
