using System;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

/// <summary>Controls authored scene objects; never rebuilds their layout at runtime.</summary>
public sealed class EnergyPurchaseUI : MonoBehaviour
{
    [Header("Offer settings")]
    [Min(1)] public int gemCost = 100;
    [Min(1)] public int energyAmount = 20;
    [Min(1)] public int dailyPurchaseLimit = 5;
    [HideInInspector] public int adEnergyAmount = 15;
    [HideInInspector] public int dailyAdLimit = 5;

    [Header("Rewarded ad offer")]
    public RewardedAdButton rewardedAdButton;

    [Header("Scene references")]
    public CurrencyManager currency;
    public GameStateManager gameState;
    public Button purchaseButton;
    public Button adButton;
    public Button closeButton;
    public TMP_Text titleText;
    public TMP_Text amountText;
    public TMP_Text adAmountText;
    public TMP_Text remainingText;
    public TMP_Text adRemainingText;
    public TMP_Text priceText;
    public TMP_Text adButtonText;
    public GameObject priceIcon;

    [Header("Reward_Open (display only)")]
    public MailRewardOpenView rewardOpenView;
    public ItemFrameData rewardFramePrefab;
    public RewardItemData energyReward;

    EnergyPurchaseTransaction transaction;
    bool purchasing;
    bool rewardAwaitingPresentation;
    int rewardCount;
    UiAudioTicket purchaseAudioTicket;
    bool purchaseUsesRemoteStorage;
    TMP_FontAsset numericPriceFont;
    Material numericPriceMaterial;
    double nextRefresh;

    void OnEnable()
    {
        if (Application.isPlaying)
        {
            if (rewardedAdButton != null)
            {
                rewardedAdButton.SetInteractionGuard(CanUseAd);
                rewardedAdButton.Changed += Refresh;
            }
        }
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        if (currency != null)
        {
            currency.GemChanged += OnCurrencyChanged;
            currency.EnergyPurchaseStateChanged += Refresh;
        }
        Refresh();
        rewardedAdButton?.PrepareAd();
    }

    void OnDisable()
    {
        if (rewardedAdButton != null) rewardedAdButton.Changed -= Refresh;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (currency != null)
        {
            currency.GemChanged -= OnCurrencyChanged;
            currency.EnergyPurchaseStateChanged -= Refresh;
        }
    }

    void Update()
    {
        if (Time.unscaledTimeAsDouble >= nextRefresh)
        {
            nextRefresh = Time.unscaledTimeAsDouble + 1;
            Refresh();
        }
#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true) Close();
#else
        if (Input.GetKeyDown(KeyCode.Escape)) Close();
#endif
    }

    void OnApplicationFocus(bool focused)
    {
        if (focused && isActiveAndEnabled) RefreshAdOffer();
    }
    void OnLocaleChanged(Locale _) => Refresh();
    void OnCurrencyChanged(int _) => Refresh();

