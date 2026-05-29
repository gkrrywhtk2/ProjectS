using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RuneInfo_HeroDetail : MonoBehaviour
{
    public Color[] rankColors;
    public Image rankLabelImage;
    public Sprite[] rankLabels;
    public TMP_Text runeName_Text;
    public TMP_Text runeRankLabel_Text;
    public Image runeIcon;//128
    public TMP_Text runeEffect_Text;
    public TMP_Text runeEffectValue_Text;

    RuneData currentRuneData;

    public void Refresh()
    {
        Refresh(currentRuneData);
    }

    public void Refresh(RuneData runeData)
    {
        currentRuneData = runeData;

        if (runeData == null)
        {
            Clear();
            return;
        }

        if (runeName_Text != null)
        {
            runeName_Text.text = runeData.RuneName;
            runeName_Text.color = GetGradeColor(runeData.Grade);
        }

        if (runeRankLabel_Text != null)
        {
            runeRankLabel_Text.text = $"Lv. {GetRomanLevel(runeData.Grade)}";
            runeRankLabel_Text.color = Color.white;
        }

        if (rankLabelImage != null)
        {
            rankLabelImage.sprite = GetGradeLabelSprite(runeData.Grade);
            rankLabelImage.enabled = rankLabelImage.sprite != null;
        }

        if (runeIcon != null)
        {
            runeIcon.sprite = GetRuneIcon(runeData);
            runeIcon.enabled = runeIcon.sprite != null;
        }

        SetEffectTexts(runeData);
    }

    void Clear()
    {
        if (runeName_Text != null)
        {
            runeName_Text.text = string.Empty;
        }

        if (runeRankLabel_Text != null)
        {
            runeRankLabel_Text.text = string.Empty;
        }

        if (rankLabelImage != null)
        {
            rankLabelImage.sprite = null;
            rankLabelImage.enabled = false;
        }

        if (runeIcon != null)
        {
            runeIcon.sprite = null;
            runeIcon.enabled = false;
        }

        if (runeEffect_Text != null)
        {
            runeEffect_Text.text = string.Empty;
        }

        if (runeEffectValue_Text != null)
        {
            runeEffectValue_Text.text = string.Empty;
        }
    }

    void SetEffectTexts(RuneData runeData)
    {
        if (runeData == null || runeData.Effects == null)
        {
            return;
        }

        string names = string.Empty;
        string values = string.Empty;

        foreach (RuneEffect effect in runeData.Effects)
        {
            if (!string.IsNullOrEmpty(names))
            {
                names += "\n";
                values += "\n";
            }

            names += GetEffectName(effect);
            values += GetEffectValueText(effect);
        }

        if (runeEffect_Text != null)
        {
            runeEffect_Text.text = names;
        }

        if (runeEffectValue_Text != null)
        {
            runeEffectValue_Text.text = values;
        }
    }

    string GetEffectName(RuneEffect effect)
    {
        return effect.EffectType == RuneEffectType.SkillDamagePercent && effect.SkillId > 0
            ? $"{effect.EffectType} ({effect.SkillId})"
            : effect.EffectType.ToString();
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
            case RuneEffectType.CriticalChancePercent:
            case RuneEffectType.CriticalDamagePercent:
            case RuneEffectType.AllSkillDamagePercent:
            case RuneEffectType.SkillDamagePercent:
                return $"+{effect.Value:0.##}%";
            default:
                return $"+{effect.Value:0.##}";
        }
    }

    Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
        }

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
        }

        if (runeData.Icon_64 != null)
        {
            return runeData.Icon_64;
        }

        if (runeData.Icon_256 != null)
        {
            return runeData.Icon_256;
        }

        return runeData.Icon_512;
    }

    Color GetGradeColor(RuneGrade grade)
    {
        int gradeIndex = Mathf.Max(0, (int)grade - 1);
        if (rankColors != null && gradeIndex >= 0 && gradeIndex < rankColors.Length)
        {
            return rankColors[gradeIndex];
        }

        return Color.white;
    }

    Sprite GetGradeLabelSprite(RuneGrade grade)
    {
        int gradeIndex = Mathf.Max(0, (int)grade - 1);
        if (rankLabels != null && gradeIndex >= 0 && gradeIndex < rankLabels.Length)
        {
            return rankLabels[gradeIndex];
        }

        return null;
    }

    string GetRomanLevel(RuneGrade grade)
    {
        switch (grade)
        {
            case RuneGrade.Grade1:
                return "I";
            case RuneGrade.Grade2:
                return "II";
            case RuneGrade.Grade3:
                return "III";
            case RuneGrade.Grade4:
                return "IV";
            case RuneGrade.Grade5:
                return "V";
            case RuneGrade.Grade6:
                return "VI";
            default:
                return "I";
        }
    }
}
