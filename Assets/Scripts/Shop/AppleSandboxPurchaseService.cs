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
    int inventoryRevision, requestedInventoryRevision, restoreRevision;
    bool connecting, fetchingPurchases, purchasesFetched, checkout, processing;
    AppleNoAdsRequest noAdsRequest;
    AppleNoAdsRecovery noAds;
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
    public bool IsResolved => noAds?.Resolved == true;
    public bool IsOwned => noAds?.Owned == true;
    public AppleNoAdsIssue NoAdsIssue => noAds?.Issue ?? AppleNoAdsIssue.None;
    public bool IsCheckingNoAds => noAdsRequest == AppleNoAdsRequest.Checkout || noAds?.Checking == true;
    public bool NeedsNoAdsRecovery => noAds?.NeedsRecovery == true;
    public bool IsNoAdsEntitlementResolved => IsResolved;
    public bool IsNoAdsOwned => IsOwned;
    public bool IsRestoringPurchases => noAdsRequest == AppleNoAdsRequest.Restore || noAds?.Restoring == true;
    static bool RefundQaBusy =>
#if UNITY_IOS && !UNITY_EDITOR && PROJECTS_IOS_REFUND_QA
        ProjectSRefundQA.IsBusy;
#else
        false;
#endif
    bool HasCurrentPlayer => IsAuthorized && ownerPlayerId == BackendSession.HandshakeResult.Bootstrap.state.playerId;
    public bool CanRestorePurchases => HasCurrentPlayer && store != null && !fetchingPurchases
        && !checkout && !processing && !IsCheckingNoAds && !IsRestoringPurchases && pendingOrder == null
        && State != AppleSandboxPurchaseState.Processing && State != AppleSandboxPurchaseState.Deferred
        && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking && !RefundQaBusy;
    public bool IsNoAdsCheckoutAvailable => HasCurrentPlayer && CheckoutEnabled && CanOfferNoAds && purchasesFetched && !RefundQaBusy;
    bool CanOfferNoAds => IsResolved && !IsOwned && !NeedsNoAdsRecovery && !IsCheckingNoAds && !IsRestoringPurchases;
    bool CanRetryNoAds => NeedsNoAdsRecovery && NoAdsIssue != AppleNoAdsIssue.OtherAccount
        && NoAdsIssue != AppleNoAdsIssue.Deferred && CanRestorePurchases;
    public bool CanSkipAd(string placementId) => IsOwned && RewardedAdClaimTransaction.IsValidPlacementId(placementId);
    public bool IsAuthorized => Application.platform == RuntimePlatform.IPhonePlayer
        && IsSupportedIdentity(Application.identifier, ProjectSBackendSettings.LoadFromResources()?.Environment)
        && BackendSession.State == BackendSessionState.Ready
        && (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true
            || BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true)
        && Guid.TryParse(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId, out Guid id) && id != Guid.Empty;
    public bool BlocksAccountChanges => checkout || processing || IsRestoringPurchases || noAdsRequest == AppleNoAdsRequest.Checkout
        || pendingOrder != null || RefundQaBusy
        || State == AppleSandboxPurchaseState.Processing || State == AppleSandboxPurchaseState.Deferred;
    public bool CanInteractWithProduct(string productId) => HasCurrentPlayer && !RefundQaBusy
        && ((State == AppleSandboxPurchaseState.Retry && pendingOrder != null && productId == activeProductId)
            || (productId == GooglePlayNoAdsCatalog.ProductId && CanRetryNoAds)
            || CanBuyProduct(productId));

    internal static bool CheckoutAllowed(bool sandbox, bool liveRecovery, bool liveCheckout) =>
        liveRecovery ? liveCheckout : sandbox;

    bool CheckoutEnabled => CheckoutAllowed(
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapSandbox == true,
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLive == true,
            BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleIapLiveCheckout == true);

    bool UidNoAdsCheckout => BackendSession.HandshakeResult?.Bootstrap?.capabilities?.appleUidNoAdsCheckout == true;
    string CheckoutStoreProductId(string id) => GooglePlayNoAdsCatalog.CheckoutProductId(id, UidNoAdsCheckout);

    bool CanBuyProduct(string id) => HasCurrentPlayer && CheckoutEnabled && store != null && InventoryReadyFor(id)
        && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking && !RefundQaBusy;

    bool InventoryReadyFor(string id) => purchasesFetched && !fetchingPurchases && noAdsRequest == AppleNoAdsRequest.Inventory
        && !checkout && !processing && pendingOrder == null && State == AppleSandboxPurchaseState.Ready
        && (id != GooglePlayNoAdsCatalog.ProductId || CanOfferNoAds)
        && products.TryGetValue(CheckoutStoreProductId(id), out Product product) && product != null && product.availableToPurchase
        && prices.ContainsKey(CheckoutStoreProductId(id));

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
        if (!GooglePlayNoAdsCatalog.IsNoAdsProduct(logicalId)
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
        inventoryRevision = requestedInventoryRevision = 0;
        noAdsRequest = AppleNoAdsRequest.Inventory;
        restoreRevision++;
        noAds = null;
        SetState(AppleSandboxPurchaseState.Unavailable);
        RewardedAdEntitlements.SetProvider(IsAuthorized ? this : null);
        if (IsAuthorized)
        {
            int session = generation;
            string player = ownerPlayerId;
            noAds = new AppleNoAdsRecovery(Guid.Parse(player),
                () => RemoteEconomyCoordinator.GetOrCreate().GetAppleSandboxNoAdsAsync(),
                proof => RemoteEconomyCoordinator.GetOrCreate().ClaimAppleSandboxNoAdsAsync(proof),
                order => store.ConfirmPurchase(order), () => Current(session, player), () => Changed?.Invoke(),
                UidNoAdsCheckout);
            _ = noAds.CheckAsync();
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
            // Fetch for recovery even if new checkout is disabled.
            definitions.Add(new ProductDefinition(GooglePlayNoAdsCatalog.UidProductId,
                StoreProductId(GooglePlayNoAdsCatalog.UidProductId, bundle, environment), ProductType.Consumable));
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
        return prices.TryGetValue(CheckoutStoreProductId(id), out var price) && (localizedPrice = price.LocalizedPrice) != null;
    }
    void PublishPrices()
    {
        if (priceFeed == null) return;
        var published = prices.Values.Where(p => !GooglePlayNoAdsCatalog.IsNoAdsProduct(p.ProductId)).ToList();
        if (prices.TryGetValue(CheckoutStoreProductId(GooglePlayNoAdsCatalog.ProductId), out var noAdsPrice))
            published.Add(new ShopStorePrice(GooglePlayNoAdsCatalog.ProductId, noAdsPrice.LocalizedPrice, noAdsPrice.CurrencyCode));
        priceFeed.ReplacePrices(published);
    }

    void OnProductsFetched(List<Product> fetched)
    {
        foreach (var product in fetched ?? new List<Product>())
        {
            string id = product?.definition?.id;
            if ((!GooglePlayNoAdsCatalog.IsNoAdsProduct(id)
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
        purchasesFetched = fetchingPurchases = false;
        noAdsRequest = AppleNoAdsRequest.Inventory;
        checkout = false;
        noAds?.OnDisconnected();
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
            InventoryFailed();
            Debug.LogWarning("[AppleSandbox] Inventory unavailable: " + error.GetType().Name);
        }
    }

    void OnPurchasesFetched(Orders orders)
    {
        fetchingPurchases = false;
        if (requestedInventoryRevision != inventoryRevision)
        { purchasesFetched = false; RequestPurchases(); return; }
        if (processing || checkout) return; // An earlier fetch cannot prove completion of a newer order.
        if (orders == null) { InventoryFailed(); return; }
        var request = noAdsRequest;
        noAdsRequest = AppleNoAdsRequest.Inventory;
        if (request != AppleNoAdsRequest.Checkout)
            _ = noAds.ReconcileAsync(orders, request);

        // A non-consumable is independently recoverable. Keep the one-at-a-time
        // wallet/journal invariant for consumables and fail closed on unknown products.
        var pendingGems = orders.PendingOrders.Where(o => ProductId(o) != GooglePlayNoAdsCatalog.ProductId
            && !IsOtherPlayersGem(o)).ToArray();
        var deferredGems = orders.DeferredOrders.Where(o => ProductId(o) != GooglePlayNoAdsCatalog.ProductId
            && !IsOtherPlayersGem(o)).ToArray();
        if (pendingGems.Length + deferredGems.Length > 1)
        { purchasesFetched = false; SetState(AppleSandboxPurchaseState.Unavailable); return; }
        purchasesFetched = true;
        if (pendingGems.Length == 1 || deferredGems.Length == 1)
        {
            if (request == AppleNoAdsRequest.Checkout)
                _ = noAds.ReconcileAsync(orders, AppleNoAdsRequest.Inventory);
            if (pendingGems.Length == 1) OnPending(pendingGems[0]);
            else OnDeferred(deferredGems[0]);
            return;
        }
        try
        {
            var journal = new RemoteAppleIapOutbox();
            foreach (var entry in journal.LoadAll(ownerPlayerId))
            {
                if (!entry.granted || !products.ContainsKey(entry.productId))
                { purchasesFetched = false; SetState(AppleSandboxPurchaseState.Unavailable); return; }
                journal.RemoveConfirmed(ownerPlayerId, entry.signedTransaction);
            }
        }
        catch (Exception error)
        {
            purchasesFetched = false;
            Debug.LogWarning("[AppleSandbox] Journal recovery failed: " + error.GetType().Name);
            SetState(AppleSandboxPurchaseState.Unavailable); return;
        }
        activeProductId = null;
        if (request == AppleNoAdsRequest.Checkout)
        {
            noAdsRequest = request;
            _ = CompleteNoAdsCheckoutAsync(orders, generation, ownerPlayerId, restoreRevision);
        }
        else SetReady();
    }

    async Task CompleteNoAdsCheckoutAsync(Orders orders, int session, string player, int revision)
    {
        bool eligible = await noAds.ReconcileAsync(orders, AppleNoAdsRequest.Checkout);
        if (revision != restoreRevision || !Current(session, player)) return;
        noAdsRequest = AppleNoAdsRequest.Inventory;
        if (eligible && CanBuyProduct(GooglePlayNoAdsCatalog.ProductId))
            StartCheckout(GooglePlayNoAdsCatalog.ProductId);
        else Changed?.Invoke();
    }

    // An inventory/server response must never open a payment sheet after the popup closed.
    public void CancelNoAdsCheckoutCheck()
    {
        if (noAdsRequest != AppleNoAdsRequest.Checkout) return;
        restoreRevision++;
        noAdsRequest = AppleNoAdsRequest.Inventory;
        Changed?.Invoke();
    }

    void OnPurchasesFailed(PurchasesFetchFailureDescription _)
    {
        if (requestedInventoryRevision != inventoryRevision)
        { fetchingPurchases = purchasesFetched = false; RequestPurchases(); return; }
        InventoryFailed();
    }

    void InventoryFailed()
    {
        fetchingPurchases = false;
        if (noAdsRequest != AppleNoAdsRequest.Inventory || (purchasesFetched && State == AppleSandboxPurchaseState.Ready))
        {
            // A cancelled preflight may still have a fetch in flight. Keep any
            // previously verified inventory unless a gem transaction invalidated it.
            noAdsRequest = AppleNoAdsRequest.Inventory;
            noAds.ReportLookupFailure();
            return;
        }
        purchasesFetched = false;
        noAds?.ReportLookupFailure();
        SetState(pendingOrder != null ? AppleSandboxPurchaseState.Retry : AppleSandboxPurchaseState.Unavailable);
    }

    void EndNoAdsCheckout()
    {
        if (activeProductId != GooglePlayNoAdsCatalog.ProductId) return;
        checkout = false;
        activeProductId = null;
        SetReady();
    }

    void OnDeferred(DeferredOrder order)
    {
        if (UidNoAdsCheckout && BelongsToOtherPlayer(order)
            && ProductId(order) == GooglePlayNoAdsCatalog.ProductId) return;
        if (IsOtherPlayersGem(order)) return;
        string id = ProductId(order) ?? activeProductId;
        if (id == GooglePlayNoAdsCatalog.ProductId)
        {
            noAds.Report(AppleNoAdsIssue.Deferred);
            EndNoAdsCheckout();
            return;
        }
        checkout = false;
        activeProductId = id;
        SetState(AppleSandboxPurchaseState.Deferred);
    }

    void OnFailed(FailedOrder order)
    {
        if (IsOtherPlayersGem(order)) return;
        var reason = order?.FailureReason ?? PurchaseFailureReason.Unknown;
        string id = ProductId(order) ?? activeProductId;
        if (reason != PurchaseFailureReason.UserCancelled)
            Debug.LogWarning($"[AppleIAP] Checkout failed: {id} ({reason})");
        if (id == GooglePlayNoAdsCatalog.ProductId)
        {
            EndNoAdsCheckout();
            if (reason == PurchaseFailureReason.DuplicateTransaction || reason == PurchaseFailureReason.ExistingPurchasePending)
            {
                if (BelongsToOtherPlayer(order) && !UidNoAdsCheckout) noAds.Report(AppleNoAdsIssue.OtherAccount);
                else RetryNoAdsRecovery();
            }
            else if (reason != PurchaseFailureReason.UserCancelled)
                noAds.Report(AppleNoAdsIssue.VerificationFailed);
            else if (NoAdsIssue == AppleNoAdsIssue.Deferred)
                noAds.Report(AppleNoAdsIssue.None);
            return;
        }
        checkout = false;
        if (pendingOrder != null) SetState(AppleSandboxPurchaseState.Retry);
        else { activeProductId = null; SetReady(); }
    }

    internal static string RawProductId(Order order)
    {
        var items = order?.CartOrdered?.Items()?.ToArray();
        return items?.Length == 1 ? items[0]?.Product?.definition?.id : null;
    }

    internal static string ProductId(Order order)
    {
        string id = RawProductId(order);
        if (GooglePlayNoAdsCatalog.IsNoAdsProduct(id)) return GooglePlayNoAdsCatalog.ProductId;
        return GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _) ? id : null;
    }

    bool BelongsToOtherPlayer(Order order)
    {
        var token = order?.Info?.Apple?.AppAccountToken;
        return token.HasValue && token.Value != Guid.Empty && Guid.TryParse(ownerPlayerId, out Guid owner)
            && token.Value != owner;
    }

    // Leave another player's unfinished consumable untouched for their next sign-in, including guests.
    bool IsOtherPlayersGem(Order order) => BelongsToOtherPlayer(order)
        && GooglePlayTestGemCatalog.TryGetGems(ProductId(order), GooglePlayTestGemCatalog.CurrentVersion, out _);

    void OnPending(PendingOrder order)
    {
        string id = ProductId(order);
        if (UidNoAdsCheckout && id == GooglePlayNoAdsCatalog.ProductId && BelongsToOtherPlayer(order)) return;
        if (id == GooglePlayNoAdsCatalog.ProductId)
        {
            _ = noAds.RecoverAsync(order);
            EndNoAdsCheckout();
            return;
        }
        if (IsOtherPlayersGem(order)) return;
        if (id == null && activeProductId == GooglePlayNoAdsCatalog.ProductId)
        {
            noAds.Report(AppleNoAdsIssue.VerificationFailed);
            EndNoAdsCheckout();
            return;
        }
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
            if (BackendSession.UsesGooglePlayLiveServerOwnedGem)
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
        if (IsOtherPlayersGem(order)) return;
        if (ProductId(order) == GooglePlayNoAdsCatalog.ProductId)
        {
            noAds.OnConfirmed(order);
            return;
        }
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
        if (!HasCurrentPlayer || RefundQaBusy) return;
        if (productId == GooglePlayNoAdsCatalog.ProductId && CanRetryNoAds) { RetryNoAdsRecovery(); return; }
        if (State == AppleSandboxPurchaseState.Retry && pendingOrder != null && productId == activeProductId)
        { OnPending(pendingOrder); return; }
        if (!CanBuyProduct(productId)) return;
        if (productId == GooglePlayNoAdsCatalog.ProductId)
        {
            restoreRevision++;
            noAdsRequest = AppleNoAdsRequest.Checkout;
            noAds.Report(AppleNoAdsIssue.None);
            RequestPurchases();
            return;
        }
        StartCheckout(productId);
    }

    void StartCheckout(string productId)
    {
        activeProductId = productId; checkout = true; SetState(AppleSandboxPurchaseState.Processing);
        try
        {
            store.AppleStoreExtendedService.SetAppAccountToken(Guid.Parse(ownerPlayerId));
            store.PurchaseProduct(products[CheckoutStoreProductId(productId)]);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[AppleSandbox] Checkout could not start: " + error.GetType().Name);
            if (productId == GooglePlayNoAdsCatalog.ProductId) noAds.Report(AppleNoAdsIssue.VerificationFailed);
            checkout = false; activeProductId = null; SetReady();
        }
    }

    public void RetryNoAdsRecovery()
    {
        if (!CanRestorePurchases) return;
        restoreRevision++;
        noAdsRequest = AppleNoAdsRequest.Restore;
        Changed?.Invoke();
        RequestPurchases(); // Re-read current signed orders without opening a second checkout.
    }

    // StoreKit may ask for credentials. Only the explicit Restore Purchases
    // action requests a sync. Launch and duplicate callbacks use FetchPurchases.
    public void RestorePurchases()
    {
        if (!CanRestorePurchases) return;
        int expectedGeneration = generation;
        int expectedRestore = ++restoreRevision;
        string playerId = ownerPlayerId;
        StoreController connection = store;
        noAdsRequest = AppleNoAdsRequest.Restore;
        fetchingPurchases = true;
        requestedInventoryRevision = inventoryRevision;
        Changed?.Invoke();
        try
        {
            connection.RestoreTransactions((success, _) =>
            {
                if (!Current(expectedGeneration, playerId) || !ReferenceEquals(store, connection)
                    || expectedRestore != restoreRevision || noAdsRequest != AppleNoAdsRequest.Restore) return;
                // On success Unity IAP starts FetchPurchases. Only its result
                // and server validation can establish ownership.
                if (!success) InventoryFailed();
            });
        }
        catch (Exception error)
        {
            if (Current(expectedGeneration, playerId) && expectedRestore == restoreRevision && noAdsRequest == AppleNoAdsRequest.Restore)
            {
                InventoryFailed();
                Debug.LogWarning("[AppleIAP] Restore could not start: " + error.GetType().Name);
            }
        }
    }

    void SetReady() => SetState(purchasesFetched && prices.Count > 0 ? AppleSandboxPurchaseState.Ready : AppleSandboxPurchaseState.Unavailable);
    void SetState(AppleSandboxPurchaseState value) { State = value; Changed?.Invoke(); }
}
