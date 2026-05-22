using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HeroHome_HeroCard : MonoBehaviour
{
    public string heroCard_ID;
    public TMP_Text heroLv_Text;
    public TMP_Text sldier_Text;//레벨이 10이면 MAX, 10미만이면서 nowexp >= maxexp 라면 Upgrade, 그 이외 정상상황에서는 nowexp/maxexp 로표현
    public TMP_Text heroName_Text;
    public Image characterImage;
    public Slider slider;
    public Image Lock;

    public void Init(HeroData heroData, HeroProgressData progressData, int maxExp)
    {
        Init(heroData, progressData, maxExp, 10);
    }

    public void Init(HeroData heroData, HeroProgressData progressData, int maxExp, int maxLevel)
    {
        if (heroData == null)
        {
            return;
        }

        heroCard_ID = heroData.HeroId;

        int level = progressData != null ? Mathf.Max(1, progressData.level) : 1;
        int exp = progressData != null ? Mathf.Max(0, progressData.exp) : 0;
        bool isOwned = progressData != null && progressData.isOwned;
        int safeMaxExp = Mathf.Max(1, maxExp);
        int safeMaxLevel = Mathf.Max(1, maxLevel);

        if (heroLv_Text != null)
        {
            heroLv_Text.text = $"Lv.{level}";
        }

        if (sldier_Text != null)
        {
            if (level >= safeMaxLevel)
            {
                sldier_Text.text = "MAX";
            }
            else
            {
                sldier_Text.text = exp >= safeMaxExp ? "Upgrade" : $"{exp}/{safeMaxExp}";
            }
        }

        if (heroName_Text != null)
        {
            heroName_Text.text = string.IsNullOrWhiteSpace(heroData.HeroId) ? heroData.name : heroData.HeroId;
        }

        if (characterImage != null && heroData.CardImage != null)
        {
            characterImage.sprite = heroData.CardImage;
        }

        ApplyCharacterImageSize(heroData);

        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = level >= safeMaxLevel ? 1f : Mathf.Clamp01((float)exp / safeMaxExp);
        }

        if (Lock != null)
        {
            Lock.gameObject.SetActive(!isOwned);
        }
    }

    public void Init(int heroid)
    {
        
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
}
