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
    bool readOnlyPreview;
    RuneGrade previewGrade;
    string previewName, previewDescription, previewValues;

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
        Render();
    }

    public void Refresh(RuneData runeData)
    {
        readOnlyPreview = false;
        currentRuneData = runeData;
        Render();
    }

    // Display a server snapshot without changing the shared RuneData asset or local equipment.
    public void RefreshReadOnly(RuneData runeData, RuneGrade grade, string name, string description, string values)
    {
        currentRuneData = runeData;
        readOnlyPreview = true;
        previewGrade = grade;
        previewName = name;
        previewDescription = description;
        previewValues = values;
        Render();
    }

    void Render()
    {
        EnsureRuneManager();
        RuneData runeData = currentRuneData;

        if (runeData == null && !readOnlyPreview)
        {
            Clear();
            return;
        }

        RuneGrade grade = readOnlyPreview ? previewGrade : runeData.Grade;
        if (runeName_Text != null)
        {
            runeName_Text.text = readOnlyPreview ? previewName : runeData.RuneName;
            runeName_Text.color = GetGradeColor(grade);
        }

        if (runeRankLabel_Text != null)
        {
            runeRankLabel_Text.text = $"Lv. {GetRomanLevel(grade)}";
            runeRankLabel_Text.color = Color.white;
        }

        if (rankLabelImage != null)
        {
            rankLabelImage.sprite = GetGradeLabelSprite(grade);
            rankLabelImage.enabled = rankLabelImage.sprite != null;
        }

        if (runeIcon != null)
        {
            runeIcon.sprite = GetRuneIcon(runeData);
            runeIcon.type = Image.Type.Simple;
            runeIcon.preserveAspect = true;
            runeIcon.enabled = runeIcon.sprite != null;
        }

        if (readOnlyPreview)
        {
            if (runeEffect_Text != null) runeEffect_Text.text = previewDescription;
            if (runeEffectValue_Text != null) runeEffectValue_Text.text = previewValues;
        }
        else SetEffectTexts(runeData);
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
        return runeManager != null ? runeManager.GetRuneGradeRomanLevel(grade) : grade switch
        {
            RuneGrade.Grade1 => "I", RuneGrade.Grade2 => "II", RuneGrade.Grade3 => "III",
            RuneGrade.Grade4 => "IV", RuneGrade.Grade5 => "V", RuneGrade.Grade6 => "VI", _ => "—"
        };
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
