using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Scene-owned purchase panel for the permanent ad-removal item.</summary>
public sealed class AdFreeShopPopup : MonoBehaviour
{
    [SerializeField] Button purchaseButton;
    [SerializeField] Button closeButton;
    [SerializeField] TMP_Text titleText;
    [SerializeField] TMP_Text descriptionText;
    [SerializeField] TMP_Text priceText;

    GooglePlayTestPurchaseService purchaseService;
    AppleSandboxPurchaseService applePurchaseService;

    void Awake()
    {
        ResolveReferences();
        UiTextStyle.SetRole(titleText, UiTextRole.Title)?.SetAlignment(TextAlignmentOptions.Center);
        UiTextStyle.SetRole(descriptionText, UiTextRole.Body)?.SetAlignment(TextAlignmentOptions.Center);
        UiTextStyle.SetRole(priceText, UiTextRole.Numeric)?.SetAlignment(TextAlignmentOptions.Center);
    }

    void OnEnable()
    {
        ResolveReferences();
        if (purchaseButton != null) purchaseButton.onClick.AddListener(BuyOrRecover);
        if (closeButton != null) closeButton.onClick.AddListener(Close);
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        BindPurchaseService();
        Refresh();
    }

    void OnDisable()
    {
        if (purchaseButton != null) purchaseButton.onClick.RemoveListener(BuyOrRecover);
        if (closeButton != null) closeButton.onClick.RemoveListener(Close);
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (purchaseService != null) purchaseService.Changed -= Refresh;
        purchaseService = null;
        if (applePurchaseService != null) applePurchaseService.Changed -= Refresh;
        applePurchaseService = null;
    }

    void Update()
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (applePurchaseService != AppleSandboxPurchaseService.Existing) BindPurchaseService();
#else
        if (purchaseService != GooglePlayTestPurchaseService.Existing) BindPurchaseService();
#endif
    }

    void ResolveReferences()
    {
        if (purchaseButton == null)
        {
            Transform button = transform.Find("Popup_Ticket/Button_Price");
            if (button != null) purchaseButton = button.GetComponent<Button>();
        }
        if (closeButton == null)
        {
            Transform button = transform.Find("Button_Close03");
            if (button != null) closeButton = button.GetComponent<Button>();
        }
        if (titleText == null) titleText = transform.Find("Popup_Ticket/Title_Ribbon/Text_Title")?.GetComponent<TMP_Text>();
        if (descriptionText == null) descriptionText = transform.Find("Popup_Ticket/Text_Info")?.GetComponent<TMP_Text>();
        if (priceText == null) priceText = transform.Find("Popup_Ticket/Button_Price/Area/Text (TMP)")?.GetComponent<TMP_Text>();
    }

    public void Open()
    {
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        if (gameObject.activeSelf) gameObject.SetActive(false);
    }

    void BuyOrRecover()
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (applePurchaseService == null) return;
        if (!applePurchaseService.IsNoAdsEntitlementResolved || applePurchaseService.IsNoAdsOwned
            || !applePurchaseService.IsNoAdsCheckoutAvailable
            || (applePurchaseService.State == AppleSandboxPurchaseState.Retry
                && applePurchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId))
            applePurchaseService.RetryNoAdsRecovery();
        else applePurchaseService.BuyOrRetry(GooglePlayNoAdsCatalog.ProductId);
#else
        if (purchaseService == null) return;
        if (!purchaseService.IsNoAdsEntitlementResolved || purchaseService.IsNoAdsOwned
            || !purchaseService.IsNoAdsCheckoutAvailable
            || (purchaseService.State == GooglePlayTestPurchaseState.Retry
                && purchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId))
        {
            purchaseService.RetryNoAdsRecovery();
            return;
        }
        purchaseService.BuyOrRetry(GooglePlayNoAdsCatalog.ProductId);
