using System;
using TMPro;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class LanguageList_Button : MonoBehaviour
{
   [SerializeField] private string localeCode = "en";
   [SerializeField] private TMP_Text nativeLabel;

   public Image icon_Flag;
   public Image icon_Check;
   public Image buttonBg;
   public Image countryName;
   public Image countryFlag;
   public Color selectedColor_White;
   public Color unSelectedColor_Black;

   public string LocaleCode => localeCode;
   public event Action<string> LocaleSelected;

   public void ConfigureLanguage(ProjectSLanguageDefinition language)
   {
      localeCode = language.Code;
      name = "Language " + language.Code;
      if (countryFlag != null)
      {
         countryFlag.sprite = string.IsNullOrEmpty(language.FlagResourcePath)
            ? null : Resources.Load<Sprite>(language.FlagResourcePath);
         countryFlag.preserveAspect = true;
         countryFlag.gameObject.SetActive(countryFlag.sprite != null);
      }
      if (countryName != null) countryName.gameObject.SetActive(false);
      var labelObject = new GameObject("Native language", typeof(RectTransform), typeof(TextMeshProUGUI));
      labelObject.transform.SetParent(transform, false);
      var label = labelObject.GetComponent<TMP_Text>();
      nativeLabel = label;
      label.text = language.PickerLabel;
      label.raycastTarget = false;
      label.enableAutoSizing = false;
      label.rectTransform.anchorMin = new Vector2(0, 0);
      label.rectTransform.anchorMax = new Vector2(1, 1);
      label.rectTransform.offsetMin = new Vector2(countryFlag != null && countryFlag.sprite != null ? 105 : 16, 8);
      label.rectTransform.offsetMax = new Vector2(-44, -8);
      var style = UiTextStyle.SetRole(label, UiTextRole.Label);
      style.SetAlignment(TextAlignmentOptions.Center);
      var calibration = style.EditLocale(language.Code);
      calibration.multiline = true; calibration.maximumLines = 2;
      // A native language name keeps its own metrics and glyphs when the rest of
      // the interface changes language, including two-line regional labels.
      style.SetNativeLabelLocale(language.Code);
   }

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

      if (nativeLabel != null)
      {
         var style = nativeLabel.GetComponent<UiTextStyle>();
         style.Configure(selected ? UiTextSurface.Default : UiTextSurface.Light, true);
         style.Apply();
      }
   }
}
