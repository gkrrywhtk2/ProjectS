using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.UI;

public class SettingUI : MonoBehaviour
{
   public LanguageList_Button[] buttons;
   public TMP_Text languageTitle;
   public TMP_Text selectedLanguageLabel;
   public Image flag;

   [SerializeField] private RectTransform popupPanel;
   [SerializeField, Range(0f, 1f)] private float popupStartScale = 0.85f;
   [SerializeField, Min(0f)] private float popupDuration = 0.3f;

   private Vector3 popupOriginalScale;
   private Tween popupTween;

   private void Awake()
   {
      if (popupPanel != null)
         popupOriginalScale = popupPanel.localScale;
   }

   private void OnEnable()
   {
      if (popupPanel == null)
         return;

      popupTween?.Kill();
      popupPanel.localScale = popupOriginalScale * popupStartScale;
      popupTween = popupPanel.DOScale(popupOriginalScale, popupDuration)
         .SetEase(Ease.OutBack)
         .SetUpdate(true)
         .SetLink(gameObject, LinkBehaviour.KillOnDisable);
   }

   private void OnDisable()
   {
      popupTween?.Kill();
      popupTween = null;

      if (popupPanel != null)
         popupPanel.localScale = popupOriginalScale;
   }

   public void RefreshLanguage(Locale locale)
   {
      string code = locale != null ? locale.Identifier.Code : string.Empty;

      if (buttons != null)
      {
         foreach (var button in buttons)
         {
            if (button != null)
            {
               bool selected = button.LocaleCode == code;
               button.SetSelected(selected);
               if (selected && flag != null && button.countryFlag != null)
                  flag.sprite = button.countryFlag.sprite;
            }
         }
      }

      if (languageTitle != null)
      {
         switch (code)
         {
            case "ko": languageTitle.text = "언어"; break;
            case "ja": languageTitle.text = "言語"; break;
            default: languageTitle.text = "Language"; break;
         }
      }

      if (selectedLanguageLabel != null)
      {
         switch (code)
         {
            case "ko": selectedLanguageLabel.text = "한국어"; break;
            case "ja": selectedLanguageLabel.text = "日本語"; break;
            default: selectedLanguageLabel.text = "English"; break;
         }
      }
   }
}
