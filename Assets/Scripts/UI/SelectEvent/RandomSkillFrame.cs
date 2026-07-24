using System;
using System.Collections.Generic;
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
    public Color positiveHighlightColor = new(0.298f, 0.686f, 0.314f);
    public Color negativeHighlightColor = new(0.894f, 0.208f, 0.208f);
    public Color neutralHighlightColor = Color.white;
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
            desc.text = BuildLocalizedDescription();
        }
    }

    string BuildLocalizedDescription()
    {
        string localized = GetLocalizedString(presentation.Description);
        if (string.IsNullOrEmpty(localized) || ContainsColorTag(localized))
        {
            return localized;
        }

        IReadOnlyList<TraitHighlightValue> highlights = presentation.HighlightValues;
        if (HasHighlightValues(highlights))
        {
            return TryFormatHighlightedDescription(localized, highlights, out string formatted)
                ? formatted
                : localized;
        }

        if (string.IsNullOrEmpty(presentation.HighlightValue))
        {
            return localized;
        }

        TraitHighlightValue fallbackHighlight = new(presentation.HighlightValue, TraitHighlightTone.Positive);
        return TryFormatHighlightedDescription(localized, new[] { fallbackHighlight }, out string fallbackFormatted)
            ? fallbackFormatted
            : localized;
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

    static bool ContainsColorTag(string text)
    {
        return text.IndexOf("<color", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    static bool HasHighlightValues(IReadOnlyList<TraitHighlightValue> highlights)
    {
        if (highlights == null || highlights.Count == 0)
        {
            return false;
        }

        for (int index = 0; index < highlights.Count; index++)
        {
            if (!string.IsNullOrEmpty(highlights[index].Value))
            {
                return true;
            }
        }

        return false;
    }

    bool TryFormatHighlightedDescription(
        string localized,
        IReadOnlyList<TraitHighlightValue> highlights,
        out string formatted)
    {
        formatted = localized;

        if (!TryGetSequentialPlaceholderCount(localized, out int placeholderCount)
            || placeholderCount != highlights.Count)
        {
            return false;
        }

        object[] args = new object[highlights.Count];
        for (int index = 0; index < highlights.Count; index++)
        {
            string value = highlights[index].Value;
            if (string.IsNullOrEmpty(value))
            {
                return false;
            }

            args[index] = ColorizeText(value, GetHighlightColor(highlights[index].Tone));
        }

        try
        {
            formatted = string.Format(localized, args);
            return true;
        }
        catch (FormatException)
        {
            formatted = localized;
            return false;
        }
    }

    static bool TryGetSequentialPlaceholderCount(string text, out int count)
    {
        count = 0;
        bool[] found = null;

        for (int index = 0; index < text.Length; index++)
        {
            if (text[index] != '{')
            {
                continue;
            }

            if (index + 1 < text.Length && text[index + 1] == '{')
            {
                index++;
                continue;
            }

            int cursor = index + 1;
            int placeholderIndex = 0;
            bool hasDigit = false;
            while (cursor < text.Length && char.IsDigit(text[cursor]))
            {
                hasDigit = true;
                placeholderIndex = placeholderIndex * 10 + (text[cursor] - '0');
                cursor++;
            }

            if (!hasDigit)
            {
                return false;
            }

            if (cursor >= text.Length || (text[cursor] != '}' && text[cursor] != ':' && text[cursor] != ','))
            {
                return false;
            }

            while (cursor < text.Length && text[cursor] != '}')
            {
                cursor++;
            }

            if (cursor >= text.Length)
            {
                return false;
            }

            found ??= new bool[Mathf.Max(placeholderIndex + 1, 4)];
            if (placeholderIndex >= found.Length)
            {
                Array.Resize(ref found, placeholderIndex + 1);
            }

            found[placeholderIndex] = true;
            index = cursor;
        }

        if (found == null)
        {
            return false;
        }

        for (int index = 0; index < found.Length; index++)
        {
            if (!found[index])
            {
                continue;
            }

            count = index + 1;
        }

        for (int index = 0; index < count; index++)
        {
            if (!found[index])
            {
                return false;
            }
        }

        return count > 0;
    }

    Color GetHighlightColor(TraitHighlightTone tone)
    {
        return NormalizeColor(tone switch
        {
            TraitHighlightTone.Negative => negativeHighlightColor,
            TraitHighlightTone.Neutral => neutralHighlightColor,
            _ => positiveHighlightColor
        });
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
