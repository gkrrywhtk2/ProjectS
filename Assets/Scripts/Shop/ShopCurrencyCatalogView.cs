using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

[ExecuteAlways]
public sealed class ShopCurrencyCatalogView : MonoBehaviour
{
    public ShopCurrencyCatalog catalog;
    public ShopStorePriceFeed storePrices;
    public ShopCurrencyProductView[] cards = Array.Empty<ShopCurrencyProductView>();
    float nextRefresh;
    ShopStorePriceFeed subscribedPrices;
    GooglePlayTestPurchaseService purchaseService;
    sealed class TestPurchaseBinding
    {
        public Button Button;
        public UnityAction Handler;
        public string ProductId;
    }
    readonly Dictionary<ShopCurrencyProductView, TestPurchaseBinding> testPurchaseButtons = new();

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Refresh();
    }
    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (purchaseService != null)
        {
            purchaseService.Changed -= Refresh;
            purchaseService.DetachPriceFeed(storePrices);
        }
        purchaseService = null;
        foreach (var binding in testPurchaseButtons.Values)
            if (binding.Button != null)
            {
                binding.Button.onClick.RemoveListener(binding.Handler);
                binding.Button.interactable = false;
            }
        testPurchaseButtons.Clear();
        if (subscribedPrices != null) subscribedPrices.Changed -= Refresh;
        subscribedPrices = null;
    }
    void OnLocaleChanged(Locale _) => Refresh();
    void Update()
    {
        if (Time.realtimeSinceStartup >= nextRefresh) Refresh();
    }
    public void Refresh()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (Application.isPlaying) BindTestPurchase();
#endif
        if (isActiveAndEnabled && subscribedPrices != storePrices)
        {
            if (subscribedPrices != null) subscribedPrices.Changed -= Refresh;
            subscribedPrices = storePrices;
            if (subscribedPrices != null) subscribedPrices.Changed += Refresh;
        }
        nextRefresh = Time.realtimeSinceStartup + .25f;
        bool preview = false;
#if UNITY_EDITOR
        preview = catalog != null && catalog.previewPlannedPrices;
#endif
#if UNITY_ANDROID
        const ShopMobileStore store = ShopMobileStore.Google;
#else
        const ShopMobileStore store = ShopMobileStore.Apple;
#endif
        foreach (var card in cards ?? Array.Empty<ShopCurrencyProductView>())
        {
            if (card == null) continue;
            card.Refresh(storePrices, store, preview, catalog != null ? catalog.previewCountryCode : string.Empty);
            if (!testPurchaseButtons.TryGetValue(card, out var binding) || binding.Button == null) continue;
            binding.Button.interactable = purchaseService != null && purchaseService.CanInteractWithProduct(binding.ProductId);
            if (purchaseService == null) continue;
            var state = purchaseService.State;
            if (card.priceText != null && binding.ProductId == purchaseService.ActiveProductId
                && (state == GooglePlayTestPurchaseState.Processing || state == GooglePlayTestPurchaseState.Retry || state == GooglePlayTestPurchaseState.Deferred))
                card.priceText.text = state == GooglePlayTestPurchaseState.Processing
                    ? ShopLocalization.Get("energy_purchase.processing", "Processing")
                    : ShopLocalization.Get("energy_purchase.retry", "Retry");
        }
    }

    void BindTestPurchase()
    {
        var service = GooglePlayTestPurchaseService.Existing;
        if (purchaseService != service)
        {
            if (purchaseService != null) { purchaseService.Changed -= Refresh; purchaseService.DetachPriceFeed(storePrices); }
            purchaseService = service;
            if (purchaseService != null) { purchaseService.Changed += Refresh; purchaseService.AttachPriceFeed(storePrices); }
        }
        if (purchaseService == null || !purchaseService.IsAuthorized) return;
        foreach (var card in cards ?? Array.Empty<ShopCurrencyProductView>())
        {
            if (card?.product == null || testPurchaseButtons.ContainsKey(card)
                || card.product.payment != ShopCurrencyPayment.Store) continue;
            string productId = card.product.StoreId(ShopMobileStore.Google);
            if (!GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int gems)
                || card.product.TotalAmount != gems) continue;
            var button = card.GetComponent<Button>() ?? card.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            UnityAction handler = () => purchaseService?.BuyOrRetry(productId);
            button.onClick.AddListener(handler);
            testPurchaseButtons.Add(card, new TestPurchaseBinding { Button = button, Handler = handler, ProductId = productId });
        }
    }
}
