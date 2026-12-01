using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CurrencyManager : MonoBehaviour
{
    // MaxEnerge is the natural recovery cap, not a limit on purchased energy.
    public const int MaxStoredEnergy = 1_000_000_000;
    public const string EnergyAdPlacementId = "lobby_energy";
    readonly List<RewardedAdClaimState> rewardedAdClaims = new();
    string energyPurchaseDayKey = string.Empty;
    int energyPurchasesToday;
    string energyAdDayKey = string.Empty;
    int energyAdsClaimedToday;
    long resourceServerTime;
    double resourceServerTimeReceivedAt;
    public int gold;
    public int gem;
    // LIVE only: the purchase-ledger total already included in `gem`. Gems are
    // client-owned like gold; this reports to the server how much of the
    // server's purchase/refund ledger the balance has absorbed.
    int purchasedGemApplied;
    public int PurchasedGemApplied => purchasedGemApplied;
    public int normalKey;
    public int epicKey;
    public int dungeonKey;
    public int nowEnerge;
    private int maxEnerge = NewPlayerBaselineV2.DefaultMaxEnergy;
    public float energerecoveryTime_remained;//에너지 1회복까지 남은 시간
    private float energyRecoverySeconds = NewPlayerBaselineV2.EnergyRecoverySeconds;
    public Slider energeSlider;


    public TMP_Text topbar_Gold;
    public TMP_Text topbar_Gem;
    public TMP_Text topbar_Energe;
    public TMP_Text topbar_Energe_RecoveryTime;//00:00이라면 비활성화
    public TMP_Text topbar_DungeonKey;
    public GameObject dungeonkey_Root;
    [SerializeField] private BottomFlushMenuControl bottomFlushMenuControl;
    [SerializeField] private int dungeonKeyTabIndex = 3;

    int lastNotifiedGold = int.MinValue;
    int lastNotifiedGem = int.MinValue;
    int lastNotifiedNormalKey = int.MinValue;
    int lastNotifiedEpicKey = int.MinValue;
    int lastNotifiedDungeonKey = int.MinValue;
    int lastNotifiedEnerge = int.MinValue;
    float lastNotifiedEnergeRecoveryTime = float.MinValue;
    bool hasUnsavedCurrencyChanges;
    bool isLoaded;
    bool isRefillingEnergy;
    ICurrencyDataStore dataStore;

    public event Action<int> GoldChanged;
    public event Action<int> GemChanged;
    public event Action<int> NormalKeyChanged;
    public event Action<int> EpicKeyChanged;
    public event Action<int> DungeonKeyChanged;
    public event Action<int, int> EnergeChanged;
    public event Action<float> EnergeRecoveryTimeChanged;
    public event Action EnergyPurchaseStateChanged;
    public event Action RewardedAdStateChanged;
    public event Action<CurrencyKind> InsufficientCurrency;

    public void NotifyInsufficientCurrency(CurrencyKind kind)
    {
        CurrencyAmountFeedback.Bind(topbar_Gold, this, CurrencyKind.Gold);
        CurrencyAmountFeedback.Bind(topbar_Gem, this, CurrencyKind.Gem);
        InsufficientCurrency?.Invoke(kind);
    }

    public int Gold => Mathf.Max(0, gold);
    public int Gem => Mathf.Max(-MaxStoredEnergy, gem);
    public int NormalKey => Mathf.Max(0, normalKey);
    public int EpicKey => Mathf.Max(0, epicKey);
    public int DungeonKey => Mathf.Max(0, dungeonKey);
    public int NowEnerge => Mathf.Clamp(nowEnerge, 0, MaxStoredEnergy);
    public DateTimeOffset ResourceUtcNow => resourceServerTime > 0
        ? DateTimeOffset.FromUnixTimeSeconds(resourceServerTime).AddSeconds(
            Math.Max(0, Time.realtimeSinceStartupAsDouble - resourceServerTimeReceivedAt))
        : DateTimeOffset.UtcNow;

    public int GetEnergyPurchasesRemaining(string dayKey, int dailyLimit)
    {
        int used = string.CompareOrdinal(dayKey, energyPurchaseDayKey) > 0 ? 0 : energyPurchasesToday;
        return Mathf.Max(0, dailyLimit - used);
    }

    public int GetEnergyAdsRemaining(string dayKey, int dailyLimit)
    {
        int used = string.CompareOrdinal(dayKey, energyAdDayKey) > 0 ? 0 : energyAdsClaimedToday;
        return Mathf.Max(0, dailyLimit - used);
    }

    public int GetRewardedAdsRemaining(string placementId, string dayKey, int dailyLimit)
    {
        if (dailyLimit == 0) return int.MaxValue;
        if (placementId == EnergyAdPlacementId) return GetEnergyAdsRemaining(dayKey, dailyLimit);
        RewardedAdClaimState state = rewardedAdClaims.Find(item => item.placementId == placementId);
        int used = state == null || string.CompareOrdinal(dayKey, state.dayKey) > 0 ? 0 : state.claimedToday;
        return Mathf.Max(0, dailyLimit - used);
    }

    // 쿨타임 광고: 마지막 시청 시각(unix 초) 기준 남은 시간. 기록이 없거나 시계가 되감겨 비정상이면 0/최대 쿨타임으로 제한.
    public int GetRewardedAdCooldownRemainingSeconds(string placementId, int cooldownSeconds)
    {
        if (cooldownSeconds <= 0) return 0;
        RewardedAdClaimState state = rewardedAdClaims.Find(item => item.placementId == placementId);
        if (state == null || state.lastClaimedAt <= 0) return 0;
        long elapsed = ResourceUtcNow.ToUnixTimeSeconds() - state.lastClaimedAt;
        if (elapsed < 0) return cooldownSeconds;
        return (int)Math.Max(0, cooldownSeconds - elapsed);
    }

    public bool CanRecordRewardedAdClaim(string placementId, string dayKey, int dailyLimit)
    {
        if (!RewardedAdClaimTransaction.IsValidPlacementId(placementId) || dailyLimit < 0 || dailyLimit > MaxStoredEnergy
            || !DateTime.TryParseExact(dayKey, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)
            || GetRewardedAdsRemaining(placementId, dayKey, dailyLimit) == 0)
            return false;
        return placementId == EnergyAdPlacementId || rewardedAdClaims.Count < 64
            || rewardedAdClaims.Exists(item => item.placementId == placementId);
    }

    public bool TryRecordRewardedAdClaim(string placementId, string dayKey, int dailyLimit)
    {
        if (!CanRecordRewardedAdClaim(placementId, dayKey, dailyLimit)
            || RejectLocalMutation(nameof(TryRecordRewardedAdClaim))) return false;
        if (placementId == EnergyAdPlacementId)
        {
            if (string.CompareOrdinal(dayKey, energyAdDayKey) > 0)
            {
                energyAdDayKey = dayKey;
                energyAdsClaimedToday = 0;
            }
            energyAdsClaimedToday = (int)Math.Min(MaxStoredEnergy, (long)energyAdsClaimedToday + 1);
            EnergyPurchaseStateChanged?.Invoke();
        }
        else
        {
            RewardedAdClaimState state = rewardedAdClaims.Find(item => item.placementId == placementId);
            if (state == null)
            {
                state = new RewardedAdClaimState { placementId = placementId, dayKey = dayKey };
                rewardedAdClaims.Add(state);
            }
            if (string.CompareOrdinal(dayKey, state.dayKey) > 0)
            {
                state.dayKey = dayKey;
                state.claimedToday = 0;
            }
            state.claimedToday = (int)Math.Min(MaxStoredEnergy, (long)state.claimedToday + 1);
            state.lastClaimedAt = ResourceUtcNow.ToUnixTimeSeconds();
        }
        MarkCurrencyDirty();
        RewardedAdStateChanged?.Invoke();
        return true;
    }

    void ApplyRewardedAdClaims(RewardedAdClaimState[] claims)
    {
        rewardedAdClaims.Clear();
        if (claims == null) return;
        foreach (RewardedAdClaimState state in claims)
            if (state != null && RewardedAdClaimTransaction.IsValidPlacementId(state.placementId)
                && state.placementId != EnergyAdPlacementId && state.claimedToday >= 0 && state.lastClaimedAt >= 0
                && !rewardedAdClaims.Exists(item => item.placementId == state.placementId)
                && rewardedAdClaims.Count < 64)
                rewardedAdClaims.Add(state.Copy());
    }

    public EnergyPurchaseResult TryClaimAdEnergy(int amount, int dailyLimit, string dayKey)
    {
        if (amount <= 0 || dailyLimit <= 0
            || !DateTime.TryParseExact(dayKey, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)
            || RejectLocalMutation(nameof(TryClaimAdEnergy)))
            return EnergyPurchaseResult.Unavailable;
        if (GetEnergyAdsRemaining(dayKey, dailyLimit) == 0)
            return EnergyPurchaseResult.DailyLimitReached;
        if (NowEnerge > MaxStoredEnergy - amount)
            return EnergyPurchaseResult.StorageLimitReached;

        if (string.CompareOrdinal(dayKey, energyAdDayKey) > 0)
        {
            energyAdDayKey = dayKey;
            energyAdsClaimedToday = 0;
        }
        energyAdsClaimedToday++;
        SetEnerge(NowEnerge + amount);
        return EnergyPurchaseResult.Success;
    }

    public EnergyPurchaseResult TryPurchaseEnergy(int gemCost, int amount, int dailyLimit, string dayKey)
    {
        if (gemCost <= 0 || amount <= 0 || dailyLimit <= 0
            || !DateTime.TryParseExact(dayKey, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _)
            || BackendSession.UsesServerOwnedGem
            || RejectLocalMutation(nameof(TryPurchaseEnergy)))
            return EnergyPurchaseResult.Unavailable;
        if (GetEnergyPurchasesRemaining(dayKey, dailyLimit) == 0)
            return EnergyPurchaseResult.DailyLimitReached;
        if (Gem < gemCost)
        {
            NotifyInsufficientCurrency(CurrencyKind.Gem);
            return EnergyPurchaseResult.InsufficientGems;
        }
        if (NowEnerge > MaxStoredEnergy - amount) return EnergyPurchaseResult.StorageLimitReached;

        if (string.CompareOrdinal(dayKey, energyPurchaseDayKey) > 0)
        {
            energyPurchaseDayKey = dayKey;
            energyPurchasesToday = 0;
        }
        // Mutate all three values before notifying any UI or save subscriber.
        gem = Gem - gemCost;
        nowEnerge = NowEnerge + amount;
        energyPurchasesToday++;
        EnsureEnergeRecoveryTimerState();
        lastNotifiedGem = gem;
        lastNotifiedEnerge = nowEnerge;
        MarkCurrencyDirty();
        GemChanged?.Invoke(Gem);
        EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
        EnergyPurchaseStateChanged?.Invoke();
        return EnergyPurchaseResult.Success;
    }
    public int MaxEnerge => maxEnerge;
    public float EnergeRecoveryTimeRemained => Mathf.Max(0f, energerecoveryTime_remained);
    public bool HasUnsavedChanges => hasUnsavedCurrencyChanges;

    bool RejectLocalMutation(string operation)
    {
        if (!BackendSession.UsesServerOnlyStorage
            || RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return false;
        }

        Debug.LogWarning(
            $"[CurrencyManager] Ignored local {operation}; the server-only startup resource snapshot is not available yet.",
            this);
        return true;
    }

    private void Awake()
    {
        if (!BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalCurrencyDataStore();
        }

        EnsureServerOnlySnapshotApplied();
        if (!isLoaded)
        {
            EnsureLoaded();
        }
        NormalizeValues();
        EnsureEnergeRecoveryTimerState();
        SubscribeTopbarPresentation();
        SubscribeBottomFlushMenu();
        NotifyAllChanged();
        RefreshDungeonKeyRoot();
    }

    private void OnEnable()
    {
        SubscribeBottomFlushMenu();
        RefreshTopbar();
        RefreshDungeonKeyRoot();
    }

    private void Update()
    {
        TickEnergeRecoveryTime();
        NotifyChangedValues();
    }

    private void OnDestroy()
    {
        UnsubscribeBottomFlushMenu();
        UnsubscribeTopbarPresentation();
    }

    private void OnValidate()
    {
        NormalizeValues();
        RefreshTopbar();
    }

    public void SetGold(int value)
    {
        if (RejectLocalMutation(nameof(SetGold)))
        {
            return;
        }

        int nextGold = Mathf.Max(0, value);
        if (gold == nextGold)
        {
            return;
        }

        gold = nextGold;
        lastNotifiedGold = gold;
        MarkCurrencyDirty();
        GoldChanged?.Invoke(Gold);
    }

    public void AddGold(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetGold(gold + amount);
    }

    public bool TrySpendGold(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (RejectLocalMutation(nameof(TrySpendGold)))
        {
            return false;
        }

        if (Gold < amount)
        {
            NotifyInsufficientCurrency(CurrencyKind.Gold);
            return false;
        }

        SetGold(Gold - amount);
        return true;
    }

    public void SetGem(int value)
    {
        if (BackendSession.UsesServerOwnedGem || RejectLocalMutation(nameof(SetGem)))
        {
            return;
        }

        int nextGem = Mathf.Max(-MaxStoredEnergy, value);
        if (gem == nextGem)
        {
            return;
        }

        gem = nextGem;
        lastNotifiedGem = gem;
        MarkCurrencyDirty();
        GemChanged?.Invoke(Gem);
    }

    public void AddGem(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetGem((int)Math.Clamp((long)gem + amount, -MaxStoredEnergy, int.MaxValue));
    }

    public void Grant300Gems()
    {
        int previousGem = Gem;
        AddGem(300);
        if (Gem == previousGem)
        {
            return;
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet);
        PlayerDataCoordinator.TryRequestExplicitServerSnapshotSave();
    }

    public bool TrySpendGem(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (BackendSession.UsesServerOwnedGem || RejectLocalMutation(nameof(TrySpendGem)))
        {
            return false;
        }

        if (Gem < amount)
        {
            NotifyInsufficientCurrency(CurrencyKind.Gem);
            return false;
        }

        SetGem(Gem - amount);
        return true;
    }

    public void SetNormalKey(int value)
    {
        if (RejectLocalMutation(nameof(SetNormalKey)))
        {
            return;
        }

        int nextNormalKey = Mathf.Max(0, value);
        if (normalKey == nextNormalKey)
        {
            return;
        }

        normalKey = nextNormalKey;
        lastNotifiedNormalKey = normalKey;
        MarkCurrencyDirty();
        NormalKeyChanged?.Invoke(NormalKey);
    }

    public void AddNormalKey(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetNormalKey(normalKey + amount);
    }

    public bool TrySpendNormalKey(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (RejectLocalMutation(nameof(TrySpendNormalKey)))
        {
            return false;
        }

        if (NormalKey < amount)
        {
            NotifyInsufficientCurrency(CurrencyKind.NormalKey);
            return false;
        }

        SetNormalKey(NormalKey - amount);
        return true;
    }

    public void SetEpicKey(int value)
    {
        if (RejectLocalMutation(nameof(SetEpicKey)))
        {
            return;
        }

        int nextEpicKey = Mathf.Max(0, value);
        if (epicKey == nextEpicKey)
        {
            return;
        }

        epicKey = nextEpicKey;
        lastNotifiedEpicKey = epicKey;
        MarkCurrencyDirty();
        EpicKeyChanged?.Invoke(EpicKey);
    }

    public void AddEpicKey(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetEpicKey(epicKey + amount);
    }

    public bool TrySpendEpicKey(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (RejectLocalMutation(nameof(TrySpendEpicKey)))
        {
            return false;
        }

        if (EpicKey < amount)
        {
            NotifyInsufficientCurrency(CurrencyKind.EpicKey);
            return false;
        }

        SetEpicKey(EpicKey - amount);
        return true;
    }

    public void SetDungeonKey(int value)
    {
        if (RejectLocalMutation(nameof(SetDungeonKey)))
        {
            return;
        }

        int nextDungeonKey = Mathf.Max(0, value);
        if (dungeonKey == nextDungeonKey)
        {
            return;
        }

        dungeonKey = nextDungeonKey;
        lastNotifiedDungeonKey = dungeonKey;
        MarkCurrencyDirty();
        DungeonKeyChanged?.Invoke(DungeonKey);
    }

    public void AddDungeonKey(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetDungeonKey(dungeonKey + amount);
    }

    public bool TrySpendDungeonKey(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (RejectLocalMutation(nameof(TrySpendDungeonKey)))
        {
            return false;
        }

        if (DungeonKey < amount)
        {
            return false;
        }

        SetDungeonKey(DungeonKey - amount);
        return true;
    }

    public void SetEnerge(int value)
    {
        if (RejectLocalMutation(nameof(SetEnerge)))
        {
            return;
        }

        int nextEnerge = Mathf.Clamp(value, 0, MaxStoredEnergy);
        if (nowEnerge == nextEnerge)
        {
            EnsureEnergeRecoveryTimerState();
            return;
        }

        nowEnerge = nextEnerge;
        EnsureEnergeRecoveryTimerState();
        lastNotifiedEnerge = nowEnerge;
        MarkCurrencyDirty();
        EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
    }

    public void AddEnerge(int amount)
    {
        if (amount == 0)
        {
            return;
        }

        SetEnerge((int)Math.Clamp((long)NowEnerge + amount, 0L, MaxStoredEnergy));
    }

    public async void RefillEnergyToMax()
    {
        if (isRefillingEnergy) return;
        isRefillingEnergy = true;
        try
        {
            if (PlayerProgressionClient.UsesServerProgression)
            {
                // The full-snapshot write used by this test button is supported only in dev.
                if (ProjectSBackendSettings.LoadFromResources()?.Environment != "dev")
                    throw new InvalidOperationException("Energy refill requires the development server.");
                await PlayerProgressionClient.GetOrCreate().EnsureInitializedAsync();
            }

            await EnsureLoadedAsync();
            if (this == null) return;
            SetEnerge(MaxEnerge);
            RefreshTopbar();

            if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
                await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ExplicitlyConfigured);
            else
                await SaveAsync();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[CurrencyManager] Energy refill failed: " + exception.Message, this);
        }
        finally { isRefillingEnergy = false; }
    }

    public bool TrySpendEnerge(int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (RejectLocalMutation(nameof(TrySpendEnerge)))
        {
            return false;
        }

        if (NowEnerge < amount)
        {
            return false;
        }

        SetEnerge(NowEnerge - amount);
        return true;
    }

    public void SetEnergeRecoveryTimeRemained(float seconds)
    {
        if (RejectLocalMutation(nameof(SetEnergeRecoveryTimeRemained)))
        {
            return;
        }

        float nextSeconds = Mathf.Max(0f, seconds);
        if (Mathf.Approximately(energerecoveryTime_remained, nextSeconds))
        {
            return;
        }

        energerecoveryTime_remained = nextSeconds;
        lastNotifiedEnergeRecoveryTime = energerecoveryTime_remained;
        MarkCurrencyDirty();
        EnergeRecoveryTimeChanged?.Invoke(EnergeRecoveryTimeRemained);
    }

    public void Save()
    {
        SaveAsync().GetAwaiter().GetResult();
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        await EnsureLoadedAsync(cancellationToken);
        dataStore ??= new LocalCurrencyDataStore();
        await dataStore.SaveAsync(BuildCurrencyData(), cancellationToken);
        hasUnsavedCurrencyChanges = false;
    }

    public void Load()
    {
        LoadAsync().GetAwaiter().GetResult();
    }

    public async Task<CurrencyData> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return BuildCurrencyData();
        }

        dataStore ??= new LocalCurrencyDataStore();
        CurrencyData data = await dataStore.LoadAsync(cancellationToken);
        ApplyCurrencyData(data);
        isLoaded = true;
        NotifyAllChanged();
        return data;
    }

    public async Task<CurrencyData> EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return BuildCurrencyData();
        }

        if (!isLoaded)
        {
            return await LoadAsync(cancellationToken);
        }

        return BuildCurrencyData();
    }

    /// <summary>
    /// Returns the current local cache projection used solely by the explicit
    /// one-time wallet migration.  It is not a general server-save payload.
    /// </summary>
    public CurrencyData GetCurrentDataSnapshot()
    {
        EnsureLoaded();
        return BuildCurrencyData();
    }

    /// <summary>
    /// Applies the Gold/Gem projection owned by the Wallet aggregate. Keys
    /// and energy are projected separately from RESOURCE_STATE so their
    /// recovery timer cannot create a Wallet revision conflict.
    /// </summary>
    public void ApplyAuthoritativeWallet(RemoteWalletState wallet)
    {
        if (wallet == null)
        {
            throw new ArgumentNullException(nameof(wallet));
        }

        // A SERVER_ONLY_V1 manager can receive this projection during Awake,
        // before any LocalCurrencyDataStore may be consulted. Legacy sessions
        // keep their existing lazy-load behavior.
        if (!isLoaded && !BackendSession.UsesServerOnlyStorage)
        {
            EnsureLoaded();
        }

        gold = Mathf.Max(0, wallet.gold);
        gem = Mathf.Max(-MaxStoredEnergy, wallet.gem);
        purchasedGemApplied = 0;
        if (wallet.purchasedGemVersion > 0)
        {
            // Purchases and refunds the saved balance does not include yet
            // (ledger total minus what the server recorded as applied).
            // A refund makes this negative and may leave the balance below zero.
            long adjusted = (long)gem + wallet.purchasedGem - wallet.purchasedGemApplied;
            gem = (int)Math.Max(-MaxStoredEnergy, Math.Min(MaxStoredEnergy, adjusted));
            purchasedGemApplied = wallet.purchasedGem;
        }
        isLoaded = true;
        hasUnsavedCurrencyChanges = !BackendSession.UsesServerOnlyStorage;
        NotifyAllChanged();
    }

    /// <summary>
    /// Projects a server-verified dev test purchase without replacing runtime
    /// currency changes made after the pre-purchase snapshot was captured.
    /// The caller must validate the server wallet revision and grant first.
    /// </summary>
    internal void ApplyVerifiedLivePurchasedGemTotal(int total)
    {
        if (!BackendSession.UsesGooglePlayLiveServerOwnedGem
            || total < -RemoteLiveGemWalletProjection.BalanceLimit || total > RemoteLiveGemWalletProjection.BalanceLimit)
            throw new InvalidOperationException("The live purchased-gem total is invalid for this session.");
        // The server's ledger is a running total. Add only the part this
        // runtime balance has not absorbed yet; the next save reports it.
        long adjusted = (long)gem + total - purchasedGemApplied;
        gem = (int)Math.Max(-MaxStoredEnergy, Math.Min(MaxStoredEnergy, adjusted));
        purchasedGemApplied = total;
        lastNotifiedGem = gem;
        hasUnsavedCurrencyChanges = true;
        GemChanged?.Invoke(Gem);
    }

    internal void ApplyVerifiedGooglePlayTestGemDelta(int delta)
    {
        // The purchase service already matched this delta to the durable
        // product journal and the verified server receipt.
        if (!GooglePlayTestGemCatalog.IsKnownGrantAmount(delta) || Gem > MaxStoredEnergy - delta)
            throw new InvalidOperationException("The verified test purchase amount is invalid.");
        gem = Gem + delta;
        lastNotifiedGem = gem;
        hasUnsavedCurrencyChanges = true;
        GemChanged?.Invoke(Gem);
    }

    internal void ApplyVerifiedTestHeroPurchase(string heroId, int serverGem)
    {
        if (!BackendSession.UsesGooglePlayTestServerOwnedGem
            || !GooglePlayTestHeroCatalog.TryGetCost(heroId, GooglePlayTestHeroCatalog.CurrentVersion, out int cost)
            || (long)Gem - cost != serverGem || serverGem < 0)
            throw new InvalidOperationException("The verified test hero purchase balance is invalid.");
        gem = serverGem;
        lastNotifiedGem = gem;
        hasUnsavedCurrencyChanges = true;
        GemChanged?.Invoke(Gem);
    }

    internal void ApplyVerifiedTestEnergyPurchase(RemoteEnergyTestPurchaseResponse response, PendingRemoteEnergyTestPurchase entry)
    {
        if (!BackendSession.UsesGooglePlayTestServerOwnedGem || response?.snapshot?.wallet == null || entry == null
            || response.gemCost != 100 || response.energyGranted != 20
            || (long)Gem - response.gemCost != response.snapshot.wallet.gem
            || response.snapshot.wallet.gem < 0 || NowEnerge > MaxStoredEnergy - response.energyGranted
            || (energyPurchaseDayKey ?? "") != entry.baselinePurchaseDayKey
            || energyPurchasesToday != entry.baselinePurchasesToday)
            throw new InvalidOperationException("The verified test energy purchase runtime changed.");
        gem = response.snapshot.wallet.gem;
        nowEnerge = NowEnerge + response.energyGranted;
        energyPurchaseDayKey = response.energyPurchaseDayKey;
        energyPurchasesToday = response.energyPurchasesToday;
        EnsureEnergeRecoveryTimerState();
        lastNotifiedGem = gem;
        lastNotifiedEnerge = nowEnerge;
        MarkCurrencyDirty();
        GemChanged?.Invoke(Gem);
        EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
        EnergyPurchaseStateChanged?.Invoke();
    }

    // Applies only a server-validated adjustment to the current runtime, so
    // currency changes made while the snapshot request was in flight survive.
    internal void ApplyVerifiedRefundGemAdjustment(int delta)
    {
        long adjusted = (long)Gem + delta;
        if (delta >= 0 || adjusted < -MaxStoredEnergy || adjusted > MaxStoredEnergy)
            throw new InvalidOperationException("The verified refund adjustment is invalid.");
        gem = (int)adjusted;
        lastNotifiedGem = gem;
        hasUnsavedCurrencyChanges = true;
        GemChanged?.Invoke(Gem);
    }

    /// <summary>
    /// Applies the startup or full-snapshot resource projection. SERVER_ONLY_V1
    /// advances energy in this runtime cache; only an explicit full snapshot
    /// event makes that value durable.
    /// </summary>
    public void ApplyAuthoritativeResources(RemoteResourceState resources)
    {
        if (resources == null)
        {
            throw new ArgumentNullException(nameof(resources));
        }

        if (!RemoteEconomyProjection.IsResourceStateComplete(resources))
        {
            throw new InvalidOperationException(
                "The server returned an incomplete resource-state projection.");
        }

        if (!isLoaded && !BackendSession.UsesServerOnlyStorage)
        {
            EnsureLoaded();
        }

        maxEnerge = Mathf.Max(1, resources.maxEnergy);
        energyRecoverySeconds = Mathf.Max(1f, resources.energyRecoverySeconds);
        normalKey = Mathf.Max(0, resources.normalKey);
        epicKey = Mathf.Max(0, resources.epicKey);
        dungeonKey = Mathf.Max(0, resources.dungeonKey);
        nowEnerge = Mathf.Clamp(resources.energy, 0, MaxStoredEnergy);
        energyPurchaseDayKey = resources.energyPurchaseDayKey ?? string.Empty;
        energyPurchasesToday = Mathf.Max(0, resources.energyPurchasesToday);
        energyAdDayKey = resources.energyAdDayKey ?? string.Empty;
        energyAdsClaimedToday = Mathf.Max(0, resources.energyAdsClaimedToday);
        ApplyRewardedAdClaims(resources.rewardedAdClaims);
        resourceServerTime = resources.serverNow;
        resourceServerTimeReceivedAt = Time.realtimeSinceStartupAsDouble;
        energerecoveryTime_remained = nowEnerge >= maxEnerge
            ? 0f
            : Mathf.Max(0f, resources.nextEnergyRecoveryAt - resources.serverNow);
        isLoaded = true;
        hasUnsavedCurrencyChanges = !BackendSession.UsesServerOnlyStorage;
        NotifyAllChanged();
    }

    public void SetDataStore(ICurrencyDataStore nextDataStore)
    {
        dataStore = nextDataStore;
        if (dataStore == null && !BackendSession.UsesServerOnlyStorage)
        {
            dataStore = new LocalCurrencyDataStore();
        }

        isLoaded = false;
    }

    public void SaveCurrencyData()
    {
        Save();
    }

    public void LoadCurrencyData()
    {
        Load();
    }

    public void RefreshTopbar()
    {
        UpdateGoldText(Gold);
        UpdateGemText(Gem);
        UpdateDungeonKeyText(DungeonKey);
        UpdateEnergePresentation(NowEnerge, MaxEnerge);
        UpdateEnergeRecoveryTime(EnergeRecoveryTimeRemained);
    }

    private void SubscribeTopbarPresentation()
    {
        UnsubscribeTopbarPresentation();
        GoldChanged += UpdateGoldText;
        GemChanged += UpdateGemText;
        DungeonKeyChanged += UpdateDungeonKeyText;
        EnergeChanged += UpdateEnergePresentation;
        EnergeRecoveryTimeChanged += UpdateEnergeRecoveryTime;
    }

    private void UnsubscribeTopbarPresentation()
    {
        GoldChanged -= UpdateGoldText;
        GemChanged -= UpdateGemText;
        DungeonKeyChanged -= UpdateDungeonKeyText;
        EnergeChanged -= UpdateEnergePresentation;
        EnergeRecoveryTimeChanged -= UpdateEnergeRecoveryTime;
    }

    private void SubscribeBottomFlushMenu()
    {
        if (bottomFlushMenuControl == null)
        {
            bottomFlushMenuControl = FindFirstObjectByType<BottomFlushMenuControl>();
        }

        if (bottomFlushMenuControl == null)
        {
            return;
        }

        bottomFlushMenuControl.FocusedIndexChanged -= HandleFocusedMenuChanged;
        bottomFlushMenuControl.FocusedIndexChanged += HandleFocusedMenuChanged;
    }

    private void UnsubscribeBottomFlushMenu()
    {
        if (bottomFlushMenuControl != null)
        {
            bottomFlushMenuControl.FocusedIndexChanged -= HandleFocusedMenuChanged;
        }
    }

    private void HandleFocusedMenuChanged(int focusedIndex)
    {
        RefreshDungeonKeyRoot(focusedIndex);
    }

    private void RefreshDungeonKeyRoot()
    {
        int focusedIndex = bottomFlushMenuControl != null
            ? bottomFlushMenuControl.CurrentFocusedIndex
            : -1;
        RefreshDungeonKeyRoot(focusedIndex);
    }

    private void RefreshDungeonKeyRoot(int focusedIndex)
    {
        if (dungeonkey_Root != null)
        {
            dungeonkey_Root.SetActive(focusedIndex == dungeonKeyTabIndex);
        }
    }

    private void NotifyAllChanged()
    {
        lastNotifiedGold = Gold;
        lastNotifiedGem = Gem;
        lastNotifiedNormalKey = NormalKey;
        lastNotifiedEpicKey = EpicKey;
        lastNotifiedDungeonKey = DungeonKey;
        lastNotifiedEnerge = NowEnerge;
        lastNotifiedEnergeRecoveryTime = EnergeRecoveryTimeRemained;

        GoldChanged?.Invoke(Gold);
        GemChanged?.Invoke(Gem);
        NormalKeyChanged?.Invoke(NormalKey);
        EpicKeyChanged?.Invoke(EpicKey);
        DungeonKeyChanged?.Invoke(DungeonKey);
        EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
        EnergeRecoveryTimeChanged?.Invoke(EnergeRecoveryTimeRemained);
        EnergyPurchaseStateChanged?.Invoke();
    }

    private void NotifyChangedValues()
    {
        NormalizeValues();
        EnsureEnergeRecoveryTimerState();

        if (lastNotifiedGold != Gold)
        {
            lastNotifiedGold = Gold;
            MarkCurrencyDirty();
            GoldChanged?.Invoke(Gold);
        }

        if (lastNotifiedGem != Gem)
        {
            lastNotifiedGem = Gem;
            MarkCurrencyDirty();
            GemChanged?.Invoke(Gem);
        }

        if (lastNotifiedNormalKey != NormalKey)
        {
            lastNotifiedNormalKey = NormalKey;
            MarkCurrencyDirty();
            NormalKeyChanged?.Invoke(NormalKey);
        }

        if (lastNotifiedEpicKey != EpicKey)
        {
            lastNotifiedEpicKey = EpicKey;
            MarkCurrencyDirty();
            EpicKeyChanged?.Invoke(EpicKey);
        }

        if (lastNotifiedDungeonKey != DungeonKey)
        {
            lastNotifiedDungeonKey = DungeonKey;
            MarkCurrencyDirty();
            DungeonKeyChanged?.Invoke(DungeonKey);
        }

        if (lastNotifiedEnerge != NowEnerge)
        {
            lastNotifiedEnerge = NowEnerge;
            MarkCurrencyDirty();
            EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
        }

        if (!Mathf.Approximately(lastNotifiedEnergeRecoveryTime, EnergeRecoveryTimeRemained))
        {
            lastNotifiedEnergeRecoveryTime = EnergeRecoveryTimeRemained;
            MarkCurrencyDirty();
            EnergeRecoveryTimeChanged?.Invoke(EnergeRecoveryTimeRemained);
        }
    }

    private void ApplyCurrencyData(CurrencyData data)
    {
        if (data == null)
        {
            return;
        }

        gold = data.gold;
        gem = data.gem;
        normalKey = data.normalKey;
        epicKey = data.epicKey;
        dungeonKey = data.dungeonKey;
        nowEnerge = data.nowEnerge;
        energyPurchaseDayKey = data.energyPurchaseDayKey ?? string.Empty;
        energyPurchasesToday = Mathf.Max(0, data.energyPurchasesToday);
        energyAdDayKey = data.energyAdDayKey ?? string.Empty;
        energyAdsClaimedToday = Mathf.Max(0, data.energyAdsClaimedToday);
        ApplyRewardedAdClaims(data.rewardedAdClaims);
        energerecoveryTime_remained = data.energeRecoveryTimeRemained;
        ApplyOfflineEnergeRecovery(data.lastUpdatedUnixTime);
        hasUnsavedCurrencyChanges = false;
    }

    private CurrencyData BuildCurrencyData()
    {
        NormalizeValues();
        return new CurrencyData
        {
            schemaVersion = 1,
            gold = Gold,
            gem = Gem,
            normalKey = NormalKey,
            epicKey = EpicKey,
            dungeonKey = DungeonKey,
            nowEnerge = NowEnerge,
            energyPurchaseDayKey = energyPurchaseDayKey,
            energyPurchasesToday = energyPurchasesToday,
            energyAdDayKey = energyAdDayKey,
            energyAdsClaimedToday = energyAdsClaimedToday,
            rewardedAdClaims = rewardedAdClaims.Select(state => state.Copy()).ToArray(),
            energeRecoveryTimeRemained = EnergeRecoveryTimeRemained,
            lastUpdatedUnixTime = GetUnixTime()
        };
    }

    private void ApplyOfflineEnergeRecovery(long lastUpdatedUnixTime)
    {
        if (lastUpdatedUnixTime <= 0 || NowEnerge >= MaxEnerge)
        {
            return;
        }

        float elapsedSeconds = Mathf.Max(0f, GetUnixTime() - lastUpdatedUnixTime);
        if (elapsedSeconds <= 0f)
        {
            return;
        }

        float remainedTime = energerecoveryTime_remained > 0f
            ? energerecoveryTime_remained
            : energyRecoverySeconds;

        while (elapsedSeconds >= remainedTime && NowEnerge < MaxEnerge)
        {
            elapsedSeconds -= remainedTime;
            nowEnerge = Mathf.Clamp(nowEnerge + 1, 0, maxEnerge);
            remainedTime = energyRecoverySeconds;
        }

        energerecoveryTime_remained = NowEnerge >= MaxEnerge
            ? 0f
            : Mathf.Max(0f, remainedTime - elapsedSeconds);
    }

    private void MarkCurrencyDirty()
    {
        hasUnsavedCurrencyChanges = true;
    }

    private void EnsureLoaded()
    {
        if (isLoaded)
        {
            return;
        }

        if (BackendSession.UsesServerOnlyStorage)
        {
            EnsureServerOnlySnapshotApplied();
            return;
        }

        Load();
    }

    void EnsureServerOnlySnapshotApplied()
    {
        if (!BackendSession.UsesServerOnlyStorage || isLoaded)
        {
            return;
        }

        RemoteEconomySnapshotResponse snapshot = BackendSession.GetServerOnlyEconomySnapshotOrThrow();
        RemoteWalletState wallet = snapshot.wallet;
        RemoteResourceState resources = snapshot.resources;
        if (wallet == null || resources == null)
        {
            throw new InvalidOperationException(
                "The server-only startup snapshot is missing its wallet or resource aggregate.");
        }

        ApplyAuthoritativeWallet(wallet);
        ApplyAuthoritativeResources(resources);
    }

    private void NormalizeValues()
    {
        maxEnerge = Mathf.Max(1, maxEnerge);
        energyRecoverySeconds = Mathf.Max(1f, energyRecoverySeconds);
        gold = Mathf.Max(0, gold);
        gem = Mathf.Max(-MaxStoredEnergy, gem);
        normalKey = Mathf.Max(0, normalKey);
        epicKey = Mathf.Max(0, epicKey);
        dungeonKey = Mathf.Max(0, dungeonKey);
        nowEnerge = Mathf.Clamp(nowEnerge, 0, MaxStoredEnergy);
        energerecoveryTime_remained = Mathf.Max(0f, energerecoveryTime_remained);
    }

    private void TickEnergeRecoveryTime()
    {
        if (BackendSession.UsesServerOnlyStorage)
        {
            TickDeferredSnapshotEnergeCache();
            return;
        }

        if (NowEnerge >= MaxEnerge)
        {
            energerecoveryTime_remained = 0f;
            return;
        }

        if (energerecoveryTime_remained <= 0f)
        {
            energerecoveryTime_remained = energyRecoverySeconds;
            return;
        }

        energerecoveryTime_remained = Mathf.Max(0f, energerecoveryTime_remained - Time.deltaTime);
        if (energerecoveryTime_remained > 0f)
        {
            return;
        }

        SetEnerge(NowEnerge + 1);
        if (NowEnerge < MaxEnerge)
        {
            energerecoveryTime_remained = energyRecoverySeconds;
        }

        MarkCurrencyDirty();
    }

    private void EnsureEnergeRecoveryTimerState()
    {
        if (NowEnerge >= MaxEnerge)
        {
            energerecoveryTime_remained = 0f;
            return;
        }

        if (energerecoveryTime_remained <= 0f)
        {
            energerecoveryTime_remained = energyRecoverySeconds;
        }
    }

    private void TickDeferredSnapshotEnergeCache()
    {
        if (NowEnerge >= MaxEnerge)
        {
            energerecoveryTime_remained = 0f;
            return;
        }

        float elapsedSeconds = Mathf.Max(0f, Time.deltaTime);
        float remainedTime = energerecoveryTime_remained > 0f
            ? energerecoveryTime_remained
            : energyRecoverySeconds;
        while (elapsedSeconds >= remainedTime && NowEnerge < MaxEnerge)
        {
            elapsedSeconds -= remainedTime;
            nowEnerge = Mathf.Clamp(nowEnerge + 1, 0, maxEnerge);
            lastNotifiedEnerge = nowEnerge;
            EnergeChanged?.Invoke(NowEnerge, MaxEnerge);
            MarkCurrencyDirty();
            remainedTime = energyRecoverySeconds;
        }

        energerecoveryTime_remained = NowEnerge >= MaxEnerge
            ? 0f
            : Mathf.Max(0f, remainedTime - elapsedSeconds);
        if (!Mathf.Approximately(lastNotifiedEnergeRecoveryTime, energerecoveryTime_remained))
        {
            lastNotifiedEnergeRecoveryTime = energerecoveryTime_remained;
            EnergeRecoveryTimeChanged?.Invoke(energerecoveryTime_remained);
        }
    }

    private void UpdateGoldText(int value)
    {
        if (topbar_Gold != null)
        {
            topbar_Gold.text = value.ToString();
        }
    }

    private void UpdateGemText(int value)
    {
        if (topbar_Gem != null)
        {
            topbar_Gem.text = value.ToString();
        }
    }

    private void UpdateDungeonKeyText(int value)
    {
        if (topbar_DungeonKey != null)
        {
            topbar_DungeonKey.text = value.ToString();
        }
    }

    private void UpdateEnergePresentation(int nowValue, int maxValue)
    {
        if (topbar_Energe != null)
        {
            topbar_Energe.text = $"{nowValue}/{maxValue}";
        }

        if (energeSlider != null)
        {
            energeSlider.minValue = 0f;
            energeSlider.maxValue = 1f;
            energeSlider.value = maxValue > 0 ? Mathf.Clamp01((float)nowValue / maxValue) : 0f;
        }
    }

    private void UpdateEnergeRecoveryTime(float seconds)
    {
        if (topbar_Energe_RecoveryTime == null)
        {
            return;
        }

        bool hasRecoveryTime = seconds > 0f;
        topbar_Energe_RecoveryTime.gameObject.SetActive(hasRecoveryTime);
        if (!hasRecoveryTime)
        {
            return;
        }

        int totalSeconds = Mathf.CeilToInt(seconds);
        int minutes = totalSeconds / 60;
        int remainedSeconds = totalSeconds % 60;
        topbar_Energe_RecoveryTime.text = $"{minutes:00}:{remainedSeconds:00}";
    }

    private static long GetUnixTime()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}
