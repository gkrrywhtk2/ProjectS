using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class MonsterPopupUI : MonoBehaviour
{
   public TMP_Text monsterName;
   public Image monsterIcon;
   public TMP_Text monsterDesc;

   public void Open(MonsterData monsterData)
    {
        Refresh(monsterData);
        gameObject.SetActive(true);
    }

    public void Refresh(MonsterData monsterData)
    {
        if (monsterName != null)
        {
            monsterName.text = monsterData != null ? monsterData.MonsterName : string.Empty;
        }

        if (monsterDesc != null)
        {
            monsterDesc.text = monsterData != null ? monsterData.Description : string.Empty;
        }

        RefreshIcon(monsterData);
    }

    void RefreshIcon(MonsterData monsterData)
    {
        if (monsterIcon == null)
        {
            return;
        }

        Sprite icon = monsterData != null ? monsterData.ProfileImage : null;
        monsterIcon.sprite = icon;
        monsterIcon.enabled = icon != null;
        monsterIcon.preserveAspect = true;
        if (icon != null)
        {
            monsterIcon.SetNativeSize();
        }
    }
}
