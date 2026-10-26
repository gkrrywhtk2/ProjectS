using System;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class LanguageList_Button : MonoBehaviour
{
   [SerializeField] private string localeCode = "en";

   public Image icon_Flag;
   public Image icon_Check;
   public Image buttonBg;
   public Image countryName;
   public Image countryFlag;
   public Color selectedColor_White;
   public Color unSelectedColor_Black;

   public string LocaleCode => localeCode;
   public event Action<string> LocaleSelected;

   public void SelectLocale()
   {
      string code = ProjectSLanguageCatalog.Load()?.GetReleasedCode(localeCode);
      var locale = code == null ? null : LocalizationSettings.AvailableLocales.GetLocale(code);
      if (locale == null)
      {
         Debug.LogWarning($"No locale is configured for '{localeCode}'.", this);
         return;
      }

      if (LocaleSelected != null)
         LocaleSelected.Invoke(code);
      else
         LocalizationSettings.SelectedLocale = locale;
   }

   public void SetSelected(bool selected)
   {
      if (icon_Check != null)
         icon_Check.gameObject.SetActive(selected);

      if (buttonBg != null)
         buttonBg.color = selected ? unSelectedColor_Black : selectedColor_White;
   }
}
