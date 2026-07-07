using UnityEngine;
using UnityEngine.UI;

public class SkillFrame_s : MonoBehaviour
{
    public GameObject empty;//스킬없을때 아이콘
    public GameObject occupied;//스킬 있을때 아이콘
    public Image icon;
    public Image coolTimeSprite;
    public Color white;
    public Color green;
    public Image border;

    ISkillRuntimeManager runtimeManager;

    public void SetEmpty()
    {
        runtimeManager = null;
        SetActiveState(empty, true);
        SetActiveState(occupied, false);

        if (icon != null)
        {
            icon.sprite = null;
        }

        if (coolTimeSprite != null)
        {
            coolTimeSprite.fillAmount = 0f;
        }

        SetBorderColor(white);
    }

    public void Init(SkillDefinitionSO skillDefinition, ISkillRuntimeManager skillRuntimeManager)
    {
        runtimeManager = skillRuntimeManager;
        SetActiveState(empty, false);
        SetActiveState(occupied, true);

        if (icon != null)
        {
            icon.sprite = skillDefinition != null ? skillDefinition.Icon : null;
        }

        RefreshRuntimeState();
    }

    public void Refresh(SkillDefinitionSO skillDefinition)
    {
        runtimeManager = null;

        if (skillDefinition == null)
        {
            SetEmpty();
            return;
        }

        SetActiveState(empty, false);
        SetActiveState(occupied, true);

        if (icon != null)
        {
            icon.sprite = skillDefinition.Icon;
            icon.color = Color.white;
        }

        if (coolTimeSprite != null)
        {
            coolTimeSprite.fillAmount = 0f;
        }

        SetBorderColor(skillDefinition.IconColor);
    }

    public void RefreshRuntimeState()
    {
        if (runtimeManager == null)
        {
            return;
        }

        bool isRunning = runtimeManager.IsSkillRunning;
        SetBorderColor(isRunning ? green : white);

        if (coolTimeSprite == null)
        {
            return;
        }

        if (isRunning)
        {
            coolTimeSprite.fillAmount = 0f;
            return;
        }

        float cooldownDuration = runtimeManager.CooldownDuration;
        if (cooldownDuration <= 0f)
        {
            coolTimeSprite.fillAmount = 0f;
            return;
        }

        coolTimeSprite.fillAmount = Mathf.Clamp01(runtimeManager.CooldownRemaining / cooldownDuration);
    }

    static void SetActiveState(GameObject target, bool isActive)
    {
        if (target != null && target.activeSelf != isActive)
        {
            target.SetActive(isActive);
        }
    }

    void SetBorderColor(Color color)
    {
        if (border != null)
        {
            border.color = color;
        }
    }
}
