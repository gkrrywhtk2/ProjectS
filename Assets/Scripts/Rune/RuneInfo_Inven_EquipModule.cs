using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

public class RuneInfo_Inven_EquipModule : MonoBehaviour
{
   const string RuneTable = "Rune";
   const string EquipKey = "rune.equip";
   const string UnequipKey = "rune.unequip";

   public TMP_Text button_text;
   public CanvasGroup canvasGroup;
   public Button actionButton;

   RuneManager runeManager;
   RunePage runePage;
   Mode mode;
   string heroId;
   int heroLevel;
   int slotIndex;
   string ownedRuneId;

   enum Mode
   {
      None,
      Equip,
      Unequip
   }

   public void InitEquip(RuneManager targetRuneManager, RunePage targetRunePage, string targetHeroId, int targetHeroLevel, OwnedRuneData ownedRuneData)
   {
      runeManager = targetRuneManager;
      runePage = targetRunePage;
      heroId = targetHeroId;
      heroLevel = targetHeroLevel;
      slotIndex = -1;
      ownedRuneId = ownedRuneData != null ? ownedRuneData.ownedRuneId : string.Empty;
      mode = Mode.Equip;

      SetInteractable(runeManager != null && !string.IsNullOrWhiteSpace(heroId) && !string.IsNullOrWhiteSpace(ownedRuneId));
      RefreshButtonText();
      BindButton();
   }

   public void InitUnequip(RuneManager targetRuneManager, RunePage targetRunePage, string targetHeroId, int targetSlotIndex)
   {
      runeManager = targetRuneManager;
      runePage = targetRunePage;
      heroId = targetHeroId;
      heroLevel = 0;
      slotIndex = targetSlotIndex;
      ownedRuneId = string.Empty;
      mode = Mode.Unequip;

      SetInteractable(runeManager != null && !string.IsNullOrWhiteSpace(heroId) && slotIndex >= 0);
      RefreshButtonText();
      BindButton();
   }

   void OnEnable()
   {
      LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
      RefreshButtonText();
   }

   void OnDisable()
   {
      LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
   }

   void BindButton()
   {
      if (actionButton == null)
      {
         actionButton = GetComponent<Button>();
      }

      if (actionButton == null)
      {
         actionButton = GetComponentInChildren<Button>(true);
      }

      if (actionButton == null)
      {
         return;
      }

      actionButton.onClick.RemoveListener(HandleActionClicked);
      actionButton.onClick.AddListener(HandleActionClicked);
   }

   void HandleActionClicked()
   {
      bool success = false;
      switch (mode)
      {
         case Mode.Equip:
            if (runeManager != null && !runeManager.HasAvailableRuneSlot(heroId, heroLevel))
            {
               ToastMessage.Instance?.ShowRuneEquipSlotFull();
               return;
            }

            success = runeManager != null && runeManager.TryEquipRuneToFirstAvailableSlot(heroId, ownedRuneId, heroLevel);
            break;
         case Mode.Unequip:
            success = runeManager != null && runeManager.TryUnequipRune(heroId, slotIndex);
            break;
      }

      if (!success)
      {
         return;
      }

      runePage?.CloseRuneInfoInven();
      runePage?.RunePageRefresh();
   }

   void HandleLocaleChanged(Locale locale)
   {
      RefreshButtonText();
   }

   void RefreshButtonText()
   {
      switch (mode)
      {
         case Mode.Equip:
            SetButtonText(GetLocalizedString(EquipKey, "Equip"));
            break;
         case Mode.Unequip:
            SetButtonText(GetLocalizedString(UnequipKey, "Unequip"));
            break;
         default:
            SetButtonText(string.Empty);
            break;
      }
   }

   static string GetLocalizedString(string key, string fallback)
   {
      if (string.IsNullOrWhiteSpace(key))
      {
         return fallback;
      }

      try
      {
         string localized = LocalizationSettings.StringDatabase.GetLocalizedString(RuneTable, key);
         return string.IsNullOrEmpty(localized) ? fallback : localized;
      }
      catch
      {
         return fallback;
      }
   }

   void SetButtonText(string text)
   {
      if (button_text != null)
      {
         button_text.text = text;
      }
   }

   void SetInteractable(bool isInteractable)
   {
      if (canvasGroup != null)
      {
         canvasGroup.alpha = isInteractable ? 1f : 0.45f;
         canvasGroup.interactable = isInteractable;
         canvasGroup.blocksRaycasts = isInteractable;
      }

      if (actionButton != null)
      {
         actionButton.interactable = isInteractable;
      }
   }

   void OnDestroy()
   {
      if (actionButton != null)
      {
         actionButton.onClick.RemoveListener(HandleActionClicked);
      }
   }
}
