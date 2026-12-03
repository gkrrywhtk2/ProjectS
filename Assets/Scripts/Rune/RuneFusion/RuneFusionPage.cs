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
    bool isSubmitting;
    bool costsReady;
    int costRefreshVersion;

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

    void OnDisable()
    {
        costRefreshVersion++;
        costsReady = false;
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
        if (isActiveAndEnabled && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            costsReady = false;
            RefreshFusionButton();
            _ = LoadFusionCostsAsync(++costRefreshVersion);
        }
    }

    async System.Threading.Tasks.Task LoadFusionCostsAsync(int version)
    {
        try
        {
            int[] costs = await RemoteEconomyCoordinator.GetOrCreate().LoadRuneFusionCostsAsync();
            if (this != null && isActiveAndEnabled && version == costRefreshVersion)
            {
                ServerBalanceCache.ApplyRuneFusionGold(costs);
                costsReady = true;
            }
        }
        catch (Exception exception)
        {
            if (this != null && version == costRefreshVersion)
            {
                BackendServiceControlOverlay.ShowRequestFailure(exception, false);
                Debug.LogWarning("[RuneFusion] Could not load fusion costs.\n" + exception, this);
            }
        }
        finally { if (this != null && version == costRefreshVersion) RefreshFusionButton(); }
    }

    public void CancelTargetRune()
    {
        ResetSelection();
    }

    public void FuseRunes()
    {
        if (runeManager == null || isSubmitting || !RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        var coordinator = RemoteEconomyCoordinator.GetOrCreate();
        if (!coordinator.HasPendingRuneFusion && (!costsReady || !IsReadyToFuse())) return;
        _ = SaveFusionAsync(coordinator);
    }

    async System.Threading.Tasks.Task SaveFusionAsync(RemoteEconomyCoordinator coordinator)
    {
        isSubmitting = true;
        RefreshFusionButton();
        try
        {
            OwnedRuneData resultRune;
            using (PlayLoading.BeginBackendRequest())
            {
                if (!coordinator.HasPendingRuneFusion)
                {
                    if (targetRune == null || targetRune.runeData == null
                        || !ServerBalanceCache.TryGetRuneFusionGold((int)targetRune.runeData.Grade, out int displayedCost)) return;
                    string targetId = targetRune.ownedRuneId;
                    string firstId = ingredientRune1.ownedRuneId;
                    string secondId = ingredientRune2.ownedRuneId;
                    int level = (int)targetRune.runeData.Grade;
                    int[] costs = await coordinator.LoadRuneFusionCostsAsync();
                    if (this == null || !isActiveAndEnabled || !IsReadyToFuse()
                        || targetRune.ownedRuneId != targetId || ingredientRune1.ownedRuneId != firstId
                        || ingredientRune2.ownedRuneId != secondId) return;
                    ServerBalanceCache.ApplyRuneFusionGold(costs);
                    if (!ServerBalanceCache.TryGetRuneFusionGold(level, out int currentCost)
                        || currentCost != displayedCost) return; // Show the refreshed price before accepting it.
                    var wallet = FindFirstObjectByType<CurrencyManager>();
                    if (wallet == null || wallet.Gold < currentCost)
                    {
                        ToastMessage.Instance?.ShowNotEnoughCurrency();
                        return;
                    }
                    if (!coordinator.BeginRuneFusion(targetId, firstId, secondId, currentCost)) return;
                }
                resultRune = await coordinator.SavePendingRuneFusionAsync();
            }
            if (resultRune == null || this == null) return;
            ownerRunePage?.RunePageRefresh();
            ResetSelection();
            if (isActiveAndEnabled)
            {
                UiAudioFeedback.Present(ProjectS.Audio.SoundId.UpgradeSuccess, UiAudioFeedback.Begin());
                runeFusion_ResultPage?.Open(resultRune.runeData, runeManager);
            }
        }
        catch (Exception exception)
        {
            BackendServiceControlOverlay.ShowRequestFailure(exception, true);
            Debug.LogWarning("[RuneFusion] Fusion has not been confirmed; retry the pending save.\n" + exception, this);
            if (this != null && !coordinator.HasPendingRuneFusion) ResetSelection();
        }
        finally
        {
            isSubmitting = false;
            if (this != null) Refresh();
        }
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
        var coordinator = RemoteEconomyCoordinator.Existing;
        bool pending = coordinator != null && coordinator.HasPendingRuneFusion;
        int cost = pending ? coordinator.PendingRuneFusionGoldCost : 0;
        bool hasCost = pending || targetRune?.runeData != null
            && ServerBalanceCache.TryGetRuneFusionGold((int)targetRune.runeData.Grade, out cost);
        bool isReady = !isSubmitting && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled
            && (pending || costsReady && IsReadyToFuse() && hasCost);
        if (fusionButton != null)
        {
            fusionButton.interactable = isReady;
        }

        if (fusionCost != null)
        {
            fusionCost.text = (pending || costsReady && IsReadyToFuse() && hasCost) ? cost.ToString("N0") : string.Empty;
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
        if (isSubmitting || RemoteEconomyCoordinator.Existing != null && RemoteEconomyCoordinator.Existing.HasPendingRuneFusion
            || slot == null || !slot.HasRune || ownedRuneData == null || ownedRuneData.runeData == null)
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
