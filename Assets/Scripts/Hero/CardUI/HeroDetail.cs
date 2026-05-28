using System;
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine;
using UnityEngine.UI;

public class HeroDetail : MonoBehaviour
{
    public Image charecter;
    public Image rankLabel;
    public TMP_Text rankLabel_Text;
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
    public Button purchaseButton;
    public Image purchaseButton_Lock;
    public TMP_Text priceText_purchaseButton;
    public GameObject Button_Lock;
    public GameObject finalCheckUI;

    HeroDetailViewData currentViewData;
    Button selectHeroButton;
    Action<string> selected;
    Action<string> upgraded;
    Action<string> purchased;
    Color upgradeGoldTextDefaultColor;
    Color purchasePriceTextDefaultColor;
    bool hasUpgradeGoldTextDefaultColor;
    bool hasPurchasePriceTextDefaultColor;

    public TMP_Text heroStat_ATK;
    public TMP_Text heroStat_SPD;
    public TMP_Text heroStat_CRI;
    public TMP_Text heroStat_CRI_DMG;
    public TMP_Text UpgradeGold_Text;



    //SkillInfo
    public GameObject SkillInfoUI;
    public TMP_Text skillInfo_NameText;
    public TMP_Text skilInfo_DescText;
    public Image skillInfo_skillIcon;
    public Image skillInfo_skillBorder;
    

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        UpdateLocalizedSkillInfoTexts();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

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
        Open(viewData, onSelected, onUpgraded, null);
    }

    public void Open(
        HeroDetailViewData viewData,
        Action<string> onSelected,
        Action<string> onUpgraded,
        Action<string> onPurchased)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        BindSelectButton(onSelected);
        BindUpgradeButton(onUpgraded);
        BindPurchaseButton(onPurchased);
        ClosePurchaseFinalCheck();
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

        if (purchaseButton != null)
        {
            purchaseButton.onClick.RemoveListener(OpenPurchaseFinalCheck);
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
        HideSkillInfo();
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

        if (rankLabel_Text != null)
        {
            rankLabel_Text.text = viewData.rank.ToString();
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

        if (priceText_purchaseButton != null)
        {
            CachePurchasePriceTextDefaultColor();
            priceText_purchaseButton.text = Mathf.Max(0, viewData.purchasePrice).ToString();
            priceText_purchaseButton.color = !viewData.hasEnoughPurchaseGem
                ? Color.red
                : purchasePriceTextDefaultColor;
        }

    }

    public void InitSkillInfo()
    {
        InitSkillInfo(currentViewData);
    }

    private void InitSkillInfo(HeroDetailViewData viewData)
    {
        bool hasSkillInfo = viewData != null && viewData.hasSkillPresentation;

        if (SkillInfoUI != null)
        {
            SkillInfoUI.SetActive(true);
        }

        if (!hasSkillInfo)
        {
            if (skillInfo_NameText != null)
            {
                skillInfo_NameText.text = string.Empty;
            }

            if (skilInfo_DescText != null)
            {
                skilInfo_DescText.text = string.Empty;
            }

            if (skillInfo_skillIcon != null)
            {
                skillInfo_skillIcon.sprite = null;
                skillInfo_skillIcon.enabled = false;
            }

            if (skillInfo_skillBorder != null)
            {
                skillInfo_skillBorder.enabled = false;
            }

            return;
        }

        UpdateLocalizedSkillInfoTexts();

        if (skillInfo_skillIcon != null)
        {
            skillInfo_skillIcon.sprite = viewData.skillIcon;
            skillInfo_skillIcon.enabled = viewData.skillIcon != null;
        }

        if (skillInfo_skillBorder != null)
        {
            skillInfo_skillBorder.enabled = true;
            skillInfo_skillBorder.color = viewData.skillBorderColor;
        }
    }

    public void HideSkillInfo()
    {
        if (SkillInfoUI != null)
        {
            SkillInfoUI.SetActive(false);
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
        bool isOwned = viewData.isOwned;

        if (selectButton != null)
        {
            selectButton.gameObject.SetActive(isOwned && !viewData.isEquipped);
        }

        if (selectedButton != null)
        {
            selectedButton.gameObject.SetActive(isOwned && viewData.isEquipped);
        }

        if (upgradeButton != null)
        {
            upgradeButton.gameObject.SetActive(isOwned);
            upgradeButton.interactable = canUpgrade;
        }

        if (purchaseButton != null)
        {
            purchaseButton.gameObject.SetActive(!isOwned);
            purchaseButton.interactable = viewData.hasEnoughPurchaseGem;
        }

        if (purchaseButton_Lock != null)
        {
            purchaseButton_Lock.gameObject.SetActive(!isOwned && !viewData.hasEnoughPurchaseGem);
        }

        if (Button_Lock != null)
        {
            Button_Lock.SetActive(isOwned && !canUpgrade);
        }

        if (finalCheckUI != null && isOwned)
        {
            finalCheckUI.SetActive(false);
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

    private void BindPurchaseButton(Action<string> onPurchased)
    {
        purchased = onPurchased;

        if (purchaseButton == null)
        {
            return;
        }

        purchaseButton.onClick.RemoveListener(OpenPurchaseFinalCheck);
        purchaseButton.onClick.AddListener(OpenPurchaseFinalCheck);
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

    public void OpenPurchaseFinalCheck()
    {
        if (currentViewData == null || currentViewData.isOwned || !currentViewData.hasEnoughPurchaseGem)
        {
            return;
        }

        if (finalCheckUI != null)
        {
            finalCheckUI.SetActive(true);
        }
    }

    public void ConfirmPurchaseCurrentHero()
    {
        if (currentViewData == null || string.IsNullOrWhiteSpace(currentViewData.heroId))
        {
            return;
        }

        if (finalCheckUI != null)
        {
            finalCheckUI.SetActive(false);
        }

        purchased?.Invoke(currentViewData.heroId);
    }

    public void ClosePurchaseFinalCheck()
    {
        if (finalCheckUI != null)
        {
            finalCheckUI.SetActive(false);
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

    private static string FormatPercent(float value)
    {
        return $"{value:0.##}%";
    }

    private void OnLocaleChanged(Locale locale)
    {
        UpdateLocalizedSkillInfoTexts();
    }

    private void UpdateLocalizedSkillInfoTexts()
    {
        if (currentViewData == null || !currentViewData.hasSkillPresentation)
        {
            return;
        }

        if (skillInfo_NameText != null)
        {
            skillInfo_NameText.text = GetLocalizedString(currentViewData.skillDisplayName);
        }

        if (skilInfo_DescText != null)
        {
            skilInfo_DescText.text = GetLocalizedString(currentViewData.skillDescription);
        }
    }

    private static string GetLocalizedString(TraitLocalizationEntry entry)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return entry.Key;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(
            entry.TableKey,
            entry.Key);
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

    private void CachePurchasePriceTextDefaultColor()
    {
        if (hasPurchasePriceTextDefaultColor || priceText_purchaseButton == null)
        {
            return;
        }

        purchasePriceTextDefaultColor = priceText_purchaseButton.color;
        hasPurchasePriceTextDefaultColor = true;
    }
}
