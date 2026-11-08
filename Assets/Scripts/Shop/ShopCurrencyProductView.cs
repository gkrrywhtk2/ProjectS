using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Components;
using UnityEngine.UI;

/// <summary>Binds the existing artwork to SO merchandising and store-owned price text.</summary>
public sealed class ShopCurrencyProductView : MonoBehaviour
{
    public ShopCurrencyProduct product;
    public TMP_Text nameText;
    public TMP_Text amountText;
    public TMP_Text priceText;
    public Image itemIcon;
    public Image gemPriceIcon;
    public LocalizeStringEvent nameLocalizer;

    public static string ResolvePrice(ShopCurrencyProduct product, ShopStorePriceFeed feed,
        ShopMobileStore store, bool preview, string previewCountry)
    {
        if (product == null || !product.isEnabled) return ShopLocalization.Get("shop.currency.unavailable", "Unavailable");
        if (product.payment == ShopCurrencyPayment.Free) return ShopLocalization.Get("shop.daily.free", "Free");
        if (product.payment == ShopCurrencyPayment.Gem) return product.gemCost.ToString("N0", ProjectSLocalization.CultureFor());
        if (feed != null && feed.TryGet(product.StoreId(store), out var actual)) return actual.LocalizedPrice;
        if (preview && product.PlannedPrice(previewCountry) is ShopPlannedRegionalPrice planned) return planned.PreviewText;
        return ShopLocalization.Get("shop.currency.unavailable", "Unavailable");
    }

    public void Refresh(ShopStorePriceFeed feed, ShopMobileStore store, bool preview, string previewCountry)
    {
        if (product == null) return;
        if (nameLocalizer != null && nameLocalizer.StringReference.TableEntryReference.Key != product.nameLocalizationKey)
        {
            nameLocalizer.StringReference.TableReference = ShopLocalization.TableName;
            nameLocalizer.StringReference.TableEntryReference = product.nameLocalizationKey;
        }
        if (nameText != null) nameText.text = product.DisplayName;
        if (amountText != null) amountText.text = product.TotalAmount.ToString("N0", ProjectSLocalization.CultureFor());
        if (itemIcon != null && product.icon != null) itemIcon.sprite = product.icon;
        if (gemPriceIcon != null) gemPriceIcon.gameObject.SetActive(product.payment == ShopCurrencyPayment.Gem);
        if (priceText != null)
        {
            priceText.text = ResolvePrice(product, feed, store, preview, previewCountry);
            // This font has KRW/JPY/USD glyphs as well as localized availability labels.
            var style = priceText.GetComponent<UiTextStyle>();
            if (style == null || style.Role != UiTextRole.Action)
                UiTextStyle.SetRole(priceText, UiTextRole.Action);
        }
    }
}
