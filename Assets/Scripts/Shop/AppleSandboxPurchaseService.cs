using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Purchasing;

public enum AppleSandboxPurchaseState { Unavailable, Ready, Processing, Retry, Deferred }

/// <summary>StoreKit 2 purchases gated by the server's verified purchase capabilities.</summary>
public sealed class AppleSandboxPurchaseService : MonoBehaviour, IRewardedAdEntitlementProvider
{
    const string DevelopmentBundle = "com.ninedragonsgames.shootshoothero.dev";
    const string ProductionBundle = "com.komopirates.shootshoothero";
    static AppleSandboxPurchaseService instance;
    readonly Dictionary<string, Product> products = new(StringComparer.Ordinal);
    readonly Dictionary<string, ShopStorePrice> prices = new(StringComparer.Ordinal);
    StoreController store;
    ShopStorePriceFeed priceFeed;
    PendingOrder pendingOrder;
    string ownerPlayerId, activeProductId;
    int generation;
    int inventoryRevision, requestedInventoryRevision, noAdsRevision, restoreRevision;
    bool connecting, fetchingPurchases, purchasesFetched, checkout, processing;
    bool noAdsResolved, noAdsOwned, checkingNoAds, restoringNoAds, requestingRestore;
    Action<StoreConnectionFailureDescription> disconnected;
    Action<List<Product>> productsFetched;
    Action<ProductFetchFailed> productsFailed;
    Action<Orders> inventoryFetched;
    Action<PurchasesFetchFailureDescription> inventoryFailed;
    Action<PendingOrder> pending;
    Action<DeferredOrder> deferred;
    Action<FailedOrder> failed;
    Action<Order> confirmed;

    public static AppleSandboxPurchaseService Existing => instance;
    public AppleSandboxPurchaseState State { get; private set; } = AppleSandboxPurchaseState.Unavailable;
    public string ActiveProductId => activeProductId;
    public event Action Changed;
    public bool IsResolved => noAdsResolved;
    public bool IsOwned => noAdsResolved && noAdsOwned;
    public bool IsNoAdsEntitlementResolved => IsResolved;
    public bool IsNoAdsOwned => IsOwned;
    public bool IsRestoringPurchases => requestingRestore || restoringNoAds;
    static bool RefundQaBusy =>
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
        ProjectSRefundQA.IsBusy;
#else
        false;
#endif
    public bool CanRestorePurchases => IsAuthorized && store != null && !fetchingPurchases
        && !checkout && !processing && !restoringNoAds && !requestingRestore && pendingOrder == null
        && State != AppleSandboxPurchaseState.Processing && State != AppleSandboxPurchaseState.Deferred
        && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking && !RefundQaBusy;
    public bool IsNoAdsCheckoutAvailable => IsAuthorized && CheckoutEnabled && noAdsResolved && !noAdsOwned && !RefundQaBusy;
    public bool CanSkipAd(string placementId) => IsOwned && RewardedAdClaimTransaction.IsValidPlacementId(placementId);
    public bool IsAuthorized => Application.platform == RuntimePlatform.IPhonePlayer
        && IsSupportedIdentity(Application.identifier, ProjectSBackendSettings.LoadFromResources()?.Environment)
        && BackendSession.State == BackendSessionState.Ready
        && (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true)
        && Guid.TryParse(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, out _);
    public bool BlocksAccountChanges => checkout || processing || restoringNoAds || requestingRestore || pendingOrder != null || RefundQaBusy
        || State == AppleSandboxPurchaseState.Processing || State == AppleSandboxPurchaseState.Deferred;
    public bool CanInteractWithProduct(string productId) => IsAuthorized && !RefundQaBusy
        && ((State == AppleSandboxPurchaseState.Retry && pendingOrder != null && productId == activeProductId)
            || (productId == GooglePlayNoAdsCatalog.ProductId && !noAdsResolved && !checkingNoAds && !restoringNoAds)
            || CanBuyProduct(productId));

    internal static bool CheckoutAllowed(bool sandbox, bool liveRecovery, bool liveCheckout) =>
        liveRecovery ? liveCheckout : sandbox;

    bool CheckoutEnabled => CheckoutAllowed(
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true,
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true,
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLiveCheckout == true);