#endif
    }

    void BindPurchaseService()
    {
#if UNITY_IOS && !UNITY_EDITOR
        if (applePurchaseService != null) applePurchaseService.Changed -= Refresh;
        applePurchaseService = AppleSandboxPurchaseService.Existing;
        if (applePurchaseService != null) applePurchaseService.Changed += Refresh;
#else
        if (purchaseService != null) purchaseService.Changed -= Refresh;
        purchaseService = GooglePlayTestPurchaseService.Existing;
        if (purchaseService != null) purchaseService.Changed += Refresh;
#endif
        Refresh();
    }

    void OnLocaleChanged(Locale _) => Refresh();

    void Refresh()
    {
        if (titleText != null) titleText.text = ShopLocalization.Get("adfree.title", "Remove Ads");
        if (descriptionText != null)
            descriptionText.text = ShopLocalization.Get("adfree.description", "Permanently skip every rewarded ad and still receive the same reward.");
#if UNITY_IOS && !UNITY_EDITOR
        RefreshApple();
        return;
#else
        if (purchaseService == null)
        {
            if (priceText != null) priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
            if (purchaseButton != null) purchaseButton.interactable = false;
            return;
        }

        bool owned = purchaseService.IsNoAdsOwned;
        bool resolved = purchaseService.IsNoAdsEntitlementResolved;
        bool retrying = purchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId
            && purchaseService.State == GooglePlayTestPurchaseState.Retry;
        bool processing = purchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId
            && purchaseService.State == GooglePlayTestPurchaseState.Processing;
        if (priceText != null)
        {
            if (owned) priceText.text = ShopLocalization.Get("adfree.owned", "Purchased");
            else if (!resolved) priceText.text = ShopLocalization.Get("adfree.checking", "Checking…");
            else if (processing) priceText.text = ShopLocalization.Get("adfree.processing", "Processing…");
            else if (retrying) priceText.text = ShopLocalization.Get("adfree.retry", "Retry");
            else if (!purchaseService.IsNoAdsCheckoutAvailable)
                priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
            else if (purchaseService.TryGetLocalizedPrice(GooglePlayNoAdsCatalog.ProductId, out string localizedPrice))
                priceText.text = localizedPrice;
            else priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
        }

        if (purchaseButton != null)
            purchaseButton.interactable = !owned && purchaseService.CanInteractWithProduct(GooglePlayNoAdsCatalog.ProductId);
#endif
    }

    void RefreshApple()
    {
        if (applePurchaseService == null)
        {
            if (priceText != null) priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
            if (purchaseButton != null) purchaseButton.interactable = false;
            return;
        }
        bool owned = applePurchaseService.IsNoAdsOwned;
        bool resolved = applePurchaseService.IsNoAdsEntitlementResolved;
        bool retrying = applePurchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId
            && applePurchaseService.State == AppleSandboxPurchaseState.Retry;
        bool processing = applePurchaseService.ActiveProductId == GooglePlayNoAdsCatalog.ProductId
            && applePurchaseService.State == AppleSandboxPurchaseState.Processing;
        if (priceText != null)
        {
            if (owned) priceText.text = ShopLocalization.Get("adfree.owned", "Purchased");
            else if (!resolved) priceText.text = ShopLocalization.Get("adfree.checking", "Checking…");
            else if (processing) priceText.text = ShopLocalization.Get("adfree.processing", "Processing…");
            else if (retrying) priceText.text = ShopLocalization.Get("adfree.retry", "Retry");
            else if (!applePurchaseService.IsNoAdsCheckoutAvailable)
                priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
            else if (applePurchaseService.TryGetLocalizedPrice(GooglePlayNoAdsCatalog.ProductId, out string price)) priceText.text = price;
            else priceText.text = ShopLocalization.Get("adfree.unavailable", "Unavailable");
        }
        if (purchaseButton != null)
            purchaseButton.interactable = !owned && applePurchaseService.CanInteractWithProduct(GooglePlayNoAdsCatalog.ProductId);
    }
}
