using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class ProjectSShopBoxRewardedAdInstaller
{
    public const string NormalPlacement = "shop_box_normal";
    public const string EpicPlacement = "shop_box_epic";

    [MenuItem("Tools/ProjectS/UI/Connect Shop Box Rewarded Ads")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity") throw new InvalidOperationException("Open Main.unity first.");
        Transform canvas = scene.GetRootGameObjects().Single(item => item.name == "UIRoot").transform.Find("Canvas");
        var shop = canvas.Find("Shop").GetComponent<ShopBoxManager>();
        var game = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<GameStateManager>(true)).Single();
        var grants = scene.GetRootGameObjects().SelectMany(item => item.GetComponentsInChildren<ResultRewardGrantService>(true)).First();
        var normal = Connect(canvas, "NormalBox", nameof(ShopBoxManager.NormalBoxShowTapItnow),
            NormalPlacement, shop.normalBoxData, shop, game, grants);
        var epic = Connect(canvas, "EpicBox", nameof(ShopBoxManager.EpicBoxShowTapItnow),
            EpicPlacement, shop.epicBoxData, shop, game, grants);
        var serialized = new SerializedObject(shop);
        serialized.FindProperty("normalBoxAdButton").objectReferenceValue = normal;
        serialized.FindProperty("epicBoxAdButton").objectReferenceValue = epic;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(shop);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[ShopBoxAds] Connected normal and epic boxes, one earned claim per day per box.");
    }

    public static void InstallBatch()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        Install();
    }

    static RewardedAdButton Connect(Transform canvas, string cardName, string paidMethod, string placement,
        ShopBoxData data, ShopBoxManager shop, GameStateManager game, ResultRewardGrantService grants)
    {
        Transform card = canvas.Find(ProjectSShopBoxDropInfoInstaller.BoxCards + cardName);
        if (card == null) throw new InvalidOperationException("Missing shop box card " + cardName);
        Button paid = card.GetComponentsInChildren<Button>(true).Single(button =>
            Enumerable.Range(0, button.onClick.GetPersistentEventCount())
                .Any(index => button.onClick.GetPersistentMethodName(index) == paidMethod));
        Button info = card.Find("Button_Info").GetComponent<Button>();
        Button free = card.GetComponentsInChildren<Button>(true).Single(button => button != paid && button != info);
        Undo.RecordObject(free, "Connect shop box rewarded ad");
        var group = free.GetComponent<CanvasGroup>();
        if (group == null) group = Undo.AddComponent<CanvasGroup>(free.gameObject);
        var ad = free.GetComponent<RewardedAdButton>();
        if (ad == null) ad = Undo.AddComponent<RewardedAdButton>(free.gameObject);
        var box = free.GetComponent<ShopBoxAdButton>();
        if (box == null) box = Undo.AddComponent<ShopBoxAdButton>(free.gameObject);
        ad.Configure(placement, Array.Empty<RewardItemStack>(), 0);
        var settings = new SerializedObject(ad);
        settings.FindProperty("cooldownSeconds").intValue = placement == EpicPlacement ? 7200 : 3600;
        settings.FindProperty("connectButtonAutomatically").boolValue = false;
        settings.FindProperty("button").objectReferenceValue = free;
        settings.FindProperty("currency").objectReferenceValue = shop.currencyManager;
        settings.FindProperty("gameState").objectReferenceValue = game;
        settings.FindProperty("rewardGrantService").objectReferenceValue = grants;
        settings.FindProperty("buttonText").objectReferenceValue = null;
        settings.FindProperty("rewardOpenView").objectReferenceValue = null;
        settings.FindProperty("exhaustedVisual").objectReferenceValue = group;
        settings.FindProperty("exhaustedAlpha").floatValue = 0.45f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var source = new SerializedObject(box);
        source.FindProperty("boxData").objectReferenceValue = data;
        source.FindProperty("boxManager").objectReferenceValue = shop;
        source.ApplyModifiedPropertiesWithoutUndo();
        free.onClick = new Button.ButtonClickedEvent();
        UnityEventTools.AddPersistentListener(free.onClick, ad.WatchAd);
        EditorUtility.SetDirty(ad);
        EditorUtility.SetDirty(box);
        EditorUtility.SetDirty(group);
        EditorUtility.SetDirty(free);
        PrefabUtility.RecordPrefabInstancePropertyModifications(free);
        return ad;
    }
}
