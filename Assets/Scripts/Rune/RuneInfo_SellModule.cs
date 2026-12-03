using UnityEngine;
using UnityEngine.UI;

public class RuneInfo_SellModule : MonoBehaviour
{
    public LevelUpCheckUI sellUI;
    public CanvasGroup canvasGroup;
    public Button actionButton;

    RuneManager runeManager;
    RunePage runePage;
    CurrencyManager currencyManager;
    string ownedRuneId;
    RuneData runeData;
    bool isSubmitting;

    public void Init(RuneManager targetRuneManager, RunePage targetRunePage, OwnedRuneData ownedRuneData)
    {
        runeManager = targetRuneManager;
        runePage = targetRunePage;
        ownedRuneId = ownedRuneData != null ? ownedRuneData.ownedRuneId : string.Empty;
        runeData = ownedRuneData != null ? ownedRuneData.runeData : null;

        EnsureReferences();
        sellUI?.Hide();
        SetButtonVisible(true);
        SetInteractable(CanSell());
    }

    public void Clear()
    {
        runeManager = null;
        runePage = null;
        ownedRuneId = string.Empty;
        runeData = null;

        sellUI?.Hide();
        EnsureReferences();
        SetInteractable(false);
        SetButtonVisible(false);
    }

    public void OpenSellUI()
    {
        EnsureReferences();
        if (!CanSell())
        {
            return;
        }

        if (sellUI == null)
        {
            Debug.LogWarning("[RuneInfo_SellModule] Sell confirmation UI reference is missing.", this);
            return;
        }

        sellUI.RefreshSell(
            GetRuneIcon(runeData),
            GetRuneBorderColor(runeData),
            GetSellPrice(runeData),
            ConfirmSell);
    }

    void ConfirmSell()
    {
        if (RemoteEconomyCoordinator.Existing != null && RemoteEconomyCoordinator.Existing.HasPendingRuneFusion)
            return;
        EnsureReferences();
        if (!CanSell())
        {
            return;
        }

        if (RemoteEconomyCoordinator.IsEnabledForCurrentBuild)
        {
            if (!isSubmitting)
            {
                _ = ConfirmRemoteSellAsync();
            }

            return;
        }

        if (currencyManager == null)
        {
            Debug.LogWarning("[RuneInfo_SellModule] CurrencyManager reference is missing.", this);
            return;
        }

        if (runeManager == null || !runeManager.TrySellInventoryRune(ownedRuneId, out int sellPrice))
        {
            return;
        }

        currencyManager.AddGold(sellPrice);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Runes | PlayerDataDomain.Wallet);
        sellUI?.Hide();
        runePage?.CloseRuneInfoInven();
        runePage?.RunePageRefresh();
    }

    async System.Threading.Tasks.Task ConfirmRemoteSellAsync()
    {
        isSubmitting = true;
        SetInteractable(false);

        try
        {
            RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate()
                .SellRuneAsync(ownedRuneId);
            if (!result.IsSuccess)
            {
                Debug.LogWarning(
                    $"[RemoteEconomy] SellRune was not accepted: {result.ErrorCode ?? "unknown_error"}.",
                    this);
                return;
            }

            sellUI?.Hide();
            runePage?.CloseRuneInfoInven();
            runePage?.RunePageRefresh();
        }
        catch (System.Exception exception)
        {
            Debug.LogWarning("[RemoteEconomy] SellRune could not be confirmed.\n" + exception, this);
        }
        finally
        {
            isSubmitting = false;
            SetInteractable(CanSell());
        }
    }

    bool CanSell()
    {
        return runeManager != null
            && runeData != null
            && !string.IsNullOrWhiteSpace(ownedRuneId);
    }

    void EnsureReferences()
    {
        if (actionButton == null)
        {
            actionButton = FindNamedButton("Button_Sell");
        }

        if (actionButton == null)
        {
            actionButton = GetComponent<Button>();
        }

        if (canvasGroup == null)
        {
            canvasGroup = actionButton != null ? actionButton.GetComponent<CanvasGroup>() : null;
        }

        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        if (canvasGroup == null)
        {
            canvasGroup = FindNamedCanvasGroup("Button_Sell");
        }

        if (sellUI == null)
        {
            sellUI = FindFirstObjectByType<LevelUpCheckUI>(FindObjectsInactive.Include);
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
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

        Graphic buttonGraphic = actionButton != null ? actionButton.targetGraphic : null;
        if (canvasGroup == null && buttonGraphic != null)
        {
            Color color = buttonGraphic.color;
            color.a = isInteractable ? 1f : 0.45f;
            buttonGraphic.color = color;
        }
    }

    void SetButtonVisible(bool isVisible)
    {
        if (actionButton != null)
        {
            actionButton.gameObject.SetActive(isVisible);
            return;
        }

        if (canvasGroup != null)
        {
            canvasGroup.gameObject.SetActive(isVisible);
        }
    }

    int GetSellPrice(RuneData targetRuneData)
    {
        return targetRuneData != null ? Mathf.Max(0, targetRuneData.SellPrice) : 0;
    }

    Color GetRuneBorderColor(RuneData targetRuneData)
    {
        return targetRuneData != null && runeManager != null
            ? runeManager.GetRuneGradeColor(targetRuneData.Grade)
            : Color.white;
    }

    Sprite GetRuneIcon(RuneData targetRuneData)
    {
        if (targetRuneData == null)
        {
            return null;
        }

        if (targetRuneData.Icon_128 != null)
        {
            return targetRuneData.Icon_128;
        }

        if (targetRuneData.Icon_Ori != null)
        {
            return targetRuneData.Icon_Ori;
        }

        if (targetRuneData.Icon_64 != null)
        {
            return targetRuneData.Icon_64;
        }

        if (targetRuneData.Icon_256 != null)
        {
            return targetRuneData.Icon_256;
        }

        return targetRuneData.Icon_512;
    }

    Button FindNamedButton(string targetName)
    {
        Button[] buttons = GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            if (button != null && button.gameObject.name == targetName)
            {
                return button;
            }
        }

        return null;
    }

    CanvasGroup FindNamedCanvasGroup(string targetName)
    {
        CanvasGroup[] canvasGroups = GetComponentsInChildren<CanvasGroup>(true);
        foreach (CanvasGroup group in canvasGroups)
        {
            if (group != null && group.gameObject.name == targetName)
            {
                return group;
            }
        }

        return null;
    }
}
