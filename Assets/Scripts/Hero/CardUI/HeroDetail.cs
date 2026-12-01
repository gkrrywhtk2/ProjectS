using System;
using TMPro;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine;
using UnityEngine.UI;
using Spine.Unity;

public class HeroDetail : MonoBehaviour
{
    const string StageTable = "Stage";

    public SkeletonAnimation[] skeletonAnimations;
    //public Image charecter;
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
    [Tooltip("Optional level-up confirmation popup (same component the skill screen uses). Empty = upgrade immediately, as before.")]
    public LevelUpCheckUI upgradeCheckUI;

    HeroDetailViewData currentViewData;
    Button selectHeroButton;
    Action<string> selected;
    Action<string> upgraded;
    Action<string> purchased;
    Color upgradeGoldTextDefaultColor;
    Color purchasePriceTextDefaultColor;
    bool hasUpgradeGoldTextDefaultColor;
    bool hasPurchasePriceTextDefaultColor;
    RuneManager runeManager;
    CurrencyManager currencyManager;

    public TMP_Text heroStat_ATK;
    public TMP_Text heroStat_SPD;
    public TMP_Text heroStat_CRI;
    public TMP_Text heroStat_CRI_DMG;
    [SerializeField] private ScrollRect statsScrollRect;
    public TMP_Text UpgradeGold_Text;



    //SkillInfo
    public GameObject SkillInfoUI;
    public TMP_Text skillInfo_NameText;
    public TMP_Text skilInfo_DescText;
    public Image skillInfo_skillIcon;
    public Image skillInfo_skillBorder;

