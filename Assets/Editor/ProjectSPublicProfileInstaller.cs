using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Uses the same CasualUI0 popup shell as boss rewards and the game's existing rune slots.</summary>
public static class ProjectSPublicProfileInstaller
{
    const string Theme = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/";
    const string Output = "Assets/Resources/UI/PlayerPublicProfilePopup.prefab";
    static TMP_Text textStyle;
    static Transform blueRow;

    [MenuItem("Tools/ProjectS/UI/Build Public Profile Popup")]
    public static void Install()
    {
        var theme = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "Prefabs/Prefabs_DemoScene_Panels/Popup_Leaderboard_Reward.prefab");
        var profileTheme = AssetDatabase.LoadAssetAtPath<GameObject>(Theme + "Prefabs/Prefabs_DemoScene_Panels/Popup_Leaderboard_PlayerInfo.prefab");
        var runeTheme = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Scripts/Rune/RuneSlot_HeroDetail.prefab");
        textStyle = theme.transform.Find("Popup04_TopBar/Top/Text_Title").GetComponent<TMP_Text>();
        blueRow = theme.transform.Find("Popup04_TopBar/ScrollView/Viewport/Content/ListFrame02_Blue");
        var root = Rect("PlayerPublicProfilePopup", null);
        root.gameObject.SetActive(false);
        Stretch(root);
        var view = root.gameObject.AddComponent<PlayerPublicProfilePopup>();
        var dim = Clone(theme.transform.Find("Dimed"), root, "Backdrop").GetComponent<Image>();
        Stretch(dim.rectTransform);
        view.backdropButton = Button(dim);
        view.safeArea = Rect("SafeArea", root); Stretch(view.safeArea);
        view.panel = Clone(theme.transform.Find("Popup04_TopBar"), view.safeArea, "Panel");
        UnityEngine.Object.DestroyImmediate(view.panel.Find("ScrollView").gameObject);
        view.panel.sizeDelta = new Vector2(1060, 1780);
        view.entrance = view.panel.gameObject.AddComponent<CanvasGroup>();
        view.title = view.panel.Find("Top/Text_Title").GetComponent<TMP_Text>();
        view.title.text = "PLAYER PROFILE"; view.title.fontSize = 48;
        view.title.enableAutoSizing = true; view.title.fontSizeMin = 32; view.title.fontSizeMax = 48;
        UiTextStyle.SetRole(view.title, UiTextRole.Title, 48);
        view.title.raycastTarget = false;
        var closeTemplate = profileTheme.GetComponentsInChildren<Button>(true).First(button => button.name == "Button_Close");
        var close = Clone(closeTemplate.transform, view.panel, "Close");
        Anchor(close, Vector2.one, Vector2.one, new Vector2(-72, -72), new Vector2(96, 96));
        view.closeButton = close.GetComponent<Button>();
        view.closeButton.onClick = new Button.ButtonClickedEvent();
        var scrollRoot = Rect("Scroll", view.panel);
        Stretch(scrollRoot); scrollRoot.offsetMin = new Vector2(36, 100); scrollRoot.offsetMax = new Vector2(-36, -158);
        var scroll = scrollRoot.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped;
        var viewport = Rect("Viewport", scrollRoot); Stretch(viewport); viewport.gameObject.AddComponent<RectMask2D>();
        // A transparent raycast surface lets empty space participate in ScrollRect dragging.
        var viewportImage = viewport.gameObject.AddComponent<Image>(); viewportImage.color = Color.clear;
        var content = Rect("Content", viewport);
        content.anchorMin = new Vector2(0, 1); content.anchorMax = Vector2.one; content.pivot = new Vector2(.5f, 1);
        content.sizeDelta = Vector2.zero; content.anchoredPosition = Vector2.zero;
        Vertical(content, 24, 22);
        scroll.viewport = viewport; scroll.content = content;
        var profile = BlueCard("Profile", content); Height(profile, 240);
        var icon = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/UserIcon.prefab"), profile).GetComponent<UserIcon>();
        icon.name = "ProfileIcon";
        Anchor((RectTransform)icon.transform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(100, 0), new Vector2(140, 140));
        icon.transform.localScale = Vector3.one * 1.28f;
        view.profileIcon = icon;
        view.nameLabel = Text("Name", profile, "Player", 48);
        Anchor(view.nameLabel.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(108, -56), new Vector2(-300, 100));
        view.nameLabel.enableAutoSizing = true; view.nameLabel.fontSizeMin = 34; view.nameLabel.fontSizeMax = 48;
        view.nameLabel.richText = false;
        view.playerLevel = Text("PlayerLevel", profile, "Player Lv. 25", 36);
        Anchor(view.playerLevel.rectTransform, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(108, -14), new Vector2(-300, 64));
        view.flag = Image("Flag", profile, null, Color.white); view.flag.preserveAspect = true;
        Anchor(view.flag.rectTransform, new Vector2(0, 0), new Vector2(0, 0), new Vector2(260, 40), new Vector2(58, 46));
        view.countryLabel = Text("Country", profile, "South Korea", 32);
        Anchor(view.countryLabel.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(150, 40), new Vector2(-380, 48));
        view.statusLabel = Text("Status", content, "Loading profile…", 36, UiTextRole.Body); FlexibleText(view.statusLabel, 100); view.statusLabel.alignment = TextAlignmentOptions.Center;
        var retry = BlueCard("Retry", content); Height(retry, 76);
        view.retryButton = Button(retry.GetComponent<Image>());
        var retryText = Text("Label", retry, "RETRY", 42, UiTextRole.Action); Stretch(retryText.rectTransform); retryText.alignment = TextAlignmentOptions.Center;
        var body = Rect("Loadout", content); Vertical(body, 20, 0); view.loadoutBody = body.gameObject;
        view.heroTitle = Section("HeroTitle", body, "SELECTED HERO");
        var heroPanel = BlueCard("Hero", body); Height(heroPanel, 270);
        var heroArt = Image("Card", heroPanel, null, Color.white); heroArt.preserveAspect = true; view.heroImage = heroArt;
        Anchor(heroArt.rectTransform, new Vector2(0, .5f), new Vector2(0, .5f), new Vector2(135, 0), new Vector2(210, 244));
        view.heroName = Text("Name", heroPanel, "Hero", 46);
        Anchor(view.heroName.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(124, -66), new Vector2(-300, 90));
        view.heroName.enableAutoSizing = true; view.heroName.fontSizeMin = 32; view.heroName.fontSizeMax = 46;
        view.heroRarity = Text("Rarity", heroPanel, "EPIC", 32);
        Anchor(view.heroRarity.rectTransform, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(124, -10), new Vector2(-300, 50));
        view.heroLevel = Text("Level", heroPanel, "Hero Lv. 10", 40);
        Anchor(view.heroLevel.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(124, 55), new Vector2(-300, 64));
        view.runesTitle = Section("RunesTitle", body, "EQUIPPED RUNES");
        var gridRect = Rect("Runes", body); Height(gridRect, 420);
        var grid = gridRect.gameObject.AddComponent<GridLayoutGroup>(); grid.cellSize = new Vector2(200, 200); grid.spacing = new Vector2(24, 20);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount; grid.constraintCount = 3; grid.childAlignment = TextAnchor.MiddleCenter;
        view.runeGrid = grid;
        view.runeSlots = new PublicProfileRuneSlotView[6];
        for (int i = 0; i < 6; i++)
        {
            var cell = Rect("Slot_" + i, gridRect);
            var slot = cell.gameObject.AddComponent<PublicProfileRuneSlotView>();
            slot.frame = Clone(runeTheme.transform.Find("Bg"), cell, "Bg").GetComponent<Image>();
            Clone(runeTheme.transform.Find("Border"), cell, "Border").GetComponent<Image>().raycastTarget = false;
            slot.borderGlow = Clone(runeTheme.transform.Find("BorderGlow"), cell, "BorderGlow").GetComponent<Image>();
            slot.borderGlow.raycastTarget = false;
            slot.button = cell.gameObject.AddComponent<Button>(); slot.button.targetGraphic = slot.frame;
            slot.button.navigation = new Navigation { mode = Navigation.Mode.None };
            slot.icon = Image("Icon", cell, null, Color.white); slot.icon.preserveAspect = true;
            Anchor(slot.icon.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 18), new Vector2(126, 126));
            slot.icon.raycastTarget = false;
            slot.lockedIcon = Clone(runeTheme.transform.Find("Lock/Icon_Lock"), cell, "Lock").GetComponent<Image>();
            slot.lockedIcon.preserveAspect = true; slot.lockedIcon.raycastTarget = false;
            Anchor(slot.lockedIcon.rectTransform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(0, 24), new Vector2(66, 80));
            slot.label = Text("Label", cell, "—", 32);
            Anchor(slot.label.rectTransform, new Vector2(0, .5f), new Vector2(1, .5f), Vector2.zero, new Vector2(-10, 52)); slot.label.alignment = TextAlignmentOptions.Center;
            view.runeSlots[i] = slot;
        }
        view.effectsTitle = Section("EffectsTitle", body, "RUNE BONUSES");
        var effects = BlueCard("EffectsPanel", body); Vertical(effects, 0, 24);
        view.effectsText = Text("Effects", effects, "Attack +15\nAttack speed +2%", 34, UiTextRole.Body); FlexibleText(view.effectsText, 90);
        view.saveLabel = Text("Saved", view.panel, "Latest saved loadout", 30);
        Anchor(view.saveLabel.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(0, 52), new Vector2(-64, 66)); view.saveLabel.alignment = TextAlignmentOptions.Center;
        view.heroes = Assets<HeroData>(); view.runes = Assets<RuneData>(); view.profiles = Assets<ProfileIconDefinitionSO>();
        InstallRecordSection(view);
        BuildRuneInfo(view, root);
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = LayerMask.NameToLayer("UI");
        if (!AssetDatabase.IsValidFolder("Assets/Resources/UI")) AssetDatabase.CreateFolder("Assets/Resources", "UI");
        PrefabUtility.SaveAsPrefabAsset(root.gameObject, Output);
        UnityEngine.Object.DestroyImmediate(root.gameObject);
        AssetDatabase.SaveAssets();
        Debug.Log("[PublicProfile] Built " + Output);
    }

    [MenuItem("Tools/ProjectS/UI/Add Record Skills to Public Profile Popup")]
    public static void UpgradeRecordLoadout()
    {
        GameObject root = PrefabUtility.LoadPrefabContents(Output);
        try
        {
            InstallRecordSection(root.GetComponent<PlayerPublicProfilePopup>());
            PrefabUtility.SaveAsPrefabAsset(root, Output);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        Debug.Log("[PublicProfile] Updated record hero and skills in " + Output);
    }

    static void InstallRecordSection(PlayerPublicProfilePopup view)
    {
        view.skills = Assets<SkillDefinitionSO>();
        if (view.recordSkillGrid != null) return; // Preserve subsequent prefab design edits.
        textStyle = view.heroName;
        view.heroTitle.text = "HERO & SKILLS";
        view.runesTitle.enableAutoSizing = true; view.runesTitle.fontSizeMin = 22; view.runesTitle.fontSizeMax = 36;
        view.runesTitle.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform hero = (RectTransform)view.heroImage.transform.parent;
        var heroLayout = hero.GetComponent<LayoutElement>();
        heroLayout.minHeight = heroLayout.preferredHeight = 540f;
        Anchor(view.heroImage.rectTransform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(135, -135), new Vector2(210, 244));
        Anchor(view.heroRarity.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(124, -145), new Vector2(-300, 50));
        Anchor(view.heroLevel.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(124, -215), new Vector2(-300, 64));
        view.recordCaption = Text("RecordCaption", hero, "At this record", 28);
        Anchor(view.recordCaption.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(0, -290), new Vector2(-52, 42));
        view.recordCaption.alignment = TextAlignmentOptions.Center;
        view.recordCaption.enableAutoSizing = true; view.recordCaption.fontSizeMin = 20; view.recordCaption.fontSizeMax = 28;
        view.recordStatus = Text("RecordUnavailable", hero, "Skill data for this record is unavailable.", 30, UiTextRole.Body);
        Anchor(view.recordStatus.rectTransform, new Vector2(0, 1), Vector2.one, new Vector2(0, -405), new Vector2(-72, 130));
        view.recordStatus.alignment = TextAlignmentOptions.Center;
        var row = Rect("RecordSkills", hero);
        Anchor(row, new Vector2(0, 1), Vector2.one, new Vector2(0, -325), new Vector2(-64, 190));
        row.pivot = new Vector2(.5f, 1f);
        view.recordSkillGrid = row.gameObject.AddComponent<GridLayoutGroup>();
        view.recordSkillGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        view.recordSkillGrid.constraintCount = 5;
        view.recordSkillGrid.cellSize = new Vector2(160, 190);
        view.recordSkillGrid.spacing = new Vector2(12, 0);
        view.recordSkillGrid.childAlignment = TextAnchor.UpperCenter;
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/UI/Ingame/SkillFrame_s.prefab");
        Transform occupied = source.transform.Find("SkillFrame_s_Occupied");
        view.recordSkills = new PublicProfileRecordSkillView[5];
        for (int index = 0; index < 5; index++)
        {
            var cell = Rect("Skill_" + index, row);
            var slot = cell.gameObject.AddComponent<PublicProfileRecordSkillView>();
            slot.frame = Clone(occupied, cell, "Frame");
            slot.frame.gameObject.SetActive(true);
            Anchor(slot.frame, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -64), new Vector2(128, 128));
            slot.background = slot.frame.Find("Bg").GetComponent<Image>();
            slot.border = slot.frame.Find("Border").GetComponent<Image>();
            slot.icon = slot.frame.Find("Bg/SkillIcon").GetComponent<Image>();
            var cooldown = slot.frame.Find("Bg/Skill_CoolTime");
            if (cooldown != null) UnityEngine.Object.DestroyImmediate(cooldown.gameObject);
            slot.levelLabel = Text("Level", slot.frame, "Lv.0", 28, UiTextRole.Numeric);
            Anchor(slot.levelLabel.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 20), new Vector2(-8, 44));
            slot.levelLabel.alignment = TextAlignmentOptions.BottomRight;
            slot.levelLabel.textWrappingMode = TextWrappingModes.NoWrap;
            slot.nameLabel = Text("Name", cell, "Skill", 26);
            Anchor(slot.nameLabel.rectTransform, Vector2.zero, new Vector2(1, 0), new Vector2(0, 30), new Vector2(-4, 58));
            slot.nameLabel.alignment = TextAlignmentOptions.Top;
            slot.nameLabel.enableAutoSizing = true; slot.nameLabel.fontSizeMin = 18; slot.nameLabel.fontSizeMax = 26;
            slot.nameLabel.richText = false;
            foreach (Graphic graphic in cell.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            view.recordSkills[index] = slot;
        }
        // Keep current saved runes as a separate block from the recorded hero.
        var savedRunes = Rect("SavedRunes", view.loadoutBody.transform);
        Vertical(savedRunes, 20, 0);
        view.runeLoadoutBody = savedRunes.gameObject;
        foreach (Transform child in new[] { view.runesTitle.transform, view.runeGrid.transform,
            view.effectsTitle.transform, view.effectsText.transform.parent }) child.SetParent(savedRunes, false);
        view.recordStatus.gameObject.SetActive(false);
        foreach (Transform child in hero.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = LayerMask.NameToLayer("UI");
        savedRunes.gameObject.layer = LayerMask.NameToLayer("UI");
    }

    static void BuildRuneInfo(PlayerPublicProfilePopup view, RectTransform root)
    {
        var source = AssetDatabase.LoadAssetAtPath<RuneInfo_HeroDetail>("Assets/Scripts/Rune/RuneInfo_Inven.prefab");
        var overlay = Rect("RuneInfo", root); Stretch(overlay);
        view.runeInfo = overlay.gameObject.AddComponent<RuneInfo_HeroDetail>();
        var dim = Clone(source.transform.Find("Dimed"), overlay, "Backdrop").GetComponent<Image>();
        dim.gameObject.SetActive(true); Stretch(dim.rectTransform); dim.raycastTarget = true;
        view.runeInfoBackdropButton = Button(dim);
        var area = Rect("SafeArea", overlay); Stretch(area);
        var sourcePanel = source.transform.Find("Popup");
        view.runeInfoPanel = Clone(sourcePanel, area, "Popup");
        view.runeInfoPanel.anchoredPosition = Vector2.zero;
        // Reuse the actual rune information artwork and layout, without inventory actions.
        // Clone only the visual subtree so equip/sell controllers never enter this read-only popup.
        for (int i = view.runeInfoPanel.childCount - 1; i >= 0; i--)
        {
            var child = view.runeInfoPanel.GetChild(i);
            if (child.name == "Group_Buttons" || child.name == "Text_Eqiup")
                UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
        var info = view.runeInfo;
        info.rankLabelImage = CopyReference(source.rankLabelImage, sourcePanel, view.runeInfoPanel);
        info.runeName_Text = CopyReference(source.runeName_Text, sourcePanel, view.runeInfoPanel);
        info.runeRankLabel_Text = CopyReference(source.runeRankLabel_Text, sourcePanel, view.runeInfoPanel);
        info.runeIcon = CopyReference(source.runeIcon, sourcePanel, view.runeInfoPanel);
        info.runeEffect_Text = CopyReference(source.runeEffect_Text, sourcePanel, view.runeInfoPanel);
        info.runeEffectValue_Text = CopyReference(source.runeEffectValue_Text, sourcePanel, view.runeInfoPanel);
        // Keep the original fonts/layout while fitting longer translated rune names and effects.
        foreach (var label in new[] { info.runeName_Text, info.runeEffect_Text, info.runeEffectValue_Text })
        {
            label.enableAutoSizing = true; label.fontSizeMax = label.fontSize; label.fontSizeMin = 18;
            label.textWrappingMode = TextWrappingModes.NoWrap; label.overflowMode = TextOverflowModes.Ellipsis;
        }
        info.runeEffect_Text.rectTransform.offsetMin = new Vector2(58, -28.6f);
        info.runeEffect_Text.rectTransform.offsetMax = new Vector2(-125, -28.6f);
        info.runeEffectValue_Text.rectTransform.offsetMin = new Vector2(300, -28.6f);
        info.runeEffectValue_Text.rectTransform.offsetMax = new Vector2(-58, -28.6f);
        foreach (var graphic in view.runeInfoPanel.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        view.runeInfoPanel.Find("Bg").GetComponent<Image>().raycastTarget = true;
        view.runeInfoCloseButton = view.runeInfoPanel.GetComponentInChildren<Button>(true);
        view.runeInfoCloseButton.onClick = new Button.ButtonClickedEvent();
        view.runeInfoCloseButton.targetGraphic.raycastTarget = true;
        view.runeInfoCloseButton.navigation = new Navigation { mode = Navigation.Mode.None };
        overlay.gameObject.SetActive(false);
    }

    static T CopyReference<T>(T source, Transform sourceRoot, Transform cloneRoot) where T : Component
        => cloneRoot.Find(AnimationUtility.CalculateTransformPath(source.transform, sourceRoot)).GetComponent<T>();

    static T[] Assets<T>() where T : UnityEngine.Object => AssetDatabase.FindAssets("t:" + typeof(T).Name, new[] { "Assets/Scripts" })
        .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.Ordinal)
        .Select(AssetDatabase.LoadAssetAtPath<T>).Where(asset => asset != null).ToArray();
    static RectTransform Clone(Transform source, Transform parent, string name)
    {
        var instance = UnityEngine.Object.Instantiate(source.gameObject, parent, false);
        instance.name = name;
        return (RectTransform)instance.transform;
    }
    static RectTransform BlueCard(string name, Transform parent)
    {
        var card = Clone(blueRow, parent, name);
        for (int i = card.childCount - 1; i >= 0; i--)
        {
            var child = card.GetChild(i);
            if (child.name != "Inner" && child.name != "Obilque") UnityEngine.Object.DestroyImmediate(child.gameObject);
            else
            {
                child.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                child.GetComponent<Graphic>().raycastTarget = false;
            }
        }
        card.localScale = Vector3.one;
        return card;
    }
    static RectTransform Rect(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); return rect;
    }
    static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    static void Anchor(RectTransform rect, Vector2 min, Vector2 max, Vector2 position, Vector2 size)
    { rect.anchorMin = min; rect.anchorMax = max; rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = position; rect.sizeDelta = size; }
    static Image Image(string name, Transform parent, Sprite sprite, Color color)
    {
        // Artwork uses Simple: Sliced ignores preserveAspect when a sprite has no border.
        // Panel backgrounds retain their original sliced settings through Clone/BlueCard.
        var image = Rect(name, parent).gameObject.AddComponent<Image>(); image.sprite = sprite; image.color = color;
        image.type = UnityEngine.UI.Image.Type.Simple; image.preserveAspect = true; return image;
    }
    static Button Button(Image image)
    {
        var button = image.gameObject.AddComponent<Button>(); button.targetGraphic = image;
        var colors = button.colors; colors.pressedColor = new Color(.74f, .78f, .9f); colors.disabledColor = Color.white; button.colors = colors;
        button.navigation = new Navigation { mode = Navigation.Mode.None }; return button;
    }
    static TMP_Text Text(string name, Transform parent, string value, float size, UiTextRole role = UiTextRole.Label)
    {
        var text = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = textStyle.font; text.fontSharedMaterial = textStyle.fontSharedMaterial; text.fontSize = size;
        text.text = value; text.color = Color.white; text.raycastTarget = false; text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.Normal; text.overflowMode = TextOverflowModes.Ellipsis;
        UiTextStyle.SetRole(text, role); return text;
    }
    static TMP_Text Section(string name, Transform parent, string value)
    { var text = Text(name, parent, value, 36, UiTextRole.SectionTitle); Height(text.rectTransform, 55); return text; }
    static void Height(RectTransform rect, float height)
    { var layout = rect.gameObject.AddComponent<LayoutElement>(); layout.minHeight = height; layout.preferredHeight = height; }
    static void FlexibleText(TMP_Text text, float minimum)
    { var layout = text.gameObject.AddComponent<LayoutElement>(); layout.minHeight = minimum; text.overflowMode = TextOverflowModes.Overflow; }
    static void Vertical(RectTransform rect, float spacing, int padding)
    {
        var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>(); layout.spacing = spacing;
        layout.padding = new RectOffset(padding, padding, padding, padding); layout.childControlHeight = true; layout.childControlWidth = true;
        layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
        var fit = rect.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }
}
