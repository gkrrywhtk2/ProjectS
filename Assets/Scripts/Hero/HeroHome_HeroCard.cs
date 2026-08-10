using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Serialization;
using UnityEngine.UI;

public class HeroHome_HeroCard : MonoBehaviour
{
    // One visual state controls the progress text, fill color, badge, and slider value.
    enum ProgressState
    {
        Normal,
        UpgradeReady,
        MaxLevel
    }

    [Header("State")]
    [SerializeField, FormerlySerializedAs("heroCard_ID")] private string heroCardId;

    [Header("Text")]
    [SerializeField, FormerlySerializedAs("heroLv_Text")] private TMP_Text heroLevelText;
    [SerializeField, FormerlySerializedAs("sldier_Text")] private TMP_Text sliderText;
    [SerializeField, FormerlySerializedAs("heroName_Text")] private TMP_Text heroNameText;

    [Header("Images")]
    [SerializeField] private Image characterImage;
    [SerializeField, FormerlySerializedAs("Lock")] private Image lockImage;
    public TMP_Text price;
    [SerializeField, FormerlySerializedAs("badge")] private Image badgeImage;
    [SerializeField] private Sprite[] badgeIcons;

    [Header("Badge Colors")]
    [SerializeField] private Color normalBadgeColor = Color.white;
    [SerializeField] private Color maxLevelBadgeColor = Color.yellow;

    public Image rankLabel_BgMask;
    public Image rankLabel_Glow;
    [SerializeField] private HeroRankColorPalette rankColorPalette;



    [Header("Progress Bar")]
    [SerializeField] private Slider slider;
    [SerializeField, FormerlySerializedAs("fill")] private Image fillImage;
    [SerializeField, FormerlySerializedAs("fillShadow")] private Image fillShadowImage;

    [Header("Progress Colors")]
    [SerializeField, FormerlySerializedAs("normalColor_Blue")] private Color normalFillColor;
    [SerializeField, FormerlySerializedAs("normalColor_Blue_Shadow")] private Color normalFillShadowColor;
    [SerializeField, FormerlySerializedAs("maxColor_Green")] private Color upgradeReadyFillColor;
    [SerializeField, FormerlySerializedAs("maxColor_Green_Shadow")] private Color upgradeReadyFillShadowColor;
    [SerializeField, FormerlySerializedAs("maxColor_Yellow")] private Color maxLevelFillColor;
    [SerializeField, FormerlySerializedAs("maxColor_Yellow_Shadow")] private Color maxLevelFillShadowColor;

    Button cardButton;
    Action<string> clicked;
    HeroData currentHeroData;

    private void Awake()
    {
        CacheButton();
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        ApplyHeroName();
    }

    private void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    private void OnDestroy()
    {
        if (cardButton != null)
        {
            cardButton.onClick.RemoveListener(HandleClick);
        }
    }

    public void Init(HeroData heroData, HeroProgressData progressData, int maxExp)
    {
        Init(heroData, progressData, maxExp, 10);
    }

    public void Init(HeroData heroData, HeroProgressData progressData, int maxExp, int maxLevel)
    {
        Init(heroData, progressData, maxExp, maxLevel, null);
    }

    public void Init(
        HeroData heroData,
        HeroProgressData progressData,
        int maxExp,
        int maxLevel,
        Action<string> onClicked)
    {
        if (heroData == null)
        {
            return;
        }

        heroCardId = heroData.HeroId;
        currentHeroData = heroData;

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        int exp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        bool isOwned = progressData != null && progressData.isOwned;
        int safeMaxExp = Mathf.Max(1, maxExp);
        int safeMaxLevel = Mathf.Max(1, maxLevel);
        ProgressState progressState = GetProgressState(level, exp, safeMaxExp, safeMaxLevel);

        // Keep card setup split by UI concern so prefab changes stay easy to reason about.
        ApplyText(heroData, level, exp, safeMaxExp, progressState);
        ApplyCharacterImage(heroData);
        ApplyCharacterImageSize(heroData);
        ApplyRankLabelColors(heroData.rank);
        ApplyProgressBar(exp, safeMaxExp, progressState);
        ApplyOwnedState(isOwned, heroData.price);
        BindClick(onClicked);
    }

    private void ApplyCharacterImageSize(HeroData heroData)
    {
        if (characterImage == null || heroData == null)
        {
            return;
        }

        if (heroData.CardImageWidth <= 0f || heroData.CardImageHeight <= 0f)
        {
            return;
        }

        characterImage.rectTransform.sizeDelta = new Vector2(
            heroData.CardImageWidth,
            heroData.CardImageHeight);
    }