    //Rune
    public RuneSlot_HeroDetail[] slots;
    public RuneInfo_HeroDetail runeInfo_HeroDetail;

    

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        UpdateLocalizedHeroNameText();
        UpdateLocalizedRankLabelText();
        UpdateLocalizedSkillInfoTexts();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        HideUpgradeCheck();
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
        HideUpgradeCheck();
        HideRuneInfo();
        ResetStatsScroll();
        Refresh(viewData);
    }

    private void ResetStatsScroll()
    {
        if (statsScrollRect == null || statsScrollRect.content == null)
        {
            return;
        }

        statsScrollRect.StopMovement();
        statsScrollRect.content.anchoredPosition = Vector2.zero;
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
        RefreshSelectedHeroAnimation(viewData.heroIndex);
        RefreshRuneSlots(viewData);
        HideSkillInfo();
    }

    private void RefreshSelectedHeroAnimation(int heroIndex)
    {
        if (skeletonAnimations == null)
        {
            return;
        }

        for (int i = 0; i < skeletonAnimations.Length; i++)
        {
            SkeletonAnimation skeletonAnimation = skeletonAnimations[i];
            if (skeletonAnimation == null)
            {
                continue;
            }

            skeletonAnimation.gameObject.SetActive(i == heroIndex);
        }
    }

    private void ApplyImages(HeroDetailViewData viewData)
    {
        // if (charecter != null && viewData.characterImage != null)
        // {
        //     charecter.sprite = viewData.characterImage;
        //     charecter.SetNativeSize();
        // }

        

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
            rankLabel_Text.text = GetLocalizedRankLabel(viewData.rank);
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
            name_Text.text = GetLocalizedString(viewData.displayNameLocalization, viewData.displayName);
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
            float runeBonus = GetRuneAdjustedStat(viewData.heroId, viewData.baseAttackPower, RuneEffectType.AttackFlat, RuneEffectType.AttackPercent)
                - viewData.baseAttackPower;
            heroStat_ATK.text = FormatRuneStat(viewData.baseAttackPower.ToString(), runeBonus, false);
        }

        if (heroStat_SPD != null)
        {
            float runeBonus = GetRuneAdjustedAttackSpeed(viewData.heroId, viewData.attackSpeed)
                - viewData.attackSpeed;
            heroStat_SPD.text = FormatRuneStat(FormatPercent(viewData.attackSpeed), runeBonus, true);
        }

        if (heroStat_CRI != null)
        {
            float runeBonus = Mathf.Clamp(
                    GetRuneAdjustedStat(viewData.heroId, viewData.criticalChance, RuneEffectType.CriticalChanceFlat, RuneEffectType.CriticalChancePercent),
                    0f,
                    100f)
                - viewData.criticalChance;
            heroStat_CRI.text = FormatRuneStat(FormatPercent(viewData.criticalChance), runeBonus, true);
        }

        if (heroStat_CRI_DMG != null)
        {
            float runeBonus = Mathf.Max(
                    0f,
                    GetRuneAdjustedCriticalDamage(viewData.heroId, viewData.criticalDamage))
                - viewData.criticalDamage;
            heroStat_CRI_DMG.text = FormatRuneStat(FormatPercent(viewData.criticalDamage), runeBonus, true);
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
            DisabledButtonFeedback.Bind(upgradeButton.gameObject, upgradeButton, ShowUpgradeCurrencyFeedback);
            DisabledButtonFeedback.Bind(Button_Lock, upgradeButton, ShowUpgradeCurrencyFeedback);
        }

        if (purchaseButton != null)
        {
            purchaseButton.gameObject.SetActive(!isOwned);
            purchaseButton.interactable = viewData.hasEnoughPurchaseGem;
            DisabledButtonFeedback.Bind(purchaseButton.gameObject, purchaseButton, ShowPurchaseCurrencyFeedback);
            if (purchaseButton_Lock != null)
                DisabledButtonFeedback.Bind(purchaseButton_Lock.gameObject, purchaseButton, ShowPurchaseCurrencyFeedback);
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

        if (currentViewData.isOwned && !currentViewData.isMaxLevel && !currentViewData.hasEnoughUpgradeGold)
        {
            ShowUpgradeCurrencyFeedback();
            return;
        }

        if (upgradeCheckUI != null && currentViewData.isOwned && !currentViewData.isMaxLevel)
        {
            string heroId = currentViewData.heroId;
            Sprite icon = currentViewData.skillIcon != null ? currentViewData.skillIcon : currentViewData.characterImage;
            Color border = currentViewData.hasSkillPresentation ? currentViewData.skillBorderColor : Color.white;
            upgradeCheckUI.RefreshGoldCost(
                icon, border, Mathf.Max(0, currentViewData.upgradeGoldCost), () => ConfirmUpgrade(heroId));
            return;
        }

        upgraded?.Invoke(currentViewData.heroId);
    }

    void ConfirmUpgrade(string heroId)
    {
        HideUpgradeCheck();
        // The detail may have moved to another hero or lost gold while the popup was open.
        if (currentViewData == null || currentViewData.heroId != heroId
            || !currentViewData.isOwned || currentViewData.isMaxLevel)
        {
            return;
        }

        if (!currentViewData.hasEnoughUpgradeGold)
        {
            ShowUpgradeCurrencyFeedback();
            return;
        }

        upgraded?.Invoke(heroId);
    }

    void HideUpgradeCheck()
    {
        if (upgradeCheckUI != null)
        {
            upgradeCheckUI.Hide();
        }
    }


    void ShowUpgradeCurrencyFeedback()
    {
        if (currentViewData == null || !currentViewData.isOwned || currentViewData.isMaxLevel
            || currentViewData.hasEnoughUpgradeGold) return;
        ShowCurrencyFeedback(CurrencyKind.Gold);
    }

    void ShowPurchaseCurrencyFeedback()
    {
        if (currentViewData == null || currentViewData.isOwned || currentViewData.hasEnoughPurchaseGem) return;
        ShowCurrencyFeedback(CurrencyKind.Gem);
    }

    void ShowCurrencyFeedback(CurrencyKind kind)
    {
        if (currencyManager == null) currencyManager = FindFirstObjectByType<CurrencyManager>();
        currencyManager?.NotifyInsufficientCurrency(kind);
        ToastMessage.Instance?.ShowNotEnoughCurrency();
    }

    public void OpenPurchaseFinalCheck()
    {
        if (currentViewData == null || currentViewData.isOwned || !currentViewData.hasEnoughPurchaseGem)
        {
            ShowPurchaseCurrencyFeedback();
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
        UpdateLocalizedHeroNameText();
        UpdateLocalizedRankLabelText();
        UpdateLocalizedSkillInfoTexts();
    }

    private void UpdateLocalizedHeroNameText()
    {
        if (currentViewData == null || name_Text == null)
        {
            return;
        }

        name_Text.text = GetLocalizedString(currentViewData.displayNameLocalization, currentViewData.displayName);
    }

    private void UpdateLocalizedRankLabelText()
    {
        if (currentViewData == null || rankLabel_Text == null)
        {
            return;
        }

        rankLabel_Text.text = GetLocalizedRankLabel(currentViewData.rank);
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
        return GetLocalizedString(entry, entry.Key);
    }

    private static string GetLocalizedString(TraitLocalizationEntry entry, string fallback)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return fallback;
        }

        string localized = LocalizationSettings.StringDatabase.GetLocalizedString(entry.TableKey, entry.Key);
        return string.IsNullOrEmpty(localized) ? fallback : localized;
    }

    private static string GetLocalizedRankLabel(HeroData.Rank rank)
    {
        string key = rank switch
        {
            HeroData.Rank.Normal => "select.normal",
            HeroData.Rank.Rare => "select.rare",
            HeroData.Rank.Epic => "select.epic",
            HeroData.Rank.Legend => "select.legend",
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(key))
        {
            return rank.ToString();
        }

        string localized = LocalizationSettings.StringDatabase.GetLocalizedString(StageTable, key);
        return string.IsNullOrEmpty(localized) ? rank.ToString() : localized;
    }

    private static string FormatStatPreview(string currentValue, string nextValue, bool showPreview)
    {
        return showPreview ? $"{currentValue} <color=green>>> {nextValue}</color>" : currentValue;
    }

    private string FormatRuneStat(string baseText, float runeBonus, bool isPercent)
    {
        if (runeBonus <= 0.0001f)
        {
            return baseText;
        }

        string bonusText = isPercent
            ? FormatPercent(runeBonus)
            : Mathf.RoundToInt(runeBonus).ToString();

        return $"{baseText} <color=green>+ {bonusText}</color>";
    }

    private float GetRuneAdjustedStat(string heroId, float baseValue, RuneEffectType flatType, RuneEffectType percentType)
    {
        GetRuneStatModifiers(heroId, flatType, percentType, out float flatBonus, out float percentBonus);
        return (baseValue + flatBonus) * (1f + percentBonus / 100f);
    }

    private float GetRuneAdjustedAttackSpeed(string heroId, float baseValue)
    {
        GetRuneStatModifiers(
            heroId,
            RuneEffectType.AttackSpeedFlat,
            RuneEffectType.AttackSpeedPercent,
            out float flatBonus,
            out float percentBonus);
        return baseValue + flatBonus + percentBonus;
    }

    private float GetRuneAdjustedCriticalDamage(string heroId, float baseValue)
    {
        GetRuneStatModifiers(
            heroId,
            RuneEffectType.CriticalDamageFlat,
            RuneEffectType.CriticalDamagePercent,
            out float flatBonus,
            out float percentBonus);
        return baseValue + flatBonus + percentBonus;
    }

    private void GetRuneStatModifiers(
        string heroId,
        RuneEffectType flatType,
        RuneEffectType percentType,
        out float flatBonus,
        out float percentBonus)
    {
        flatBonus = 0f;
        percentBonus = 0f;

        if (string.IsNullOrWhiteSpace(heroId))
        {
            return;
        }

        EnsureRuneManager();
        if (runeManager == null)
        {
            return;
        }

        foreach (RuneData runeData in runeManager.GetEquippedRunes(heroId))
        {
            if (runeData == null || runeData.Effects == null)
            {
                continue;
            }

            foreach (RuneEffect effect in runeData.Effects)
            {
                if (effect.EffectType == flatType)
                {
                    flatBonus += effect.Value;
                }
                else if (effect.EffectType == percentType)
                {
                    percentBonus += effect.Value;
                }
            }
        }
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

    private void RefreshRuneSlots(HeroDetailViewData viewData)
    {
        if (slots == null || viewData == null)
        {
            return;
        }

        EnsureRuneManager();

        int count = Mathf.Min(slots.Length, RuneManager.MaxRuneSlotCount);
        for (int slotIndex = 0; slotIndex < count; slotIndex++)
        {
            RuneSlot_HeroDetail slot = slots[slotIndex];
            if (slot == null)
            {
                continue;
            }

            slot.index = slotIndex;
            bool isUnlocked = runeManager != null && runeManager.IsSlotUnlocked(viewData.level, slotIndex);
            RuneData equippedRune = runeManager != null
                ? runeManager.GetEquippedRune(viewData.heroId, slotIndex)
                : null;

            slot.Refresh(equippedRune, isUnlocked, OpenRuneInfo);
        }
    }

    private void EnsureRuneManager()
    {
        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }
    }

    public void OpenRuneInfo(RuneSlot_HeroDetail slot)
    {
        if (slot == null || !slot.HasRune || runeInfo_HeroDetail == null)
        {
            return;
        }

        if (!runeInfo_HeroDetail.gameObject.activeSelf)
        {
            runeInfo_HeroDetail.gameObject.SetActive(true);
        }

        runeInfo_HeroDetail.Refresh(slot.EquippedRune);
    }

    public void HideRuneInfo()
    {
        if (runeInfo_HeroDetail != null)
        {
            runeInfo_HeroDetail.gameObject.SetActive(false);
        }
    }
}
