using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;
using UnityEngine.SceneManagement;

public enum GooglePlayTestPurchaseState { Unavailable, Ready, Processing, Deferred, Retry }

/// <summary>
/// Play purchases for the development test catalog and restricted live trial.
/// Store callbacks outlive the shop screen and server verification precedes consumption.
/// </summary>
public sealed class GooglePlayTestPurchaseService : MonoBehaviour, IRewardedAdEntitlementProvider
{
    public const string ProductId = GooglePlayTestGemCatalog.Handful;
    const string DevelopmentPackage = "com.ninedragonsgames.shootshoothero.dev";
    const string LivePackage = GoogleLiveBillingTestPolicy.ProductionPackage;
    // Public launch: the package-aware live purchase API is open to every
    // account; the server still decides per session via bootstrap capabilities.
    static readonly bool LivePackageBillingReady = true;
    static GooglePlayTestPurchaseService instance;
    StoreController store;
    ShopStorePriceFeed priceFeed;
    readonly Dictionary<string, Product> products = new(StringComparer.Ordinal);
    readonly Dictionary<string, ShopStorePrice> prices = new(StringComparer.Ordinal);
    PendingOrder pendingOrder;
    string activeProductId;
    string ownerPlayerId;
    bool connecting;
    bool processing;
    bool purchasesFetched;
    bool fetchingPurchases;
    bool checkoutInProgress;
    bool liveJournalPending;
    bool noAdsOwned;
    bool noAdsEntitlementResolved;
    bool noAdsEntitlementRequest;
    bool noAdsGrantDuringStatusCheck;
    bool noAdsRestorePending;
    Orders latestLiveOrders;
    string liveSettledToken;
    Coroutine settledInventoryRefresh;
    int settledInventoryAttempts;
    bool discardPreSettlementInventory;
    const int SettledInventoryRefreshLimit = 4;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
    bool foreignPlayOrder;
    Action<StoreConnectionFailureDescription> disconnectedCallback;
    Action<List<Product>> productsCallback;
    Action<ProductFetchFailed> productFailureCallback;
    Action<PendingOrder> pendingCallback;
    Action<DeferredOrder> deferredCallback;
    Action<FailedOrder> purchaseFailureCallback;
    Action<Order> confirmedCallback;
    Action<Orders> inventoryCallback;
    Action<PurchasesFetchFailureDescription> inventoryFailureCallback;
#endif
    int generation;
    readonly HashSet<string> terminalCancelledTokens = new(StringComparer.Ordinal);

