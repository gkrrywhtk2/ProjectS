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

/// <summary>One-time scene authoring. Re-running preserves subsequent Inspector/layout edits.</summary>
public static class ProjectSEnergyPurchaseInstaller
{
    const string Theme = "Assets/AssetDownloads/CasualUI0/GUI Pro-SuperCasual/ResourcesData/Sprites/Components/";
    const string Icons = "Assets/AssetDownloads/GUI Pro-MinimalGame/Shared/Icons/UniqueIcon/512/";
    static TMP_Text textTemplate;

    [MenuItem("Tools/ProjectS/UI/Install Energy Purchase in Main")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before installing.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity") throw new InvalidOperationException("Open Main.unity first.");
        Transform canvas = Find(scene, "UIRoot/Canvas");
        Transform root = canvas.Find("Popup_EnergyPurchase");
        if (root == null) throw new InvalidOperationException("Popup_EnergyPurchase is missing from Main.");
        InstallLocalization();
        if (root.GetComponent<EnergyPurchaseUI>() is EnergyPurchaseUI installed)
        {
            if (UpgradeRewardedAd(installed))
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            Debug.Log("[EnergyPurchase] Already installed; authored layout and settings were preserved.");
            return;
        }

        Undo.RegisterFullObjectHierarchyUndo(root.gameObject, "Install Energy Purchase");
        root.gameObject.SetActive(false);
        EnergyPurchaseUI view = Undo.AddComponent<EnergyPurchaseUI>(root.gameObject);
        RectTransform panel = root.Find("Popup07_Topbar_Divided_Scroll") as RectTransform;
        if (panel == null) throw new InvalidOperationException("The existing popup shell is missing.");
        panel.name = "Panel";
        Place(panel, Vector2.zero, new Vector2(980, 1080));
        panel.Find("Bg").GetComponent<Image>().color = Color.white;
        textTemplate = panel.Find("Top/Text_Title").GetComponent<TMP_Text>();
        foreach (string child in new[] { "Button_Delete", "Button_ClaimAll", "NoMessage" })
            if (panel.Find(child) != null) Undo.DestroyObjectImmediate(panel.Find(child).gameObject);
        foreach (LocalizeStringEvent localizer in root.GetComponentsInChildren<LocalizeStringEvent>(true))
            Undo.DestroyObjectImmediate(localizer);

        view.titleText = textTemplate;
        view.titleText.text = "에너지 구매";
        view.titleText.fontSize = 60;
        view.titleText.enableAutoSizing = true;
        view.titleText.fontSizeMax = 60;
        view.titleText.fontSizeMin = 42;
        UiTextStyle.SetRole(view.titleText, UiTextRole.Title);
        Image dim = root.Find("Dimed").GetComponent<Image>();
        dim.color = new Color(0, 0, 0, .68f);
        dim.raycastTarget = true;

        view.closeButton = panel.GetComponentsInChildren<Button>(true).Single();
        view.closeButton.name = "Button_Close";
        view.closeButton.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(view.closeButton.onClick, view.Close);
        view.closeButton.navigation = new Navigation { mode = Navigation.Mode.None };

        RectTransform offers = Rect("Offers", panel);
        Stretch(offers);
        Sprite energyIcon = Sprite(Icons + "Economy_Energy_02_Green.png");
        BuildOffer(offers, "GemPurchase", -230, energyIcon, true,
            out view.amountText, out view.remainingText, out view.purchaseButton, out view.priceText, out Image gem);
        view.priceIcon = gem.gameObject;
        BuildOffer(offers, "AdPurchase", 230, energyIcon, false,
            out view.adAmountText, out view.adRemainingText, out view.adButton, out view.adButtonText, out _);
        UnityEventTools.AddPersistentListener(view.purchaseButton.onClick, view.Purchase);
        UnityEventTools.AddPersistentListener(view.adButton.onClick, view.WatchAd);

        view.currency = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<CurrencyManager>(true)).Single();
        view.gameState = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<GameStateManager>(true)).Single();
        Transform reward = canvas.Find("Reward_Open");
        if (reward == null) throw new InvalidOperationException("Reward_Open is missing.");
        view.rewardOpenView = reward.GetComponent<MailRewardOpenView>() ?? Undo.AddComponent<MailRewardOpenView>(reward.gameObject);
        MailRewardCatalog catalog = AssetDatabase.LoadAssetAtPath<MailRewardCatalog>("Assets/Resources/MailRewardCatalog.asset");
        view.rewardFramePrefab = catalog.RewardItemFramePrefab;
        view.energyReward = catalog.Find("energe");
        if (view.energyReward == null || view.rewardFramePrefab == null) throw new InvalidOperationException("Energy reward catalog references are missing.");
        UpgradeRewardedAd(view);

        Transform resource = canvas.Find("Topbar/Group_ResourceBar/ResourceBar_E");
        Undo.RegisterFullObjectHierarchyUndo(resource.gameObject, "Connect Energy Resource Bar");
        foreach (Graphic graphic in resource.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
        foreach (Slider slider in resource.GetComponentsInChildren<Slider>(true)) slider.interactable = false;
        Image hitArea = resource.GetComponent<Image>() ?? Undo.AddComponent<Image>(resource.gameObject);
        hitArea.color = Color.clear;
        hitArea.raycastTarget = true;
        Button open = resource.GetComponent<Button>() ?? Undo.AddComponent<Button>(resource.gameObject);
        open.targetGraphic = hitArea;
        open.transition = Selectable.Transition.None;
        open.navigation = new Navigation { mode = Navigation.Mode.None };
        open.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(open.onClick, view.Open);
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = LayerMask.NameToLayer("UI");
        view.Refresh();
        Validate(view);
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Selection.activeGameObject = root.gameObject;
        Debug.Log("[EnergyPurchase] Installed editable Main scene UI, resource-bar button and Reward_Open references.");
    }

    static void BuildOffer(Transform parent, string name, float x, Sprite energy, bool paid,
        out TMP_Text amount, out TMP_Text remaining, out Button button, out TMP_Text buttonText, out Image actionIcon)
    {
        RectTransform offer = Rect(name, parent);
        Place(offer, new Vector2(x, 0), new Vector2(420, 1080));
        Image card = Image("Card", offer, Sprite(Theme + "Frame/ItemFrame00~03_Bg.png"), new Color(.66f, .84f, .96f));
        Place(card.rectTransform, new Vector2(0, 65), new Vector2(420, 600));
        card.type = UnityEngine.UI.Image.Type.Sliced;
        if (paid)
        {
            Icon("Energy_BackLeft", card.transform, energy, new Vector2(-65, 65), 185);
            Icon("Energy_BackRight", card.transform, energy, new Vector2(65, 65), 185);
            Icon("Icon_Energy", card.transform, energy, new Vector2(0, -30), 205);
        }
        else Icon("Icon_Energy", card.transform, energy, new Vector2(0, 30), 220);
        amount = Text("Text_Amount", card.transform, paid ? "x20" : "x15", 82, UiTextRole.Numeric);
        Place(amount.rectTransform, new Vector2(0, -200), new Vector2(360, 104));
        remaining = Text("Text_Remaining", offer, "남은 시도 횟수: 5", 32, UiTextRole.Label);
        remaining.color = new Color(.12f, .20f, .30f);
        Place(remaining.rectTransform, new Vector2(0, -282), new Vector2(420, 60));
        if (!paid)
        {
            var style = remaining.GetComponent<UiTextStyle>();
            style.Configure(UiTextSurface.Light);
            style.Apply();
        }

        Image background = Image(paid ? "Button_Purchase" : "Button_WatchAd", offer,
            Sprite(Theme + (paid ? "Button/Button01_s_Yellow.png" : "Button/Button01_l_Pink.png")), Color.white);
        Place(background.rectTransform, new Vector2(0, -398), new Vector2(410, 148));
        background.type = UnityEngine.UI.Image.Type.Sliced;
        background.raycastTarget = true;
        button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock colors = button.colors;
        colors.pressedColor = new Color(.82f, .82f, .82f);
        colors.disabledColor = new Color(.55f, .55f, .55f, .8f);
        button.colors = colors;
        actionIcon = Icon(paid ? "Icon_Gem" : "Icon_Ad", background.transform,
            Sprite(paid ? Icons + "Economy_Gem_01_Purple.png" : Theme + "Icon_ItemIcons/Original/ItemIcon_Video.png"),
            new Vector2(-125, 5), 76);
        buttonText = Text("Text_Label", background.transform, paid ? "x100" : "무료", 57, paid ? UiTextRole.Numeric : UiTextRole.Action);
        Place(buttonText.rectTransform, new Vector2(44, 5), new Vector2(272, 106));
    }

    static RectTransform Rect(string name, Transform parent)
    {
        RectTransform result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        result.SetParent(parent, false);
        return result;
    }
    static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
    }
    static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
    static Image Image(string name, Transform parent, Sprite sprite, Color color)
    {
        Image image = Rect(name, parent).gameObject.AddComponent<Image>();
        image.sprite = sprite; image.color = color; image.raycastTarget = false;
        return image;
    }
    static Image Icon(string name, Transform parent, Sprite sprite, Vector2 position, float size)
    {
        Image image = Image(name, parent, sprite, Color.white);
        Place(image.rectTransform, position, new Vector2(size, size));
        image.preserveAspect = true;
        return image;
    }
    static TMP_Text Text(string name, Transform parent, string text, float size, UiTextRole role)
    {
        TMP_Text result = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        result.font = textTemplate.font;
        result.fontSharedMaterial = textTemplate.fontSharedMaterial;
        if (role == UiTextRole.Numeric)
        {
            result.font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/ResourcesData/Fonts/LilitaOneRegularSDF_Num_Outline_M.asset");
            result.fontSharedMaterial = result.font.material;
        }
        result.text = text; result.fontSize = result.fontSizeMax = size;
        result.fontSizeMin = size * .65f; result.enableAutoSizing = true;
        result.alignment = TextAlignmentOptions.Center;
        result.textWrappingMode = TextWrappingModes.NoWrap;
        result.raycastTarget = false;
        UiTextStyle.SetRole(result, role);
        return result;
    }
    static Sprite Sprite(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path)
        ?? throw new InvalidOperationException("Missing downloaded sprite: " + path);
    static Transform Find(Scene scene, string path)
    {
        string[] parts = path.Split('/');
        Transform root = scene.GetRootGameObjects().Single(x => x.name == parts[0]).transform;
        return root.Find(string.Join("/", parts.Skip(1)));
    }

    public static void Validate(EnergyPurchaseUI view)
    {
        foreach (Image image in view.GetComponentsInChildren<Image>(true))
            if (image.sprite != null && !AssetDatabase.GetAssetPath(image.sprite).StartsWith("Assets/AssetDownloads/", StringComparison.Ordinal))
                throw new InvalidOperationException("UI sprite is outside AssetDownloads: " + image.name);
        if (view.currency == null || view.gameState == null || view.rewardOpenView == null
            || view.rewardFramePrefab == null || view.energyReward == null || view.rewardedAdButton == null)
            throw new InvalidOperationException("Energy purchase references are incomplete.");
    }

    public static bool UpgradeRewardedAd(EnergyPurchaseUI view)
    {
        if (view.rewardedAdButton != null) return false;
        RewardedAdButton ad = view.adButton.GetComponent<RewardedAdButton>()
            ?? Undo.AddComponent<RewardedAdButton>(view.adButton.gameObject);
        ad.Configure(CurrencyManager.EnergyAdPlacementId,
            new[] { new RewardItemStack(view.energyReward, view.adEnergyAmount) }, view.dailyAdLimit);
        var serialized = new SerializedObject(ad);
        serialized.FindProperty("connectButtonAutomatically").boolValue = false;
        serialized.FindProperty("button").objectReferenceValue = view.adButton;
        serialized.FindProperty("currency").objectReferenceValue = view.currency;
        serialized.FindProperty("gameState").objectReferenceValue = view.gameState;
        serialized.FindProperty("buttonText").objectReferenceValue = view.adButtonText;
        serialized.FindProperty("rewardOpenView").objectReferenceValue = view.rewardOpenView;
        serialized.FindProperty("rewardFramePrefab").objectReferenceValue = view.rewardFramePrefab;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        for (int index = view.adButton.onClick.GetPersistentEventCount() - 1; index >= 0; index--)
            if (view.adButton.onClick.GetPersistentTarget(index) == view
                && view.adButton.onClick.GetPersistentMethodName(index) == nameof(EnergyPurchaseUI.WatchAd))
                UnityEventTools.RemovePersistentListener(view.adButton.onClick, index);
        UnityEventTools.AddPersistentListener(view.adButton.onClick, ad.WatchAd);
        view.rewardedAdButton = ad;
        EditorUtility.SetDirty(ad);
        EditorUtility.SetDirty(view.adButton);
        EditorUtility.SetDirty(view);
        return true;
    }

    static void InstallLocalization()
    {
        Add("Shop", "energy_purchase.title", "에너지 구매", "Energy Purchase", "エネルギー購入");
        Add("Shop", "energy_purchase.remaining", "남은 시도 횟수: {0}", "Remaining: {0}", "残り回数：{0}");
        Add("Shop", "energy_purchase.free", "무료", "Free", "無料");
        Add("Shop", "energy_purchase.processing", "처리 중…", "Processing…", "処理中…");
        Add("Shop", "energy_purchase.retry", "다시 시도", "Retry", "再試行");
        Add("Shop", "energy_purchase.view_reward", "보상 확인", "View reward", "報酬を確認");
        Add("Shop", "energy_purchase.sold_out", "오늘 구매 완료", "Daily limit reached", "本日の購入上限");
        Add("ToastMessage", "toast.ad_in_development", "광고 제작중!", "Ads are in development!", "広告機能は開発中です！");
        Add("ToastMessage", "toast.energy_purchase_limit", "오늘 구매 가능한 횟수를 모두 사용했습니다.", "You have reached today's purchase limit.", "本日の購入回数を使い切りました。");
        Add("ToastMessage", "toast.energy_purchase_save_failed", "구매 저장을 완료하지 못했습니다. 다시 시도해 주세요.", "Could not finish saving. Retry to confirm your purchase.", "購入の保存を完了できませんでした。もう一度お試しください。");
        Add("ToastMessage", "toast.energy_purchase_unavailable", "구매를 완료하지 못했습니다. 잠시 후 다시 시도해 주세요.", "Could not complete the purchase. Please try again shortly.", "購入を完了できませんでした。しばらくしてからお試しください。");
        AssetDatabase.SaveAssets();
    }
    static void Add(string collectionName, string key, string ko, string en, string ja)
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection(collectionName);
        foreach (StringTable table in collection.StringTables)
        {
            string value = table.LocaleIdentifier.Code switch { "ko" => ko, "ja" => ja, _ => en };
            if (table.GetEntry(key) == null) table.AddEntry(key, value);
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
    }
}
