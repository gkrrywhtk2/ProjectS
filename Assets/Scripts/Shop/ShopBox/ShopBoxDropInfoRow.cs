using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System;

public sealed class ShopBoxDropInfoRow : MonoBehaviour
{
    [Serializable] public sealed class LocaleHeight { public string locale; public float minimumHeight; }
    [SerializeField] LocaleHeight[] localeHeights = Array.Empty<LocaleHeight>();
    LayoutElement layout;
    float authoredMinimumHeight, authoredPreferredHeight, authoredHeight;
    public ItemFrameData itemFrame;
    public TMP_Text itemName;
    public TMP_Text quantity;
    public TMP_Text probability;

    public void Bind(ShopBoxDropProbability data)
    {
        if (layout == null)
        {
            layout = GetComponent<LayoutElement>();
            if (layout != null)
            {
                authoredMinimumHeight = layout.minHeight; authoredPreferredHeight = layout.preferredHeight;
                authoredHeight = ((RectTransform)transform).rect.height;
            }
        }
        if (layout != null)
        {
            float height = authoredMinimumHeight;
            foreach (var entry in localeHeights)
                if (entry.locale == ProjectSLocalization.SelectedCode) height = Mathf.Max(height, entry.minimumHeight);
            layout.minHeight = height;
            bool expanded = height > authoredMinimumHeight;
            layout.preferredHeight = expanded ? Mathf.Max(height, authoredPreferredHeight) : authoredPreferredHeight;
            ((RectTransform)transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, expanded ? Mathf.Max(height, authoredHeight) : authoredHeight);
        }
        itemFrame.BindIconOnly(data.Item);
        itemName.text = data.Item.ItemName;
        quantity.text = data.QuantityText;
        probability.text = data.PercentageText;
    }
}
