using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.Localization.Settings;

public class Dailydeals : MonoBehaviour, IPointerClickHandler
{
    public Image bg;
    public Image innerBg;
    public Image itemIcon;
    [SerializeField] private Mask skillIconMask;
    [SerializeField] private Vector2 authoredItemIconSize = new(256f, 256f);
    public TMP_Text itemName;
    public TMP_Text itemCount;
    public TMP_Text itemPrice;
    public Image priceIcon;
    public GameObject soldoutDimmed;

    private DailyDealItemDefinition definition;
    private ShopManager shopManager;
    private Sprite resolvedPriceIcon;
    private bool isPurchased;
    private TMP_FontAsset numericPriceFont;
    private Material numericPriceMaterial;

    public DailyDealItemDefinition Definition => definition;
    public bool IsPurchased => isPurchased;

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        RefreshItemName();
        RefreshPurchaseState();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void Bind(
        DailyDealItemDefinition item,
        ShopManager owner,
        bool purchased,
        DailyDealsColorPalette colorPalette,
        Sprite priceIconSprite)
    {
        definition = item;
        shopManager = owner;
        isPurchased = purchased;
        resolvedPriceIcon = priceIconSprite;

        if (definition == null)
        {
            gameObject.SetActive(false);
            return;
        }

        if (itemIcon != null)
        {
            itemIcon.sprite = definition.DisplayIcon;
            bool isHeroFragment = definition.RewardItem != null
                && definition.RewardItem.ItemType == RewardItemType.HeroExp;
            if (isHeroFragment && itemIcon.sprite != null)
                itemIcon.SetNativeSize();
            else
                itemIcon.rectTransform.sizeDelta = authoredItemIconSize;
            // Scale the mask with its icon so every skill piece keeps the same corner radius.
            Transform iconRoot = skillIconMask != null ? skillIconMask.transform : itemIcon.transform;
            Vector3 currentScale = iconRoot.localScale;
            Vector2 definitionScale = definition.ItemIconScale;
            iconRoot.localScale = new Vector3(definitionScale.x, definitionScale.y, currentScale.z);
            if (skillIconMask != null)
            {
                bool isSkillPiece = definition.RewardItem != null
                    && definition.RewardItem.ItemType == RewardItemType.SkillPiece;
                skillIconMask.enabled = isSkillPiece;
                skillIconMask.graphic.enabled = isSkillPiece;
            }
            itemIcon.gameObject.SetActive(definition.DisplayIcon != null);
        }

        ApplyPaymentColors(colorPalette);

        RefreshItemName();

        if (itemCount != null)
        {
            itemCount.text = $"x{definition.RewardCount}";
        }

        if (priceIcon != null)
        {
            priceIcon.sprite = resolvedPriceIcon;
            priceIcon.gameObject.SetActive(!definition.IsFree && resolvedPriceIcon != null);
        }

        RefreshPurchaseState();
        RewardRedDot.Bind(transform, () => shopManager != null && !isPurchased
            && shopManager.CanClaimFreeOffer(definition), 40);
    }

    private void ApplyPaymentColors(DailyDealsColorPalette colorPalette)
    {
        if (definition == null
            || colorPalette == null
            || !colorPalette.TryGetColorsForPayment(definition.PaymentType, out Color bgColor, out Color innerBgColor))
        {
            return;
        }

        if (bg != null)
        {
            bg.color = bgColor;
        }

        if (innerBg != null)
        {
            innerBg.color = innerBgColor;
        }
    }

    private void HandleLocaleChanged(UnityEngine.Localization.Locale _)
    {
        RefreshItemName();
        RefreshPurchaseState();
    }

    private void RefreshItemName()
    {
        if (itemName != null)
        {
            itemName.text = definition != null ? definition.DisplayName : string.Empty;
            itemName.GetComponent<UiTextStyle>()?.SetAutoSizeInFixedRect();
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
        {
            return;
        }

        if (isPurchased || definition == null || shopManager == null)
        {
            return;
        }

        shopManager.OpenDailyDealConfirmation(definition);
    }

    public void SetPurchased(bool purchased)
    {
        isPurchased = purchased;
        RefreshPurchaseState();
    }

    private void RefreshPurchaseState()
    {
        if (soldoutDimmed != null)
        {
            soldoutDimmed.SetActive(isPurchased);
        }

        if (itemPrice != null)
        {
            if (numericPriceFont == null)
            {
                var authoredStyle = itemPrice.GetComponent<UiTextStyle>();
                numericPriceFont = authoredStyle != null ? authoredStyle.AuthoredFont : itemPrice.font;
                numericPriceMaterial = authoredStyle != null ? authoredStyle.AuthoredMaterial : itemPrice.fontSharedMaterial;
            }
            itemPrice.text = isPurchased
                ? ShopLocalization.Get("shop.daily.purchased", "Purchased")
                : definition != null ? definition.GetPriceLabel() : string.Empty;
            bool numeric = !isPurchased && (definition == null || !definition.IsFree);
            if (numeric)
            {
                itemPrice.font = numericPriceFont;
                itemPrice.fontSharedMaterial = numericPriceMaterial;
            }
            UiTextStyle.SetRole(itemPrice, numeric ? UiTextRole.Numeric : UiTextRole.Action);
        }

        if (priceIcon != null)
        {
            priceIcon.gameObject.SetActive(!isPurchased && definition != null && !definition.IsFree && resolvedPriceIcon != null);
        }
    }
}
