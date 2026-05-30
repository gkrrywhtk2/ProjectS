using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RuneInfo_Inven_EquipModule : MonoBehaviour
{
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
      SetButtonText("Equip");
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
      SetButtonText("Unequip");
      BindButton();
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
