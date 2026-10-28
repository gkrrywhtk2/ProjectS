using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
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

    [Header("Locked")]
    public Image locked_Icon;
    public TMP_Text locked_Text;
    [SerializeField] private Image background;
    [SerializeField] private Color lockedBorderColor = new Color32(104, 112, 128, 255);
    [SerializeField] private Color lockedBackgroundColor = new Color32(48, 53, 65, 255);
    [SerializeField] private Color lockedForegroundColor = new Color32(213, 218, 227, 255);

    readonly LocalizedString lockedLabel = new("SkillStat", "skill.locked.unlock_at_level");
    SkillFrameViewData currentViewData;
    Action<SkillFrameViewData> clicked;
    LocalizedFontManager localizedFontManager;
    Color unlockedBackgroundColor;
    Vector3 lockedIconScale = Vector3.one;
    Coroutine lockedFeedback;
    bool visualDefaultsCached;

    void Awake()
    {
        CacheVisualDefaults();
        BindButton();
    }

    void CacheVisualDefaults()
    {
        if (visualDefaultsCached)
            return;

        // The page can refresh under an inactive parent before Awake runs.
        // Capture the prefab colors before applying either visual state.
        if (background != null)
            unlockedBackgroundColor = background.color;
        if (locked_Icon != null)
            lockedIconScale = locked_Icon.rectTransform.localScale;
        visualDefaultsCached = true;
    }

    void OnEnable()
    {
        RefreshLockedLabel();
    }

    void OnDisable()
    {
        lockedLabel.StringChanged -= ApplyLockedLabel;
        StopLockedFeedback();
    }

    public void Initialize(Action<SkillFrameViewData> clickedCallback)
    {
        CacheVisualDefaults();
        clicked = clickedCallback;
        BindButton();
    }

    public void Refresh(SkillFrameViewData viewData)
    {
        CacheVisualDefaults();
        StopLockedFeedback();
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
        bool isLocked = !progressData.isOwned;
        bool isMaxLevel = level >= Mathf.Max(1, viewData.MaxLevel);
        bool canUpgrade = progressData.isOwned && !isMaxLevel && exp >= requiredExp;
        float sliderValue = isMaxLevel ? 1f : Mathf.Clamp01((float)exp / requiredExp);

        if (lv_Text != null)
        {
            lv_Text.gameObject.SetActive(!isLocked);
            lv_Text.text = isLocked ? string.Empty : $"LV.{level}";
        }

        if (locked_Icon != null)
        {
            locked_Icon.gameObject.SetActive(isLocked);
            locked_Icon.color = lockedForegroundColor;
        }

        if (locked_Text != null)
        {
            locked_Text.gameObject.SetActive(isLocked);
            locked_Text.color = lockedForegroundColor;
            locked_Text.text = string.Empty;
        }
        RefreshLockedLabel();

        if (icon != null)
        {
            icon.sprite = skillDefinition.Icon;
            icon.color = isLocked ? new Color(1f, 1f, 1f, 0f) : Color.white;
        }

        if (slider != null)
        {
            slider.gameObject.SetActive(!isLocked);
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
            slider_Text.gameObject.SetActive(!isLocked);
            slider_Text.text = isLocked ? string.Empty : isMaxLevel ? "MAX" : $"{exp}/{requiredExp}";
        }

        if (upArrow != null)
        {
            upArrow.gameObject.SetActive(canUpgrade);
        }

        if (border != null)
        {
            border.color = isLocked ? lockedBorderColor : skillDefinition.IconColor;
        }

        if (background != null)
        {
            background.color = isLocked ? lockedBackgroundColor : unlockedBackgroundColor;
        }
    }

    void RefreshLockedLabel()
    {
        if (!isActiveAndEnabled || locked_Text == null || currentViewData.SkillDefinition == null
            || currentViewData.ProgressData?.isOwned != false)
        {
            lockedLabel.StringChanged -= ApplyLockedLabel;
            return;
        }

        lockedLabel.Arguments = new object[] { currentViewData.SkillDefinition.RequiredPlayerLevel };
        if (lockedLabel.HasChangeHandler)
            lockedLabel.RefreshString();
        else
            lockedLabel.StringChanged += ApplyLockedLabel;
    }

    void ApplyLockedLabel(string value)
    {
        if (locked_Text == null || currentViewData.ProgressData?.isOwned != false)
            return;

        locked_Text.text = value;
        if (localizedFontManager == null)
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
        if (localizedFontManager == null)
            localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
        localizedFontManager?.ApplyFonts(locked_Text.transform);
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
        if (currentViewData.SkillDefinition == null || currentViewData.ProgressData == null)
            return;

        if (!currentViewData.ProgressData.isOwned)
        {
            StopLockedFeedback();
            if (isActiveAndEnabled)
                lockedFeedback = StartCoroutine(PlayLockedFeedback());
            return;
        }

        clicked?.Invoke(currentViewData);
    }

    IEnumerator PlayLockedFeedback()
    {
        const float duration = 0.18f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float pulse = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
            if (locked_Icon != null)
                locked_Icon.rectTransform.localScale = lockedIconScale * (1f + 0.06f * pulse);
            if (locked_Text != null)
                locked_Text.color = Color.Lerp(lockedForegroundColor, Color.white, pulse);
            yield return null;
        }

        RestoreLockedFeedbackVisuals();
        lockedFeedback = null;
    }

    void StopLockedFeedback()
    {
        if (lockedFeedback == null)
            return;

        StopCoroutine(lockedFeedback);
        lockedFeedback = null;
        RestoreLockedFeedbackVisuals();
    }

    void RestoreLockedFeedbackVisuals()
    {
        if (locked_Icon != null)
            locked_Icon.rectTransform.localScale = lockedIconScale;
        if (locked_Text != null)
            locked_Text.color = lockedForegroundColor;
    }
}
