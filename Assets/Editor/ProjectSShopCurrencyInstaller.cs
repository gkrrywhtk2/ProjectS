using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Localization;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class ProjectSShopCurrencyInstaller
{
    public const string DataFolder = "Assets/Data/Shop/CurrencyProducts";
    public const string CatalogPath = "Assets/Data/Shop/ShopCurrencyCatalog.asset";
    const string Content = "Scroll View/Viewport/Content/";
    public static readonly string[] CardPaths =
    {
        "GemPack/Group_CardFrame03/CardFrame03_Green",
        "GemPack/Group_CardFrame03/CardFrame03_Purple",
        "GemPack/Group_CardFrame03/CardFrame03_Purple (1)",
        "GemPack/Group_CardFrame03 (1)/CardFrame03_Purple (2)",
        "GemPack/Group_CardFrame03 (1)/CardFrame03_Purple (3)",
        "GemPack/Group_CardFrame03 (1)/CardFrame03_Purple (4)",
        "GoldPack/Group_CardFrame03/CardFrame03_Yellow",
        "GoldPack/Group_CardFrame03/CardFrame03_Yellow (1)",
        "GoldPack/Group_CardFrame03/CardFrame03_Yellow (2)"
    };

    [MenuItem("Tools/ProjectS/Shop/Install Currency Product Catalog")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Main.unity") throw new InvalidOperationException("Open Main.unity first.");
        Transform shop = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas/Shop");
        foreach (string path in CardPaths)
            if (shop.Find(Content + path) == null) throw new InvalidOperationException("Missing shop card: " + path);
        Directory.CreateDirectory(DataFolder);
        AssetDatabase.Refresh();
        AddTranslations();
        var catalog = AssetDatabase.LoadAssetAtPath<ShopCurrencyCatalog>(CatalogPath);
        bool newCatalog = catalog == null;
        if (newCatalog)
        {
            catalog = ScriptableObject.CreateInstance<ShopCurrencyCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        // Initial merchandising recommendations, not platform-provided or published prices.
        var seeds = new[]
        {
            Seed("gems_free_daily", "gem.tiny", "A Few Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Free, 5, 0),
            Seed("gems_handful", "gem.fistful", "Handful of Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Store, 120, 0, 0, 199, 3000, 300),
            Seed("gems_pouch", "gem.pouch", "Pouch of Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Store, 300, 30, 0, 499, 7500, 750),
            Seed("gems_basket", "gem.basket", "Basket of Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Store, 600, 120, 0, 999, 15000, 1500),
            Seed("gems_chest", "gem.chest", "Chest of Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Store, 1200, 360, 0, 1999, 30000, 3000),
            Seed("gems_vault", "gem.vault", "Vault of Gems", ShopCurrencyReward.Gem, ShopCurrencyPayment.Store, 3000, 1200, 0, 4999, 75000, 7500),
            Seed("gold_pouch", "gold.pouch", "Pouch of Gold", ShopCurrencyReward.Gold, ShopCurrencyPayment.Gem, 600, 0, 30),
            Seed("gold_basket", "gold.basket", "Basket of Gold", ShopCurrencyReward.Gold, ShopCurrencyPayment.Gem, 3000, 300, 150),
            Seed("gold_vault", "gold.vault", "Vault of Gold", ShopCurrencyReward.Gold, ShopCurrencyPayment.Gem, 12000, 2400, 600)
        };
        Undo.RegisterFullObjectHierarchyUndo(shop.gameObject, "Bind currency product catalog");
        var controller = shop.GetComponent<ShopCurrencyCatalogView>() ?? shop.gameObject.AddComponent<ShopCurrencyCatalogView>();
        controller.catalog = catalog;
        controller.storePrices = shop.GetComponent<ShopStorePriceFeed>() ?? shop.gameObject.AddComponent<ShopStorePriceFeed>();
        var products = new List<ShopCurrencyProduct>();
        var cards = new List<ShopCurrencyProductView>();
        for (int i = 0; i < seeds.Length; i++)
        {
            var card = shop.Find(Content + CardPaths[i]);
            Image icon = card.Cast<Transform>().Where(t => t.name.StartsWith("Icon_", StringComparison.Ordinal)).Select(t => t.GetComponent<Image>()).First(x => x != null);
            var seed = seeds[i];
            string path = DataFolder + "/" + seed.productId + ".asset";
            var product = AssetDatabase.LoadAssetAtPath<ShopCurrencyProduct>(path);
            if (product == null)
            {
                product = seed;
                product.icon = icon.sprite;
                AssetDatabase.CreateAsset(product, path);
            }
            else UnityEngine.Object.DestroyImmediate(seed); // Never overwrite designer-edited prices on reinstall.
            products.Add(product);
            var view = card.GetComponent<ShopCurrencyProductView>() ?? card.gameObject.AddComponent<ShopCurrencyProductView>();
            view.product = product;
            view.nameText = card.Find("Text_Name").GetComponent<TMP_Text>();
            view.nameLocalizer = view.nameText.GetComponent<LocalizeStringEvent>();
            view.amountText = card.Find("Text_Num").GetComponent<TMP_Text>();
            view.priceText = card.Find(i == 0 ? "Text_Free" : "Group_Price/Text_Price").GetComponent<TMP_Text>();
            view.gemPriceIcon = i == 0 ? null : card.Find("Group_Price/Icon").GetComponent<Image>();
            view.itemIcon = icon;
            if (view.priceText.TryGetComponent<LocalizeStringEvent>(out var priceLocalizer))
                UnityEngine.Object.DestroyImmediate(priceLocalizer); // One owner for store price / availability text.
            view.priceText.enableAutoSizing = true;
            view.priceText.fontSize = view.priceText.fontSizeMax = 34;
            view.priceText.fontSizeMin = 23;
            view.priceText.textWrappingMode = TextWrappingModes.NoWrap;
            // Keep existing artwork and layout. A shared font provides currency glyphs and status text.
            UiTextStyle.SetRole(view.priceText, UiTextRole.Action);
            foreach (var label in card.GetComponentsInChildren<LocalizeStringEvent>(true))
                if (label.StringReference.TableEntryReference.Key == "shop.badge.best")
                    label.transform.parent.gameObject.SetActive(false); // No unsupported "BEST" claim before store prices are known.
            cards.Add(view);
        }
        controller.cards = cards.ToArray();
        if (newCatalog) catalog.products = products.ToArray();
        var errors = catalog.Validate();
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
        controller.Refresh();
        EditorUtility.SetDirty(catalog);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Selection.activeObject = catalog;
        Debug.Log("[ShopCurrency] Nine SO products bound to Main. Store prices require IAP product metadata; planned prices are editor previews only.");
    }

    static ShopCurrencyProduct Seed(string id, string key, string name, ShopCurrencyReward reward, ShopCurrencyPayment payment,
        int amount, int bonus, int gemCost = 0, long usdCents = 0, long krw = 0, long jpy = 0)
    {
        var product = ScriptableObject.CreateInstance<ShopCurrencyProduct>();
        product.productId = id; product.displayName = name; product.nameLocalizationKey = "shop.pack." + key + ".name";
        product.rewardCurrency = reward; product.payment = payment;
        product.baseAmount = amount; product.bonusAmount = bonus; product.gemCost = gemCost;
        product.dailyPurchaseLimit = payment == ShopCurrencyPayment.Free ? 1 : 0;
        product.storeProductId = "projects." + id.Replace('_', '.');
        if (payment == ShopCurrencyPayment.Store)
            product.plannedPrices = new[]
            {
                new ShopPlannedRegionalPrice { countryCode = "KR", currencyCode = "KRW", amountMinor = krw, fractionDigits = 0 },
                new ShopPlannedRegionalPrice { countryCode = "US", currencyCode = "USD", amountMinor = usdCents, fractionDigits = 2 },
                new ShopPlannedRegionalPrice { countryCode = "JP", currencyCode = "JPY", amountMinor = jpy, fractionDigits = 0 }
            };
        return product;
    }

    static void AddTranslations()
    {
        var collection = LocalizationEditorSettings.GetStringTableCollection("Shop");
        foreach (var table in collection.StringTables)
        {
            if (table.GetEntry("shop.currency.unavailable") == null)
                table.AddEntry("shop.currency.unavailable", table.LocaleIdentifier.Code switch { "ko" => "준비 중", "ja" => "準備中", _ => "Unavailable" });
            EditorUtility.SetDirty(table);
        }
        EditorUtility.SetDirty(collection.SharedData);
    }
}
