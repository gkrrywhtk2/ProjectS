using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SkillFrame_SkillStatus_SkillSelect : MonoBehaviour
{
    public Image bg;
    public Image border;
    public Image icon;
    public TMP_Text level_Text;
    public Image empty;

    public void Refresh(SkillDefinitionSO skillDefinition, int choiceCount)
    {
        if (skillDefinition == null)
        {
            SetEmpty();
            return;
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }

        SetImageActive(empty, false);
        SetImageActive(bg, true);
        SetImageActive(border, true);
        SetTextActive(level_Text, true);

        if (bg != null)
        {
            bg.enabled = true;
            bg.color = NormalizeColor(skillDefinition.IconColor);
        }

        if (border != null)
        {
            border.enabled = true;
            border.color = NormalizeColor(skillDefinition.IconColor);
        }

        if (icon != null)
        {
            icon.sprite = skillDefinition.Icon;
            icon.enabled = true;
            SetImageActive(icon, true);
            icon.color = Color.white;
        }

        if (level_Text != null)
        {
            level_Text.enabled = true;
            level_Text.text = choiceCount.ToString();
        }
    }

    public void SetEmpty()
    {
        SetImageActive(empty, true);
        SetImageActive(bg, false);
        SetImageActive(border, false);
        SetTextActive(level_Text, false);

        if (icon != null)
        {
            icon.sprite = null;
            icon.enabled = false;
            SetImageActive(icon, false);
        }

        if (level_Text != null)
        {
            level_Text.text = string.Empty;
        }

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
        }
    }

    static void SetImageActive(Image image, bool isActive)
    {
        if (image == null)
        {
            return;
        }

        if (isActive)
        {
            image.enabled = true;
        }

        if (image.gameObject.activeSelf != isActive)
        {
            image.gameObject.SetActive(isActive);
        }
    }

    static void SetTextActive(TMP_Text text, bool isActive)
    {
        if (text == null)
        {
            return;
        }

        if (isActive)
        {
            text.enabled = true;
        }

        if (text.gameObject.activeSelf != isActive)
        {
            text.gameObject.SetActive(isActive);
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
