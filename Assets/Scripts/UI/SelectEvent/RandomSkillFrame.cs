using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class RandomSkillFrame : MonoBehaviour
{
    public TMP_Text title;
    public TMP_Text desc;
    public Image icon;
    public Image border;
    public Button button;
    public TMP_Text count_text;
    public Color newCountTextColor = new(1f, 0.835f, 0.29f);
    public Color nextCountTextColor = new(0.298f, 0.686f, 0.314f);
    public Image Oblique;
    public Color ObliqueColor_Normal;
    public Color ObliqueColor_Special;

    Animator countAnimator;
    TraitUpgradeCandidate candidate;
    SkillChoicePresentationData presentation;
    ChoiceSkillManager owner;
    bool initialized;

    void Awake()
    {
        if (button == null)
        {
            button = GetComponent<Button>();
        }
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
    }

    public void Init(
        TraitUpgradeCandidate candidate,
        SkillChoicePresentationData presentation,
        ChoiceSkillManager owner)
    {
        this.candidate = candidate;
        this.presentation = presentation;
        this.owner = owner;
        initialized = true;

        UpdateLocalizedTexts();

        if (icon != null)
        {
            icon.sprite = presentation.Icon;
            icon.enabled = presentation.Icon != null;
        }

        if (border != null)
        {
            border.color = NormalizeColor(presentation.IconColor);
        }

        if (Oblique != null)
        {
            Oblique.color = GetObliqueColor(presentation.Rank);
        }

        if (count_text != null)
        {
            count_text.text = BuildCountText();
            ConfigureCountAnimator();
        }

        if (button != null)
        {
            button.onClick.RemoveListener(Apply);
            button.onClick.AddListener(Apply);
        }
    }

    void OnLocaleChanged(Locale locale)
    {
        if (!initialized)
            return;

        UpdateLocalizedTexts();
    }

    void UpdateLocalizedTexts()
    {
        if (title != null)
        {
            title.text = GetLocalizedString(presentation.Title);
        }

        if (desc != null)
        {
            desc.text = GetLocalizedString(presentation.Description);
        }
    }

    void OnDestroy()
    {
        if (button != null)
        {
            button.onClick.RemoveListener(Apply);
        }
    }

    void Apply()
    {
        if (owner != null)
        {
            owner.ApplyCandidate(candidate);
        }
    }

    static string GetLocalizedString(TraitLocalizationEntry entry)
    {
        if (string.IsNullOrEmpty(entry.TableKey) || string.IsNullOrEmpty(entry.Key))
        {
            return entry.Key;
        }

        return LocalizationSettings.StringDatabase.GetLocalizedString(
            entry.TableKey,
            entry.Key);
    }

    string BuildCountText()
    {
        if (candidate.IsSkillAcquire)
        {
            return ColorizeText(presentation.CountText, newCountTextColor);
        }

        int separatorIndex = presentation.CountText.LastIndexOf(" >> ");
        if (separatorIndex < 0)
        {
            return presentation.CountText;
        }

        string currentText = presentation.CountText[..separatorIndex];
        string nextText = presentation.CountText[(separatorIndex + 4)..];
        return $"{currentText} {ColorizeText($">> {nextText}", nextCountTextColor)}";
    }

    static string ColorizeText(string text, Color color)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";
    }

    Color GetObliqueColor(TraitRank rank)
    {
        return NormalizeColor(rank == TraitRank.Special
            ? ObliqueColor_Special
            : ObliqueColor_Normal);
    }

    void ConfigureCountAnimator()
    {
        if (countAnimator == null)
        {
            countAnimator = count_text.GetComponentInParent<Animator>();
        }

        if (countAnimator != null)
        {
            countAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }
    }

    static Color NormalizeColor(Color color)
    {
        if (color == default)
        {
            return Color.white;
        }

        if (color.a <= 0f)
        {
            color.a = 1f;
        }

        return color;
    }
}
