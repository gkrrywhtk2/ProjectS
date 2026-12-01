using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;

[DisallowMultipleComponent, RequireComponent(typeof(Button))]
public sealed class RewardedAdButton : MonoBehaviour
{
    [Header("Ad placement")]
    [SerializeField] string placementId;
    [SerializeField] bool connectButtonAutomatically = true;

    [Header("Rewards and daily limit (0 = unlimited)")]
    [SerializeField] RewardItemStack[] rewards = Array.Empty<RewardItemStack>();
    [SerializeField, Min(0)] int dailyLimit = 5;

    [Header("Cooldown (0 = none)")]
    [SerializeField, Min(0)] int cooldownSeconds;
    [SerializeField] TMP_Text cooldownLabel;

    [Header("Scene references")]
    [SerializeField] Button button;
    [SerializeField] CurrencyManager currency;
    [SerializeField] GameStateManager gameState;
    [SerializeField] ResultRewardGrantService rewardGrantService;

    [Header("Optional presentation")]
    [SerializeField] TMP_Text buttonText;
    [SerializeField] MailRewardOpenView rewardOpenView;
    [SerializeField] ItemFrameData rewardFramePrefab;
    [SerializeField] CanvasGroup exhaustedVisual;
    [SerializeField, Range(0f, 1f)] float exhaustedAlpha = 0.45f;

    static RewardedAdButton claimOwner;
    static event Action ClaimStateChanged;
    RewardedAdPlacement placement;
    ProjectSBackendSettings backendSettings;
    RemoteGuestBootstrapResult account;
    BackendSessionState accountState;
    RewardedAdClaimTransaction transaction;
    RewardItemStack[] earnedRewards;
    Func<bool> interactionGuard;
    Func<IReadOnlyList<RewardItemStack>> rewardProvider;
    Func<IReadOnlyList<RewardItemStack>, bool> rewardPresenter;
    bool rewardAwaitingPresentation;
    UiAudioTicket rewardAudioTicket;
    Coroutine resetTimer;
    Coroutine cooldownTimer;
    int shownCooldown = -1;
    string cooldownRestoreText;

    public event Action Changed;
    public string PlacementId => placementId;
    public int DailyLimit => dailyLimit;
    public int CooldownSeconds => cooldownSeconds;
    public int CooldownRemaining => currency != null && cooldownSeconds > 0
        ? currency.GetRewardedAdCooldownRemainingSeconds(placementId, cooldownSeconds) : 0;
    public IReadOnlyList<RewardItemStack> Rewards => rewards;
    public bool IsBusy { get; private set; }
    public bool HasPendingSave => transaction?.HasPendingSave == true;
    public bool HasPendingReward => rewardAwaitingPresentation && IsAccountCurrent;
    public bool CanSkipAd => RewardedAdEntitlements.CanSkipAd(placementId);
    public int RemainingToday => currency != null
        ? currency.GetRewardedAdsRemaining(placementId, Today, dailyLimit) : dailyLimit;
    string Today => DailyDealsCalendar.GetDayKey(currency != null ? currency.ResourceUtcNow : DateTimeOffset.UtcNow);
    bool IsAccountCurrent => accountState == BackendSession.State && ReferenceEquals(account, BackendSession.HandshakeResult);
    bool HasOtherClaim => !ReferenceEquals(claimOwner, null) && claimOwner != this;
    bool IsLobby => gameState != null && gameState.IsReady && !StageEntryLoading.IsVisible
        && !CombatSessionContext.SuppressLobbyPresentation;
    bool CanPresentReward => rewardOpenView == null || !rewardOpenView.gameObject.activeSelf;
    bool CanStart => CanStartIgnoringCooldown && CooldownRemaining == 0;
    bool CanStartIgnoringCooldown => this != null && Application.isPlaying && isActiveAndEnabled && IsLobby
        && HasStorage && !IsBusy && !HasOtherClaim && !HasPendingSave && !HasPendingReward
        && CanPresentReward && (interactionGuard?.Invoke() ?? true)
        && currency != null && rewardGrantService != null && HasValidConfiguration
        && (CanSkipAd || HasAdUnitId)
        && currency.CanRecordRewardedAdClaim(placementId, Today, dailyLimit)
        && (rewardProvider != null || RewardsFit(rewards));
    public bool CanInteract => this != null && Application.isPlaying && isActiveAndEnabled && IsLobby
        && HasStorage && !IsBusy && !HasOtherClaim && CanPresentReward
        && (interactionGuard?.Invoke() ?? true)
        && (HasPendingSave || HasPendingReward || (CanStart && (CanSkipAd
            || RewardedAdPipeline.GetAvailability(Placement) is not
                (RewardedAdAvailability.Loading or RewardedAdAvailability.Showing))));
    bool HasAdUnitId => !string.IsNullOrWhiteSpace(Placement.AdUnitId);
    bool HasValidConfiguration => RewardedAdClaimTransaction.IsValidPlacementId(placementId)
        && dailyLimit >= 0 && dailyLimit <= CurrencyManager.MaxStoredEnergy
        && cooldownSeconds >= 0 && cooldownSeconds <= 86400
        && (rewardOpenView == null || rewardFramePrefab != null)
        && (rewardProvider != null || (rewards != null && rewards.Length > 0 && rewards.All(reward => reward.IsValid
            && reward.Item.ItemType != RewardItemType.PlayerExp)));

