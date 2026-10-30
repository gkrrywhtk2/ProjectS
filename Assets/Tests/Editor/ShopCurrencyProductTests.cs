#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public sealed class ShopCurrencyProductTests
{
    readonly List<Object> scratch = new();
    [TearDown] public void Cleanup()
    {
        foreach (var item in scratch) if (item != null) Object.DestroyImmediate(item);
        scratch.Clear();
    }
    ShopCurrencyProduct Product()
    {
        var product = ScriptableObject.CreateInstance<ShopCurrencyProduct>(); scratch.Add(product);
        product.productId = "test"; product.storeProductId = "test.store";
        product.baseAmount = 120; product.payment = ShopCurrencyPayment.Store;
        product.plannedPrices = new[]
        {
            new ShopPlannedRegionalPrice { countryCode = "KR", currencyCode = "KRW", amountMinor = 3000 },
            new ShopPlannedRegionalPrice { countryCode = "US", currencyCode = "USD", amountMinor = 199, fractionDigits = 2 }
        };
        return product;
    }
    ShopStorePriceFeed Feed()
    {
        var go = new GameObject("Test store feed"); scratch.Add(go);
        return go.AddComponent<ShopStorePriceFeed>();
    }

    [Test]
    public void StorePriceWinsOverPlanningAndLanguageNeverSelectsCurrency()
    {
        var product = Product(); var feed = Feed();
        var previous = LocalizationSettings.SelectedLocale;
        try
        {
            feed.ReplacePrices(new[] { new ShopStorePrice("test.store", "$1.99", "USD") });
            foreach (string language in new[] { "ko", "en", "ja" })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(language);
                Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, true, "KR"), Is.EqualTo("$1.99"));
            }
            feed.ReplacePrices(new[] { new ShopStorePrice("test.store", "₩3,000", "KRW") });
            Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, false, "US"), Is.EqualTo("₩3,000"));
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }

    [Test]
    public void FreeAndUnavailablePricesFollowLanguageWhileStorePricesDoNot()
    {
        var product = Product();
        var previous = LocalizationSettings.SelectedLocale;
        try
        {
            foreach (var sample in new[] { ("ko", "무료", "준비 중"), ("en", "Free", "Unavailable"), ("ja", "無料", "準備中") })
            {
                LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale(sample.Item1);
                product.payment = ShopCurrencyPayment.Free;
                Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, false, "KR"), Is.EqualTo(sample.Item2));
                product.payment = ShopCurrencyPayment.Store;
                Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, false, "KR"), Is.EqualTo(sample.Item3));
            }
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }

    [Test]
    public void MissingClearedOrWrongProductMetadataNeverUsesPlannedPriceInRuntimeMode()
    {
        var product = Product(); var feed = Feed();
        string unavailable = ShopLocalization.Get("shop.currency.unavailable", "Unavailable");
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, false, "US"), Is.EqualTo(unavailable));
        feed.ReplacePrices(new[] { new ShopStorePrice("another.product", "$0.99", "USD") });
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, false, "US"), Is.EqualTo(unavailable));
        feed.ReplacePrices(new[] { new ShopStorePrice("test.store", "$1.99", "USD") });
        feed.Clear();
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, false, "US"), Is.EqualTo(unavailable));
        product.appleProductId = "apple.override";
        feed.ReplacePrices(new[] { new ShopStorePrice("test.store", "$1.99", "USD") });
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Apple, false, "US"), Is.EqualTo(unavailable));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, feed, ShopMobileStore.Google, false, "US"), Is.EqualTo("$1.99"));
    }

    [Test]
    public void PreviewRespectsExplicitMarketMinorUnitsAndDoesNotInventUnsupportedPrices()
    {
        var product = Product();
        Assert.That(product.PlannedPrice("US").Amount, Is.EqualTo(1.99m));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, true, "US"), Is.EqualTo("US$1.99"));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, true, "KR"), Is.EqualTo("₩3,000"));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, true, "DE"), Is.EqualTo(ShopLocalization.Get("shop.currency.unavailable", "Unavailable")));
    }

    [Test]
    public void InvalidOrDuplicateStoreSnapshotClearsOldPrices()
    {
        var feed = Feed();
        var valid = new ShopStorePrice("test.store", "$1.99", "USD");
        feed.ReplacePrices(new[] { valid });
        Assert.Throws<ArgumentException>(() => feed.ReplacePrices(new[] { valid, valid }));
        Assert.That(feed.TryGet("test.store", out _), Is.False);
        Assert.Throws<ArgumentException>(() => feed.ReplacePrices(new[] { new ShopStorePrice("test.store", "", "USD") }));
        Assert.That(feed.TryGet("test.store", out _), Is.False);
    }

    [Test]
    public void ProductEditsChangeVisibleRewardAmountAndGemCostWithoutStoreConversion()
    {
        var product = Product(); product.payment = ShopCurrencyPayment.Gem;
        var go = new GameObject("Test card"); scratch.Add(go);
        var view = go.AddComponent<ShopCurrencyProductView>(); view.product = product;
        var amount = new GameObject("Amount", typeof(RectTransform), typeof(TextMeshProUGUI));
        amount.transform.SetParent(go.transform); view.amountText = amount.GetComponent<TMP_Text>();
        product.baseAmount = 3000; product.bonusAmount = 300; product.gemCost = 150;
        view.Refresh(null, ShopMobileStore.Apple, false, "KR");
        Assert.That(view.amountText.text, Is.EqualTo("3,300"));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, false, "KR"), Is.EqualTo("150"));
        product.baseAmount = 4000; product.bonusAmount = 0; product.gemCost = 200;
        view.Refresh(null, ShopMobileStore.Apple, false, "US");
        Assert.That(view.amountText.text, Is.EqualTo("4,000"));
        Assert.That(ShopCurrencyProductView.ResolvePrice(product, null, ShopMobileStore.Apple, false, "US"), Is.EqualTo("200"));
    }

    [Test]
    public void CatalogRejectsDuplicateIdentifiersAndInvalidAmounts()
    {
        var product = Product(); var catalog = ScriptableObject.CreateInstance<ShopCurrencyCatalog>(); scratch.Add(catalog);
        catalog.products = new[] { product, product };
        Assert.That(catalog.Validate().Count, Is.GreaterThanOrEqualTo(3));
        catalog.products = new[] { product }; product.baseAmount = int.MaxValue; product.bonusAmount = 1;
        Assert.That(catalog.Validate(), Is.Not.Empty);
        product.baseAmount = 120; product.bonusAmount = 0;
        product.plannedPrices[0].fractionDigits = 2;
        Assert.That(catalog.Validate(), Is.Not.Empty);
    }

    [Test]
    public void AuthoredCatalogBindsAllNineExistingCardsAndBulkValueNeverFalls()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<ShopCurrencyCatalog>(ProjectSShopCurrencyInstaller.CatalogPath);
        Assert.That(catalog, Is.Not.Null);
        Assert.That(catalog.Validate(), Is.Empty);
        Assert.That(catalog.products.Length, Is.EqualTo(9));
        foreach (var product in catalog.products) Assert.That(product.icon, Is.Not.Null, product.name);
        foreach (string country in new[] { "US", "KR", "JP" })
        {
            decimal previous = 0;
            foreach (var product in catalog.products.Where(p => p.payment == ShopCurrencyPayment.Store).OrderBy(p => p.PlannedPrice(country).Amount))
            {
                decimal value = product.TotalAmount / product.PlannedPrice(country).Amount;
                Assert.That(value, Is.GreaterThan(previous), country + ": " + product.name);
                previous = value;
            }
        }
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity");
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            var view = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<ShopCurrencyCatalogView>(true)).Single();
            Assert.That(view.catalog, Is.SameAs(catalog));
            Assert.That(view.cards.Select(c => c.product), Is.EquivalentTo(catalog.products));
            foreach (var card in view.cards)
            {
                Assert.That(card.amountText, Is.Not.Null); Assert.That(card.priceText, Is.Not.Null);
                Assert.That(card.nameLocalizer, Is.Not.Null);
                Assert.That(card.GetComponent<UnityEngine.UI.Button>(), Is.Null, "Display binding must not add an unverified purchase handler.");
            }
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }
}
#endif
