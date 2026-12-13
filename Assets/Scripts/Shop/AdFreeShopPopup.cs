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
    Button restoreButton;
    TMP_Text restoreLabel, accountHint, noticeTitle, noticeBody, noticeAction;
    GameObject notice;
    AppleNoAdsIssue displayedIssue;
    bool requestedRecovery;
    float priceButtonWidth, priceAreaWidth;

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
        if (applePurchaseService != null)
        {
            applePurchaseService.Changed -= Refresh;
            applePurchaseService.CancelNoAdsCheckoutCheck();
        }
        applePurchaseService = null;
        if (restoreButton != null) restoreButton.onClick.RemoveListener(RestorePurchases);
        if (notice != null) notice.SetActive(false);
        displayedIssue = AppleNoAdsIssue.None;
        requestedRecovery = false;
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
        requestedRecovery = true;
        applePurchaseService?.BuyOrRetry(GooglePlayNoAdsCatalog.ProductId);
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
        BindApple(AppleSandboxPurchaseService.Existing);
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

    void BindApple(AppleSandboxPurchaseService service)
    {
        if (applePurchaseService != null) applePurchaseService.Changed -= Refresh;
        applePurchaseService = service;
        if (service != null) service.Changed += Refresh;
        EnsureRestoreButton();
        if (restoreButton != null)
        {
            restoreButton.onClick.RemoveListener(RestorePurchases);
            restoreButton.onClick.AddListener(RestorePurchases);
        }
    }

    // A short ribbon title and the longer, non-price actions have different space budgets.
    void ConfigureAppleLabels()
    {
        priceButtonWidth = ((RectTransform)purchaseButton.transform).rect.width;
        if (priceText != null) priceAreaWidth = ((RectTransform)priceText.transform.parent).rect.width;
        var title = titleText != null ? titleText.GetComponent<UiTextStyle>() : null;
        if (title != null)
        {
            foreach (string code in new[] { "de", "es-419", "fr", "pt-PT", "pt-BR", "ru" })
            {
                var layout = title.EditLocale(code);
                layout.multiline = true;
                layout.pointSize = 40;
                layout.size = new Vector2(366, 100);
            }
            title.EditLocale("vi").pointSize = 49;
            title.Apply();
        }
    }

    void RefreshApple()
    {
        var service = applePurchaseService;
        bool restoring = service != null && service.IsRestoringPurchases;
        bool owned = service != null && service.IsNoAdsOwned;
        bool processing = service != null && service.ActiveProductId == GooglePlayNoAdsCatalog.ProductId
            && service.State == AppleSandboxPurchaseState.Processing;
        var issue = service == null || restoring || service.IsCheckingNoAds || owned
            ? AppleNoAdsIssue.None : service.NoAdsIssue;
        bool showHint = issue == AppleNoAdsIssue.OtherAccount || issue == AppleNoAdsIssue.Deferred;
        if (showHint && purchaseButton != null)
        {
            if (accountHint == null)
                accountHint = CreateLabel("AccountHint", purchaseButton.transform.parent,
                    new Vector2(0, -390), new Vector2(680, 224), UiTextRole.Body, 34);
            accountHint.text = IssueText(issue);
        }
        if (accountHint != null) accountHint.gameObject.SetActive(showHint);
        if (restoreButton != null)
        {
            restoreButton.interactable = service != null && service.CanRestorePurchases;
            restoreLabel.text = restoring ? ShopLocalization.Get("adfree.restoring", "Restoring…")
                : ShopLocalization.Get("adfree.restore", "Restore Purchases");
        }

        bool showPrice = false;
        string label;
        if (owned) label = ShopLocalization.Get("adfree.owned", "Purchased");
        else if (processing || restoring) label = ShopLocalization.Get("adfree.processing", "Processing…");
        else if (service != null && service.IsCheckingNoAds) label = ShopLocalization.Get("adfree.checking", "Checking…");
        else if (service != null && service.NeedsNoAdsRecovery) label = ShopLocalization.Get("adfree.retry", "Retry");
        else if (service != null && service.IsNoAdsCheckoutAvailable
            && service.TryGetLocalizedPrice(GooglePlayNoAdsCatalog.ProductId, out string price))
        { label = price; showPrice = true; }
        else label = ShopLocalization.Get("adfree.unavailable", "Unavailable");

        if (priceText != null)
        {
            priceText.text = label;
            var role = showPrice ? UiTextRole.Numeric : UiTextRole.Action;
            if (priceText.GetComponent<UiTextStyle>()?.Role != role)
                UiTextStyle.SetRole(priceText, role)?.SetAlignment(TextAlignmentOptions.Center);
        }
        if (purchaseButton != null)
        {
            // Keep the scene price dimensions. Status labels need room for e.g. "Tentar novamente".
            if (priceText != null)
            {
                var buttonRect = (RectTransform)purchaseButton.transform;
                var area = (RectTransform)priceText.transform.parent;
                buttonRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, showPrice ? priceButtonWidth : 620);
                area.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, showPrice ? priceAreaWidth : 550);
            }
            purchaseButton.gameObject.SetActive(!showHint);
            purchaseButton.interactable = !showHint && !owned && service != null
                && service.CanInteractWithProduct(GooglePlayNoAdsCatalog.ProductId);
        }

        RefreshNotice(requestedRecovery && !showHint ? issue : AppleNoAdsIssue.None);
    }

    static TMP_Text CreateLabel(string name, Transform parent, Vector2 position, Vector2 size, UiTextRole role, float points)
    {
        var existing = parent.Find(name);
        if (existing != null) return existing.GetComponent<TMP_Text>();
        var caption = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        caption.layer = parent.gameObject.layer;
        var label = caption.GetComponent<TextMeshProUGUI>();
        var area = label.rectTransform;
        area.SetParent(parent, false);
        area.anchoredPosition = position;
        area.sizeDelta = size;
        label.raycastTarget = false;
        label.fontSize = points;
        UiTextStyle.SetRole(label, role)?.SetAlignment(TextAlignmentOptions.Center);
        return label;
    }

    void EnsureRestoreButton()
    {
        if (restoreButton != null || purchaseButton == null) return;
        ConfigureAppleLabels();
        var panel = purchaseButton.transform.parent;
        var existing = panel.Find("Button_RestorePurchases");
        if (existing == null)
        {
            var root = new GameObject("Button_RestorePurchases", typeof(RectTransform), typeof(Image), typeof(Button));
            root.layer = purchaseButton.gameObject.layer;
            var rect = (RectTransform)root.transform;
            rect.SetParent(panel, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, -84);
            rect.sizeDelta = new Vector2(626, 116);
            var background = root.GetComponent<Image>();
            background.sprite = purchaseButton.image.sprite;
            background.type = Image.Type.Sliced;
            restoreButton = root.GetComponent<Button>();
            restoreButton.targetGraphic = background;

            restoreLabel = CreateLabel("Text", rect, new Vector2(0, 4), new Vector2(582, 100), UiTextRole.Action, 40);
        }
        else
        {
            restoreButton = existing.GetComponent<Button>();
            restoreLabel = existing.GetComponentInChildren<TMP_Text>(true);
        }
    }

    void RestorePurchases()
    {
        requestedRecovery = true;
        applePurchaseService?.RestorePurchases();
    }

    void RefreshNotice(AppleNoAdsIssue issue)
    {
        if (issue == AppleNoAdsIssue.None)
        {
            displayedIssue = issue;
            if (notice != null) notice.SetActive(false);
            return;
        }
        if (notice == null)
        {
            notice = ServerNoticePopup.Create(transform, "AdFreeNotice", () => notice.SetActive(false),
                out noticeTitle, out noticeBody, out noticeAction);
            noticeTitle.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 846);
        }
        if (displayedIssue != issue)
        {
            displayedIssue = issue;
            notice.SetActive(true);
        }
        noticeTitle.text = ShopLocalization.Get("adfree.title", "Remove Ads");
        noticeAction.text = ShopLocalization.Get("shop.check", "OK");
        noticeBody.text = IssueText(issue);
    }

    static string IssueText(AppleNoAdsIssue issue) => issue switch
    {
        AppleNoAdsIssue.OtherAccount => ShopLocalization.Get("adfree.other_account",
            "This purchase belongs to another game account. Sign in to that account to restore it."),
        AppleNoAdsIssue.Deferred => ShopLocalization.Get("adfree.deferred",
            "This purchase is awaiting approval. Check again after approval."),
        AppleNoAdsIssue.NothingToRestore => ShopLocalization.Get("adfree.empty",
            "No ad removal purchase was found to restore."),
        _ => ShopLocalization.Get("adfree.verification_failed",
            "We couldn't verify your purchase. Please try again.")
    };
}
