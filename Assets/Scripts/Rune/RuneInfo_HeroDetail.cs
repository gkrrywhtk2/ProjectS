using TMPro;
using UnityEngine.Localization.Settings;
using UnityEngine;
using UnityEngine.UI;

public class RuneInfo_HeroDetail : MonoBehaviour
{
    public Image rankLabelImage;
    public TMP_Text runeName_Text;
    public TMP_Text runeRankLabel_Text;
    public Image runeIcon;//128
    public TMP_Text runeEffect_Text;
    public TMP_Text runeEffectValue_Text;
    [SerializeField] private RuneManager runeManager;

    RuneData currentRuneData;

    void Awake()
    {
        EnsureRuneManager();
    }

    void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        Refresh();
    }

    void OnDisable()
    {
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
    }

    public void Refresh()
    {
        Refresh(currentRuneData);
    }

    public void Refresh(RuneData runeData)
    {
        EnsureRuneManager();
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

        string description = runeData.Description;
        string values = string.Empty;

        foreach (RuneEffect effect in runeData.Effects)
        {
            if (!string.IsNullOrEmpty(values))
            {
                values += "\n";
            }

            values += GetEffectValueText(effect);
        }

        if (runeEffect_Text != null)
        {
            runeEffect_Text.text = description;
        }

        if (runeEffectValue_Text != null)
        {
            runeEffectValue_Text.text = values;
        }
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
        return runeManager != null ? runeManager.GetRuneGradeColor(grade) : Color.white;
    }

    Sprite GetGradeLabelSprite(RuneGrade grade)
    {
        return runeManager != null ? runeManager.GetRuneGradeLabelSprite(grade) : null;
    }

    string GetRomanLevel(RuneGrade grade)
    {
        return runeManager != null ? runeManager.GetRuneGradeRomanLevel(grade) : "I";
    }

    void EnsureRuneManager()
    {
        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }
    }

    void HandleLocaleChanged(UnityEngine.Localization.Locale locale)
    {
        Refresh();
    }
}