    bool CanBuyProduct(string id) => IsAuthorized && CheckoutEnabled && store != null && purchasesFetched
        && noAdsResolved && !checkout && !processing && pendingOrder == null && State == AppleSandboxPurchaseState.Ready
        && (id != GooglePlayNoAdsCatalog.ProductId || !noAdsOwned)
        && products.TryGetValue(id, out Product product) && product != null && product.availableToPurchase
        && prices.ContainsKey(id) && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking && !RefundQaBusy;

#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
    internal void NotifyRefundQaBusyChanged() => Changed?.Invoke();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void CreateForIos()
    {
#if UNITY_IOS && !UNITY_EDITOR
        if ((Application.identifier != DevelopmentBundle && Application.identifier != ProductionBundle) || instance != null) return;
        var owner = new GameObject(nameof(AppleSandboxPurchaseService));
        DontDestroyOnLoad(owner);
        instance = owner.AddComponent<AppleSandboxPurchaseService>();
#endif
    }

    public static bool IsSupportedIdentity(string bundle, string environment) =>
        (bundle == DevelopmentBundle && environment == "dev") ||
        (bundle == ProductionBundle && environment == "live");

    // The DEV and official apps cannot own the same App Store product IDs.
    // Keep the existing logical game IDs while StoreKit uses the app's IDs.
    public static string StoreProductId(string logicalId, string bundle, string environment)
    {
        if (!IsSupportedIdentity(bundle, environment)) return null;
        if (logicalId != GooglePlayNoAdsCatalog.ProductId
            && !GooglePlayTestGemCatalog.TryGetGems(logicalId, GooglePlayTestGemCatalog.CurrentVersion, out _)) return null;
        return bundle == DevelopmentBundle ? logicalId : logicalId.Replace("projects.", "projects.ios.");
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        BackendSession.StateChanged += OnSessionChanged;
        OnSessionChanged(BackendSession.State);
    }

    void OnDestroy()
    {
        BackendSession.StateChanged -= OnSessionChanged;
        DetachStore();
        if (ReferenceEquals(instance, this)) { RewardedAdEntitlements.SetProvider(null); instance = null; }
    }

    void OnSessionChanged(BackendSessionState state)
    {
        generation++;
        DetachStore();
        ownerPlayerId = IsAuthorized ? BackendSession.HandshakeResult.Bootstrap.state.playerId : null;
        products.Clear(); prices.Clear(); priceFeed?.Clear();
        pendingOrder = null; activeProductId = null;
        fetchingPurchases = purchasesFetched = checkout = processing = false;
        inventoryRevision = requestedInventoryRevision = noAdsRevision = 0;
        noAdsResolved = noAdsOwned = checkingNoAds = restoringNoAds = requestingRestore = false;
        SetState(AppleSandboxPurchaseState.Unavailable);
        RewardedAdEntitlements.SetProvider(IsAuthorized ? this : null);
        if (IsAuthorized)
        {
            _ = RefreshOwnershipAsync(generation, ownerPlayerId);
            _ = InitializeAsync(generation, ownerPlayerId);
        }
    }

    bool Current(int expectedGeneration, string playerId) => this != null && expectedGeneration == generation
        && IsAuthorized && ownerPlayerId == playerId && BackendSession.HandshakeResult?.Bootstrap?.state?.playerId == playerId;

