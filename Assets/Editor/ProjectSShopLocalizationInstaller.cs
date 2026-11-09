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

/// <summary>Authors localization on the existing shop; leaves purchase wiring and inactive offers intact.</summary>
public static class ProjectSShopLocalizationInstaller
{
    const string Content = "Shop/Scroll View/Viewport/Content/";
    const string Gem = Content + "GemPack/";
    const string Gold = Content + "GoldPack/";
    const string Offers = Content + "Offers/";

    public static readonly (string key, string en, string ko, string ja)[] Translations =
    {
        ("shop.title", "SHOP", "상점", "ショップ"),
        ("shop.category.daily_deals", "DAILY DEALS", "일일 특가", "デイリーセール"),
        ("shop.category.item_box", "ITEM BOX", "아이템 상자", "アイテムボックス"),
        ("shop.category.gem_pack", "GEM PACK", "젬 팩", "ジェムパック"),
        ("shop.category.gold_pack", "GOLD PACK", "골드 팩", "ゴールドパック"),
        ("shop.category.offers", "OFFERS", "특별 상품", "特別オファー"),
        ("shop.tab.daily", "Daily", "일일 상점", "デイリー"),
        ("shop.tab.resources", "Resources", "재화", "資源"),
        ("shop.tab.offers", "Offers", "특별 상품", "特別商品"),
        ("shop.daily.free", "Free", "무료", "無料"),
        ("shop.daily.purchased", "Purchased", "구매 완료", "購入済み"),
        ("shop.daily.reset_remaining", "Resets in {0}", "갱신까지 {0}", "更新まで {0}"),
        ("shop.item_box.normal.name", "Normal Box", "일반 상자", "ノーマルボックス"),
        ("shop.item_box.normal.description", "Open a normal box to receive rewards.", "일반 상자를 열어 보상을 획득합니다.", "ノーマルボックスを開けて報酬を獲得します。"),
        ("shop.item_box.epic.name", "Epic Box", "고급 상자", "エピックボックス"),
        ("shop.item_box.epic.description", "Open an epic box to receive rewards.", "고급 상자를 열어 보상을 획득합니다.", "エピックボックスを開けて報酬を獲得します。"),
        ("shop.item_box.tap_to_open", "Tap to open!", "터치하여 열기!", "タップで開く！"),
        ("shop.item_box.skip", "Skip", "건너뛰기", "スキップ"),
        ("shop.purchase.cancel", "Cancel", "취소", "キャンセル"),
        ("shop.pack.gem.tiny.name", "A Few Gems", "소량의 젬", "少量のジェム"),
        ("shop.pack.gem.fistful.name", "Handful of Gems", "젬 한 줌", "ひと握りのジェム"),
        ("shop.pack.gem.pouch.name", "Pouch of Gems", "젬 주머니", "ジェムの袋"),
        ("shop.pack.gem.basket.name", "Basket of Gems", "젬 바구니", "ジェムのかご"),
        ("shop.pack.gem.chest.name", "Chest of Gems", "젬 상자", "ジェムの宝箱"),
        ("shop.pack.gem.vault.name", "Vault of Gems", "젬 금고", "ジェムの金庫"),
        ("shop.pack.gold.pouch.name", "Pouch of Gold", "골드 주머니", "ゴールドの袋"),
        ("shop.pack.gold.basket.name", "Basket of Gold", "골드 바구니", "ゴールドのかご"),
        ("shop.pack.gold.vault.name", "Vault of Gold", "골드 금고", "ゴールドの金庫"),
        ("shop.badge.best", "BEST", "추천", "おすすめ"),
        ("shop.badge.limited", "LIMITED", "한정", "限定"),
        ("shop.badge.value", "Value", "혜택", "お得"),
        ("shop.offers.super_pass.name", "SUPER PASS", "슈퍼 패스", "スーパーパス"),
        ("shop.offers.super_pass.description", "Unlock season-exclusive rewards!", "시즌 한정 보상을 획득하세요!", "シーズン限定報酬を獲得しよう！"),
        ("shop.offers.chest.name", "Special Chest Pack", "특별 상자 팩", "特別ボックスパック"),
        ("shop.offers.remaining", "{days}d {hours}h", "{days}일 {hours}시간", "{days}日 {hours}時間")
    };

