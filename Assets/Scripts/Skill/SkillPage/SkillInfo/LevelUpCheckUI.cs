using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class LevelUpCheckUI : MonoBehaviour
{
    public Image LevelUpCheckUI_icon;
    public Image LevelUpCheckUI_border;
    public TMP_Text LevelUpCheckUI_exp;
    public TMP_Text LevelUpCheckUI_gold;
    public Button LevelUpCheckUI_Confirm;

    Action confirmed;

    void OnDisable()
    {
        UnbindConfirm();
    }

    public void Refresh(
        Sprite icon,
        Color borderColor,
        int currentExp,
        int requiredExp,
        int currentGold,
        int requiredGold,
        Action confirmedCallback)
    {
        gameObject.SetActive(true);

        if (LevelUpCheckUI_icon != null)
        {
            LevelUpCheckUI_icon.sprite = icon;
        }

        if (LevelUpCheckUI_border != null)
        {
            LevelUpCheckUI_border.color = borderColor;
        }

        if (LevelUpCheckUI_exp != null)
        {
            LevelUpCheckUI_exp.text = $"{Mathf.Max(1, requiredExp)}";
        }

        if (LevelUpCheckUI_gold != null)
        {
            LevelUpCheckUI_gold.text = $"{requiredGold}";
        }

        confirmed = confirmedCallback;
        if (LevelUpCheckUI_Confirm != null)
        {
            LevelUpCheckUI_Confirm.onClick.RemoveListener(Confirm);
            LevelUpCheckUI_Confirm.onClick.AddListener(Confirm);
        }
    }

    /// <summary>Gold-only confirmation (the experience cell is left empty), e.g. for hero level-up.</summary>
    public void RefreshGoldCost(
        Sprite icon,
        Color borderColor,
        int requiredGold,
        Action confirmedCallback)
    {
        RefreshSell(icon, borderColor, requiredGold, confirmedCallback);
    }

    public void RefreshSell(
        Sprite icon,
        Color borderColor,
        int sellGold,
        Action confirmedCallback)
    {
        gameObject.SetActive(true);

        if (LevelUpCheckUI_icon != null)
        {
            LevelUpCheckUI_icon.sprite = icon;
        }

        if (LevelUpCheckUI_border != null)
        {
            LevelUpCheckUI_border.color = borderColor;
        }

        if (LevelUpCheckUI_exp != null)
        {
            LevelUpCheckUI_exp.text = string.Empty;
        }

        if (LevelUpCheckUI_gold != null)
        {
            LevelUpCheckUI_gold.text = $"{Mathf.Max(0, sellGold)}";
        }

        confirmed = confirmedCallback;
        if (LevelUpCheckUI_Confirm != null)
        {
            LevelUpCheckUI_Confirm.onClick.RemoveListener(Confirm);
            LevelUpCheckUI_Confirm.onClick.AddListener(Confirm);
        }
    }

    void Confirm()
    {
        confirmed?.Invoke();
    }

    public void Hide()
    {
        UnbindConfirm();
        gameObject.SetActive(false);
    }

    void UnbindConfirm()
    {
        if (LevelUpCheckUI_Confirm != null)
        {
            LevelUpCheckUI_Confirm.onClick.RemoveListener(Confirm);
        }

        confirmed = null;
    }
}
