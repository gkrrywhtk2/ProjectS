using TMPro;
using UnityEngine;

public sealed class ShopBoxDropInfoRow : MonoBehaviour
{
    public ItemFrameData itemFrame;
    public TMP_Text itemName;
    public TMP_Text quantity;
    public TMP_Text probability;

    public void Bind(ShopBoxDropProbability data)
    {
        itemFrame.BindIconOnly(data.Item);
        itemName.text = data.Item.ItemName;
        quantity.text = data.QuantityText;
        probability.text = data.PercentageText;
    }
}