    [MenuItem("Tools/ProjectS/Localization/Install Shop Localization")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity") throw new InvalidOperationException("Open Main.unity first.");
        Transform canvas = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");
        InstallTables();
        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Localize Shop");
        Undo.RegisterFullObjectHierarchyUndo(canvas.Find("Shop").gameObject, "Localize Shop");

        Bind(canvas, "Shop/Top_Roof/Text_Title", "shop.title", UiTextRole.Title);
        Bind(canvas, Content + "DailyDeals (1)/Title_Tapered/Text (TMP)", "shop.category.daily_deals");
        Bind(canvas, Content + "Box/Title_Tapered/Text (TMP)", "shop.category.item_box");
        Bind(canvas, Gem + "Title_Tapered/Text (TMP)", "shop.category.gem_pack");
        Bind(canvas, Gold + "Title_Tapered/Text (TMP)", "shop.category.gold_pack");
        Bind(canvas, Offers + "Title_Tapered/Text (TMP)", "shop.category.offers");
        Bind(canvas, "Shop/Bottom/TabButton_Focus/Text (TMP)", "shop.tab.offers", UiTextRole.Label);
        // The authored hierarchy contains two siblings named TabButton.
        foreach (TMP_Text label in canvas.Find("Shop/Bottom").GetComponentsInChildren<TMP_Text>(true))
        {
            if (label.name == "Text (TMP) (1)") Bind(label, "shop.tab.resources", UiTextRole.Label);
            else if (label.transform.parent.name == "TabButton") Bind(label, "shop.tab.daily", UiTextRole.Label);
        }

        InstallBox(canvas, "Normal", "normal");
        InstallBox(canvas, "Epic", "epic");
        Bind(canvas, "Shop/ConfirmUI/Popup04_TopBar/HorizatialLayout/Cancel/Text (TMP)", "shop.purchase.cancel", UiTextRole.Action);
        // Replace stale template copy as well as its runtime reference.
        Bind(canvas, "Shop/ConfirmUI/Popup04_TopBar/Text_Info", "shop.confirm", UiTextRole.Body);
        Bind(canvas, "Shop/ConfirmUI/Popup04_TopBar/HorizatialLayout/Confirm/Text (TMP)", "shop.check", UiTextRole.Action);
        Bind(canvas, "Shop/ConfirmUI/Popup04_TopBar/Top/Text_Title", "shop.check", UiTextRole.Title);

        Bind(canvas, Gem + "Group_CardFrame03/CardFrame03_Green/Text_Name", "shop.pack.gem.tiny.name");
        Bind(canvas, Gem + "Group_CardFrame03/CardFrame03_Green/Text_Free", "shop.daily.free", UiTextRole.Action);
        Bind(canvas, Gem + "Group_CardFrame03/CardFrame03_Purple/Text_Name", "shop.pack.gem.fistful.name");
        Bind(canvas, Gem + "Group_CardFrame03/CardFrame03_Purple (1)/Text_Name", "shop.pack.gem.pouch.name");
        Bind(canvas, Gem + "Group_CardFrame03 (1)/CardFrame03_Purple (2)/Text_Name", "shop.pack.gem.basket.name");
        Bind(canvas, Gem + "Group_CardFrame03 (1)/CardFrame03_Purple (3)/Text_Name", "shop.pack.gem.chest.name");
        Bind(canvas, Gem + "Group_CardFrame03 (1)/CardFrame03_Purple (4)/Text_Name", "shop.pack.gem.vault.name");
        Bind(canvas, Gold + "Group_CardFrame03/CardFrame03_Yellow/Text_Name", "shop.pack.gold.pouch.name");
        Bind(canvas, Gold + "Group_CardFrame03/CardFrame03_Yellow (1)/Text_Name", "shop.pack.gold.basket.name");
        Bind(canvas, Gold + "Group_CardFrame03/CardFrame03_Yellow (2)/Text_Name", "shop.pack.gold.vault.name");
        foreach (TMP_Text label in canvas.Find("Shop").GetComponentsInChildren<TMP_Text>(true))
        {
            if (label.text == "BEST") Bind(label, "shop.badge.best", UiTextRole.Label);
            // Some ad buttons are nested prefab instances rather than direct scene texts.
            if ((label.text == "Free" || label.text == "FREE") && label.GetComponent<LocalizeStringEvent>() == null)
                Bind(label, "shop.daily.free", UiTextRole.Action);
            if (label.transform.parent.name == "Group_IconText"
                && label.GetComponent<LocalizeStringEvent>()?.StringReference.TableEntryReference.Key == "shop.daily.free")
                ConfigureAdButtonLayout(label);
        }
        Bind(canvas, Offers + "BannerFrame01_Yellow/Text_Title", "shop.offers.super_pass.name");
        Bind(canvas, Offers + "BannerFrame01_Yellow/Text_Info", "shop.offers.super_pass.description", UiTextRole.Body);
        Bind(canvas, Offers + "BannerFrame01_Yellow/Label_Badge01_Purple/Text_Value", "shop.badge.value", UiTextRole.Label);
        Bind(canvas, Offers + "BannerFrame02_Blue/Title_Ribbon03/Text (TMP)", "shop.offers.chest.name");
        Bind(canvas, Offers + "BannerFrame02_Blue/Label_Ribbon_Hologram/Text (TMP)", "shop.badge.limited", UiTextRole.Label);
        // Inactive mock offers retain their authored duration; these are not live countdowns.
        foreach (string banner in new[] { "BannerFrame01_Yellow", "BannerFrame02_Blue" })
        {
            var label = canvas.Find(Offers + banner + "/BorderFrame_Oval46_Timer/Text (TMP)").GetComponent<TMP_Text>();
            Bind(label, "shop.offers.remaining", UiTextRole.Label);
            var localizer = label.GetComponent<LocalizeStringEvent>();
            localizer.StringReference.Add("days", new UnityEngine.Localization.SmartFormat.PersistentVariables.IntVariable { Value = 14 });
            localizer.StringReference.Add("hours", new UnityEngine.Localization.SmartFormat.PersistentVariables.IntVariable { Value = 23 });
            EditorUtility.SetDirty(localizer);
        }

        ShopBoxManager boxes = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopBoxManager>(true)).Single();
        foreach (GameObject cover in new[] { boxes.tapitnow, boxes.epicTapitnow })
        {
            var label = cover.transform.Find("Text_Tap").GetComponent<TMP_Text>();
            Bind(label, "shop.item_box.tap_to_open", UiTextRole.Action);
            Undo.RecordObject(label.rectTransform, "Fit Shop Box Prompt");
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 90);
            PrefabUtility.RecordPrefabInstancePropertyModifications(label.rectTransform);
        }
        Bind(canvas, "VideoParent/BoxAnim_Normal/Button_Skip/Text (TMP)", "shop.item_box.skip", UiTextRole.Action);
        Bind(canvas, "VideoParent/BoxAnim_Epic/Button_Skip/Text (TMP)", "shop.item_box.skip", UiTextRole.Action);
        ConfigureTimer(canvas);
        ConfigureDailyDealPrefab();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[ShopLocalization] Installed shop translations, scene bindings, box data and daily-card typography.");
    }

    [MenuItem("Tools/ProjectS/Localization/Fix Shop Ad Button Layout")]
    public static void FixAdButtonLayout()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity") throw new InvalidOperationException("Open Main.unity first.");
        var shop = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas/Shop");
        foreach (TMP_Text label in shop.GetComponentsInChildren<TMP_Text>(true))
            if (label.transform.parent.name == "Group_IconText"
                && label.GetComponent<LocalizeStringEvent>()?.StringReference.TableEntryReference.Key == "shop.daily.free")
                ConfigureAdButtonLayout(label);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[ShopLocalization] Fixed ad icon proportions and free-button spacing.");
    }

    static void ConfigureAdButtonLayout(TMP_Text label)
    {
        var group = label.transform.parent.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        var groupRect = (RectTransform)group.transform;
        var icon = group.transform.Find("Icon").GetComponent<UnityEngine.UI.Image>();
        var textLayout = label.GetComponent<UnityEngine.UI.LayoutElement>()
            ?? Undo.AddComponent<UnityEngine.UI.LayoutElement>(label.gameObject);
        var iconLayout = icon.GetComponent<UnityEngine.UI.LayoutElement>()
            ?? Undo.AddComponent<UnityEngine.UI.LayoutElement>(icon.gameObject);
        var targets = new UnityEngine.Object[] { group, groupRect, icon, icon.rectTransform,
            iconLayout, label, label.rectTransform, textLayout };
        Undo.RecordObjects(targets, "Fit Localized Ad Button");

        // Reserve space for both children: 40 icon + 6 gap + 64 text + 12 insets fits the 124.2-wide button.
        groupRect.offsetMin = new Vector2(6, groupRect.offsetMin.y);
        groupRect.offsetMax = new Vector2(-6, groupRect.offsetMax.y);
        group.padding = new RectOffset();
        group.spacing = 6;
        group.childAlignment = TextAnchor.MiddleCenter;
        group.childControlWidth = true;
        group.childControlHeight = false;
        group.childForceExpandWidth = group.childForceExpandHeight = false;
        iconLayout.minWidth = iconLayout.preferredWidth = 40;
        iconLayout.flexibleWidth = 0;
        icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 40);
        icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 40);
        icon.preserveAspect = true;
        textLayout.minWidth = textLayout.preferredWidth = 64;
        textLayout.flexibleWidth = 0;
        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 64);
        label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 60);
        label.fontSize = label.fontSizeMax = 30;
        label.fontSizeMin = 25.5f;
        UiTextStyle.SetRole(label, UiTextRole.Action);
        UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(groupRect);
        foreach (var target in targets)
        {
            EditorUtility.SetDirty(target);
            PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }
    }

    static void InstallTables()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection("Shop");
        foreach (StringTable table in collection.StringTables)
        {
            foreach (var row in Translations)
            {
                string value = table.LocaleIdentifier.Code == "ko" ? row.ko : table.LocaleIdentifier.Code == "ja" ? row.ja : row.en;
                if (table.GetEntry(row.key) == null) table.AddEntry(row.key, value);
            }
            table.GetEntry("shop.offers.remaining").IsSmart = true;
            // This legacy entry still contains English in the Korean/Japanese tables.
            var energy = table.GetEntry("shop.energypurchase");
            if (energy != null && energy.Value == "Energy purchase")
                energy.Value = table.LocaleIdentifier.Code == "ko" ? "에너지 구매" : table.LocaleIdentifier.Code == "ja" ? "エネルギー購入" : "Energy Purchase";
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
    }

    static void InstallBox(Transform canvas, string assetName, string key)
    {
        string prefix = "shop.item_box." + key;
        var asset = AssetDatabase.LoadAssetAtPath<ShopBoxData>("Assets/Scripts/Shop/ShopBox/Data/" + assetName + "ShopBox.asset");
        var serialized = new SerializedObject(asset);
        foreach (var item in new[] { (field: "localizedName", key: prefix + ".name"), (field: "localizedDescription", key: prefix + ".description") })
        {
            var entry = serialized.FindProperty(item.field);
            entry.FindPropertyRelative("tableKey").stringValue = "Shop";
            entry.FindPropertyRelative("key").stringValue = item.key;
        }
        serialized.ApplyModifiedProperties();
        Bind(canvas, Content + "Box/Group_CardFrame03 (1)/" + assetName + "Box/Text_Name", prefix + ".name");
    }

    static void Bind(Transform canvas, string path, string key, UiTextRole role = UiTextRole.SectionTitle)
    {
        var target = canvas.Find(path);
        if (target == null) throw new InvalidOperationException("Shop text missing: " + path);
        Bind(target.GetComponent<TMP_Text>(), key, role);
    }

    static void Bind(TMP_Text label, string key, UiTextRole role)
    {
        if (label == null) throw new InvalidOperationException("Missing TMP label for " + key);
        Undo.RecordObject(label, "Localize Shop Text");
        var localizer = label.GetComponent<LocalizeStringEvent>() ?? Undo.AddComponent<LocalizeStringEvent>(label.gameObject);
        Undo.RecordObject(localizer, "Localize Shop Text");
        localizer.StringReference = new LocalizedString("Shop", key);
        // Own just this label's text binding; reruns cannot accumulate callbacks.
        localizer.OnUpdateString = new UnityEngine.Localization.Events.UnityEventString();
        UnityEventTools.AddPersistentListener(localizer.OnUpdateString, label.SetText);
        var english = LocalizationEditorSettings.GetStringTableCollection("Shop").StringTables.Single(x => x.LocaleIdentifier.Code == "en");
        label.text = english.GetEntry(key).Value;
        float authoredSize = label.enableAutoSizing ? label.fontSizeMax : label.fontSize;
        label.enableAutoSizing = true;
        label.fontSizeMax = authoredSize;
        label.fontSizeMin = label.fontSizeMax * .85f;
        label.textWrappingMode = role == UiTextRole.Body ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        UiTextStyle.SetRole(label, role);
        if (key.StartsWith("shop.pack.", StringComparison.Ordinal) && key.EndsWith(".name", StringComparison.Ordinal)
            || key == "shop.item_box.normal.name" || key == "shop.item_box.epic.name")
            label.GetComponent<UiTextStyle>().SetAutoSizeInFixedRect();
        EditorUtility.SetDirty(label.GetComponent<UiTextStyle>());
        EditorUtility.SetDirty(label);
        EditorUtility.SetDirty(localizer);
        PrefabUtility.RecordPrefabInstancePropertyModifications(label);
        PrefabUtility.RecordPrefabInstancePropertyModifications(localizer);
    }

    static void ConfigureTimer(Transform canvas)
    {
        var label = canvas.Find(Content + "DailyDeals (1)/BorderFrame_Oval46_Timer/Text (TMP)").GetComponent<TMP_Text>();
        var frame = (RectTransform)label.transform.parent;
        frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 400);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(12, 2);
        label.rectTransform.offsetMax = new Vector2(-12, -2);
        label.text = "Resets in 00:00:00";
        label.enableAutoSizing = true;
        label.fontSize = label.fontSizeMax = 32;
        label.fontSizeMin = 27.2f;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        UiTextStyle.SetRole(label, UiTextRole.Label);
    }

    static void ConfigureDailyDealPrefab()
    {
        const string path = "Assets/Scripts/Shop/DailyDeals.prefab";
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var deal = root.GetComponent<Dailydeals>();
            foreach (TMP_Text text in new[] { deal.itemName, deal.itemPrice })
            {
                float authoredSize = text.enableAutoSizing ? text.fontSizeMax : text.fontSize;
                text.enableAutoSizing = true;
                text.fontSizeMax = authoredSize;
                text.fontSizeMin = text.fontSizeMax * .85f;
                text.textWrappingMode = TextWrappingModes.NoWrap;
            }
            deal.itemName.GetComponent<UiTextStyle>().SetAutoSizeInFixedRect();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }
}
