using System;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

[ExecuteAlways]
public sealed class ShopCurrencyCatalogView : MonoBehaviour
{
    public ShopCurrencyCatalog catalog;
    public ShopStorePriceFeed storePrices;
    public ShopCurrencyProductView[] cards = Array.Empty<ShopCurrencyProductView>();
    float nextRefresh;
    ShopStorePriceFeed subscribedPrices;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        Refresh();
    }
    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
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
            if (card != null) card.Refresh(storePrices, store, preview, catalog != null ? catalog.previewCountryCode : string.Empty);
    }
}
