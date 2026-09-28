using TMPro;
using System;
using UnityEngine;

public class BoxUI : MonoBehaviour
{
    public TMP_Text boxLv_Now;//현재 레벨 : Lv.1
    public TMP_Text boxLv_Next;//레벨업 후 레벨 : Lv.2
    public TMP_Text hp_Now;//현재 박스 체력
    public TMP_Text hp_Next;//레벨업 후 박스 체력
    public TMP_Text levelUpCost;//레벨업 비용 텍스트

    [SerializeField] private BoxProgressManager boxProgressManager;
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private Color affordableCostColor = Color.white;
    [SerializeField] private Color insufficientCostColor = Color.red;

    bool isRemoteCommandInFlight;

    private void Awake()
    {
        CacheReferences();
    }

    private void OnEnable()
    {
        CacheReferences();
        SubscribeEvents();
        Refresh();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    private void OnValidate()
    {
        if (Application.isPlaying)
        {
            Refresh();
        }
    }

    public void Refresh()
    {
        CacheReferences();

        if (boxProgressManager == null)
        {
            return;
        }

        int currentLevel = boxProgressManager.Level;
        bool isMaxLevel = boxProgressManager.IsMaxLevel;
        int nextLevel = Mathf.Min(currentLevel + 1, BoxProgressManager.MaxLevel);
        int currentHp = boxProgressManager.MaxHealth;
        int nextHp = BoxProgressManager.GetMaxHealthForLevel(nextLevel);
        int upgradeCost = boxProgressManager.NextUpgradeCost;

        SetText(boxLv_Now, $"Lv.{currentLevel}");
        SetText(boxLv_Next, isMaxLevel ? "MAX" : $"Lv.{nextLevel}");
        SetText(hp_Now, currentHp.ToString("N0"));
        SetText(hp_Next, isMaxLevel ? "MAX" : nextHp.ToString("N0"));
        SetText(levelUpCost, isMaxLevel ? "MAX" : upgradeCost.ToString("N0"));

        RefreshCostColor(upgradeCost, isMaxLevel);
    }

    public async void OnClickLevelUp()
    {
        CacheReferences();

        if (boxProgressManager == null || boxProgressManager.IsMaxLevel)
        {
            Refresh();
            return;
        }

        if (currencyManager == null || !boxProgressManager.CanUpgradeWithGold(currencyManager))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            Refresh();
            return;
        }

        if (RemoteEconomyCoordinator.IsBoxProgressEnabledForCurrentBuild)
        {
            if (isRemoteCommandInFlight)
            {
                return;
            }

            isRemoteCommandInFlight = true;
            try
            {
                RemoteEconomyCommandResult result = await RemoteEconomyCoordinator.GetOrCreate()
                    .UpgradeBoxAsync();
                if (!result.IsSuccess)
                {
                    if (string.Equals(result.ErrorCode, "INSUFFICIENT_GOLD", StringComparison.Ordinal))
                    {
                        ToastMessage.Instance?.ShowNotEnoughCurrency();
                    }
                    else
                    {
                        Debug.LogWarning($"[BoxUI] UpgradeBox was rejected: {result.ErrorCode}", this);
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
            }
            finally
            {
                isRemoteCommandInFlight = false;
                Refresh();
            }

            return;
        }

        if (!boxProgressManager.TryUpgradeWithGold(currencyManager))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            Refresh();
            return;
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Box | PlayerDataDomain.Wallet);
        Refresh();
    }

    public void LevelUp()
    {
        OnClickLevelUp();
    }

    void RefreshCostColor(int upgradeCost, bool isMaxLevel)
    {
        if (levelUpCost == null)
        {
            return;
        }

        bool isInsufficient = !isMaxLevel
            && currencyManager != null
            && currencyManager.Gold < upgradeCost;
        levelUpCost.color = isInsufficient ? insufficientCostColor : affordableCostColor;
    }

    void SubscribeEvents()
    {
        UnsubscribeEvents();

        if (boxProgressManager != null)
        {
            boxProgressManager.ProgressChanged += HandleBoxProgressChanged;
        }

        if (currencyManager != null)
        {
            currencyManager.GoldChanged += HandleGoldChanged;
        }
    }

    void UnsubscribeEvents()
    {
        if (boxProgressManager != null)
        {
            boxProgressManager.ProgressChanged -= HandleBoxProgressChanged;
        }

        if (currencyManager != null)
        {
            currencyManager.GoldChanged -= HandleGoldChanged;
        }
    }

    void HandleBoxProgressChanged(BoxProgressManager manager)
    {
        Refresh();
    }

    void HandleGoldChanged(int gold)
    {
        Refresh();
    }

    void CacheReferences()
    {
        if (boxProgressManager == null)
        {
            boxProgressManager = FindFirstObjectByType<BoxProgressManager>(FindObjectsInactive.Include);
        }

        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        }
    }

    static void SetText(TMP_Text text, string value)
    {
        if (text != null)
        {
            text.text = value;
        }
    }
}
