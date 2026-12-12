#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Purchasing;

public sealed class GooglePlaySettledInventoryPlayModeTests
{
    const string Player = "12345678-1234-4234-8234-123456789abc";
    const string ProductId = "projects.gems.handful";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Test]
    public void StaleSettledPurchaseBlocksNewCheckoutUntilFreshInventoryIsEmpty()
    {
        var owner = new GameObject("SettledInventoryTest");
        var service = owner.AddComponent<GooglePlayTestPurchaseService>();
        try
        {
            Set(service, "ownerPlayerId", Player);
            Set(service, "activeProductId", ProductId);
            Set(service, "liveSettledToken", "settled-token");
            var pending = Purchase("settled-token");
            var stale = new Orders(Array.Empty<ConfirmedOrder>(), new[] { pending }, Array.Empty<DeferredOrder>());
            Invoke(service, "HandleLivePurchasesFetched", stale);
            Assert.That(service.State, Is.EqualTo(GooglePlayTestPurchaseState.Processing));
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(Get(service, "pendingOrder"), Is.SameAs(pending));
            object timer = Get(service, "settledInventoryRefresh");
            Assert.That(timer, Is.Not.Null);
            Invoke(service, "HandleLivePurchasesFetched", stale);
            Assert.That(Get(service, "settledInventoryRefresh"), Is.SameAs(timer), "Repeated Play callbacks share one timer.");

            var empty = new Orders(Array.Empty<ConfirmedOrder>(), Array.Empty<PendingOrder>(), Array.Empty<DeferredOrder>());
            Invoke(service, "HandleLivePurchasesFetched", empty);
            Assert.That(service.BlocksAccountChanges, Is.False);
            Assert.That(Get(service, "pendingOrder"), Is.Null);
            Assert.That(Get(service, "liveSettledToken"), Is.Null);
            Assert.That(Get(service, "settledInventoryRefresh"), Is.Null);
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void ASettledTokenNeverMatchesAnUnrelatedPurchase()
    {
        Assert.That(GooglePlayTestPurchaseService.IsSettledPlayToken("settled", "settled"), Is.True);
        Assert.That(GooglePlayTestPurchaseService.IsSettledPlayToken("settled", "other"), Is.False);
        Assert.That(GooglePlayTestPurchaseService.IsSettledPlayToken(null, null), Is.False);
        Assert.That(GooglePlayTestPurchaseService.IsSettledPlayToken("", ""), Is.False);
    }

    [Test]
    public void AConflictingProductDoesNotClearTheSettledAccountFence()
    {
        var owner = new GameObject("ConflictingSettledInventoryTest");
        var service = owner.AddComponent<GooglePlayTestPurchaseService>();
        try
        {
            Set(service, "ownerPlayerId", Player);
            Set(service, "activeProductId", ProductId);
            Set(service, "liveSettledToken", "settled-token");
            var conflicting = Purchase("settled-token", "projects.gems.pouch");
            Invoke(service, "HandleLivePurchasesFetched",
                new Orders(Array.Empty<ConfirmedOrder>(), new[] { conflicting }, Array.Empty<DeferredOrder>()));
            Assert.That(service.State, Is.EqualTo(GooglePlayTestPurchaseState.Unavailable));
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(Get(service, "liveSettledToken"), Is.EqualTo("settled-token"));
            Assert.That(Get(service, "settledInventoryRefresh"), Is.Null);
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void InventoryRequestedBeforeSettlementCannotClearThePurchaseFence()
    {
        var owner = new GameObject("InFlightInventoryTest");
        var service = owner.AddComponent<GooglePlayTestPurchaseService>();
        try
        {
            Set(service, "liveSettledToken", "settled-token");
            Set(service, "discardPreSettlementInventory", true);
            Set(service, "purchasesFetched", true);
            Set(service, "latestLiveOrders", new Orders(Array.Empty<ConfirmedOrder>(),
                Array.Empty<PendingOrder>(), Array.Empty<DeferredOrder>()));
            Assert.That(InvokeWithoutArguments(service, "DiscardPreSettlementInventory"), Is.True);
            Assert.That(Get(service, "latestLiveOrders"), Is.Null);
            Assert.That(Get(service, "purchasesFetched"), Is.False);
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(InvokeWithoutArguments(service, "DiscardPreSettlementInventory"), Is.False);
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    [Test]
    public void RepeatedStaleInventoryEventuallyAllowsExplicitRetry()
    {
        var owner = new GameObject("StaleInventoryLimitTest");
        var service = owner.AddComponent<GooglePlayTestPurchaseService>();
        try
        {
            Set(service, "liveSettledToken", "settled-token");
            Set(service, "settledInventoryAttempts", 4);
            InvokeWithoutArguments(service, "ScheduleSettledInventoryRefresh");
            Assert.That(service.State, Is.EqualTo(GooglePlayTestPurchaseState.Retry));
            Assert.That(service.BlocksAccountChanges, Is.True);
            Assert.That(Get(service, "settledInventoryRefresh"), Is.Null);
        }
        finally { UnityEngine.Object.DestroyImmediate(owner); }
    }

    static PendingOrder Purchase(string token, string productId = ProductId)
    {
        var product = (Product)Activator.CreateInstance(typeof(Product), Private, null,
            new object[] { new ProductDefinition(productId, ProductType.Consumable), new ProductMetadata(), true }, null);
        return new PendingOrder(new Cart(product), new FakeOrderInfo(token));
    }

    static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    static void Invoke(object target, string name, object value) => target.GetType().GetMethod(name, Private).Invoke(target, new[] { value });
    static object InvokeWithoutArguments(object target, string name) => target.GetType().GetMethod(name, Private).Invoke(target, null);

    sealed class FakeOrderInfo : IOrderInfo, IGoogleOrderInfo
    {
        public FakeOrderInfo(string token) { PurchaseToken = token; }
        public IAppleOrderInfo Apple => null;
        public IGoogleOrderInfo Google => this;
        public IPaymentProvidersOrderInfo PaymentProviders => null;
        public List<IPurchasedProductInfo> PurchasedProductInfo { get; set; } = new();
        public string Receipt => "";
        public string TransactionID => PurchaseToken;
        public DateTime? PurchaseDate => null;
        public string ObfuscatedAccountId { get; set; }
        public string ObfuscatedProfileId { get; set; }
        public string OrderId => null;
        public string PurchaseToken { get; }
    }
}
#endif