    public static GooglePlayTestPurchaseService Existing => instance;
    public GooglePlayTestPurchaseState State { get; private set; } = GooglePlayTestPurchaseState.Unavailable;
    public event Action Changed;
    public bool IsResolved => !RequiresNoAdsEntitlement || noAdsEntitlementResolved;
    public bool IsOwned => RequiresNoAdsEntitlement && noAdsEntitlementResolved && noAdsOwned;
    public bool CanSkipAd(string placementId) => IsOwned
        && RewardedAdClaimTransaction.IsValidPlacementId(placementId);
    bool RequiresNoAdsEntitlement => (IsLiveProductionAuthorized
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds == true)
        || IsDevNoAdsAuthorized;
    bool IsDevGemAuthorized => Application.platform == RuntimePlatform.Android
        && Application.identifier == DevelopmentPackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "dev"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTest == true
        && !string.IsNullOrWhiteSpace(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId);
    bool IsDevNoAdsAuthorized => Application.platform == RuntimePlatform.Android
        && Application.identifier == DevelopmentPackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "dev"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds == true
        && !string.IsNullOrWhiteSpace(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId);
    bool IsLiveProductionAuthorized => LivePackageBillingReady && Application.platform == RuntimePlatform.Android
        && Application.identifier == LivePackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "live"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIap == true
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        && GoogleLoginSession.IsActive
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveGoogleAccount == true
        && GoogleLoginSession.PlayerId == BackendSession.HandshakeResult?.Bootstrap?.state?.playerId
#endif
        && BackendSession.LiveGemWallet != null;
    bool IsDevParityAuthorized => Application.platform == RuntimePlatform.Android
        && Application.identifier == DevelopmentPackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "dev"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevParityIap == true
        && BackendSession.LiveGemWallet != null;
    bool IsLiveAuthorized => IsLiveProductionAuthorized || IsDevParityAuthorized;
    bool UidNoAdsCheckout => BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googleUidNoAdsCheckout == true;
    string CheckoutStoreProductId(string id) => GooglePlayNoAdsCatalog.CheckoutProductId(id, UidNoAdsCheckout);
    public bool IsAuthorized => IsLiveAuthorized || IsDevGemAuthorized || IsDevNoAdsAuthorized;
    public bool CanBuy => CanBuyProduct(ProductId);
    public string ActiveProductId => activeProductId;
    public bool AllProductsEnabled => IsAuthorized
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTestAllProducts == true;
    public bool CanBuyProduct(string productId) => IsAuthorized && IsCheckoutProductEnabled(productId)
        && IsNewCheckoutEnabled(productId)
        && (productId != GooglePlayNoAdsCatalog.ProductId
            || (noAdsEntitlementResolved && !noAdsOwned && !noAdsEntitlementRequest))
        && State == GooglePlayTestPurchaseState.Ready
        && purchasesFetched && !checkoutInProgress && !processing && pendingOrder == null
        && RemoteEconomyCoordinator.Existing?.TestGemCommandBlocksCheckout != true
        && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking
        && products.TryGetValue(CheckoutStoreProductId(productId), out Product item) && item != null && item.availableToPurchase
        && prices.ContainsKey(CheckoutStoreProductId(productId));
    public bool CanInteractWithProduct(string productId) => CanBuyProduct(productId)
        || (IsAuthorized && string.Equals(activeProductId, productId, StringComparison.Ordinal)
            && ((State == GooglePlayTestPurchaseState.Retry && pendingOrder != null)
                || State == GooglePlayTestPurchaseState.Deferred))
        || ((IsLiveAuthorized && (liveJournalPending || !string.IsNullOrEmpty(liveSettledToken))
                || RequiresNoAdsEntitlement && noAdsRestorePending)
            && pendingOrder == null
            && string.Equals(activeProductId, productId, StringComparison.Ordinal)
            && State == GooglePlayTestPurchaseState.Retry)
        || (RequiresNoAdsEntitlement && productId == GooglePlayNoAdsCatalog.ProductId
            && !noAdsEntitlementResolved);
    // The live server advertises the larger packs separately, so a new app never opens
    // a checkout that an older or switched-off server would reject after payment.
    bool LiveAllProductsEnabled => (IsLiveProductionAuthorized
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIapAllProducts == true)
        || (IsDevParityAuthorized
            && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevParityIapAllProducts == true);
    bool IsCheckoutProductEnabled(string productId)
    {
        if (productId == GooglePlayNoAdsCatalog.ProductId)
            return RequiresNoAdsEntitlement && IsNoAdsCheckoutAvailable;
        if (!IsLiveAuthorized && !IsDevGemAuthorized) return false;
        return GooglePlayTestGemCatalog.TryGetGems(productId, GooglePlayTestGemCatalog.CurrentVersion, out _)
            && (productId == ProductId || (IsLiveAuthorized ? LiveAllProductsEnabled : AllProductsEnabled));
    }
    bool IsNewCheckoutEnabled(string productId)
    {
        if (productId == GooglePlayNoAdsCatalog.ProductId) return IsNoAdsCheckoutAvailable;
        if (!IsLiveAuthorized) return IsDevGemAuthorized;
        return ((IsLiveProductionAuthorized && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIapCheckout == true)
            || (IsDevParityAuthorized && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevParityIapCheckout == true))
            && !liveJournalPending;
    }
    public bool ReadyForTestGameCommands => !IsLiveAuthorized && CanStartTestGameCommands(IsAuthorized, purchasesFetched,
        checkoutInProgress, processing, pendingOrder != null, State);
    internal static bool CanStartTestGameCommands(bool authorized, bool fetched, bool checkout, bool processing,
        bool pending, GooglePlayTestPurchaseState state) => authorized && fetched && !checkout && !processing
        && !pending && state == GooglePlayTestPurchaseState.Ready;
    public bool BlocksAccountChanges => checkoutInProgress || processing || pendingOrder != null || liveJournalPending
        || !string.IsNullOrEmpty(liveSettledToken)
        || State == GooglePlayTestPurchaseState.Processing || State == GooglePlayTestPurchaseState.Deferred;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateForDevelopmentAndroid()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if ((Application.identifier != DevelopmentPackage && Application.identifier != LivePackage) || instance != null) return;
        var owner = new GameObject(nameof(GooglePlayTestPurchaseService));
        DontDestroyOnLoad(owner);
        instance = owner.AddComponent<GooglePlayTestPurchaseService>();
#endif
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        BackendSession.StateChanged += OnSessionChanged;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSessionChanged(BackendSession.State);
    }

    void OnDestroy()
    {
        BackendSession.StateChanged -= OnSessionChanged;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        DetachStore();
        if (ReferenceEquals(instance, this)) RewardedAdEntitlements.SetProvider(null);
        if (instance == this) instance = null;
    }

    void OnSessionChanged(BackendSessionState state)
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        foreignPlayOrder = false;
#endif
        generation++;
        StopSettledInventoryRefresh();
        DetachStore();
        ownerPlayerId = IsAuthorized
            ? BackendSession.HandshakeResult?.Bootstrap?.state?.playerId : null;
        pendingOrder = null;
        activeProductId = null;
        prices.Clear();
        products.Clear();
        processing = false;
        purchasesFetched = false;
        fetchingPurchases = false;
        checkoutInProgress = false;
        noAdsOwned = false;
        noAdsEntitlementResolved = !RequiresNoAdsEntitlement;
        noAdsEntitlementRequest = false;
        noAdsGrantDuringStatusCheck = false;
        noAdsRestorePending = false;
        latestLiveOrders = null;
        terminalCancelledTokens.Clear();
        liveJournalPending = false;
        liveSettledToken = null;
        priceFeed?.Clear();
        SetState(GooglePlayTestPurchaseState.Unavailable);
        RewardedAdEntitlements.SetProvider(IsAuthorized ? this : null);
        if (IsAuthorized) _ = InitializeAsync(generation);
    }

    async System.Threading.Tasks.Task InitializeAsync(int expectedGeneration)
    {
        if (connecting || !IsAuthorized) return;
        connecting = true;
        ownerPlayerId = BackendSession.HandshakeResult.Bootstrap.state.playerId;
        try
        {
            store = UnityIAPServices.StoreController(GooglePlay.Name);
            StoreController connectingStore = store;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            Func<bool> current = () => this != null && expectedGeneration == generation && ReferenceEquals(store, connectingStore);
            disconnectedCallback = GooglePlayAccountSwitchPolicy.FenceCallback<StoreConnectionFailureDescription>(current, OnStoreDisconnected);
            productsCallback = GooglePlayAccountSwitchPolicy.FenceCallback<List<Product>>(current, OnProductsFetched);
            productFailureCallback = GooglePlayAccountSwitchPolicy.FenceCallback<ProductFetchFailed>(current, OnProductsFetchFailed);
            pendingCallback = GooglePlayAccountSwitchPolicy.FenceCallback<PendingOrder>(current, OnPurchasePending);
            deferredCallback = GooglePlayAccountSwitchPolicy.FenceCallback<DeferredOrder>(current, OnPurchaseDeferred);
            purchaseFailureCallback = GooglePlayAccountSwitchPolicy.FenceCallback<FailedOrder>(current, OnPurchaseFailed);
            confirmedCallback = GooglePlayAccountSwitchPolicy.FenceCallback<Order>(current, OnPurchaseConfirmed);
            inventoryCallback = GooglePlayAccountSwitchPolicy.FenceCallback<Orders>(current, OnPurchasesFetched);
            inventoryFailureCallback = GooglePlayAccountSwitchPolicy.FenceCallback<PurchasesFetchFailureDescription>(current, OnPurchasesFetchFailed);
            store.OnStoreDisconnected += disconnectedCallback;
            store.OnProductsFetched += productsCallback;
            store.OnProductsFetchFailed += productFailureCallback;
            store.OnPurchasePending += pendingCallback;
            store.OnPurchaseDeferred += deferredCallback;
            store.OnPurchaseFailed += purchaseFailureCallback;
            store.OnPurchaseConfirmed += confirmedCallback;
            store.OnPurchasesFetched += inventoryCallback;
            store.OnPurchasesFetchFailed += inventoryFailureCallback;
#else
            store.OnStoreDisconnected += OnStoreDisconnected;
            store.OnProductsFetched += OnProductsFetched;
            store.OnProductsFetchFailed += OnProductsFetchFailed;
            store.OnPurchasePending += OnPurchasePending;
            store.OnPurchaseDeferred += OnPurchaseDeferred;
            store.OnPurchaseFailed += OnPurchaseFailed;
            store.OnPurchaseConfirmed += OnPurchaseConfirmed;
            store.OnPurchasesFetched += OnPurchasesFetched;
            store.OnPurchasesFetchFailed += OnPurchasesFetchFailed;
#endif
            await connectingStore.Connect();
            if (this == null || expectedGeneration != generation || !IsAuthorized || store != connectingStore) return;
            var google = store.GooglePlayStoreExtendedService;
            if (google == null) throw new InvalidOperationException("Google Play is unavailable.");
            google.SetObfuscatedAccountId(AccountIdForPlayer(ownerPlayerId));
            FetchProductCatalog();
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                SetState(GooglePlayTestPurchaseState.Unavailable);
                Debug.LogWarning("[GooglePlayTest] Store initialization failed: " + exception.GetType().Name);
            }
        }
        finally
        {
            connecting = false;
            if (this != null && expectedGeneration != generation && IsAuthorized) _ = InitializeAsync(generation);
        }
    }

    void DetachStore()
    {
        if (store == null) return;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        store.OnStoreDisconnected -= disconnectedCallback;
        store.OnProductsFetched -= productsCallback;
        store.OnProductsFetchFailed -= productFailureCallback;
        store.OnPurchasePending -= pendingCallback;
        store.OnPurchaseDeferred -= deferredCallback;
        store.OnPurchaseFailed -= purchaseFailureCallback;
        store.OnPurchaseConfirmed -= confirmedCallback;
        store.OnPurchasesFetched -= inventoryCallback;
        store.OnPurchasesFetchFailed -= inventoryFailureCallback;
        disconnectedCallback = null; productsCallback = null; productFailureCallback = null; pendingCallback = null;
        deferredCallback = null; purchaseFailureCallback = null; confirmedCallback = null; inventoryCallback = null;
        inventoryFailureCallback = null;
#else
        store.OnStoreDisconnected -= OnStoreDisconnected;
        store.OnProductsFetched -= OnProductsFetched;
        store.OnProductsFetchFailed -= OnProductsFetchFailed;
        store.OnPurchasePending -= OnPurchasePending;
        store.OnPurchaseDeferred -= OnPurchaseDeferred;
        store.OnPurchaseFailed -= OnPurchaseFailed;
        store.OnPurchaseConfirmed -= OnPurchaseConfirmed;
        store.OnPurchasesFetched -= OnPurchasesFetched;
        store.OnPurchasesFetchFailed -= OnPurchasesFetchFailed;
#endif
        store = null;
    }

    public void AttachPriceFeed(ShopStorePriceFeed feed)
    {
        priceFeed = feed;
        if (priceFeed == null) return;
        PublishPrices();
    }

    public void DetachPriceFeed(ShopStorePriceFeed feed) { if (priceFeed == feed) priceFeed = null; }

    public bool TryGetLocalizedPrice(string productId, out string localizedPrice)
    {
        localizedPrice = null;
        return prices.TryGetValue(CheckoutStoreProductId(productId), out ShopStorePrice price)
            && (localizedPrice = price.LocalizedPrice) != null;
    }

    public bool IsNoAdsEntitlementResolved => IsResolved;
    public bool IsNoAdsOwned => IsOwned;
    public bool IsNoAdsCheckoutAvailable => RequiresNoAdsEntitlement && (IsLiveProductionAuthorized
        ? BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAdsCheckout == true
        : BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAdsCheckout == true);

    public void RetryNoAdsRecovery()
    {
        if (!RequiresNoAdsEntitlement) return;
        if (!noAdsEntitlementResolved) _ = RefreshNoAdsEntitlementAsync(generation, ownerPlayerId);
        if (pendingOrder != null && ProductIdForOrder(pendingOrder) == GooglePlayNoAdsCatalog.ProductId)
            OnPurchasePending(pendingOrder);
        else RequestPurchases();
    }

    public void BuyOrRetry(string productId)
    {
        if (!IsAuthorized || store == null) return;
        if (IsLiveAuthorized && State == GooglePlayTestPurchaseState.Retry
            && !string.IsNullOrEmpty(liveSettledToken) && string.Equals(activeProductId, productId, StringComparison.Ordinal)
            && (pendingOrder == null || IsSettledPlayToken(liveSettledToken, pendingOrder.Info?.Google?.PurchaseToken)))
        {
            settledInventoryAttempts = 0;
            purchasesFetched = false;
            SetState(GooglePlayTestPurchaseState.Processing);
            RequestPurchases();
            ScheduleSettledInventoryRefresh();
            return;
        }
        if (productId == GooglePlayNoAdsCatalog.ProductId && (!noAdsEntitlementResolved || noAdsRestorePending))
        {
            RetryNoAdsRecovery();
            return;
        }
        if (IsLiveAuthorized && liveJournalPending && pendingOrder == null
            && State == GooglePlayTestPurchaseState.Retry && string.Equals(activeProductId, productId, StringComparison.Ordinal))
        {
            RecoverLiveJournal();
            return;
        }
        // A game command must not overlap an external checkout, including
        // its pre-save window before its durable journal has been written.
        if (RemoteEconomyCoordinator.Existing?.TestGemCommandBlocksCheckout == true) return;
        try
        {
        if (!IsLiveAuthorized && IsDevGemAuthorized && (new RemoteHeroTestPurchaseOutbox().Load(ownerPlayerId) != null
                || new RemoteEnergyTestPurchaseOutbox().Load(ownerPlayerId) != null)) return;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[GooglePlayTest] Pending game purchase could not be checked: " + exception.GetType().Name);
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        if (State == GooglePlayTestPurchaseState.Retry && pendingOrder != null
            && string.Equals(productId, activeProductId, StringComparison.Ordinal))
        {
            OnPurchasePending(pendingOrder);
            return;
        }
        if (State == GooglePlayTestPurchaseState.Deferred
            && string.Equals(productId, activeProductId, StringComparison.Ordinal))
        {
            RequestPurchases();
            return;
        }
        if (!CanBuyProduct(productId)) return;
        Product product = products[CheckoutStoreProductId(productId)];
        activeProductId = productId;
        checkoutInProgress = true;
        SetState(GooglePlayTestPurchaseState.Processing);
        if (UidNoAdsCheckout && productId == GooglePlayNoAdsCatalog.ProductId)
        {
            // A cached negative result can become stale if this UID buys on
            // another device. Check the server again before opening Play.
            _ = StartUidNoAdsCheckoutAsync(generation, ownerPlayerId, store, product);
            return;
        }
        StartCheckout(productId, product);
    }

    void StartCheckout(string productId, Product product)
    {
        try
        {
            // DEV ad-removal has its own existing receipt identity. Shared
            // gem settlement uses the live-style account hash, selected per
            // product so old DEV ad-removal purchases remain recoverable.
            if (IsDevParityAuthorized)
                store.GooglePlayStoreExtendedService.SetObfuscatedAccountId(AccountIdForPlayer(ownerPlayerId, productId));
            store.PurchaseProduct(product);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[GooglePlayTest] Purchase could not start: " + exception.GetType().Name);
            checkoutInProgress = false;
            activeProductId = null;
            SetReadyOrUnavailable();
        }
    }

    internal static async Task<bool> CheckUidNoAdsCheckoutAsync(
        Func<Task<RemoteLiveGoogleNoAdsEntitlementResponse>> lookup, Func<bool> current,
        Func<bool> grantedDuringLookup, Action<bool> updateOwnership)
    {
        var entitlement = await lookup();
        if (!current()) return false;
        if (entitlement == null || (entitlement.owned && entitlement.productId != GooglePlayNoAdsCatalog.ProductId))
            throw new InvalidOperationException("The ad-removal entitlement response is invalid.");
        bool owned = entitlement.owned || grantedDuringLookup();
        updateOwnership(owned);
        return !owned && current();
    }

    async Task StartUidNoAdsCheckoutAsync(int expectedGeneration, string playerId,
        StoreController connection, Product product)
    {
        bool production = IsLiveProductionAuthorized;
        bool Current() => this != null && expectedGeneration == generation && IsAuthorized
            && ReferenceEquals(store, connection)
            && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == playerId;
        noAdsEntitlementRequest = true;
        noAdsGrantDuringStatusCheck = false;
        bool start = false;
        try
        {
            using (PlayLoading.BeginBackendRequest())
                start = await CheckUidNoAdsCheckoutAsync(
                    () => production
                        ? RemoteEconomyCoordinator.GetOrCreate().GetLiveGoogleNoAdsEntitlementAsync()
                        : RemoteEconomyCoordinator.GetOrCreate().GetDevGoogleNoAdsEntitlementAsync(),
                    Current, () => noAdsGrantDuringStatusCheck && noAdsOwned,
                    owned => { noAdsOwned = owned; noAdsEntitlementResolved = true; });
        }
        catch (Exception exception)
        {
            if (Current())
            {
                if (!noAdsOwned) noAdsEntitlementResolved = false;
                Debug.LogWarning("[GooglePlay] Ad-removal checkout check failed: " + exception.GetType().Name);
            }
        }
        finally
        {
            if (Current())
            {
                noAdsEntitlementRequest = false;
                noAdsGrantDuringStatusCheck = false;
                RaiseNoAdsOwnershipChanged();
            }
        }
        if (!Current()) return;
        if (!start || !UidNoAdsCheckout || !IsNoAdsCheckoutAvailable || noAdsOwned
            || GuestLoginSession.IsChangingAccount || PlayerAccountReset.IsBlocking
            || !products.TryGetValue(GooglePlayNoAdsCatalog.UidProductId, out var latestProduct)
            || !ReferenceEquals(product, latestProduct) || !product.availableToPurchase)
        {
            checkoutInProgress = false;
            activeProductId = null;
            if (noAdsEntitlementResolved) SetReadyOrUnavailable();
            else SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        StartCheckout(GooglePlayNoAdsCatalog.ProductId, product);
    }

    void FetchProductCatalog()
    {
        products.Clear();
        prices.Clear();
        purchasesFetched = false;
        PublishPrices();
        var definitions = new List<ProductDefinition>();
        if (IsLiveAuthorized || IsDevGemAuthorized)
            foreach (string id in GooglePlayTestGemCatalog.ProductIds)
                definitions.Add(new ProductDefinition(id, ProductType.Consumable));
        if (RequiresNoAdsEntitlement)
        {
            definitions.Add(new ProductDefinition(GooglePlayNoAdsCatalog.ProductId, ProductType.NonConsumable));
            // A disabled checkout must still recover an already-started order.
            definitions.Add(new ProductDefinition(GooglePlayNoAdsCatalog.UidProductId, ProductType.Consumable));
        }
        // Fetch every known SKU even when checkout is disabled: Play may
        // redeliver a previously started order after a capability change.
        store.FetchProducts(definitions);
        if (RequiresNoAdsEntitlement && !string.IsNullOrWhiteSpace(ownerPlayerId))
            _ = RefreshNoAdsEntitlementAsync(generation, ownerPlayerId);
    }

    void PublishPrices()
    {
        if (priceFeed == null) return;
        var available = new List<ShopStorePrice>();
        foreach (var pair in prices)
            if (!GooglePlayNoAdsCatalog.IsNoAdsProduct(pair.Key) && IsCheckoutProductEnabled(pair.Key))
                available.Add(pair.Value);
        if (IsCheckoutProductEnabled(GooglePlayNoAdsCatalog.ProductId)
            && prices.TryGetValue(CheckoutStoreProductId(GooglePlayNoAdsCatalog.ProductId), out var noAdsPrice))
            available.Add(new ShopStorePrice(GooglePlayNoAdsCatalog.ProductId, noAdsPrice.LocalizedPrice, noAdsPrice.CurrencyCode));
        priceFeed.ReplacePrices(available);
    }

    void RequestPurchases()
    {
        if (fetchingPurchases || store == null) return;
        fetchingPurchases = true;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        Changed?.Invoke();
#endif
        try { store.FetchPurchases(); }
        catch (Exception exception)
        {
            fetchingPurchases = false;
            purchasesFetched = false;
            SetState(GooglePlayTestPurchaseState.Unavailable);
            Debug.LogWarning("[GooglePlayTest] Purchase inventory is unavailable: " + exception.GetType().Name);
        }
    }

    void SetReadyOrUnavailable()
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (foreignPlayOrder) { SetState(GooglePlayTestPurchaseState.Unavailable); return; }
#endif
        if (IsCheckoutProductEnabled(GooglePlayNoAdsCatalog.ProductId)
            && prices.ContainsKey(CheckoutStoreProductId(GooglePlayNoAdsCatalog.ProductId)))
        { SetState(GooglePlayTestPurchaseState.Ready); return; }
        foreach (var pair in prices)
            if (!GooglePlayNoAdsCatalog.IsNoAdsProduct(pair.Key) && IsCheckoutProductEnabled(pair.Key))
            { SetState(GooglePlayTestPurchaseState.Ready); return; }
        SetState(GooglePlayTestPurchaseState.Unavailable);
    }

    void OnProductsFetched(List<Product> fetched)
    {
        if (!IsAuthorized) return;
        foreach (Product product in fetched ?? new List<Product>())
        {
            string id = product?.definition?.id;
            bool supportedGem = (IsLiveAuthorized || IsDevGemAuthorized)
                && GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _);
            bool supportedNoAds = RequiresNoAdsEntitlement && GooglePlayNoAdsCatalog.IsNoAdsProduct(id);
            if ((!supportedGem && !supportedNoAds) || !product.availableToPurchase || product.metadata == null) continue;
            var price = new ShopStorePrice(id, product.metadata.localizedPriceString, product.metadata.isoCurrencyCode);
            if (!price.IsValid || products.ContainsKey(id)) continue;
            products.Add(id, product);
            prices.Add(id, price);
        }
        PublishPrices();
        if (!purchasesFetched) RequestPurchases();
        else if (!checkoutInProgress && !processing && pendingOrder == null) SetReadyOrUnavailable();
    }

    void OnProductsFetchFailed(ProductFetchFailed failure)
    {
        if (!IsAuthorized) return;
        // Unity IAP 5 reports a successful subset and then a failure for the
        // missing definitions. Preserve the successfully fetched products.
        foreach (var item in failure?.FailedFetchProducts ?? new List<ProductDefinition>())
        {
            if (item?.id == null) continue;
            products.Remove(item.id);
            prices.Remove(item.id);
        }
        PublishPrices();
        if (!purchasesFetched) RequestPurchases();
        else if (!checkoutInProgress && !processing && pendingOrder == null) SetReadyOrUnavailable();
    }
    void OnStoreDisconnected(StoreConnectionFailureDescription _)
    {
        prices.Clear(); products.Clear(); purchasesFetched = false; fetchingPurchases = false;
        priceFeed?.Clear(); SetState(GooglePlayTestPurchaseState.Unavailable);
    }
    void OnPurchasesFetched(Orders orders)
    {
        if (!IsAuthorized)
        {
            return;
        }
        fetchingPurchases = false;
        if (UidNoAdsCheckout && orders != null)
            orders = new Orders(orders.ConfirmedOrders,
                orders.PendingOrders.Where(o => !IsOtherPlayersNoAdsOrder(o)).ToArray(),
                orders.DeferredOrders.Where(o => !IsOtherPlayersNoAdsOrder(o)).ToArray());
        if (IsLiveAuthorized)
        {
            // A request started before the server finished consuming cannot
            // prove that Play's inventory has observed that settlement.
            if (DiscardPreSettlementInventory())
            {
                RequestPurchases();
                ScheduleSettledInventoryRefresh();
                return;
            }
            HandleLivePurchasesFetched(orders);
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            Changed?.Invoke();
#endif
            return;
        }
        if (orders == null) { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); return; }
        purchasesFetched = true;
        if (orders.PendingOrders.Count + orders.DeferredOrders.Count > 1)
        { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); return; }
        if (orders.PendingOrders.Count == 1)
        {
            var fetched = orders.PendingOrders[0];
            if (pendingOrder == null) OnPurchasePending(fetched);
            else if (fetched?.Info?.Google == null
                || fetched.Info.Google.PurchaseToken != pendingOrder.Info.Google.PurchaseToken
                || !string.Equals(ProductIdForOrder(fetched), ProductIdForOrder(pendingOrder), StringComparison.Ordinal))
            { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); }
            return;
        }
        if (checkoutInProgress || pendingOrder != null || processing) return;
        if (RequiresNoAdsEntitlement && !noAdsOwned)
        {
            ConfirmedOrder restoredNoAds = orders.ConfirmedOrders?.FirstOrDefault(IsCurrentPlayersNoAdsOrder);
            if (restoredNoAds != null)
            {
                _ = ProcessDevNoAdsOrderAsync(restoredNoAds, generation, ownerPlayerId, restore: true);
                return;
            }
        }
        if (orders.DeferredOrders.Count == 1)
        {
            activeProductId = ProductIdForOrder(orders.DeferredOrders[0]);
            SetState(GooglePlayTestPurchaseState.Deferred);
        }
        else
        {
            terminalCancelledTokens.Clear();
            // A crash after a successful consumption can leave only the local
            // granted journal. Only clean it after an empty Play inventory
            // when that SKU's details were fetched successfully. A partial
            // catalog response may otherwise hide an outstanding order.
            try
            {
                var journal = new RemoteGooglePlayIapOutbox();
                foreach (var entry in journal.LoadAll(ownerPlayerId))
                {
                    if (!entry.granted || !products.ContainsKey(RemoteGooglePlayIapOutbox.ProductId(entry)))
                    { SetState(GooglePlayTestPurchaseState.Unavailable); return; }
                    journal.RemoveConfirmed(ownerPlayerId, entry.purchaseToken);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[GooglePlayTest] Purchase journal recovery failed: " + exception.GetType().Name);
                SetState(GooglePlayTestPurchaseState.Unavailable);
                return;
            }
            activeProductId = null;
            SetReadyOrUnavailable();
        }
    }
    void OnPurchasesFetchFailed(PurchasesFetchFailureDescription _)
    {
        fetchingPurchases = false;
        if (IsLiveAuthorized && DiscardPreSettlementInventory())
        {
            RequestPurchases();
            ScheduleSettledInventoryRefresh();
            return;
        }
        purchasesFetched = false;
        SetState(pendingOrder != null ? GooglePlayTestPurchaseState.Retry : GooglePlayTestPurchaseState.Unavailable);
    }
    void OnPurchaseDeferred(DeferredOrder order)
    {
        if (UidNoAdsCheckout && IsOtherPlayersNoAdsOrder(order)) return;
        checkoutInProgress = false;
        activeProductId = ProductIdForOrder(order) ?? activeProductId;
        SetState(GooglePlayTestPurchaseState.Deferred);
    }
    void OnPurchaseFailed(FailedOrder _)
    {
        checkoutInProgress = false;
        if (pendingOrder != null) SetState(GooglePlayTestPurchaseState.Retry);
        else { activeProductId = null; if (purchasesFetched) SetReadyOrUnavailable(); else SetState(GooglePlayTestPurchaseState.Unavailable); }
    }

    static string ProductIdForOrder(Order order)
    {
        var items = order?.CartOrdered?.Items()?.ToArray();
        string id = items?.Length == 1 ? items[0]?.Product?.definition?.id : null;
        if (GooglePlayNoAdsCatalog.IsNoAdsProduct(id)) return GooglePlayNoAdsCatalog.ProductId;
        return GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _) ? id : null;
    }

    bool IsCurrentPlayersNoAdsOrder(Order order)
    {
        string productId = ProductIdForOrder(order);
        return IsNoAdsOrderForAccount(order, AccountIdForPlayer(ownerPlayerId, productId));
    }

    internal static bool IsNoAdsOrderForAccount(Order order, string expectedAccountId)
    {
        string accountId = order?.Info?.Google?.ObfuscatedAccountId;
        return ProductIdForOrder(order) == GooglePlayNoAdsCatalog.ProductId
            && !string.IsNullOrEmpty(accountId) && !string.IsNullOrEmpty(expectedAccountId)
            && string.Equals(accountId, expectedAccountId, StringComparison.Ordinal);
    }

    bool IsOtherPlayersNoAdsOrder(Order order)
    {
        if (ProductIdForOrder(order) != GooglePlayNoAdsCatalog.ProductId) return false;
        string accountId = order?.Info?.Google?.ObfuscatedAccountId;
        return !string.IsNullOrEmpty(accountId)
            && !string.Equals(accountId, AccountIdForPlayer(ownerPlayerId, GooglePlayNoAdsCatalog.ProductId),
                StringComparison.Ordinal);
    }

    void OnPurchasePending(PendingOrder order)
    {
        if (!IsAuthorized || order?.Info?.Google == null || order.CartOrdered?.Items() == null) return;
        string productId = ProductIdForOrder(order);
        if (UidNoAdsCheckout && IsOtherPlayersNoAdsOrder(order)) return;
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (IsLiveAuthorized && productId != GooglePlayNoAdsCatalog.ProductId
            && GooglePlayAccountSwitchPolicy.Classify(productId, order.Info.Google.PurchaseToken,
            order.Info.Google.ObfuscatedAccountId, AccountIdForPlayer(ownerPlayerId)) == GooglePlayOrderOwnership.OtherPlayer)
        {
            // Keep the Play order untouched; its owner can sign back in and recover it.
            foreignPlayOrder = true;
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
#endif
        if (productId == null || (productId == GooglePlayNoAdsCatalog.ProductId && !RequiresNoAdsEntitlement)
            || string.IsNullOrEmpty(order.Info.Google.PurchaseToken)
            || (productId != GooglePlayNoAdsCatalog.ProductId
                && order.Info.Google.ObfuscatedAccountId != AccountIdForPlayer(ownerPlayerId)))
        {
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        if (terminalCancelledTokens.Contains(order.Info.Google.PurchaseToken))
        {
            // Play may briefly redeliver a cancelled order after the server
            // fenced it. Do not recreate a journal or retry in a tight loop.
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        if (pendingOrder != null && (pendingOrder.Info.Google.PurchaseToken != order.Info.Google.PurchaseToken
            || !string.Equals(ProductIdForOrder(pendingOrder), productId, StringComparison.Ordinal)))
        {
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        checkoutInProgress = false;
        pendingOrder = order;
        activeProductId = productId;
        SetState(GooglePlayTestPurchaseState.Processing);
        if (IsLiveAuthorized && IsSettledPlayToken(liveSettledToken, order.Info.Google.PurchaseToken))
        {
            // The server already consumed this purchase. Play can briefly
            // redeliver its older inventory; wait for a fresh inventory
            // instead of asking the player to retry a completed purchase.
            ScheduleSettledInventoryRefresh();
            return;
        }
        if (SceneManager.GetSceneByName("Main").isLoaded) _ = ProcessPendingAsync(order, generation, ownerPlayerId);
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Main" && pendingOrder != null && IsAuthorized)
            _ = ProcessPendingAsync(pendingOrder, generation, ownerPlayerId);
        else if (scene.name == "Main" && IsLiveAuthorized && liveJournalPending)
            RecoverLiveJournal();
    }

    async System.Threading.Tasks.Task ProcessPendingAsync(PendingOrder order, int expectedGeneration, string playerId)
    {
        string productId = ProductIdForOrder(order);
        if (productId == GooglePlayNoAdsCatalog.ProductId && RequiresNoAdsEntitlement)
        {
            bool restore = order.Info.Google.ObfuscatedAccountId != AccountIdForPlayer(playerId, productId);
            if (IsLiveProductionAuthorized)
                await ProcessLiveNoAdsOrderAsync(order, expectedGeneration, playerId, restore);
            else
                await ProcessDevNoAdsOrderAsync(order, expectedGeneration, playerId, restore);
            return;
        }
        if (IsLiveAuthorized)
        {
            await ProcessLiveTokenAsync(order.Info.Google.PurchaseToken, expectedGeneration, playerId, productId);
            return;
        }
        if (processing || store == null || !IsAuthorized) return;
        processing = true;
        try
        {
            using (PlayLoading.BeginBackendRequest())
                await RemoteEconomyCoordinator.GetOrCreate().ClaimGooglePlayTestAsync(
                    order.Info.Google.PurchaseToken, ProductIdForOrder(order));
            if (this == null || expectedGeneration != generation || !IsAuthorized || store == null
                || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId) return;
            store.ConfirmPurchase(order);
        }
        catch (RemotePlayerApiException exception) when (exception.StatusCode == 409 && exception.ErrorCode == "PURCHASE_FINAL_CANCELLED")
        {
            if (this != null && expectedGeneration == generation && IsAuthorized
                && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == playerId)
            {
                terminalCancelledTokens.Add(order.Info.Google.PurchaseToken);
                pendingOrder = null;
                activeProductId = null;
                checkoutInProgress = false;
                purchasesFetched = false;
                processing = false;
                SetState(GooglePlayTestPurchaseState.Unavailable);
                // Refresh the authoritative Play inventory; no purchase is
                // confirmed or consumed for a cancelled order.
                RequestPurchases();
            }
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                Debug.LogWarning("[GooglePlayTest] Purchase recovery is pending: " + exception.GetType().Name);
                SetState(GooglePlayTestPurchaseState.Retry);
            }
        }
        finally
        {
            if (expectedGeneration == generation)
            {
                processing = false;
                // If another outstanding order appeared during confirmation,
                // reload inventory before allowing checkout or gem commands.
                if (pendingOrder == null && !purchasesFetched && IsAuthorized) RequestPurchases();
            }
        }
    }

    void OnPurchaseConfirmed(Order order)
    {
        if (RequiresNoAdsEntitlement && order is ConfirmedOrder && order.Info?.Google != null
            && ProductIdForOrder(order) == GooglePlayNoAdsCatalog.ProductId
            && pendingOrder?.Info?.Google?.PurchaseToken == order.Info.Google.PurchaseToken)
        {
            pendingOrder = null;
            activeProductId = null;
            checkoutInProgress = false;
            noAdsRestorePending = false;
            noAdsOwned = true;
            noAdsEntitlementResolved = true;
            if (noAdsEntitlementRequest) noAdsGrantDuringStatusCheck = true;
            RaiseNoAdsOwnershipChanged();
            SetReadyOrUnavailable();
            return;
        }
        // Live settlement is performed and reported by the server. A store
        // confirmation callback must never clean up its durable journal or
        // alter its recovery state, even if delivered unexpectedly.
        if (IsLiveAuthorized) return;
        string confirmedProduct = ProductIdForOrder(order);
        if (order is not ConfirmedOrder || order.Info?.Google == null || !IsAuthorized || pendingOrder == null
            || order.Info.Google.PurchaseToken != pendingOrder.Info.Google.PurchaseToken
            || confirmedProduct == null || !string.Equals(confirmedProduct, ProductIdForOrder(pendingOrder), StringComparison.Ordinal)
            || order.Info.Google.ObfuscatedAccountId != RemoteGooglePlayIapOutbox.AccountIdForPlayer(ownerPlayerId))
        {
            if (pendingOrder != null) SetState(GooglePlayTestPurchaseState.Retry);
            return;
        }
        try { new RemoteGooglePlayIapOutbox().RemoveConfirmed(ownerPlayerId, order.Info.Google.PurchaseToken); }
        catch (Exception exception)
        {
            Debug.LogWarning("[GooglePlayTest] Confirmation journal cleanup failed: " + exception.GetType().Name);
            SetState(GooglePlayTestPurchaseState.Retry);
            return;
        }
        pendingOrder = null;
        activeProductId = null;
        if (!purchasesFetched)
        {
            SetState(GooglePlayTestPurchaseState.Unavailable);
            if (!processing) RequestPurchases();
        }
        else SetReadyOrUnavailable();
    }

    string AccountIdForPlayer(string playerId, string productId = null) => IsLiveAuthorized
        && !(IsDevParityAuthorized && productId == GooglePlayNoAdsCatalog.ProductId)
        ? RemoteLiveGooglePlayIapOutbox.AccountIdForPlayer(playerId)
        : RemoteGooglePlayIapOutbox.AccountIdForPlayer(playerId);

    void HandleLivePurchasesFetched(Orders orders)
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        foreignPlayOrder = false;
#endif
        if (orders == null || orders.PendingOrders.Count + orders.DeferredOrders.Count > 1)
        { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); return; }
        purchasesFetched = true;
        latestLiveOrders = orders;
        if (RequiresNoAdsEntitlement && !noAdsEntitlementResolved)
        { SetState(GooglePlayTestPurchaseState.Unavailable); return; }
        if (orders.PendingOrders.Count == 1)
        {
            var fetched = orders.PendingOrders[0];
            if (IsSettledPlayToken(liveSettledToken, fetched?.Info?.Google?.PurchaseToken))
            {
                if (!string.Equals(ProductIdForOrder(fetched), activeProductId, StringComparison.Ordinal))
                {
                    purchasesFetched = false;
                    SetState(GooglePlayTestPurchaseState.Unavailable);
                    return;
                }
                pendingOrder = fetched;
                purchasesFetched = false;
                SetState(GooglePlayTestPurchaseState.Processing);
                ScheduleSettledInventoryRefresh();
                return;
            }
            if (pendingOrder == null) OnPurchasePending(fetched);
            else if (fetched?.Info?.Google == null || pendingOrder.Info?.Google == null
                     || fetched.Info.Google.PurchaseToken != pendingOrder.Info.Google.PurchaseToken)
            { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); }
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
            if (pendingOrder == null && !foreignPlayOrder)
            { purchasesFetched = false; SetState(GooglePlayTestPurchaseState.Unavailable); }
#endif
            return;
        }
        if (orders.DeferredOrders.Count == 1)
        {
            activeProductId = ProductIdForOrder(orders.DeferredOrders[0]);
            SetState(GooglePlayTestPurchaseState.Deferred);
            return;
        }
        if (RequiresNoAdsEntitlement && !noAdsOwned)
        {
            ConfirmedOrder restoredNoAds = orders.ConfirmedOrders?.FirstOrDefault(IsCurrentPlayersNoAdsOrder);
            if (restoredNoAds != null)
            {
                if (IsLiveProductionAuthorized)
                    _ = ProcessLiveNoAdsOrderAsync(restoredNoAds, generation, ownerPlayerId, restore: true);
                else
                    _ = ProcessDevNoAdsOrderAsync(restoredNoAds, generation, ownerPlayerId, restore: true);
                return;
            }
        }
        if (processing || checkoutInProgress) return;
        try
        {
            var entries = new RemoteLiveGooglePlayIapOutbox().LoadAll(ownerPlayerId);
            liveJournalPending = entries.Count != 0;
            if (entries.Count > 1) throw new InvalidOperationException("Multiple live purchases require recovery.");
            if (liveJournalPending)
            {
                activeProductId = entries[0].productId;
                SetState(GooglePlayTestPurchaseState.Retry);
                if (SceneManager.GetSceneByName("Main").isLoaded) RecoverLiveJournal();
                return;
            }
            pendingOrder = null;
            activeProductId = null;
            liveSettledToken = null;
            StopSettledInventoryRefresh();
            SetReadyOrUnavailable();
        }
        catch (Exception exception)
        {
            liveJournalPending = true;
            Debug.LogWarning("[GooglePlay] Live purchase recovery unavailable: " + exception.GetType().Name);
            SetState(GooglePlayTestPurchaseState.Unavailable);
        }
    }

    async Task RefreshNoAdsEntitlementAsync(int expectedGeneration, string playerId)
    {
        if (!RequiresNoAdsEntitlement || noAdsEntitlementRequest || string.IsNullOrWhiteSpace(playerId)) return;
        bool production = IsLiveProductionAuthorized;
        bool liveOrderFlow = IsLiveAuthorized;
        bool available = production
            ? BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveNoAds == true
            : BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayDevNoAds == true;
        if (!available)
        {
            noAdsEntitlementResolved = true;
            noAdsOwned = false;
            RaiseNoAdsOwnershipChanged();
            return;
        }
        noAdsEntitlementRequest = true;
        noAdsGrantDuringStatusCheck = false;
        try
        {
            RemoteLiveGoogleNoAdsEntitlementResponse entitlement;
            using (PlayLoading.BeginBackendRequest())
                entitlement = production
                    ? await RemoteEconomyCoordinator.GetOrCreate().GetLiveGoogleNoAdsEntitlementAsync()
                    : await RemoteEconomyCoordinator.GetOrCreate().GetDevGoogleNoAdsEntitlementAsync();
            if (this == null || expectedGeneration != generation || !RequiresNoAdsEntitlement
                || production != IsLiveProductionAuthorized || liveOrderFlow != IsLiveAuthorized
                || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId) return;
            if (!(noAdsGrantDuringStatusCheck && noAdsOwned)) noAdsOwned = entitlement.owned;
            noAdsGrantDuringStatusCheck = false;
            noAdsEntitlementResolved = true;
            RaiseNoAdsOwnershipChanged();
            Orders inventory = liveOrderFlow ? latestLiveOrders : null;
            if (liveOrderFlow && inventory != null) HandleLivePurchasesFetched(inventory);
            else SetReadyOrUnavailable();
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                Debug.LogWarning("[GooglePlay] Ad-removal ownership check is pending: " + exception.GetType().Name);
                if (!noAdsEntitlementResolved) SetState(GooglePlayTestPurchaseState.Unavailable);
            }
        }
        finally
        {
            if (expectedGeneration == generation)
            {
                noAdsEntitlementRequest = false;
                Changed?.Invoke();
            }
        }
    }

    async Task ProcessDevNoAdsOrderAsync(Order order, int expectedGeneration, string playerId, bool restore)
    {
        if (processing || store == null || !IsDevNoAdsAuthorized || order?.Info?.Google == null) return;
        string token = order.Info.Google.PurchaseToken;
        if (string.IsNullOrWhiteSpace(token) || ProductIdForOrder(order) != GooglePlayNoAdsCatalog.ProductId) return;
        bool isPendingOrder = order is PendingOrder;
        processing = true;
        noAdsRestorePending = !isPendingOrder;
        activeProductId = GooglePlayNoAdsCatalog.ProductId;
        SetState(GooglePlayTestPurchaseState.Processing);
        try
        {
            RemoteLiveGoogleNoAdsClaimResponse receipt;
            using (PlayLoading.BeginBackendRequest())
                receipt = await RemoteEconomyCoordinator.GetOrCreate().ClaimDevGoogleNoAdsAsync(token, restore);
            if (this == null || expectedGeneration != generation || !IsDevNoAdsAuthorized
                || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId) return;
            if (receipt == null || !receipt.granted || !receipt.owned
                || receipt.productId != GooglePlayNoAdsCatalog.ProductId)
                throw new InvalidOperationException("The development ad-removal receipt is invalid.");
            noAdsOwned = true;
            noAdsEntitlementResolved = true;
            if (noAdsEntitlementRequest) noAdsGrantDuringStatusCheck = true;
            RaiseNoAdsOwnershipChanged();
            if (isPendingOrder)
            {
                pendingOrder = (PendingOrder)order;
                checkoutInProgress = false;
                noAdsRestorePending = false;
                store.ConfirmPurchase((PendingOrder)order);
            }
            else
            {
                noAdsRestorePending = false;
                activeProductId = null;
                SetReadyOrUnavailable();
            }
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                noAdsRestorePending = !isPendingOrder;
                activeProductId = GooglePlayNoAdsCatalog.ProductId;
                Debug.LogWarning("[GooglePlayTest] Ad-removal recovery is pending: " + exception.GetType().Name);
                SetState(GooglePlayTestPurchaseState.Retry);
            }
        }
        finally
        {
            if (expectedGeneration == generation) processing = false;
        }
    }

    async Task ProcessLiveNoAdsOrderAsync(Order order, int expectedGeneration, string playerId, bool restore)
    {
        if (processing || store == null || !IsLiveProductionAuthorized || order?.Info?.Google == null) return;
        string token = order.Info.Google.PurchaseToken;
        if (string.IsNullOrWhiteSpace(token) || ProductIdForOrder(order) != GooglePlayNoAdsCatalog.ProductId) return;
        bool isPendingOrder = order is PendingOrder;
        processing = true;
        noAdsRestorePending = !isPendingOrder;
        activeProductId = GooglePlayNoAdsCatalog.ProductId;
        SetState(GooglePlayTestPurchaseState.Processing);
        try
        {
            RemoteLiveGoogleNoAdsClaimResponse receipt;
            using (PlayLoading.BeginBackendRequest())
                receipt = await RemoteEconomyCoordinator.GetOrCreate().ClaimLiveGoogleNoAdsAsync(token, restore);
            if (this == null || expectedGeneration != generation || !IsLiveProductionAuthorized
                || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId) return;
            if (receipt == null || !receipt.granted || !receipt.owned
                || receipt.productId != GooglePlayNoAdsCatalog.ProductId)
                throw new InvalidOperationException("The ad-removal receipt is invalid.");
            noAdsOwned = true;
            noAdsEntitlementResolved = true;
            if (noAdsEntitlementRequest) noAdsGrantDuringStatusCheck = true;
            RaiseNoAdsOwnershipChanged();
            if (isPendingOrder)
            {
                pendingOrder = (PendingOrder)order;
                checkoutInProgress = false;
                noAdsRestorePending = false;
                // The server has durably granted ownership before Play is acknowledged.
                store.ConfirmPurchase((PendingOrder)order);
            }
            else
            {
                noAdsRestorePending = false;
                activeProductId = null;
                latestLiveOrders = null;
                SetReadyOrUnavailable();
            }
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                noAdsRestorePending = !isPendingOrder;
                activeProductId = GooglePlayNoAdsCatalog.ProductId;
                Debug.LogWarning("[GooglePlay] Ad-removal purchase recovery is pending: " + exception.GetType().Name);
                SetState(GooglePlayTestPurchaseState.Retry);
            }
        }
        finally
        {
            if (expectedGeneration == generation) processing = false;
        }
    }

    void RaiseNoAdsOwnershipChanged()
    {
        Changed?.Invoke();
    }

    void RecoverLiveJournal()
    {
        if (!IsLiveAuthorized || processing) return;
        try
        {
            var entries = new RemoteLiveGooglePlayIapOutbox().LoadAll(ownerPlayerId);
            if (entries.Count != 1) throw new InvalidOperationException("A single live purchase journal is required.");
            _ = ProcessLiveTokenAsync(entries[0].purchaseToken, generation, ownerPlayerId, entries[0].productId);
        }
        catch (Exception exception)
        {
            liveJournalPending = true;
            Debug.LogWarning("[GooglePlay] Live purchase recovery unavailable: " + exception.GetType().Name);
            SetState(GooglePlayTestPurchaseState.Unavailable);
        }
    }

    async System.Threading.Tasks.Task ProcessLiveTokenAsync(string token, int expectedGeneration, string playerId, string productId)
    {
        if (processing || store == null || !IsLiveAuthorized) return;
        if (!RemoteLiveGooglePlayIapOutbox.IsSupportedProduct(productId))
        {
            liveJournalPending = true;
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
        processing = true;
        bool refresh = false;
        try
        {
            liveJournalPending = true;
            RemoteLiveGooglePlayClaimResponse receipt;
            using (PlayLoading.BeginBackendRequest())
                receipt = await RemoteEconomyCoordinator.GetOrCreate().ClaimGooglePlayLiveAsync(token, productId);
            if (this == null || expectedGeneration != generation || !IsLiveAuthorized
                || BackendSession.HandshakeResult?.Bootstrap?.state?.playerId != playerId) return;
            liveJournalPending = receipt.consumePending;
            if (receipt.consumePending)
            {
                activeProductId = productId;
                SetState(GooglePlayTestPurchaseState.Retry);
            }
            else
            {
                // Google is consumed by the backend. A fresh inventory clears
                // Unity IAP's pending cache without issuing a second consume.
                liveSettledToken = token;
                settledInventoryAttempts = 0;
                discardPreSettlementInventory = fetchingPurchases;
                latestLiveOrders = null;
                pendingOrder = null;
                purchasesFetched = false;
                refresh = true;
            }
        }
        catch (Exception exception)
        {
            if (this != null && expectedGeneration == generation)
            {
                liveJournalPending = true;
                Debug.LogWarning("[GooglePlay] Live purchase recovery pending: " + exception.GetType().Name);
                SetState(GooglePlayTestPurchaseState.Retry);
            }
        }
        finally
        {
            if (expectedGeneration == generation)
            {
                processing = false;
                if (refresh && IsLiveAuthorized)
                {
                    RequestPurchases();
                    ScheduleSettledInventoryRefresh();
                }
            }
        }
    }

    internal static bool IsSettledPlayToken(string settled, string received) =>
        !string.IsNullOrEmpty(settled) && string.Equals(settled, received, StringComparison.Ordinal);

    bool DiscardPreSettlementInventory()
    {
        if (!discardPreSettlementInventory || string.IsNullOrEmpty(liveSettledToken)) return false;
        discardPreSettlementInventory = false;
        purchasesFetched = false;
        latestLiveOrders = null;
        return true;
    }

    void StopSettledInventoryRefresh()
    {
        if (settledInventoryRefresh != null) StopCoroutine(settledInventoryRefresh);
        settledInventoryRefresh = null;
        settledInventoryAttempts = 0;
        discardPreSettlementInventory = false;
    }

    void ScheduleSettledInventoryRefresh()
    {
        if (settledInventoryRefresh != null || string.IsNullOrEmpty(liveSettledToken)) return;
        if (settledInventoryAttempts >= SettledInventoryRefreshLimit)
        {
            SetState(GooglePlayTestPurchaseState.Retry);
            return;
        }
        SetState(GooglePlayTestPurchaseState.Processing);
        settledInventoryRefresh = StartCoroutine(RefreshSettledInventoryAfterDelay(generation, liveSettledToken));
    }

    IEnumerator RefreshSettledInventoryAfterDelay(int expectedGeneration, string token)
    {
        yield return new WaitForSecondsRealtime(1.5f);
        if (this == null || expectedGeneration != generation || !IsLiveAuthorized
            || !IsSettledPlayToken(liveSettledToken, token)) yield break;
        settledInventoryRefresh = null;
        settledInventoryAttempts++;
        if (!fetchingPurchases)
        {
            purchasesFetched = false;
            RequestPurchases();
        }
        // Also cover an inventory request already in flight when settlement
        // finished. Never allow another checkout before Play confirms it.
        if (this != null && expectedGeneration == generation && IsSettledPlayToken(liveSettledToken, token))
            ScheduleSettledInventoryRefresh();
    }

    void OnApplicationPause(bool paused)
    {
        if (!paused && store != null && IsAuthorized)
        {
            FetchProductCatalog();
        }
    }

    void SetState(GooglePlayTestPurchaseState next)
    {
        if (State == next) return;
        State = next;
        Changed?.Invoke();
    }
}
