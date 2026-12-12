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
    [SerializeField] ShopManager shopManager;
    float nextRefresh;
    ShopStorePriceFeed subscribedPrices;
    GooglePlayTestPurchaseService purchaseService;
    AppleSandboxPurchaseService applePurchaseService;
    sealed class TestPurchaseBinding
    {
        public Button Button;
        public UnityAction Handler;
        public string ProductId;
    }
    readonly Dictionary<ShopCurrencyProductView, TestPurchaseBinding> testPurchaseButtons = new();
    readonly Dictionary<ShopCurrencyProductView, TestPurchaseBinding> gemPurchaseButtons = new();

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
        if (applePurchaseService != null)
        {
            applePurchaseService.Changed -= Refresh;
            applePurchaseService.DetachPriceFeed(storePrices);
        }
        applePurchaseService = null;
        foreach (var binding in testPurchaseButtons.Values)
            if (binding.Button != null)
            {
                binding.Button.onClick.RemoveListener(binding.Handler);
                binding.Button.interactable = false;
            }
        testPurchaseButtons.Clear();
        foreach (var binding in gemPurchaseButtons.Values)
            if (binding.Button != null) binding.Button.onClick.RemoveListener(binding.Handler);
        gemPurchaseButtons.Clear();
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
#elif UNITY_IOS && !UNITY_EDITOR
        if (Application.isPlaying) BindAppleSandboxPurchase();
#endif
        if (isActiveAndEnabled && subscribedPrices != storePrices)
        {
            if (subscribedPrices != null) subscribedPrices.Changed -= Refresh;
            subscribedPrices = storePrices;
            if (subscribedPrices != null) subscribedPrices.Changed += Refresh;
        }
        if (Application.isPlaying) BindGemPurchase();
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
            if (Application.isPlaying && shopManager != null && ShopManager.IsFreeGemProduct(card.product))
            {
                bool claimed = shopManager.IsFreeGemClaimed(card.product);
                if (claimed && card.priceText != null)
                    card.priceText.text = ShopLocalization.Get("energy_ad.limit", "오늘 완료");
                if (gemPurchaseButtons.TryGetValue(card, out var freeBinding) && freeBinding.Button != null)
                    freeBinding.Button.interactable = !claimed;
            }
            if (!testPurchaseButtons.TryGetValue(card, out var binding) || binding.Button == null) continue;
#if UNITY_IOS && !UNITY_EDITOR
            binding.Button.interactable = applePurchaseService != null && applePurchaseService.CanInteractWithProduct(binding.ProductId);
            if (applePurchaseService == null) continue;
            var state = applePurchaseService.State;
            if (card.priceText != null && binding.ProductId == applePurchaseService.ActiveProductId
                && (state == AppleSandboxPurchaseState.Processing || state == AppleSandboxPurchaseState.Retry || state == AppleSandboxPurchaseState.Deferred))
                card.priceText.text = state == AppleSandboxPurchaseState.Processing
                    ? ShopLocalization.Get("energy_purchase.processing", "Processing")
                    : ShopLocalization.Get("energy_purchase.retry", "Retry");
#else
            binding.Button.interactable = purchaseService != null && purchaseService.CanInteractWithProduct(binding.ProductId);
            if (purchaseService == null) continue;
            var state = purchaseService.State;
            if (card.priceText != null && binding.ProductId == purchaseService.ActiveProductId
                && (state == GooglePlayTestPurchaseState.Processing || state == GooglePlayTestPurchaseState.Retry || state == GooglePlayTestPurchaseState.Deferred))
                card.priceText.text = state == GooglePlayTestPurchaseState.Processing
                    ? ShopLocalization.Get("energy_purchase.processing", "Processing")
                    : ShopLocalization.Get("energy_purchase.retry", "Retry");
#endif
        }
    }

    // Gem-priced gold packs open the shared purchase confirmation, like the daily deals.
    void BindGemPurchase()
    {
        if (!isActiveAndEnabled) return;
        foreach (var card in cards ?? Array.Empty<ShopCurrencyProductView>())
        {
            if (card?.product == null || gemPurchaseButtons.ContainsKey(card)
                || !(ShopManager.IsGemGoldPack(card.product) || ShopManager.IsFreeGemProduct(card.product))) continue;
            if (shopManager == null)
                shopManager = GetComponentInParent<ShopManager>(true) ?? FindFirstObjectByType<ShopManager>(FindObjectsInactive.Include);
            if (shopManager == null) return;
            var button = card.GetComponent<Button>();
            if (button == null)
            {
                button = card.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
            }
            ShopCurrencyProduct product = card.product;
            UnityAction handler = ShopManager.IsFreeGemProduct(product)
                ? () => shopManager.ClaimFreeGems(product)
                : () => shopManager.OpenGoldPackConfirmation(product);
            button.onClick.AddListener(handler);
            button.interactable = true;
            gemPurchaseButtons.Add(card, new TestPurchaseBinding { Button = button, Handler = handler, ProductId = product.productId });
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

    void BindAppleSandboxPurchase()
    {
        var service = AppleSandboxPurchaseService.Existing;
        if (applePurchaseService != service)
        {
            if (applePurchaseService != null) { applePurchaseService.Changed -= Refresh; applePurchaseService.DetachPriceFeed(storePrices); }
            applePurchaseService = service;
            if (applePurchaseService != null) { applePurchaseService.Changed += Refresh; applePurchaseService.AttachPriceFeed(storePrices); }
        }
        if (applePurchaseService == null || !applePurchaseService.IsAuthorized) return;
        foreach (var card in cards ?? Array.Empty<ShopCurrencyProductView>())
        {
            if (card?.product == null || testPurchaseButtons.ContainsKey(card)
                || card.product.payment != ShopCurrencyPayment.Store) continue;
            string productId = card.product.StoreId(ShopMobileStore.Apple);
            if (!GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out int gems)
                || card.product.TotalAmount != gems) continue;
            var button = card.GetComponent<Button>() ?? card.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            UnityAction handler = () => applePurchaseService?.BuyOrRetry(productId);
            button.onClick.AddListener(handler);
            testPurchaseButtons.Add(card, new TestPurchaseBinding { Button = button, Handler = handler, ProductId = productId });
        }
    }
}
