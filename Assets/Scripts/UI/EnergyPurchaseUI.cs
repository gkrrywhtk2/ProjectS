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
#if UNITY_IOS
    const string TestAdUnitId = "ca-app-pub-3940256099942544/1712485313";
#else
    const string TestAdUnitId = "ca-app-pub-3940256099942544/5224354917";
#endif
    static readonly RewardedAdPlacement EnergyAd = new("lobby_energy", TestAdUnitId);

    [Header("Offer settings")]
    [Min(1)] public int gemCost = 100;
    [Min(1)] public int energyAmount = 20;
    [Min(1)] public int dailyPurchaseLimit = 5;
    [Min(1)] public int adEnergyAmount = 15;
    [Min(1)] public int dailyAdLimit = 5;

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
    EnergyPurchaseTransaction adTransaction;
    RemoteGuestBootstrapResult adOwner;
    BackendSessionState adOwnerState;
    ProjectSBackendSettings backendSettings;
    bool purchasing;
    bool adBusy;
    bool rewardFromAd;
    bool rewardAwaitingPresentation;
    int rewardCount;
    bool purchaseUsesRemoteStorage;
    TMP_FontAsset numericPriceFont;
    Material numericPriceMaterial;
    double nextRefresh;

    void OnEnable()
    {
        if (Application.isPlaying)
        {
            backendSettings = ProjectSBackendSettings.LoadFromResources();
            RewardedAdPipeline.Changed += Refresh;
            BackendSession.StateChanged += OnBackendStateChanged;
            if (gameState != null) gameState.StateChanged += OnGameStateChanged;
        }
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        if (currency != null)
        {
            currency.GemChanged += OnCurrencyChanged;
            currency.EnergyPurchaseStateChanged += Refresh;
        }
        Refresh();
        PrepareAd();
    }

    void OnDisable()
    {
        RewardedAdPipeline.Changed -= Refresh;
        BackendSession.StateChanged -= OnBackendStateChanged;
        if (gameState != null) gameState.StateChanged -= OnGameStateChanged;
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
    void OnBackendStateChanged(BackendSessionState _) => RefreshAdOffer();
    void OnGameStateChanged(GameState _) => RefreshAdOffer();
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
        if (purchasing || adBusy || (rewardOpenView != null && rewardOpenView.gameObject.activeSelf)) return;
        gameObject.SetActive(false);
    }

    bool IsLobby => gameState != null && gameState.IsReady
        && !StageEntryLoading.IsVisible && !CombatSessionContext.SuppressLobbyPresentation;

    bool HasAdStorage
    {
        get
        {
            if (PlayerAccountReset.IsBlocking || GuestLoginSession.BlocksRequests) return false;
            if (Application.isEditor && BackendSession.State is BackendSessionState.Bypassed or BackendSessionState.NotStarted)
                return true;
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && (UNITY_ANDROID || UNITY_IOS))
            return backendSettings != null && backendSettings.Environment == "dev"
                && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled
                && BackendSession.EconomySnapshot?.resources?.energyAdVersion >= 1;
#else
            return false;
#endif
        }
    }

    bool IsAdOwnerCurrent => adOwnerState == BackendSession.State
        && ReferenceEquals(adOwner, BackendSession.HandshakeResult);
    bool AdSavePending => adTransaction?.HasPendingSave == true;
    string Today => DailyDealsCalendar.GetDayKey(currency != null ? currency.ResourceUtcNow : DateTimeOffset.UtcNow);
    bool CanLoadAd => this != null && Application.isPlaying && isActiveAndEnabled
        && IsLobby && HasAdStorage && HasRewardReferences
        && !purchasing && !adBusy && !AdSavePending && !rewardAwaitingPresentation
        && transaction?.HasPendingSave != true
        && adEnergyAmount > 0 && currency.NowEnerge <= CurrencyManager.MaxStoredEnergy - adEnergyAmount
        && currency.GetEnergyAdsRemaining(Today, dailyAdLimit) > 0;

    void RefreshAdOffer()
    {
        Refresh();
        PrepareAd();
    }

    void PrepareAd()
    {
        if (CanLoadAd) RewardedAdPipeline.Prepare(EnergyAd, () => CanLoadAd);
    }

    public async void WatchAd()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || !IsLobby || !HasAdStorage
            || adBusy || purchasing || !CanPresentReward() || transaction?.HasPendingSave == true)
            return;

        if (rewardAwaitingPresentation)
        {
            if (rewardFromAd && IsAdOwnerCurrent) PresentReward();
            return;
        }

        bool retryingSave = AdSavePending;
        if (retryingSave && !IsAdOwnerCurrent) { Refresh(); return; }
        if (!retryingSave)
        {
            if (!CanLoadAd) return;
            if (RewardedAdPipeline.GetAvailability(EnergyAd) != RewardedAdAvailability.Ready)
            {
                PrepareAd();
                return;
            }
            adOwner = BackendSession.HandshakeResult;
            adOwnerState = BackendSession.State;
            adTransaction = new EnergyPurchaseTransaction(currency, CheckAdOwnerAsync, SaveAdAsync,
                () => currency.ResourceUtcNow);
        }

        adBusy = true;
        Refresh();
        try
        {
            var result = EnergyPurchaseResult.Unavailable;
            if (retryingSave)
            {
                result = await adTransaction.ClaimAdAsync(adEnergyAmount, dailyAdLimit, Today);
            }
            else
            {
                if (adOwner != null)
                {
                    using var scope = PlayerAccountReset.BeginRequest("save-all", CancellationToken.None, out var token);
                    await RemoteEconomyCoordinator.GetOrCreate().PrepareRewardedEnergyAsync(token);
                }
                await currency.EnsureLoadedAsync();
                if (this == null || !isActiveAndEnabled || !IsLobby || !HasAdStorage || !IsAdOwnerCurrent
                    || currency.NowEnerge > CurrencyManager.MaxStoredEnergy - adEnergyAmount
                    || currency.GetEnergyAdsRemaining(Today, dailyAdLimit) == 0)
                    return;
                int amount = adEnergyAmount;
                int limit = dailyAdLimit;
                await RewardedAdPipeline.TryShowAsync(EnergyAd, async () =>
                {
                    result = await adTransaction.ClaimAdAsync(amount, limit, Today);
                });
            }
            if (this != null && IsAdOwnerCurrent && result == EnergyPurchaseResult.Success)
            {
                rewardCount = adTransaction.GrantedCount;
                rewardFromAd = true;
                rewardAwaitingPresentation = true;
                if (isActiveAndEnabled && IsLobby && CanPresentReward()) PresentReward();
            }
        }
        catch (OperationCanceledException) when (!IsAdOwnerCurrent || !HasAdStorage) { }
        catch (Exception exception)
        {
            Debug.LogWarning("[RewardedAd] Energy reward could not finish: " + exception.Message, this);
        }
        finally
        {
            adBusy = false;
            if (this != null && isActiveAndEnabled) RefreshAdOffer();
        }
    }

    Task CheckAdOwnerAsync()
    {
        if (!IsAdOwnerCurrent || !HasAdStorage || currency == null)
            throw new OperationCanceledException("The rewarded energy account changed.");
        return Task.CompletedTask;
    }

    async Task SaveAdAsync()
    {
        await CheckAdOwnerAsync();
        using var scope = PlayerAccountReset.BeginRequest("save-all", CancellationToken.None, out var token);
        if (adOwner != null)
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.RewardedAd, token);
        else
            await currency.SaveAsync(token);
    }

    public async void Purchase()
    {
        if (purchasing || adBusy || AdSavePending || !CanPresentReward()
            || (rewardAwaitingPresentation && rewardFromAd)) return;
        if (rewardAwaitingPresentation) { PresentReward(); return; }
        purchasing = true;
        Refresh();
        try
        {
            transaction ??= new EnergyPurchaseTransaction(currency, PrepareAsync, SaveAsync,
                () => currency.ResourceUtcNow);
            EnergyPurchaseResult result = await transaction.PurchaseAsync(gemCost, energyAmount, dailyPurchaseLimit);
            if (this == null) return;
            switch (result)
            {
                case EnergyPurchaseResult.Success:
                    rewardCount = transaction.GrantedCount;
                    rewardFromAd = false;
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
        if (rewardOpenView.Show(new[] { new RewardItemStack(energyReward, rewardCount) }, rewardFramePrefab))
            rewardAwaitingPresentation = false;
        else
            ToastMessage.Instance?.Show(ToastMessageMenu.EnergyPurchaseUnavailable, ToastMessageColorType.Red);
    }

    public void Refresh()
    {
        if (!adBusy && adTransaction != null && !IsAdOwnerCurrent)
        {
            adTransaction = null;
            if (rewardFromAd) rewardAwaitingPresentation = false;
        }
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
        if (adAmountText != null) adAmountText.text = "x" + adEnergyAmount;
        string format = Localized("energy_purchase.remaining", "남은 시도 횟수: {0}");
        if (remainingText != null) remainingText.text = string.Format(format, remaining);
        int adRemaining = currency != null ? currency.GetEnergyAdsRemaining(dayKey, dailyAdLimit) : dailyAdLimit;
        if (adRemainingText != null) adRemainingText.text = string.Format(format, adRemaining);
        RefreshAdButton(adRemaining, pending);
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
        if (purchaseButton != null) purchaseButton.interactable = !purchasing && !adBusy && !AdSavePending
            && !(rewardAwaitingPresentation && rewardFromAd) && CanPresentReward()
            && (remaining > 0 || pending || rewardAwaitingPresentation);
        if (closeButton != null) closeButton.interactable = !purchasing && !adBusy;
    }

    void RefreshAdButton(int remaining, bool purchasePending)
    {
        var availability = RewardedAdPipeline.GetAvailability(EnergyAd);
        bool readyForInput = Application.isPlaying && IsLobby && HasAdStorage && CanPresentReward()
            && !purchasing && !adBusy && !purchasePending;
        bool rewardReady = rewardAwaitingPresentation && rewardFromAd;
        bool canWatch = remaining > 0 && adEnergyAmount > 0
            && currency != null && currency.NowEnerge <= CurrencyManager.MaxStoredEnergy - adEnergyAmount;
        if (adButton != null)
            adButton.interactable = readyForInput && (AdSavePending || rewardReady
                || (!rewardAwaitingPresentation && canWatch
                    && availability is not (RewardedAdAvailability.Loading or RewardedAdAvailability.Showing)));
        if (adButtonText == null) return;
        adButtonText.text = adBusy ? Localized("energy_ad.processing", "처리 중…")
            : AdSavePending ? Localized("energy_ad.retry_save", "저장 재시도")
            : rewardReady ? Localized("energy_purchase.view_reward", "보상 확인")
            : !HasAdStorage ? Localized("energy_ad.unavailable", "이용 불가")
            : remaining == 0 ? Localized("energy_ad.limit", "오늘 완료")
            : !canWatch ? Localized("energy_ad.storage", "보관 한도")
            : availability == RewardedAdAvailability.Loading ? Localized("energy_ad.loading", "준비 중…")
            : availability == RewardedAdAvailability.Ready ? Localized("energy_ad.watch", "광고 보기")
            : Localized("energy_ad.reload", "광고 로드");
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
