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