    public void Open()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Refresh();
    }

    public void Close()
    {
        if (purchasing || AdBusy || (rewardOpenView != null && rewardOpenView.gameObject.activeSelf)) return;
        gameObject.SetActive(false);
    }

    bool AdBusy => rewardedAdButton != null && rewardedAdButton.IsBusy;
    bool AdSavePending => rewardedAdButton != null && rewardedAdButton.HasPendingSave;
    bool AdRewardPending => rewardedAdButton != null && rewardedAdButton.HasPendingReward;
    string Today => DailyDealsCalendar.GetDayKey(currency != null ? currency.ResourceUtcNow : DateTimeOffset.UtcNow);
    bool CanUseAd() => !purchasing && transaction?.HasPendingSave != true
        && !rewardAwaitingPresentation && HasRewardReferences;

    void RefreshAdOffer()
    {
        Refresh();
        rewardedAdButton?.PrepareAd();
    }

    // Preserves authored callers while the button delegates to its reusable component.
    public void WatchAd() => rewardedAdButton?.WatchAd();

    public async void Purchase()
    {
        if (purchasing || AdBusy || AdSavePending || AdRewardPending || !CanPresentReward()) return;
        if (rewardAwaitingPresentation) { PresentReward(); return; }
        purchaseAudioTicket = UiAudioFeedback.Begin();
        purchasing = true;
        Refresh();
        try
        {
            transaction ??= new EnergyPurchaseTransaction(currency, PrepareAsync, SaveAsync,
                () => currency.ResourceUtcNow);
            EnergyPurchaseResult result = BackendSession.UsesGooglePlayTestServerOwnedGem
                ? await transaction.PurchaseServerAsync(gemCost, energyAmount, dailyPurchaseLimit,
                    (cost, amount, limit) => RemoteEconomyCoordinator.GetOrCreate().PurchaseTestEnergyAsync(cost, amount, limit))
                : await transaction.PurchaseAsync(gemCost, energyAmount, dailyPurchaseLimit);
            if (this == null) return;
            switch (result)
            {
                case EnergyPurchaseResult.Success:
                    rewardCount = transaction.GrantedCount;
                    rewardAwaitingPresentation = true;
                    PresentReward();
                    break;
                case EnergyPurchaseResult.InsufficientGems:
                    ToastMessage.Instance?.ShowNotEnoughGem();
                    break;
                case EnergyPurchaseResult.DailyLimitReached:
                    ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseLimit, ToastMessageColorType.Blue);
                    break;
                case EnergyPurchaseResult.StorageLimitReached:
                case EnergyPurchaseResult.Unavailable:
                    ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseUnavailable, ToastMessageColorType.Red);
                    break;
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[EnergyPurchase] Purchase could not finish: " + exception.Message, this);
            if (this != null)
                ToastMessage.Instance?.Show(transaction?.HasPendingSave == true
                    ? ToastMessageMenu.EnergyPurchaseSaveFailed : ToastMessageMenu.EnergyPurchaseUnavailable,
                    ToastMessageColorType.Red);
        }
        finally
        {
            purchasing = false;
            if (this != null) Refresh();
        }
    }

    async Task PrepareAsync()
    {
        if (currency == null) throw new InvalidOperationException("CurrencyManager is not assigned.");
        purchaseUsesRemoteStorage = BackendSession.EconomySnapshot != null || BackendSession.UsesServerOnlyStorage;
        if (purchaseUsesRemoteStorage && !RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
            throw new InvalidOperationException("The backend resource snapshot is not ready.");
        if (purchaseUsesRemoteStorage)
        {
            await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
            RemoteResourceState resources = RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot?.resources
                ?? BackendSession.EconomySnapshot?.resources;
            // Older servers silently discard purchase counters and cap energy.
            if (resources == null || resources.energyPurchaseVersion < 1)
                throw new InvalidOperationException("The server needs the energy-purchase update.");
        }
        await currency.EnsureLoadedAsync();
    }

    async Task SaveAsync()
    {
        if (purchaseUsesRemoteStorage)
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
        else
            await currency.SaveAsync();
    }

    bool HasRewardReferences => currency != null && energyReward != null && rewardFramePrefab != null
        && rewardOpenView != null;
    bool CanPresentReward() => HasRewardReferences && !rewardOpenView.gameObject.activeSelf;

    void PresentReward()
    {
        if (rewardOpenView.Show(new[] { new RewardItemStack(energyReward, rewardCount) }, rewardFramePrefab,
            ProjectS.Audio.SoundId.PurchaseSuccess, purchaseAudioTicket))
            rewardAwaitingPresentation = false;
        else
            ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseUnavailable, ToastMessageColorType.Red);
    }

    public void Refresh()
    {
        if (numericPriceFont == null && priceText != null)
        {
            var authoredStyle = priceText.GetComponent<UiTextStyle>();
            numericPriceFont = authoredStyle != null ? authoredStyle.AuthoredFont : priceText.font;
            numericPriceMaterial = authoredStyle != null ? authoredStyle.AuthoredMaterial : priceText.fontSharedMaterial;
        }
        string dayKey = Today;
        int remaining = currency != null ? currency.GetEnergyPurchasesRemaining(dayKey, dailyPurchaseLimit) : dailyPurchaseLimit;
        bool pending = transaction?.HasPendingSave == true;
        bool showNumericPrice = !purchasing && !pending && !rewardAwaitingPresentation && remaining > 0;
        if (titleText != null) titleText.text = Localized("energy_purchase.title", "에너지 구매");
        if (amountText != null) amountText.text = "x" + energyAmount;
        if (adAmountText != null) adAmountText.text = "x" + (rewardedAdButton != null
            ? rewardedAdButton.GetRewardCount(RewardItemType.Energe) : adEnergyAmount);
        string format = Localized("energy_purchase.remaining", "남은 시도 횟수: {0}");
        if (remainingText != null) remainingText.text = string.Format(format, remaining);
        int adRemaining = rewardedAdButton != null ? rewardedAdButton.RemainingToday : dailyAdLimit;
        if (adRemainingText != null)
        {
            adRemainingText.gameObject.SetActive(rewardedAdButton == null || rewardedAdButton.DailyLimit > 0);
            adRemainingText.text = string.Format(format, adRemaining);
        }
        rewardedAdButton?.Refresh();
        if (priceText != null) priceText.text = purchasing ? Localized("energy_purchase.processing", "처리 중…")
            : pending ? Localized("energy_purchase.retry", "다시 시도")
            : rewardAwaitingPresentation ? Localized("energy_purchase.view_reward", "보상 확인")
            : remaining == 0 ? Localized("energy_purchase.sold_out", "오늘 구매 완료") : "x" + gemCost;
        if (priceText != null)
        {
            if (showNumericPrice)
            {
                priceText.font = numericPriceFont;
                priceText.fontSharedMaterial = numericPriceMaterial;
            }
            UiTextStyle.SetRole(priceText, showNumericPrice ? UiTextRole.Numeric : UiTextRole.Action);
        }
        if (priceIcon != null) priceIcon.SetActive(showNumericPrice);
        if (purchaseButton != null) purchaseButton.interactable = !purchasing && !AdBusy && !AdSavePending && !AdRewardPending && CanPresentReward()
            && (remaining > 0 || pending || rewardAwaitingPresentation);
        if (closeButton != null) closeButton.interactable = !purchasing && !AdBusy;
    }

    static string Localized(string key, string fallback)
    {
        try
        {
            string text = LocalizationSettings.StringDatabase.GetLocalizedString("Shop", key);
            return string.IsNullOrEmpty(text) || text.StartsWith("No translation found") ? fallback : text;
        }
        catch { return fallback; }
    }
}
