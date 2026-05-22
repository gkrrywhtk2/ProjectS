using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HeroDetail : MonoBehaviour
{
    public Image charecter;
    public Image rankLabel;
    public Sprite[] rankLabels;//0 noraml 1 rare 2 epic 3legend 4 mythic
    public TMP_Text name_Text;
    public TMP_Text lv_text;//only int
    public Image badge;//HeroCard와 동일하게
    public Sprite[] badgeicons;
    public Slider sldier;
    public TMP_Text slider_Text;
    public Image fill;
    public Image fill_shadow;//HeroCard와 색상 동일하게
    public Color maxColor_Yellow;
    public Color maxColor_Yellow_Shadow;
    public Color normalColor_Blue;
    public Color normalColor_Blue_Shadow;
    public Color maxColor_Green;
    public Color maxColor_Green_Shadow;

    HeroDetailViewData currentViewData;

    public void Open(HeroDetailViewData viewData)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        Refresh(viewData);
    }

    public void Refresh()
    {
        Refresh(currentViewData);
    }

    public void Refresh(HeroDetailViewData viewData)
    {
        if (viewData == null)
        {
            return;
        }

        currentViewData = viewData;
        ApplyImages(viewData);
        ApplyText(viewData);
        ApplyProgress(viewData);
        ApplyProgressColors(viewData);
    }

    private void ApplyImages(HeroDetailViewData viewData)
    {
        if (charecter != null && viewData.characterImage != null)
        {
            charecter.sprite = viewData.characterImage;
        }

        if (rankLabel != null)
        {
            Sprite rankSprite = GetSprite(rankLabels, viewData.rankIndex);
            if (rankSprite != null)
            {
                rankLabel.sprite = rankSprite;
            }
        }

        if (badge != null)
        {
            Sprite badgeSprite = GetSprite(badgeicons, viewData.badgeIconIndex);
            if (badgeSprite != null)
            {
                badge.sprite = badgeSprite;
            }
        }
    }

    private void ApplyText(HeroDetailViewData viewData)
    {
        if (name_Text != null)
        {
            name_Text.text = viewData.displayName;
        }

        if (lv_text != null)
        {
            lv_text.text = $"{viewData.level}";
        }

        if (slider_Text != null)
        {
            slider_Text.text = viewData.progressText;
        }
    }

    private void ApplyProgress(HeroDetailViewData viewData)
    {
        if (sldier == null)
        {
            return;
        }

        sldier.minValue = 0f;
        sldier.maxValue = 1f;
        sldier.value = Mathf.Clamp01(viewData.progress);
    }

    private void ApplyProgressColors(HeroDetailViewData viewData)
    {
        Color fillColor = normalColor_Blue;
        Color shadowColor = normalColor_Blue_Shadow;

        if (viewData.isMaxLevel)
        {
            fillColor = maxColor_Yellow;
            shadowColor = maxColor_Yellow_Shadow;
        }
        else if (viewData.isUpgradeReady)
        {
            fillColor = maxColor_Green;
            shadowColor = maxColor_Green_Shadow;
        }

        if (fill != null)
        {
            fill.color = fillColor;
        }

        if (fill_shadow != null)
        {
            fill_shadow.color = shadowColor;
        }
    }

    private static Sprite GetSprite(Sprite[] sprites, int index)
    {
        if (sprites == null || index < 0 || index >= sprites.Length)
        {
            return null;
        }

        return sprites[index];
    }
}
