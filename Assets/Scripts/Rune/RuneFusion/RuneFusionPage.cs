using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RuneFusionPage : MonoBehaviour
{
    enum FusionMode
    {
        WaitingTarget,
        SelectingIngredients
    }

    public Image targetRuneIcon;//강화할 룬의 이미지
    public Button targetRuneIcon_Button;//강화할 룬의 이미지 버튼
    public Image nextRuneIcon;//업그레이드 된 룬의 이미지
    public Image ingredient_1_RuneIcon;
    public Image ingredient_2_RuneIcon;
    public Button fusionButton;
    public TMP_Text fusionCost;


    public RunePageInvenSlot[] runePageInvenSlots;

    [SerializeField] private RuneManager runeManager;

    RunePage ownerRunePage;
    FusionMode mode = FusionMode.WaitingTarget;
    OwnedRuneData targetRune;
    OwnedRuneData ingredientRune1;
    OwnedRuneData ingredientRune2;

    //
    public RuneFusion_Popup runeFusion_Popup;
    [SerializeField] private RuneFusion_ResultPage runeFusion_ResultPage;

    void Awake()
    {
        EnsureReferences();
        BindButtons();
    }

    void OnEnable()
    {
        Open(runeManager, ownerRunePage);
    }

    void OnDestroy()
    {
        if (targetRuneIcon_Button != null)
        {
            targetRuneIcon_Button.onClick.RemoveListener(CancelTargetRune);
        }

        if (fusionButton != null)
        {
            fusionButton.onClick.RemoveListener(FuseRunes);
        }
    }

    public void Open(RuneManager targetRuneManager, RunePage targetOwnerRunePage = null)
    {
        if (targetRuneManager != null)
        {
            runeManager = targetRuneManager;
        }

        if (targetOwnerRunePage != null)
        {
            ownerRunePage = targetOwnerRunePage;
        }

        EnsureReferences();
        BindButtons();
        runeFusion_ResultPage?.Close();
        ResetSelection();
    }

    public void CancelTargetRune()
    {
        ResetSelection();
    }

    public void FuseRunes()
    {
        if (runeManager == null || !IsReadyToFuse())
        {
            return;
        }

        bool didFuse = runeManager.TryFuseRunes(
            targetRune.ownedRuneId,
            ingredientRune1.ownedRuneId,
            ingredientRune2.ownedRuneId,
            out OwnedRuneData resultRune);

        if (!didFuse)
        {
            Refresh();
            return;
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Runes);
        UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, UiAudioFeedback.Begin());
        ownerRunePage?.RunePageRefresh();
        ResetSelection();
        runeFusion_ResultPage?.Open(resultRune != null ? resultRune.runeData : null, runeManager);
    }

    void ResetSelection()
    {
        mode = FusionMode.WaitingTarget;
        targetRune = null;
        ingredientRune1 = null;
        ingredientRune2 = null;
        Refresh();
    }

    void SelectTargetRune(OwnedRuneData ownedRuneData)
    {
        if (runeManager == null || ownedRuneData == null || !runeManager.CanUseAsFusionTarget(ownedRuneData))
        {
            return;
        }

        targetRune = ownedRuneData;
        ingredientRune1 = null;
        ingredientRune2 = null;
        mode = FusionMode.SelectingIngredients;
        Refresh();
    }

    void SelectIngredientRune(OwnedRuneData ownedRuneData)
    {
        if (runeManager == null || targetRune == null || ownedRuneData == null)
        {
            return;
        }

        if (IsSelectedRune(ownedRuneData.ownedRuneId) || !runeManager.CanUseAsFusionIngredient(targetRune.runeData, ownedRuneData))
        {
            return;
        }

        if (ingredientRune1 == null)
        {
            ingredientRune1 = ownedRuneData;
        }
        else if (ingredientRune2 == null)
        {
            ingredientRune2 = ownedRuneData;
        }

        Refresh();
    }

    void Refresh()
    {
        RefreshSelectedRuneIcons();
        RefreshFusionButton();
        RefreshPopup();
        RefreshInventorySlots();
    }

    void RefreshSelectedRuneIcons()
    {
        SetRuneIcon(targetRuneIcon, targetRune != null ? targetRune.runeData : null);
        SetRuneIcon(ingredient_1_RuneIcon, ingredientRune1 != null ? ingredientRune1.runeData : null);
        SetRuneIcon(ingredient_2_RuneIcon, ingredientRune2 != null ? ingredientRune2.runeData : null);

        RuneData nextRuneData = runeManager != null && targetRune != null ? runeManager.GetFusionResultRune(targetRune.runeData) : null;
        SetRuneIcon(nextRuneIcon, nextRuneData);

        if (targetRuneIcon_Button != null)
        {
            targetRuneIcon_Button.interactable = targetRune != null;
        }
    }

    void RefreshFusionButton()
    {
        bool isReady = IsReadyToFuse();
        if (fusionButton != null)
        {
            fusionButton.interactable = isReady;
        }

        if (fusionCost != null)
        {
            fusionCost.text = isReady ? "0" : string.Empty;
        }
    }

    void RefreshPopup()
    {
        if (runeFusion_Popup == null)
        {
            return;
        }

        if (mode == FusionMode.WaitingTarget)
        {
            runeFusion_Popup.RefreshWaiting();
            return;
        }

        RuneData targetRuneData = targetRune != null ? targetRune.runeData : null;
        RuneData nextRuneData = runeManager != null && targetRuneData != null ? runeManager.GetFusionResultRune(targetRuneData) : null;
        runeFusion_Popup.RefreshIngredients(targetRuneData, nextRuneData, runeManager);
    }

    void RefreshInventorySlots()
    {
        if (runeManager == null || runePageInvenSlots == null)
        {
            return;
        }

        runeManager.SortInventoryByEffectType();
        List<RuneInventoryStackData> visibleRuneStacks = BuildVisibleInventoryRuneStacks();

        for (int index = 0; index < runePageInvenSlots.Length; index++)
        {
            RunePageInvenSlot slot = runePageInvenSlots[index];
            if (slot == null)
            {
                continue;
            }

            slot.slotIndex = index;
            RuneInventoryStackData stack = index < visibleRuneStacks.Count ? visibleRuneStacks[index] : null;
            OwnedRuneData ownedRuneData = stack != null ? stack.representativeRune : null;
            int runeCount = stack != null ? stack.count : 0;
            slot.Refresh(
                ownedRuneData,
                runeCount,
                true,
                false,
                (clickedSlot, clickedRuneData) => HandleInventorySlotClicked(clickedSlot, clickedRuneData));
        }
    }

    List<RuneInventoryStackData> BuildVisibleInventoryRuneStacks()
    {
        if (runeManager == null)
        {
            return new List<RuneInventoryStackData>();
        }

        return runeManager.GetInventoryRuneStacks(ownedRuneData =>
        {
            if (ownedRuneData == null || ownedRuneData.runeData == null)
            {
                return false;
            }

            if (mode == FusionMode.WaitingTarget)
            {
                return runeManager.CanUseAsFusionTarget(ownedRuneData);
            }

            return targetRune != null
                && !IsSelectedRune(ownedRuneData.ownedRuneId)
                && runeManager.CanUseAsFusionIngredient(targetRune.runeData, ownedRuneData);
        });
    }

    void HandleInventorySlotClicked(RunePageInvenSlot slot)
    {
        HandleInventorySlotClicked(slot, slot != null ? slot.OwnedRuneData : null);
    }

    void HandleInventorySlotClicked(RunePageInvenSlot slot, OwnedRuneData ownedRuneData)
    {
        if (slot == null || !slot.HasRune || ownedRuneData == null || ownedRuneData.runeData == null)
        {
            return;
        }

        if (mode == FusionMode.WaitingTarget)
        {
            SelectTargetRune(ownedRuneData);
            return;
        }

        SelectIngredientRune(ownedRuneData);
    }

    bool IsReadyToFuse()
    {
        return targetRune != null && ingredientRune1 != null && ingredientRune2 != null;
    }

    bool IsSelectedRune(string ownedRuneId)
    {
        if (string.IsNullOrWhiteSpace(ownedRuneId))
        {
            return false;
        }

        return targetRune != null && string.Equals(targetRune.ownedRuneId, ownedRuneId, StringComparison.Ordinal)
            || ingredientRune1 != null && string.Equals(ingredientRune1.ownedRuneId, ownedRuneId, StringComparison.Ordinal)
            || ingredientRune2 != null && string.Equals(ingredientRune2.ownedRuneId, ownedRuneId, StringComparison.Ordinal);
    }

    void BindButtons()
    {
        if (targetRuneIcon_Button != null)
        {
            targetRuneIcon_Button.onClick.RemoveListener(CancelTargetRune);
            targetRuneIcon_Button.onClick.AddListener(CancelTargetRune);
        }

        if (fusionButton != null)
        {
            fusionButton.onClick.RemoveListener(FuseRunes);
            fusionButton.onClick.AddListener(FuseRunes);
        }
    }

    void EnsureReferences()
    {
        if (runeManager == null)
        {
            runeManager = FindFirstObjectByType<RuneManager>();
        }

        if (runeFusion_Popup == null)
        {
            runeFusion_Popup = GetComponentInChildren<RuneFusion_Popup>(true);
        }

        if (runeFusion_ResultPage == null)
        {
            runeFusion_ResultPage = GetComponentInChildren<RuneFusion_ResultPage>(true);
        }

        if (runeFusion_ResultPage == null)
        {
            runeFusion_ResultPage = FindFirstObjectByType<RuneFusion_ResultPage>(FindObjectsInactive.Include);
        }
    }

    void SetRuneIcon(Image image, RuneData runeData)
    {
        if (image == null)
        {
            return;
        }

        bool hasRune = runeData != null;
        image.gameObject.SetActive(hasRune);
        image.enabled = hasRune;
        image.sprite = hasRune ? GetRuneIcon(runeData) : null;
    }

    Sprite GetRuneIcon(RuneData runeData)
    {
        if (runeData == null)
        {
            return null;
        }

        if (runeData.Icon_128 != null)
        {
            return runeData.Icon_128;
        }

        if (runeData.Icon_Ori != null)
        {
            return runeData.Icon_Ori;
        }

        if (runeData.Icon_64 != null)
        {
            return runeData.Icon_64;
        }

        if (runeData.Icon_256 != null)
        {
            return runeData.Icon_256;
        }

        return runeData.Icon_512;
    }
}
