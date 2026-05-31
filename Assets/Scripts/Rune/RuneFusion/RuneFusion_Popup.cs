using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RuneFusion_Popup : MonoBehaviour
{
    public TMP_Text RuneName;
    public TMP_Text rankLabel_Before_Text;
    public Image rankLabel_Before;
    public TMP_Text rankLabel_Next_Text;
    public Image rankLabel_Next;

    public TMP_Text runeEffectName_Text;
    public TMP_Text runeEffectValueBefore_Text;
    public TMP_Text runeEffectValueNext_Text;

    public GameObject Waiting_Objects;
    public TMP_Text waiting_Text;
    public GameObject Ingredients_Objects;

    public void RefreshWaiting()
    {
        SetModeObjects(true);
        ClearIngredientInfo();
    }

    public void RefreshIngredients(RuneData targetRuneData, RuneData nextRuneData, RuneManager runeManager)
    {
        SetModeObjects(false);

        if (targetRuneData == null)
        {
            ClearIngredientInfo();
            return;
        }

        if (RuneName != null)
        {
            RuneName.text = targetRuneData.RuneName;
            RuneName.color = Color.white;
        }

        SetRankLabel(rankLabel_Before_Text, rankLabel_Before, targetRuneData, runeManager);
        SetRankLabel(rankLabel_Next_Text, rankLabel_Next, nextRuneData, runeManager);
        SetEffectTexts(targetRuneData, nextRuneData);
    }

    void SetModeObjects(bool isWaiting)
    {
        if (Waiting_Objects != null)
        {
            Waiting_Objects.SetActive(isWaiting);
        }

        if (Ingredients_Objects != null)
        {
            Ingredients_Objects.SetActive(!isWaiting);
        }
    }

    void ClearIngredientInfo()
    {
        if (RuneName != null)
        {
            RuneName.text = string.Empty;
            RuneName.color = Color.white;
        }

        ClearText(rankLabel_Before_Text);
        ClearText(rankLabel_Next_Text);
        ClearText(runeEffectName_Text);
        ClearText(runeEffectValueBefore_Text);
        ClearText(runeEffectValueNext_Text);
        ClearImage(rankLabel_Before);
        ClearImage(rankLabel_Next);
    }

    void SetRankLabel(TMP_Text labelText, Image labelImage, RuneData runeData, RuneManager runeManager)
    {
        if (labelText != null)
        {
            labelText.text = runeData != null && runeManager != null ? $"Lv. {runeManager.GetRuneGradeRomanLevel(runeData.Grade)}" : string.Empty;
            labelText.color = Color.white;
        }

        if (labelImage != null)
        {
            Sprite labelSprite = runeData != null && runeManager != null ? runeManager.GetRuneGradeLabelSprite(runeData.Grade) : null;
            labelImage.sprite = labelSprite;
            labelImage.enabled = labelSprite != null;
            labelImage.gameObject.SetActive(labelSprite != null);
        }
    }

    void SetEffectTexts(RuneData targetRuneData, RuneData nextRuneData)
    {
        string effectNames = string.Empty;
        string beforeValues = string.Empty;
        string nextValues = string.Empty;

        int effectCount = targetRuneData != null && targetRuneData.Effects != null ? targetRuneData.Effects.Count : 0;
        for (int index = 0; index < effectCount; index++)
        {
            RuneEffect targetEffect = targetRuneData.Effects[index];
            RuneEffect? nextEffect = GetMatchingNextEffect(nextRuneData, targetEffect, index);

            if (!string.IsNullOrEmpty(effectNames))
            {
                effectNames += "\n";
                beforeValues += "\n";
                nextValues += "\n";
            }

            effectNames += GetEffectName(targetEffect);
            beforeValues += GetEffectValueText(targetEffect);
            nextValues += nextEffect.HasValue ? GetEffectValueText(nextEffect.Value) : "-";
        }

        if (runeEffectName_Text != null)
        {
            runeEffectName_Text.text = effectNames;
        }

        if (runeEffectValueBefore_Text != null)
        {
            runeEffectValueBefore_Text.text = beforeValues;
        }

        if (runeEffectValueNext_Text != null)
        {
            runeEffectValueNext_Text.text = nextValues;
        }
    }

    RuneEffect? GetMatchingNextEffect(RuneData nextRuneData, RuneEffect targetEffect, int fallbackIndex)
    {
        if (nextRuneData == null || nextRuneData.Effects == null)
        {
            return null;
        }

        foreach (RuneEffect effect in nextRuneData.Effects)
        {
            if (effect.EffectType == targetEffect.EffectType && effect.SkillId == targetEffect.SkillId)
            {
                return effect;
            }
        }

        if (fallbackIndex >= 0 && fallbackIndex < nextRuneData.Effects.Count)
        {
            return nextRuneData.Effects[fallbackIndex];
        }

        return null;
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
            targetImage.gameObject.SetActive(false);
        }
    }
}
