using System;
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
    public Image skillIcon;
    public Image skillBorder;
    public Image selectButton;
    public Image selectedButton;
    public Button upgradeButton;
    public GameObject Button_Lock;

    HeroDetailViewData currentViewData;
    Button selectHeroButton;
    Action<string> selected;
    Action<string> upgraded;
    Color upgradeGoldTextDefaultColor;
    bool hasUpgradeGoldTextDefaultColor;

    public TMP_Text heroStat_ATK;
    public TMP_Text heroStat_SPD;
    public TMP_Text heroStat_CRI;
    public TMP_Text heroStat_CRI_DMG;
    public TMP_Text UpgradeGold_Text;

    public void Open(HeroDetailViewData viewData)
    {
        Open(viewData, null);
    }

    public void Open(HeroDetailViewData viewData, Action<string> onSelected)
    {
        Open(viewData, onSelected, null);
    }

    public void Open(HeroDetailViewData viewData, Action<string> onSelected, Action<string> onUpgraded)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        BindSelectButton(onSelected);
        BindUpgradeButton(onUpgraded);
        Refresh(viewData);
    }

    private void OnDestroy()
    {
        if (selectHeroButton != null)
        {
            selectHeroButton.onClick.RemoveListener(HandleSelect);
        }

        if (upgradeButton != null)
        {
            upgradeButton.onClick.RemoveListener(UpgradeCurrentHero);
        }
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
        ApplySelectionButtons(viewData);
    }

    private void ApplyImages(HeroDetailViewData viewData)
    {
        if (charecter != null && viewData.characterImage != null)
        {
            charecter.sprite = viewData.characterImage;
            charecter.SetNativeSize();
        }

        if (rankLabel != null)
        {
            Sprite rankSprite = GetSprite(rankLabels, (int)viewData.rank);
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

        if (skillIcon != null)
        {
            skillIcon.sprite = viewData.skillIcon;
            skillIcon.enabled = viewData.skillIcon != null;
        }

        if (skillBorder != null && viewData.hasSkillPresentation)
        {
            skillBorder.enabled = true;
            skillBorder.color = viewData.skillBorderColor;
        }
        else if (skillBorder != null)
        {
            skillBorder.enabled = false;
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

        if (heroStat_ATK != null)
        {
            heroStat_ATK.text = FormatStatPreview(
                viewData.baseAttackPower.ToString(),
                viewData.nextAttackPower.ToString(),
                viewData.canPreviewUpgradeStats && viewData.nextAttackPower != viewData.baseAttackPower);
        }

        if (heroStat_SPD != null)
        {
            string attackSpeedText = FormatPercent(viewData.attackSpeed);
            heroStat_SPD.text = FormatStatPreview(attackSpeedText, attackSpeedText, false);
        }

        if (heroStat_CRI != null)
        {
            string criticalChanceText = FormatPercent(viewData.criticalChance);
            heroStat_CRI.text = FormatStatPreview(criticalChanceText, criticalChanceText, false);
        }

        if (heroStat_CRI_DMG != null)
        {
            string criticalDamageText = FormatPercent(viewData.criticalDamage);
            heroStat_CRI_DMG.text = FormatStatPreview(criticalDamageText, criticalDamageText, false);
        }

        if (UpgradeGold_Text != null)
        {
            CacheUpgradeGoldTextDefaultColor();
            UpgradeGold_Text.text = viewData.isMaxLevel ? "MAX" : viewData.upgradeGoldCost.ToString();
            UpgradeGold_Text.color = !viewData.isMaxLevel && !viewData.hasEnoughUpgradeGold
                ? Color.red
                : upgradeGoldTextDefaultColor;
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

    private void ApplySelectionButtons(HeroDetailViewData viewData)
    {
        bool canUpgrade = viewData.isUpgradeReady && viewData.hasEnoughUpgradeGold && !viewData.isMaxLevel;

        if (selectButton != null)
        {
            selectButton.gameObject.SetActive(!viewData.isEquipped);
        }

        if (selectedButton != null)
        {
            selectedButton.gameObject.SetActive(viewData.isEquipped);
        }

        if (upgradeButton != null)
        {
            upgradeButton.interactable = canUpgrade;
        }

        if (Button_Lock != null)
        {
            Button_Lock.SetActive(!canUpgrade);
        }
    }

    private void BindSelectButton(Action<string> onSelected)
    {
        selected = onSelected;

        if (selectHeroButton == null && selectButton != null)
        {
            selectHeroButton = selectButton.GetComponent<Button>();
            if (selectHeroButton == null)
            {
                selectHeroButton = selectButton.GetComponentInParent<Button>();
            }
        }

        if (selectHeroButton == null)
        {
            return;
        }

        selectHeroButton.onClick.RemoveListener(HandleSelect);
        selectHeroButton.onClick.AddListener(HandleSelect);
    }

    private void BindUpgradeButton(Action<string> onUpgraded)
    {
        upgraded = onUpgraded;

        if (upgradeButton == null)
        {
            return;
        }

        upgradeButton.onClick.RemoveListener(UpgradeCurrentHero);
        upgradeButton.onClick.AddListener(UpgradeCurrentHero);
    }

    private void HandleSelect()
    {
        if (currentViewData == null || string.IsNullOrWhiteSpace(currentViewData.heroId))
        {
            return;
        }

        selected?.Invoke(currentViewData.heroId);
    }

    public void UpgradeCurrentHero()
    {
        if (currentViewData == null || string.IsNullOrWhiteSpace(currentViewData.heroId))
        {
            return;
        }

        upgraded?.Invoke(currentViewData.heroId);
    }

    private static Sprite GetSprite(Sprite[] sprites, int index)
    {
        if (sprites == null || index < 0 || index >= sprites.Length)
        {
            return null;
        }

        return sprites[index];
    }

    private static string FormatPercent(float value)
    {
        return $"{value:0.##}%";
    }

    private static string FormatStatPreview(string currentValue, string nextValue, bool showPreview)
    {
        return showPreview ? $"{currentValue} <color=green>>> {nextValue}</color>" : currentValue;
    }

    private void CacheUpgradeGoldTextDefaultColor()
    {
        if (hasUpgradeGoldTextDefaultColor || UpgradeGold_Text == null)
        {
            return;
        }

        upgradeGoldTextDefaultColor = UpgradeGold_Text.color;
        hasUpgradeGoldTextDefaultColor = true;
    }
}
