using UnityEngine;
using TMPro;
using UnityEngine.UI;
using UnityEngine.Localization.Settings;

public class RuneFusion_ResultPage : MonoBehaviour
{
    public TMP_Text RuneName;
    public Image rankLabel;
    public TMP_Text rankLabel_Text;
    public Image runeIcon;//512
    public TMP_Text runeDescName;
    public TMP_Text runeDescValue;

    RuneData currentRuneData;
    RuneManager currentRuneManager;

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void Open(RuneData runeData, RuneManager runeManager)
    {
        currentRuneData = runeData;
        currentRuneManager = runeManager;
        gameObject.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        currentRuneData = null;
        currentRuneManager = null;
        Clear();
        gameObject.SetActive(false);
    }

    public void Refresh()
    {
        RuneData runeData = currentRuneData;
        if (runeData == null)
        {
            Clear();
            return;
        }

        if (RuneName != null)
        {
            RuneName.text = runeData.RuneName;
            RuneName.color = GetGradeColor(runeData.Grade);
        }

        if (rankLabel_Text != null)
        {
            rankLabel_Text.text = $"Lv. {GetRomanLevel(runeData.Grade)}";
            rankLabel_Text.color = Color.white;
        }

        if (rankLabel != null)
        {
            Sprite labelSprite = GetGradeLabelSprite(runeData.Grade);
            rankLabel.sprite = labelSprite;
            rankLabel.enabled = labelSprite != null;
        }

        if (runeIcon != null)
        {
            runeIcon.sprite = GetRuneIcon(runeData);
            runeIcon.enabled = runeIcon.sprite != null;
        }

        SetEffectTexts(runeData);
    }

    void SetEffectTexts(RuneData runeData)
    {
        if (runeDescName != null)
        {
            runeDescName.text = runeData != null ? runeData.Description : string.Empty;
        }

        if (runeDescValue != null)
        {
            runeDescValue.text = GetEffectValues(runeData);
        }
    }

    string GetEffectValues(RuneData runeData)
    {
        if (runeData == null || runeData.Effects == null)
        {
            return string.Empty;
        }

        string values = string.Empty;
        foreach (RuneEffect effect in runeData.Effects)
        {
            if (!string.IsNullOrEmpty(values))
            {
                values += "\n";
            }

            values += GetEffectValueText(effect);
        }

        return values;
    }

    string GetEffectValueText(RuneEffect effect)
    {
        switch (effect.EffectType)
        {
            case RuneEffectType.EndGameGoldRewardMultiplier:
            case RuneEffectType.EndGameExpRewardMultiplier:
                return $"x{effect.Value:0.##}";
            case RuneEffectType.AttackPercent:
            case RuneEffectType.AttackSpeedPercent:
            case RuneEffectType.CriticalChanceFlat:
            case RuneEffectType.CriticalChancePercent:
            case RuneEffectType.CriticalDamageFlat:
            case RuneEffectType.CriticalDamagePercent:
            case RuneEffectType.AllSkillDamagePercent:
            case RuneEffectType.SkillDamagePercent:
                return $"+{effect.Value:0.##}%";
            default:
                return $"+{effect.Value:0.##}";
        }
    }

    void Clear()
    {
        ClearText(RuneName);
        ClearText(rankLabel_Text);
        ClearText(runeDescName);
        ClearText(runeDescValue);
        ClearImage(rankLabel);
        ClearImage(runeIcon);
    }

    void ClearText(TMP_Text targetText)
    {
        if (targetText != null)
        {
            targetText.text = string.Empty;
        }
    }

    void ClearImage(Image targetImage)
    {
        if (targetImage != null)
        {
            targetImage.sprite = null;
            targetImage.enabled = false;
        }
    }

    Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_512 != null)
        {
            return runeData.Icon_512;
        }

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
        }

        if (runeData.Icon_256 != null)
        {
            return runeData.Icon_256;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
        }

        return runeData.Icon_64;
    }

    Color GetGradeColor(RuneGrade grade)
    {
        return currentRuneManager != null ? currentRuneManager.GetRuneGradeColor(grade) : Color.white;
    }

    Sprite GetGradeLabelSprite(RuneGrade grade)
    {
        return currentRuneManager != null ? currentRuneManager.GetRuneGradeLabelSprite(grade) : null;
    }

    string GetRomanLevel(RuneGrade grade)
    {
        return currentRuneManager != null ? currentRuneManager.GetRuneGradeRomanLevel(grade) : "I";
    }

    void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        Refresh();
    }
}
