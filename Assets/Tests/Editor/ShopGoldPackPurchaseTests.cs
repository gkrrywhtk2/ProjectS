using NUnit.Framework;
using UnityEditor;

public sealed class ShopGoldPackPurchaseTests
{
    static ShopCurrencyProduct Load(string id)
        => AssetDatabase.LoadAssetAtPath<ShopCurrencyProduct>("Assets/Data/Shop/CurrencyProducts/" + id + ".asset");

    [TestCase("gold_pouch", 30, 600)]
    [TestCase("gold_basket", 150, 3300)]
    [TestCase("gold_vault", 600, 14400)]
    public void GoldPacksArePurchasableWithGemsAndIncludeBonus(string id, int gems, int gold)
    {
        ShopCurrencyProduct product = Load(id);
        Assert.That(product, Is.Not.Null, id);
        Assert.That(ShopManager.IsGemGoldPack(product), Is.True, id);
        Assert.That(product.gemCost, Is.EqualTo(gems));
        Assert.That(product.TotalAmount, Is.EqualTo(gold));
        Assert.That(product.dailyPurchaseLimit, Is.EqualTo(0));
    }

    [Test]
    public void StorePricedAndDisabledProductsAreNotGemGoldPacks()
    {
        Assert.That(ShopManager.IsGemGoldPack(null), Is.False);
        ShopCurrencyProduct product = UnityEngine.Object.Instantiate(Load("gold_pouch"));
        product.isEnabled = false;
        Assert.That(ShopManager.IsGemGoldPack(product), Is.False);
        product.isEnabled = true;
        product.payment = ShopCurrencyPayment.Store;
        Assert.That(ShopManager.IsGemGoldPack(product), Is.False);
        UnityEngine.Object.DestroyImmediate(product);
    }

    [Test]
    public void DailyFreeGemsAreClaimableOncePerDay()
    {
        ShopCurrencyProduct product = Load("gems_free_daily");
        Assert.That(ShopManager.IsFreeGemProduct(product), Is.True);
        Assert.That(product.TotalAmount, Is.EqualTo(5));
        Assert.That(product.dailyPurchaseLimit, Is.EqualTo(1));
        Assert.That(ShopManager.FreeGemPlacementId(product), Does.Match("^[A-Za-z0-9_-]{1,64}$"));
        Assert.That(ShopManager.IsGemGoldPack(product), Is.False);
    }
}
