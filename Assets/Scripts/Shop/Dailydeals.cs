using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class Dailydeals : MonoBehaviour, IPointerClickHandler
{
    public Image bg;
    public Image innerBg;
    public Image itemIcon;
    public TMP_Text itemName;
    public TMP_Text itemCount;
    public TMP_Text itemPrice;
    public Image priceIcon;
    public GameObject soldoutDimmed;

    private DailyDealItemDefinition definition;
    private ShopManager shopManager;
    private Sprite resolvedPriceIcon;
    private bool isPurchased;

    public DailyDealItemDefinition Definition => definition;
    public bool IsPurchased => isPurchased;

    public void Bind(
        DailyDealItemDefinition item,
        ShopManager owner,
        bool purchased,
        HeroRankColorPalette rankColorPalette,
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
            Vector3 currentScale = itemIcon.transform.localScale;
            Vector2 definitionScale = definition.ItemIconScale;
            itemIcon.transform.localScale = new Vector3(definitionScale.x, definitionScale.y, currentScale.z);
            itemIcon.gameObject.SetActive(definition.DisplayIcon != null);
        }

        ApplyRankColors(rankColorPalette);

        if (itemName != null)
        {
            itemName.text = definition.DisplayName;
        }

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
    }

    private void ApplyRankColors(HeroRankColorPalette rankColorPalette)
    {
        if (definition == null
            || rankColorPalette == null
            || !rankColorPalette.TryGetColors(definition.VisualRank, out Color bgColor, out Color innerBgColor))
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
            itemPrice.text = isPurchased
                ? "SOLD OUT"
                : definition != null ? definition.GetPriceLabel() : string.Empty;
        }

        if (priceIcon != null)
        {
            priceIcon.gameObject.SetActive(!isPurchased && definition != null && !definition.IsFree && resolvedPriceIcon != null);
        }
    }
}