    private void ApplyText(HeroData heroData, int level, int exp, int maxExp, ProgressState progressState)
    {
        if (heroLevelText != null)
        {
            heroLevelText.text = $"{level}";
        }

        if (sliderText != null)
        {
            sliderText.text = GetProgressText(exp, maxExp, progressState);
        }

        if (heroNameText != null)
        {
            ApplyHeroName();
        }
    }

    private void ApplyHeroName()
    {
        if (heroNameText == null || currentHeroData == null)
        {
            return;
        }

        heroNameText.text = currentHeroData.HeroName;
    }

    private void HandleLocaleChanged(Locale locale)
    {
        ApplyHeroName();
    }

    private void ApplyCharacterImage(HeroData heroData)
    {
        if (characterImage != null && heroData.CardImage != null)
        {
            characterImage.sprite = heroData.CardImage;
        }
    }

    private void ApplyRankLabelColors(HeroData.Rank rank)
    {
        if (rankColorPalette == null || !rankColorPalette.TryGetColors(rank, out Color bgMaskColor, out Color glowColor))
        {
            return;
        }

        if (rankLabel_BgMask != null)
        {
            rankLabel_BgMask.color = bgMaskColor;
        }

        if (rankLabel_Glow != null)
        {
            rankLabel_Glow.color = glowColor;
        }
    }

    private void ApplyProgressBar(int exp, int maxExp, ProgressState progressState)
    {
        // Max-level heroes always show a full bar. Upgrade-ready heroes fill according to current exp.
        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = progressState == ProgressState.MaxLevel ? 1f : Mathf.Clamp01((float)exp / maxExp);
        }

        ApplyProgressColors(progressState);
        ApplyBadge(progressState);
    }

    private void ApplyOwnedState(bool isOwned, int heroPrice)
    {
        if (lockImage != null)
        {
            lockImage.gameObject.SetActive(!isOwned);
        }

        if (price != null)
        {
            price.gameObject.SetActive(!isOwned);
            price.text = Mathf.Max(0, heroPrice).ToString();
        }
    }

    private void ApplyProgressColors(ProgressState progressState)
    {
        Color fillColor = normalFillColor;
        Color shadowColor = normalFillShadowColor;

        if (progressState == ProgressState.UpgradeReady)
        {
            fillColor = upgradeReadyFillColor;
            shadowColor = upgradeReadyFillShadowColor;
        }
        else if (progressState == ProgressState.MaxLevel)
        {
            fillColor = maxLevelFillColor;
            shadowColor = maxLevelFillShadowColor;
        }

        if (fillImage != null)
        {
            fillImage.color = fillColor;
        }

        if (fillShadowImage != null)
        {
            fillShadowImage.color = shadowColor;
        }
    }

    private void ApplyBadge(ProgressState progressState)
    {
        if (badgeImage == null)
        {
            return;
        }

        int iconIndex = progressState == ProgressState.MaxLevel ? 1 : 0;
        Sprite icon = GetBadgeIcon(iconIndex);
        if (icon != null)
        {
            badgeImage.sprite = icon;
        }

        badgeImage.color = progressState == ProgressState.MaxLevel
            ? maxLevelBadgeColor
            : normalBadgeColor;
    }

    private Sprite GetBadgeIcon(int index)
    {
        if (badgeIcons == null || index < 0 || index >= badgeIcons.Length)
        {
            return null;
        }

        return badgeIcons[index];
    }

    private static ProgressState GetProgressState(int level, int exp, int maxExp, int maxLevel)
    {
        if (level >= maxLevel)
        {
            return ProgressState.MaxLevel;
        }

        return exp >= maxExp ? ProgressState.UpgradeReady : ProgressState.Normal;
    }

    private static string GetProgressText(int exp, int maxExp, ProgressState progressState)
    {
        if (progressState == ProgressState.MaxLevel)
        {
            return "MAX";
        }

        return $"{exp}/{maxExp}";
    }

    private void BindClick(Action<string> onClicked)
    {
        clicked = onClicked;
        CacheButton();

        if (cardButton == null)
        {
            return;
        }

        cardButton.onClick.RemoveListener(HandleClick);
        cardButton.onClick.AddListener(HandleClick);
    }

    private void HandleClick()
    {
        if (!string.IsNullOrWhiteSpace(heroCardId))
        {
            clicked?.Invoke(heroCardId);
        }
    }

    private void CacheButton()
    {
        if (cardButton == null)
        {
            cardButton = GetComponent<Button>();
        }
    }
}
