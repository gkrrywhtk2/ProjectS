using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Scene-owned purchase panel for the permanent Google Play ad-removal item.</summary>
public sealed class AdFreeShopPopup : MonoBehaviour
{
    [SerializeField] Button purchaseButton;
    [SerializeField] Button closeButton;
    [SerializeField] TMP_Text titleText;
    [SerializeField] TMP_Text descriptionText;
    [SerializeField] TMP_Text priceText;

    GooglePlayTestPurchaseService purchaseService;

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
    }

    void Update()
    {
        if (purchaseService != GooglePlayTestPurchaseService.Existing) BindPurchaseService();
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
    }

    void BindPurchaseService()
    {
        if (purchaseService != null) purchaseService.Changed -= Refresh;
        purchaseService = GooglePlayTestPurchaseService.Existing;
        if (purchaseService != null) purchaseService.Changed += Refresh;
        Refresh();
    }

    void OnLocaleChanged(Locale _) => Refresh();

    void Refresh()
    {
        if (titleText != null) titleText.text = ShopLocalization.Get("adfree.title", "Remove Ads");
        if (descriptionText != null)
            descriptionText.text = ShopLocalization.Get("adfree.description", "Permanently skip every rewarded ad and still receive the same reward.");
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
    }
}
