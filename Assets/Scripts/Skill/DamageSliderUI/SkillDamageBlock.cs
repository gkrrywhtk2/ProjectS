using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;


public class SkillDamageBlock : MonoBehaviour
{
    public SkillFrame_s skillFrame_S;
    public TMP_Text skillName;
    public TMP_Text damageValue;
    public TMP_Text skillFame_s_lv;
    public TMP_Text damagepercent;
    public Slider damageSlider;

    public void SetData(SkillDefinitionSO skillDefinition, float damage, float percent, int choiceCount)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        if (skillName != null)
        {
            skillName.text = skillDefinition != null
                ? GetLocalizedString(skillDefinition.DisplayName)
                : string.Empty;
        }

        if (damageValue != null)
        {
            damageValue.text = Mathf.RoundToInt(damage).ToString();
        }

        if (damagepercent != null)
        {
            damagepercent.text = $"{percent * 100f:0.#}%";
        }

        if (skillFame_s_lv != null)
        {
            skillFame_s_lv.text = choiceCount.ToString();
        }

        if (damageSlider != null)
        {
            damageSlider.minValue = 0f;
            damageSlider.maxValue = 1f;
            damageSlider.value = Mathf.Clamp01(percent);
        }

        if (skillFrame_S != null)
        {
            skillFrame_S.Init(skillDefinition, null);
        }
    }

    public void SetEmpty()
    {
        if (skillName != null)
        {
            skillName.text = string.Empty;
        }

        if (damageValue != null)
        {
            damageValue.text = string.Empty;
        }

        if (damagepercent != null)
        {
            damagepercent.text = string.Empty;
        }

        if (skillFame_s_lv != null)
        {
            skillFame_s_lv.text = string.Empty;
        }

        if (damageSlider != null)
        {
            damageSlider.value = 0f;
        }

        if (skillFrame_S != null)
        {
            skillFrame_S.SetEmpty();
        }

        if (gameObject.activeSelf)
        {
            gameObject.SetActive(false);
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
}
