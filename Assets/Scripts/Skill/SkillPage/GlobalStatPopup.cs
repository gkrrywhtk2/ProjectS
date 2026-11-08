using TMPro;
using UnityEngine;

public class GlobalStatPopup : MonoBehaviour
{
    [SerializeField] private GlobalStat globalStat;

    public TMP_Text global_ATK_value;
    public TMP_Text Crichance_value;
    public TMP_Text global_CriDmg_value;
    public TMP_Text global_ATKSPD_value;

    void OnEnable()
    {
        Refresh();
    }

    public void Refresh()
    {
        CacheReferences();

        float attackPowerBonus = globalStat != null ? globalStat.PermanentAttackPowerBonus : 0f;
        float criticalChanceBonus = globalStat != null ? globalStat.PermanentCriticalChanceBonus : 0f;
        float criticalDamageBonus = globalStat != null ? globalStat.PermanentCriticalDamageBonus : 0f;
        float attackSpeedBonus = globalStat != null ? globalStat.PermanentAttackSpeedBonus : 0f;

        SetText(global_ATK_value, FormatSignedNumber(attackPowerBonus));
        SetText(Crichance_value, FormatSignedPercent(criticalChanceBonus));
        SetText(global_CriDmg_value, FormatSignedPercent(criticalDamageBonus));
        SetText(global_ATKSPD_value, FormatSignedPercent(attackSpeedBonus));
    }

    void CacheReferences()
    {
        if (globalStat == null)
        {
            globalStat = FindFirstObjectByType<GlobalStat>();
        }
    }

    static void SetText(TMP_Text targetText, string value)
    {
        if (targetText != null)
        {
            targetText.text = value;
        }
    }

    static string FormatNumber(float value)
    {
        return Mathf.Approximately(value, Mathf.Round(value))
            ? Mathf.RoundToInt(value).ToString()
            : value.ToString("F1", ProjectSLocalization.CultureFor());
    }

    static string FormatSignedNumber(float value)
    {
        return $"+{FormatNumber(value)}";
    }

    static string FormatSignedPercent(float value)
    {
        return $"{FormatSignedNumber(value)}%";
    }
}