    async Task InitializeAsync(int expectedGeneration, string playerId)
    {
        if (connecting || !Current(expectedGeneration, playerId)) return;
        connecting = true;
        try
        {
            store = UnityIAPServices.StoreController(AppleAppStore.Name);
            StoreController connection = store;
            bool CurrentConnection() => Current(expectedGeneration, playerId) && ReferenceEquals(store, connection);
            disconnected = value => { if (CurrentConnection()) OnDisconnected(value); };
            productsFetched = value => { if (CurrentConnection()) OnProductsFetched(value); };
            productsFailed = value => { if (CurrentConnection()) OnProductsFailed(value); };
            inventoryFetched = value => { if (CurrentConnection()) OnPurchasesFetched(value); };
            inventoryFailed = value => { if (CurrentConnection()) OnPurchasesFailed(value); };
            pending = value => { if (CurrentConnection()) OnPending(value); };
            deferred = value => { if (CurrentConnection()) OnDeferred(value); };
            failed = value => { if (CurrentConnection()) OnFailed(value); };
            confirmed = value => { if (CurrentConnection()) OnConfirmed(value); };
            connection.OnStoreDisconnected += disconnected;
            connection.OnProductsFetched += productsFetched;
            connection.OnProductsFetchFailed += productsFailed;
            connection.OnPurchasesFetched += inventoryFetched;
            connection.OnPurchasesFetchFailed += inventoryFailed;
            connection.OnPurchasePending += pending;
            connection.OnPurchaseDeferred += deferred;
            connection.OnPurchaseFailed += failed;
            connection.OnPurchaseConfirmed += confirmed;
            connection.ProcessPendingOrdersOnPurchasesFetched(false);
            await connection.Connect();
            if (!CurrentConnection()) return;
            if (connection.AppleStoreExtendedService == null)
                throw new InvalidOperationException("StoreKit is unavailable.");
            connection.AppleStoreExtendedService.SetAppAccountToken(Guid.Parse(playerId));
            var definitions = new List<ProductDefinition>();
            string bundle = Application.identifier;
            string environment = ProjectSBackendSettings.LoadFromResources()?.Environment;
            foreach (string id in GooglePlayTestGemCatalog.ProductIds)
                definitions.Add(new ProductDefinition(id, StoreProductId(id, bundle, environment), ProductType.Consumable));
            definitions.Add(new ProductDefinition(GooglePlayNoAdsCatalog.ProductId,
                StoreProductId(GooglePlayNoAdsCatalog.ProductId, bundle, environment), ProductType.NonConsumable));
            connection.FetchProducts(definitions);
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId))
            {
                SetState(AppleSandboxPurchaseState.Unavailable);
                Debug.LogWarning("[AppleSandbox] Store initialization failed: " + error.GetType().Name);
            }
        }
        finally
        {
            connecting = false;
            if (this != null && expectedGeneration != generation && IsAuthorized) _ = InitializeAsync(generation, ownerPlayerId);
        }
    }

    void DetachStore()
    {
        if (store == null) return;
        store.OnStoreDisconnected -= disconnected;
        store.OnProductsFetched -= productsFetched;
        store.OnProductsFetchFailed -= productsFailed;
        store.OnPurchasesFetched -= inventoryFetched;
        store.OnPurchasesFetchFailed -= inventoryFailed;
        store.OnPurchasePending -= pending;
        store.OnPurchaseDeferred -= deferred;
        store.OnPurchaseFailed -= failed;
        store.OnPurchaseConfirmed -= confirmed;
        store = null;
    }

    public void AttachPriceFeed(ShopStorePriceFeed feed) { priceFeed = feed; PublishPrices(); }
    public void DetachPriceFeed(ShopStorePriceFeed feed) { if (priceFeed == feed) priceFeed = null; }
    public bool TryGetLocalizedPrice(string id, out string localizedPrice)
    {
        localizedPrice = null;
        return prices.TryGetValue(id, out var price) && (localizedPrice = price.LocalizedPrice) != null;
    }
    void PublishPrices() { if (priceFeed != null) priceFeed.ReplacePrices(prices.Values); }

    void OnProductsFetched(List<Product> fetched)
    {
        foreach (var product in fetched ?? new List<Product>())
        {
            string id = product?.definition?.id;
            if ((id != GooglePlayNoAdsCatalog.ProductId
                    && !GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _))
                || !product.availableToPurchase || product.metadata == null || products.ContainsKey(id)) continue;
            var price = new ShopStorePrice(id, product.metadata.localizedPriceString, product.metadata.isoCurrencyCode);
            if (!price.IsValid) continue;
            products.Add(id, product); prices.Add(id, price);
        }
        PublishPrices();
        RequestPurchases();
    }

    void OnProductsFailed(ProductFetchFailed failure)
    {
        foreach (var item in failure?.FailedFetchProducts ?? new List<ProductDefinition>())
            if (item?.id != null) { products.Remove(item.id); prices.Remove(item.id); }
        PublishPrices();
        if (!purchasesFetched) RequestPurchases(); else SetReady();
    }

    void OnDisconnected(StoreConnectionFailureDescription _)
    {
        products.Clear(); prices.Clear(); priceFeed?.Clear();
        purchasesFetched = fetchingPurchases = requestingRestore = false;
        restoreRevision++; // Ignore a late restore callback from this connection.
        SetState(AppleSandboxPurchaseState.Unavailable);
    }

    void RequestPurchases()
    {
        if (fetchingPurchases || store == null) return;
        fetchingPurchases = true;
        requestedInventoryRevision = inventoryRevision;
        try { store.FetchPurchases(); }
        catch (Exception error)
        {
            fetchingPurchases = purchasesFetched = false;
            SetState(pendingOrder != null ? AppleSandboxPurchaseState.Retry : AppleSandboxPurchaseState.Unavailable);
            Debug.LogWarning("[AppleSandbox] Inventory unavailable: " + error.GetType().Name);
        }
    }

    void OnPurchasesFetched(Orders orders)
    {
        fetchingPurchases = false;
        if (requestedInventoryRevision != inventoryRevision)
        { purchasesFetched = false; RequestPurchases(); return; }
        if (processing || checkout) return; // An earlier fetch cannot prove completion of a newer order.
        if (orders == null || orders.PendingOrders.Count + orders.DeferredOrders.Count > 1)
        { purchasesFetched = false; SetState(AppleSandboxPurchaseState.Unavailable); return; }
        purchasesFetched = true;
        if (orders.PendingOrders.Count == 1) { OnPending(orders.PendingOrders[0]); return; }
        if (orders.DeferredOrders.Count == 1)
        { activeProductId = ProductId(orders.DeferredOrders[0]); SetState(AppleSandboxPurchaseState.Deferred); return; }
        try
        {
            var journal = new RemoteAppleIapOutbox();
            foreach (var entry in journal.LoadAll(ownerPlayerId))
            {
                if (!entry.granted || !products.ContainsKey(entry.productId))
                { SetState(AppleSandboxPurchaseState.Unavailable); return; }
                journal.RemoveConfirmed(ownerPlayerId, entry.signedTransaction);
            }
        }
        catch (Exception error)
        {
            Debug.LogWarning("[AppleSandbox] Journal recovery failed: " + error.GetType().Name);
            SetState(AppleSandboxPurchaseState.Unavailable); return;
        }
        // StoreKit may already have finished a non-consumable transaction
        // while its server response was lost. Reconcile the confirmed proof
        // for the same game account before offering a second checkout.
        var restoredNoAds = orders.ConfirmedOrders?.FirstOrDefault(order =>
            ProductId(order) == GooglePlayNoAdsCatalog.ProductId
            && Guid.TryParse(ownerPlayerId, out Guid owner)
            && order?.Info?.Apple?.AppAccountToken == owner
            && !string.IsNullOrWhiteSpace(order.Info.Apple.jwsRepresentation)
            && order.Info.Apple.jwsRepresentation.Length <= 32768);
        // Reconcile Apple's own transaction even when Google already supplies
        // no-ads. The two purchases remain independent if either is refunded.
        if (restoredNoAds != null)
        {
            _ = RestoreConfirmedNoAdsAsync(restoredNoAds, generation, ownerPlayerId);
            return;
        }
        activeProductId = null;
        SetReady();
    }

    void OnPurchasesFailed(PurchasesFetchFailureDescription _)
    {
        if (requestedInventoryRevision != inventoryRevision)
        { fetchingPurchases = purchasesFetched = false; RequestPurchases(); return; }
        fetchingPurchases = purchasesFetched = false;
        SetState(pendingOrder != null ? AppleSandboxPurchaseState.Retry : AppleSandboxPurchaseState.Unavailable);
    }
    void OnDeferred(DeferredOrder order)
    { checkout = false; activeProductId = ProductId(order) ?? activeProductId; SetState(AppleSandboxPurchaseState.Deferred); }
    void OnFailed(FailedOrder _)
    { checkout = false; if (pendingOrder != null) SetState(AppleSandboxPurchaseState.Retry); else { activeProductId = null; SetReady(); } }

    static string ProductId(Order order)
    {
        var items = order?.CartOrdered?.Items()?.ToArray();
        string id = items?.Length == 1 ? items[0]?.Product?.definition?.id : null;
        return id == GooglePlayNoAdsCatalog.ProductId
            || GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _) ? id : null;
    }

    void OnPending(PendingOrder order)
    {
        string id = ProductId(order);
        var info = order?.Info?.Apple;
        if (id == null || info == null || !Guid.TryParse(ownerPlayerId, out Guid owner)
            || info.AppAccountToken != owner || string.IsNullOrWhiteSpace(info.jwsRepresentation)
            || info.jwsRepresentation.Length > 32768)
        { checkout = false; purchasesFetched = false; SetState(AppleSandboxPurchaseState.Unavailable); return; }
        if (pendingOrder != null && pendingOrder.Info?.Apple?.jwsRepresentation != info.jwsRepresentation)
        { purchasesFetched = false; SetState(AppleSandboxPurchaseState.Unavailable); return; }
        if (pendingOrder == null) { inventoryRevision++; purchasesFetched = false; }
        pendingOrder = order; activeProductId = id; checkout = false;
        if (!processing) _ = SettleAsync(order, generation, ownerPlayerId, id);
    }

    async Task SettleAsync(PendingOrder order, int expectedGeneration, string playerId, string productId)
    {
        if (processing || !Current(expectedGeneration, playerId)) return;
        processing = true; SetState(AppleSandboxPurchaseState.Processing);
        try
        {
            string jws = order.Info.Apple.jwsRepresentation;
            if (productId == GooglePlayNoAdsCatalog.ProductId)
            {
                var result = await RemoteEconomyCoordinator.GetOrCreate().ClaimAppleSandboxNoAdsAsync(jws);
                if (!Current(expectedGeneration, playerId)) return;
                noAdsRevision++;
                noAdsOwned = result.owned; noAdsResolved = true; Changed?.Invoke();
            }
            else if (BackendSession.UsesGooglePlayLiveServerOwnedGem)
                // StoreKit keeps this transaction pending until the server
                // confirms it; a lost response is safely retried by receipt.
                await RemoteEconomyCoordinator.GetOrCreate().ClaimAppleSandboxLedgerAsync(jws, productId);
            else
                await RemoteEconomyCoordinator.GetOrCreate().ClaimAppleSandboxAsync(jws, productId);
            if (!Current(expectedGeneration, playerId) || store == null) return;
            store.ConfirmPurchase(order);
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId))
            {
                SetState(AppleSandboxPurchaseState.Retry);
                Debug.LogWarning("[AppleSandbox] Settlement needs recovery: " + error.GetType().Name);
                BackendServiceControlOverlay.ShowRequestFailure(error, true);
            }
        }
        finally { if (Current(expectedGeneration, playerId)) processing = false; }
    }

    void OnConfirmed(Order order)
    {
        if (pendingOrder == null || ProductId(order) != activeProductId || order is not ConfirmedOrder)
        { SetState(AppleSandboxPurchaseState.Retry); return; }
        string expectedId = pendingOrder.Info?.TransactionID;
        string confirmedId = order.Info?.TransactionID;
        if (!string.IsNullOrEmpty(confirmedId) && !string.Equals(expectedId, confirmedId, StringComparison.Ordinal))
        { SetState(AppleSandboxPurchaseState.Retry); return; }
        pendingOrder = null; checkout = false; processing = false; purchasesFetched = false;
        inventoryRevision++;
        SetState(AppleSandboxPurchaseState.Processing);
        RequestPurchases(); // Only a fresh, successful inventory removes a granted journal.
    }

    public void BuyOrRetry(string productId)
    {
        if (!IsAuthorized || RefundQaBusy) return;
        if (productId == GooglePlayNoAdsCatalog.ProductId && !noAdsResolved) { RetryNoAdsRecovery(); return; }
        if (State == AppleSandboxPurchaseState.Retry && pendingOrder != null && productId == activeProductId)
        { OnPending(pendingOrder); return; }
        if (!CanBuyProduct(productId)) return;
        activeProductId = productId; checkout = true; SetState(AppleSandboxPurchaseState.Processing);
        try { store.PurchaseProduct(products[productId]); }
        catch (Exception error)
        {
            Debug.LogWarning("[AppleSandbox] Checkout could not start: " + error.GetType().Name);
            checkout = false; activeProductId = null; SetReady();
        }
    }

    public void RetryNoAdsRecovery()
    {
        if (!IsAuthorized || checkingNoAds || restoringNoAds) return;
        if (pendingOrder != null && activeProductId == GooglePlayNoAdsCatalog.ProductId) { OnPending(pendingOrder); return; }
        _ = RefreshOwnershipAsync(generation, ownerPlayerId);
        if (store != null && !purchasesFetched) RequestPurchases();
    }

    // StoreKit may ask for App Store credentials, so this is called only by the
    // player's explicit Restore Purchases button, never automatically on launch.
    public void RestorePurchases()
    {
        if (!CanRestorePurchases) return;
        int expectedGeneration = generation;
        int expectedRestore = ++restoreRevision;
        string playerId = ownerPlayerId;
        StoreController connection = store;
        requestingRestore = fetchingPurchases = true;
        requestedInventoryRevision = inventoryRevision;
        activeProductId = GooglePlayNoAdsCatalog.ProductId;
        SetState(AppleSandboxPurchaseState.Processing);
        try
        {
            connection.RestoreTransactions((success, _) =>
            {
                if (!Current(expectedGeneration, playerId) || !ReferenceEquals(store, connection)
                    || expectedRestore != restoreRevision) return;
                requestingRestore = false;
                if (!success)
                {
                    fetchingPurchases = false;
                    SetState(AppleSandboxPurchaseState.Retry);
                }
                else Changed?.Invoke(); // Unity IAP fetches purchases before this callback.
            });
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId) && expectedRestore == restoreRevision)
            {
                requestingRestore = fetchingPurchases = false;
                SetState(AppleSandboxPurchaseState.Retry);
                Debug.LogWarning("[AppleSandbox] Restore could not start: " + error.GetType().Name);
            }
        }
    }

    async Task RestoreConfirmedNoAdsAsync(ConfirmedOrder order, int expectedGeneration, string playerId)
    {
        if (restoringNoAds || !Current(expectedGeneration, playerId)) return;
        restoringNoAds = true;
        noAdsRevision++; // An older ownership query cannot overwrite this recovery.
        noAdsResolved = false;
        SetState(AppleSandboxPurchaseState.Processing);
        try
        {
            var result = await RemoteEconomyCoordinator.GetOrCreate().ClaimAppleSandboxNoAdsAsync(
                order.Info.Apple.jwsRepresentation);
            if (!Current(expectedGeneration, playerId)) return;
            noAdsOwned = result.owned; noAdsResolved = true; Changed?.Invoke();
        }
        catch (RemotePlayerApiException error) when (error.ErrorCode == "TRANSACTION_REVOKED")
        {
            if (Current(expectedGeneration, playerId))
            {
                try
                {
                    // Another store may still provide the entitlement.
                    var current = await RemoteEconomyCoordinator.GetOrCreate().GetAppleSandboxNoAdsAsync();
                    if (Current(expectedGeneration, playerId))
                    { noAdsOwned = current.owned; noAdsResolved = true; Changed?.Invoke(); }
                }
                catch (Exception)
                {
                    if (Current(expectedGeneration, playerId)) { noAdsResolved = false; Changed?.Invoke(); }
                }
            }
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId))
            {
                noAdsResolved = false; Changed?.Invoke();
                Debug.LogWarning("[AppleSandbox] Confirmed purchase recovery failed: " + error.GetType().Name);
            }
        }
        finally
        {
            if (Current(expectedGeneration, playerId))
            { restoringNoAds = false; if (!checkout && !processing && pendingOrder == null) SetReady(); }
        }
    }

    async Task RefreshOwnershipAsync(int expectedGeneration, string playerId)
    {
        if (checkingNoAds || !Current(expectedGeneration, playerId)) return;
        checkingNoAds = true;
        int requestedRevision = noAdsRevision;
        try
        {
            var result = await RemoteEconomyCoordinator.GetOrCreate().GetAppleSandboxNoAdsAsync();
            if (!Current(expectedGeneration, playerId) || requestedRevision != noAdsRevision) return;
            noAdsOwned = result.owned; noAdsResolved = true; Changed?.Invoke();
            if (!checkout && !processing && pendingOrder == null) SetReady();
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId) && requestedRevision == noAdsRevision)
            {
                noAdsResolved = false; Changed?.Invoke();
                Debug.LogWarning("[AppleSandbox] Entitlement check failed: " + error.GetType().Name);
            }
        }
        finally
        {
            if (Current(expectedGeneration, playerId)) { checkingNoAds = false; Changed?.Invoke(); }
        }
    }
    void SetReady() => SetState(purchasesFetched && prices.Count > 0 ? AppleSandboxPurchaseState.Ready : AppleSandboxPurchaseState.Unavailable);
    void SetState(AppleSandboxPurchaseState value) { State = value; Changed?.Invoke(); }
}
