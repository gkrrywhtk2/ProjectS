using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillFrame : MonoBehaviour
{
    [SerializeField] private Button button;
    public TMP_Text lv_Text;
    public Image border;
    public Image icon;
    public Slider slider;
    public Image fill_Slider;
    public Sprite fillColor_Bule;
    public Sprite fillColor_Green;
    public TMP_Text slider_Text;
    public Image upArrow;

    SkillFrameViewData currentViewData;
    Action<SkillFrameViewData> clicked;
    TMP_Text newBadge;

    void Awake()
    {
        BindButton();
    }

    public void Initialize(Action<SkillFrameViewData> clickedCallback)
    {
        clicked = clickedCallback;
        BindButton();
    }

    public void Refresh(SkillFrameViewData viewData)
    {
        currentViewData = viewData;
        SkillDefinitionSO skillDefinition = viewData.SkillDefinition;
        SkillProgressData progressData = viewData.ProgressData;

        if (skillDefinition == null || progressData == null)
        {
            gameObject.SetActive(false);
            return;
        }

        gameObject.SetActive(true);

        int level = Mathf.Max(0, progressData.level);
        int requiredExp = Mathf.Max(1, viewData.RequiredExp);
        int exp = Mathf.Max(0, progressData.exp);
        bool isMaxLevel = level >= Mathf.Max(1, viewData.MaxLevel);
        bool canUpgrade = progressData.isOwned && !isMaxLevel && exp >= requiredExp;
        float sliderValue = isMaxLevel ? 1f : Mathf.Clamp01((float)exp / requiredExp);

        if (lv_Text != null)
        {
            lv_Text.text = progressData.isOwned ? $"LV.{level}" : SkillUnlockText.ShortLocked(skillDefinition.RequiredPlayerLevel);
        }

        if (icon != null)
        {
            icon.sprite = skillDefinition.Icon;
            icon.color = progressData.isOwned ? Color.white : new Color(1f, 1f, 1f, 0.35f);
        }

        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = sliderValue;
        }

        if (fill_Slider != null)
        {
            fill_Slider.sprite = Mathf.Approximately(sliderValue, 1f)
                ? fillColor_Green
                : fillColor_Bule;
        }

        if (slider_Text != null)
        {
            slider_Text.text = !progressData.isOwned ? SkillUnlockText.StoredPieces(exp)
                : isMaxLevel ? "MAX" : $"{exp}/{requiredExp}";
        }

        if (upArrow != null)
        {
            upArrow.gameObject.SetActive(canUpgrade);
        }

        if (border != null)
        {
            border.color = skillDefinition.IconColor;
        }

        if (newBadge == null && lv_Text != null)
        {
            newBadge = Instantiate(lv_Text, transform);
            newBadge.name = "NewSkillBadge";
            newBadge.text = "NEW";
            newBadge.fontSize = Mathf.Min(lv_Text.fontSize, 22f);
            newBadge.color = new Color(1f, 0.85f, 0.15f);
            newBadge.raycastTarget = false;
            RectTransform rect = newBadge.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-8f, -8f);
            rect.sizeDelta = new Vector2(75f, 32f);
        }
        RefreshNotification();
    }

    void BindButton()
    {
        if (button == null)
        {
            button = GetComponent<Button>();
        }

        if (button == null)
        {
            return;
        }

        button.onClick.RemoveListener(HandleClick);
        button.onClick.AddListener(HandleClick);
    }

    void HandleClick()
    {
        clicked?.Invoke(currentViewData);
    }

    public void RefreshNotification()
    {
        if (newBadge != null && currentViewData.SkillDefinition != null)
            newBadge.gameObject.SetActive(currentViewData.ProgressData?.isOwned == true
                && SkillUnlockNotifications.IsNew(currentViewData.SkillDefinition.SkillId));
    }
}
