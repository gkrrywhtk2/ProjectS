using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class MonsterPopupUI : MonoBehaviour
{
   public TMP_Text monsterName;
   public Image monsterIcon;
   public TMP_Text monsterDesc;

   MonsterData currentMonster;
   void OnEnable() => LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
   void OnDisable() => LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
   void HandleLocaleChanged(Locale _) => Refresh(currentMonster);

   public void Open(MonsterData monsterData)
    {
        Refresh(monsterData);
        gameObject.SetActive(true);
    }

    public void Refresh(MonsterData monsterData)
    {
        currentMonster = monsterData;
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