    bool HasStorage
    {
        get
        {
            if (PlayerAccountReset.IsBlocking || GuestLoginSession.BlocksRequests) return false;
            if (Application.isEditor && BackendSession.State is BackendSessionState.Bypassed or BackendSessionState.NotStarted)
                return true;
            var resources = BackendSession.EconomySnapshot?.resources;
            return backendSettings != null && (backendSettings.Environment == "dev" || backendSettings.Environment == "live")
                && RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled && resources?.energyAdVersion >= 1
                && (placementId == CurrencyManager.EnergyAdPlacementId || resources.rewardedAdVersion >= 1);
        }
    }

    RewardedAdPlacement Placement
    {
        get
        {
            string unit = RewardedAdSettings.Load()?.ActiveAdUnitId;
            if (placement == null || placement.Id != placementId || placement.AdUnitId != unit)
                placement = new RewardedAdPlacement(placementId, unit);
            return placement;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetRuntime() { claimOwner = null; ClaimStateChanged = null; }

    void Reset() => ResolveReferences();
    void Awake() => ResolveReferences();

    void ResolveReferences()
    {
        if (button == null) button = GetComponent<Button>();
        if (currency == null) currency = FindFirstObjectByType<CurrencyManager>(FindObjectsInactive.Include);
        if (gameState == null) gameState = FindFirstObjectByType<GameStateManager>(FindObjectsInactive.Include);
        if (rewardGrantService == null)
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>(FindObjectsInactive.Include);
    }

    void OnEnable()
    {
        backendSettings = ProjectSBackendSettings.LoadFromResources();
        if (connectButtonAutomatically && button != null) button.onClick.AddListener(WatchAd);
        ClaimStateChanged += RefreshAndNotify;
        RewardedAdPipeline.Changed += RefreshAndNotify;
        RewardedAdEntitlements.Changed += OnEntitlementsChanged;
        BackendSession.StateChanged += OnAccountChanged;
        LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged;
        if (gameState != null) gameState.StateChanged += OnGameStateChanged;
        if (currency != null)
        {
            currency.RewardedAdStateChanged += RefreshAndNotify;
            currency.GoldChanged += OnCurrencyChanged;
            currency.GemChanged += OnCurrencyChanged;
            currency.NormalKeyChanged += OnCurrencyChanged;
            currency.EpicKeyChanged += OnCurrencyChanged;
            currency.DungeonKeyChanged += OnCurrencyChanged;
            currency.EnergeChanged += OnEnergyChanged;
        }
        DiscardStaleClaim();
        Refresh();
        TryPresentPendingReward();
        PrepareAd();
        if (Application.isPlaying) resetTimer = StartCoroutine(RefreshAtDailyReset());
    }

    void OnDisable()
    {
        if (resetTimer != null) { StopCoroutine(resetTimer); resetTimer = null; }
        if (cooldownTimer != null) { StopCoroutine(cooldownTimer); cooldownTimer = null; }
        RestoreCooldownLabel();
        if (button != null) button.onClick.RemoveListener(WatchAd);
        ClaimStateChanged -= RefreshAndNotify;
        RewardedAdPipeline.Changed -= RefreshAndNotify;
        RewardedAdEntitlements.Changed -= OnEntitlementsChanged;
        BackendSession.StateChanged -= OnAccountChanged;
        LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged;
        if (gameState != null) gameState.StateChanged -= OnGameStateChanged;
        if (currency != null)
        {
            currency.RewardedAdStateChanged -= RefreshAndNotify;
            currency.GoldChanged -= OnCurrencyChanged;
            currency.GemChanged -= OnCurrencyChanged;
            currency.NormalKeyChanged -= OnCurrencyChanged;
            currency.EpicKeyChanged -= OnCurrencyChanged;
            currency.DungeonKeyChanged -= OnCurrencyChanged;
            currency.EnergeChanged -= OnEnergyChanged;
        }
    }

    void OnDestroy()
    {
        if (!IsBusy && ReferenceEquals(claimOwner, this))
        {
            claimOwner = null;
            ClaimStateChanged?.Invoke();
        }
    }

    public void Configure(string id, RewardItemStack[] items, int limit)
    {
        placementId = id;
        rewards = items?.ToArray() ?? Array.Empty<RewardItemStack>();
        dailyLimit = limit;
        Refresh();
    }

    public void SetInteractionGuard(Func<bool> guard) => interactionGuard = guard;

    public void SetRewardSource(Func<IReadOnlyList<RewardItemStack>> provider,
        Func<IReadOnlyList<RewardItemStack>, bool> presenter)
    {
        rewardProvider = provider;
        rewardPresenter = presenter;
        Refresh();
    }

    public void TryPresentPendingReward()
    {
        if (HasPendingReward && isActiveAndEnabled && IsLobby && CanPresentReward
            && (interactionGuard?.Invoke() ?? true)) PresentReward();
    }
    public int GetRewardCount(RewardItemType type)
    {
        long total = 0;
        if (rewards != null)
            foreach (RewardItemStack reward in rewards)
                if (reward.IsValid && reward.Item.ItemType == type) total += reward.Count;
        return (int)Math.Min(int.MaxValue, total);
    }

    public void PrepareAd()
    {
        if (!CanSkipAd && CanStart) RewardedAdPipeline.Prepare(Placement, () => !CanSkipAd && CanStart);
    }

    public async void WatchAd()
    {
        try { await WatchAdAsync(); }
        catch (OperationCanceledException) when (!IsAccountCurrent || !HasStorage) { }
        catch (Exception exception)
        {
            Debug.LogWarning($"[RewardedAd] {placementId} could not finish: {exception.Message}", this);
            if (this != null) ToastMessage.Instance?.Show(HasPendingSave
                ? ToastMessageMenu.EnergyPurchaseSaveFailed : ToastMessageMenu.EnergyPurchaseUnavailable,
                ToastMessageColorType.Red);
        }
    }

    public async Task WatchAdAsync()
    {
        DiscardStaleClaim();
        if (!CanInteract) return;
        if (HasPendingReward) { PresentReward(); return; }
        if (!HasPendingSave && !CanSkipAd
            && RewardedAdPipeline.GetAvailability(Placement) != RewardedAdAvailability.Ready)
        { PrepareAd(); return; }

        claimOwner = this;
        IsBusy = true;
        ClaimStateChanged?.Invoke();
        try
        {
            if (HasPendingSave)
                await transaction.ClaimAsync();
            else
            {
                rewardAudioTicket = UiAudioFeedback.Begin();
                account = BackendSession.HandshakeResult;
                accountState = BackendSession.State;
                string earnedPlacement = placementId;
                int earnedLimit = dailyLimit;
                int earnedCooldown = cooldownSeconds;
                var source = rewardProvider;
                var fixedRewards = rewards?.ToArray();
                if (account != null)
                {
                    using var scope = PlayerAccountReset.BeginRequest("save-all", CancellationToken.None, out var token);
                    await RemoteEconomyCoordinator.GetOrCreate().PrepareRewardedAdAsync(token);
                }
                await currency.EnsureLoadedAsync();
                CheckAccount();
                if (this == null || !isActiveAndEnabled || !IsLobby || !HasStorage
                    || !CanPresentReward || !(interactionGuard?.Invoke() ?? true)) return;
                // Recheck ownership after account/currency preparation, before committing either route.
                bool skipAd = CanSkipAd;
                if (!skipAd && RewardedAdPipeline.GetAvailability(Placement) != RewardedAdAvailability.Ready) return;
                // Freeze one result for either route. Save retries never roll or consume another viewing.
                earnedRewards = source != null ? source()?.ToArray() : fixedRewards;
                if (!RewardsFit(earnedRewards) || !rewardGrantService.CanGrant(earnedRewards)) return;

                transaction = new RewardedAdClaimTransaction(() =>
                {
                    CheckAccount();
                    if (skipAd && !CanSkipAd)
                        throw new OperationCanceledException("The ad-removal entitlement changed.");
                    return Task.CompletedTask;
                }, () =>
                {
                    string day = Today;
                    if (!RewardsFit(earnedRewards) || !rewardGrantService.CanGrant(earnedRewards)
                        || !currency.CanRecordRewardedAdClaim(earnedPlacement, day, earnedLimit)
                        || currency.GetRewardedAdCooldownRemainingSeconds(earnedPlacement, earnedCooldown) > 0) return false;
                    if (!rewardGrantService.TryGrant(earnedRewards, requestSave: false)) return false;
                    if (!currency.TryRecordRewardedAdClaim(earnedPlacement, day, earnedLimit))
                        throw new InvalidOperationException("The ad claim changed during reward granting.");
                    return true;
                }, SaveAsync);
                if (skipAd) await transaction.ClaimAsync();
                else await RewardedAdPipeline.TryShowAsync(Placement, async () => { await transaction.ClaimAsync(); });
            }
            if (transaction?.IsCompleted == true && IsAccountCurrent && this != null)
            {
                rewardAwaitingPresentation = rewardPresenter != null || rewardOpenView != null;
                if (isActiveAndEnabled && IsLobby && CanPresentReward) PresentReward();
            }
        }
        finally
        {
            IsBusy = false;
            if (!HasPendingSave || !IsAccountCurrent || this == null) claimOwner = null;
            ClaimStateChanged?.Invoke();
            if (this != null && isActiveAndEnabled) { RefreshAndNotify(); PrepareAd(); }
        }
    }

    void CheckAccount()
    {
        if (!IsAccountCurrent || currency == null || !HasStorage)
            throw new OperationCanceledException("The rewarded ad account changed.");
    }
    async Task SaveAsync()
    {
        CheckAccount();
        using var scope = PlayerAccountReset.BeginRequest("save-all", CancellationToken.None, out var token);
        if (account != null)
            await RemoteEconomyCoordinator.GetOrCreate().SaveAllAtTriggerAsync(RemotePlayerSnapshotSaveTrigger.RewardedAd, token);
        else
        {
            PlayerDataOperationResult result = await PlayerDataCoordinator.GetOrCreate().SaveAsync(PlayerDataDomain.All, token);
            if (!result.IsSuccess) throw result.Exception ?? new InvalidOperationException("Could not save ad rewards.");
        }
    }

    bool RewardsFit(IReadOnlyList<RewardItemStack> items)
    {
        if (currency == null || items == null || items.Count == 0) return false;
        long gold = currency.Gold, gems = currency.Gem, energy = currency.NowEnerge;
        long normalKeys = currency.NormalKey, epicKeys = currency.EpicKey, dungeonKeys = currency.DungeonKey;
        foreach (RewardItemStack item in items)
        {
            if (!item.IsValid || item.Item.ItemType == RewardItemType.PlayerExp) return false;
            switch (item.Item.ItemType)
            {
                case RewardItemType.Gold: gold += item.Count; break;
                case RewardItemType.Gem: gems += item.Count; break;
                case RewardItemType.Energe: energy += item.Count; break;
                case RewardItemType.NormalKey: normalKeys += item.Count; break;
                case RewardItemType.EpicKey: epicKeys += item.Count; break;
                case RewardItemType.DungeonKey: dungeonKeys += item.Count; break;
            }
        }
        return gold <= 1_000_000_000 && gems <= 1_000_000_000 && energy <= CurrencyManager.MaxStoredEnergy
            && normalKeys <= 1_000_000_000 && epicKeys <= 1_000_000_000 && dungeonKeys <= 1_000_000_000;
    }

    void PresentReward()
    {
        if (rewardAwaitingPresentation && rewardPresenter != null)
        {
            if (rewardPresenter(earnedRewards)) rewardAwaitingPresentation = false;
            return;
        }
        if (rewardAwaitingPresentation && rewardOpenView != null && rewardFramePrefab != null
            && rewardOpenView.Show(earnedRewards, rewardFramePrefab, audioTicket: rewardAudioTicket)) rewardAwaitingPresentation = false;
    }

    void DiscardStaleClaim()
    {
        if (IsBusy || transaction == null || IsAccountCurrent) return;
        transaction = null;
        earnedRewards = null;
        rewardAwaitingPresentation = false;
        if (ReferenceEquals(claimOwner, this)) claimOwner = null;
    }

    void OnAccountChanged(BackendSessionState _) { DiscardStaleClaim(); RefreshAndNotify(); PrepareAd(); }
    void OnEntitlementsChanged() { RefreshAndNotify(); PrepareAd(); }
    void OnGameStateChanged(GameState _) { RefreshAndNotify(); PrepareAd(); }
    void OnLocaleChanged(Locale _) => RefreshAndNotify();
    void OnCurrencyChanged(int _) => RefreshAndNotify();
    void OnEnergyChanged(int _, int __) => RefreshAndNotify();
    void OnApplicationFocus(bool focused) { if (focused && isActiveAndEnabled) { RefreshAndNotify(); PrepareAd(); } }
    void RefreshAndNotify() { Refresh(); Changed?.Invoke(); }

    IEnumerator RefreshAtDailyReset()
    {
        while (true)
        {
            DateTimeOffset now = currency != null ? currency.ResourceUtcNow : DateTimeOffset.UtcNow;
            yield return new WaitForSecondsRealtime((float)Math.Max(1, DailyDealsCalendar.GetTimeUntilNextReset(now).TotalSeconds));
            RefreshAndNotify();
            PrepareAd();
        }
    }

    IEnumerator TickCooldown()
    {
        var wait = new WaitForSecondsRealtime(1f);
        bool prepared = false;
        while (true)
        {
            int remaining = CooldownRemaining;
            if (remaining <= 0) break;
            if (remaining != shownCooldown) ApplyCooldownLabel(remaining);
            if (!prepared && remaining <= 60)
            {
                prepared = true;
                if (!CanSkipAd && CanStartIgnoringCooldown)
                    RewardedAdPipeline.Prepare(Placement, () => !CanSkipAd && CanStartIgnoringCooldown);
            }
            yield return wait;
        }
        cooldownTimer = null;
        RefreshAndNotify();
        PrepareAd();
    }

    void ApplyCooldownLabel(int remaining)
    {
        shownCooldown = remaining;
        string text = FormatCooldown(remaining);
        if (buttonText != null) buttonText.text = text;
        if (cooldownLabel == null) return;
        if (cooldownRestoreText == null)
        {
            cooldownRestoreText = cooldownLabel.text ?? string.Empty;
            if (cooldownLabel.TryGetComponent(out LocalizeStringEvent localized)) localized.enabled = false;
        }
        cooldownLabel.text = text;
    }

    void RestoreCooldownLabel()
    {
        shownCooldown = -1;
        if (cooldownLabel == null || cooldownRestoreText == null) return;
        if (cooldownLabel.TryGetComponent(out LocalizeStringEvent localized))
        {
            localized.enabled = true;
            localized.RefreshString();
        }
        else cooldownLabel.text = cooldownRestoreText;
        cooldownRestoreText = null;
    }

    static string FormatCooldown(int seconds)
        => seconds >= 3600
            ? $"{seconds / 3600}:{seconds % 3600 / 60:00}:{seconds % 60:00}"
            : $"{seconds / 60:00}:{seconds % 60:00}";

    public void Refresh()
    {
        DiscardStaleClaim();
        int cooldown = Application.isPlaying && isActiveAndEnabled ? CooldownRemaining : 0;
        bool pending = HasPendingSave || HasPendingReward;
        if (button != null) button.interactable = CanInteract;
        if (exhaustedVisual != null)
            exhaustedVisual.alpha = (RemainingToday == 0 || cooldown > 0) && !pending ? exhaustedAlpha : 1f;
        if (cooldown > 0 && !pending)
        {
            if (cooldown != shownCooldown) ApplyCooldownLabel(cooldown);
            if (cooldownTimer == null) cooldownTimer = StartCoroutine(TickCooldown());
            return;
        }
        if (shownCooldown >= 0) RestoreCooldownLabel();
        if (buttonText == null) return;
        var availability = RewardedAdPipeline.GetAvailability(Placement);
        buttonText.text = IsBusy ? Localized("energy_ad.processing", "처리 중…")
            : HasPendingSave ? Localized("energy_ad.retry_save", "저장 재시도")
            : HasPendingReward ? Localized("energy_purchase.view_reward", "보상 확인")
            : !HasStorage || !HasValidConfiguration || (!CanSkipAd && !HasAdUnitId) ? Localized("energy_ad.unavailable", "이용 불가")
            : RemainingToday == 0 ? Localized("energy_ad.limit", "오늘 완료")
            : rewardProvider == null && !RewardsFit(rewards) ? Localized("energy_ad.storage", "보관 한도")
            : CanSkipAd ? Localized("rewarded_ad.claim", "보상 받기")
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
