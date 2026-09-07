using System;
using UnityEngine;

public enum DailyDealColorType
{
    Purple,
    Blue,
    Green,
    Yellow
}

[CreateAssetMenu(
    fileName = "DailyDealsColorPalette",
    menuName = "ProjectS/Shop/Daily Deals Color Palette")]
public sealed class DailyDealsColorPalette : ScriptableObject
{
    [Serializable]
    public struct ColorSet
    {
        [SerializeField] private DailyDealColorType colorType;
        [SerializeField] private Color bgColor;
        [SerializeField] private Color innerBgColor;

        public DailyDealColorType ColorType => colorType;
        public Color BgColor => bgColor;
        public Color InnerBgColor => innerBgColor;
    }

    [SerializeField] private ColorSet[] colorSets = Array.Empty<ColorSet>();

    public bool TryGetColorsForPayment(
        DailyDealPaymentType paymentType,
        out Color bgColor,
        out Color innerBgColor)
    {
        switch (paymentType)
        {
            case DailyDealPaymentType.Free:
                return TryGetColors(DailyDealColorType.Green, out bgColor, out innerBgColor);
            case DailyDealPaymentType.Gold:
                return TryGetColors(DailyDealColorType.Yellow, out bgColor, out innerBgColor);
            case DailyDealPaymentType.Gem:
                return TryGetColors(DailyDealColorType.Purple, out bgColor, out innerBgColor);
            default:
                bgColor = default;
                innerBgColor = default;
                return false;
        }
    }

    public bool TryGetColors(
        DailyDealColorType colorType,
        out Color bgColor,
        out Color innerBgColor)
    {
        if (colorSets != null)
        {
            foreach (ColorSet colorSet in colorSets)
            {
                if (colorSet.ColorType != colorType)
                {
                    continue;
                }

                bgColor = colorSet.BgColor;
                innerBgColor = colorSet.InnerBgColor;
                return true;
            }
        }

        bgColor = default;
        innerBgColor = default;
        return false;
    }
}
