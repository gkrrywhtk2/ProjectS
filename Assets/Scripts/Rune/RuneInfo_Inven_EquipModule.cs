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
   bool isSubmitting;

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
      if (RemoteEconomyCoordinator.Existing != null && RemoteEconomyCoordinator.Existing.HasPendingRuneFusion)
         return;
      if (RemoteEconomyCoordinator.IsEnabledForCurrentBuild)
      {
         if (!isSubmitting)
         {
            _ = HandleRemoteActionAsync();
         }

         return;
      }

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

      if (!RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
         PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Runes);
      runePage?.CloseRuneInfoInven();
      runePage?.RunePageRefresh();
   }

   async System.Threading.Tasks.Task HandleRemoteActionAsync()
   {
      if (runeManager == null || string.IsNullOrWhiteSpace(heroId))
      {
         return;
      }

      int targetSlotIndex = slotIndex;
      if (mode == Mode.Equip)
      {
         targetSlotIndex = FindFirstAvailableSlot();
         if (targetSlotIndex < 0)
         {
            ToastMessage.Instance?.ShowRuneEquipSlotFull();
            return;
         }
      }

      isSubmitting = true;
      SetInteractable(false);
      try
      {
         RemoteEconomyCommandResult result = mode == Mode.Equip
            ? await RemoteEconomyCoordinator.GetOrCreate().EquipRuneAsync(
               ownedRuneId,
               heroId,
               targetSlotIndex)
            : await RemoteEconomyCoordinator.GetOrCreate().UnequipRuneAsync(
               heroId,
               targetSlotIndex);

         if (!result.IsSuccess)
         {
            Debug.LogWarning(
               $"[RemoteEconomy] {(mode == Mode.Equip ? "EquipRune" : "UnequipRune")} was not accepted: " +
               $"{result.ErrorCode ?? "unknown_error"}.",
               this);
            runePage?.RunePageRefresh();
            return;
         }

         runePage?.CloseRuneInfoInven();
         runePage?.RunePageRefresh();
      }
      catch (System.Exception exception)
      {
         Debug.LogWarning("[RemoteEconomy] Rune equipment change could not be confirmed.\n" + exception, this);
      }
      finally
      {
         isSubmitting = false;
         SetInteractable(runeManager != null && !string.IsNullOrWhiteSpace(heroId));
      }
   }

   int FindFirstAvailableSlot()
   {
      if (runeManager == null)
      {
         return -1;
      }

      for (int candidateSlot = 0; candidateSlot < RuneManager.MaxRuneSlotCount; candidateSlot++)
      {
         if (!runeManager.IsSlotUnlocked(heroLevel, candidateSlot)
            || runeManager.GetEquippedRune(heroId, candidateSlot) != null)
         {
            continue;
         }

         return candidateSlot;
      }

      return -1;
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
