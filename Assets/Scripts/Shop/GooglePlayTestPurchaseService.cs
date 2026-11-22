using System;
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
public sealed class GooglePlayTestPurchaseService : MonoBehaviour
{
    public const string ProductId = GooglePlayTestGemCatalog.Handful;
    const string DevelopmentPackage = "com.ninedragonsgames.shootshoothero.dev";
    const string LivePackage = GoogleLiveBillingTestPolicy.ProductionPackage;
    // The restricted Google-account trial can use the package-aware live API.
    // Ordinary live builds remain fenced until the wider release is ready.
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
    static readonly bool LivePackageBillingReady = true;
#else
    static readonly bool LivePackageBillingReady = false;
#endif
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
    string liveSettledToken;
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
    bool IsLiveAuthorized => LivePackageBillingReady && Application.platform == RuntimePlatform.Android
        && Application.identifier == LivePackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "live"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIap == true
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        && GoogleLoginSession.IsActive
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveGoogleAccount == true
        && GoogleLoginSession.PlayerId == BackendSession.HandshakeResult?.Bootstrap?.state?.playerId
#endif
        && BackendSession.LiveGemWallet != null;
    public bool IsAuthorized => IsLiveAuthorized || (Application.platform == RuntimePlatform.Android
        && Application.identifier == DevelopmentPackage && ProjectSBackendSettings.LoadFromResources()?.Environment == "dev"
        && BackendSession.State == BackendSessionState.Ready
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTest == true
        && !string.IsNullOrWhiteSpace(BackendSession.HandshakeResult?.Bootstrap?.state?.playerId));
    public bool CanBuy => CanBuyProduct(ProductId);
    public string ActiveProductId => activeProductId;
    public bool AllProductsEnabled => IsAuthorized
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayIapTestAllProducts == true;
    public bool CanBuyProduct(string productId) => IsAuthorized && IsCheckoutProductEnabled(productId)
        && (!IsLiveAuthorized || (BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIapCheckout == true
            && !liveJournalPending))
        && State == GooglePlayTestPurchaseState.Ready
        && purchasesFetched && !checkoutInProgress && !processing && pendingOrder == null
        && RemoteEconomyCoordinator.Existing?.TestGemCommandBlocksCheckout != true
        && !GuestLoginSession.IsChangingAccount && !PlayerAccountReset.IsBlocking
        && products.TryGetValue(productId, out Product item) && item != null && item.availableToPurchase
        && prices.ContainsKey(productId);
    public bool CanInteractWithProduct(string productId) => CanBuyProduct(productId)
        || (IsAuthorized && string.Equals(activeProductId, productId, StringComparison.Ordinal)
            && ((State == GooglePlayTestPurchaseState.Retry && pendingOrder != null)
                || State == GooglePlayTestPurchaseState.Deferred))
        || (IsLiveAuthorized && liveJournalPending && pendingOrder == null
            && string.Equals(activeProductId, productId, StringComparison.Ordinal)
            && State == GooglePlayTestPurchaseState.Retry);
    // The live server advertises the larger packs separately, so a new app never opens
    // a checkout that an older or switched-off server would reject after payment.
    bool LiveAllProductsEnabled => IsLiveAuthorized
        && BackendSession.HandshakeResult?.Bootstrap?.capabilities?.googlePlayLiveIapAllProducts == true;
    bool IsCheckoutProductEnabled(string productId) => GooglePlayTestGemCatalog.TryGetGems(
        productId, GooglePlayTestGemCatalog.CurrentVersion, out _)
        && (productId == ProductId || (IsLiveAuthorized ? LiveAllProductsEnabled : AllProductsEnabled));
    public bool ReadyForTestGameCommands => !IsLiveAuthorized && CanStartTestGameCommands(IsAuthorized, purchasesFetched,
        checkoutInProgress, processing, pendingOrder != null, State);
    internal static bool CanStartTestGameCommands(bool authorized, bool fetched, bool checkout, bool processing,
        bool pending, GooglePlayTestPurchaseState state) => authorized && fetched && !checkout && !processing
        && !pending && state == GooglePlayTestPurchaseState.Ready;
    public bool BlocksAccountChanges => checkoutInProgress || processing || pendingOrder != null || liveJournalPending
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
        if (instance == this) instance = null;
    }

    void OnSessionChanged(BackendSessionState state)
    {
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        foreignPlayOrder = false;
#endif
        generation++;
        DetachStore();
        ownerPlayerId = null;
        pendingOrder = null;
        activeProductId = null;
        prices.Clear();
        products.Clear();
        processing = false;
        purchasesFetched = false;
        fetchingPurchases = false;
        checkoutInProgress = false;
        terminalCancelledTokens.Clear();
        liveJournalPending = false;
        liveSettledToken = null;
        priceFeed?.Clear();
        SetState(GooglePlayTestPurchaseState.Unavailable);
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

    public void BuyOrRetry(string productId)
    {
        if (!IsAuthorized || store == null) return;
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
            if (!IsLiveAuthorized && (new RemoteHeroTestPurchaseOutbox().Load(ownerPlayerId) != null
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
        Product product = products[productId];
        activeProductId = productId;
        checkoutInProgress = true;
        SetState(GooglePlayTestPurchaseState.Processing);
        try { store.PurchaseProduct(product); }
        catch (Exception exception)
        {
            Debug.LogWarning("[GooglePlayTest] Purchase could not start: " + exception.GetType().Name);
            checkoutInProgress = false;
            activeProductId = null;
            SetReadyOrUnavailable();
        }
    }

    void FetchProductCatalog()
    {
        products.Clear();
        prices.Clear();
        purchasesFetched = false;
        PublishPrices();
        var definitions = new List<ProductDefinition>();
        foreach (string id in GooglePlayTestGemCatalog.ProductIds)
            definitions.Add(new ProductDefinition(id, ProductType.Consumable));
        // Fetch every known SKU even when checkout is disabled: Play may
        // redeliver a previously started order after a capability change.
        store.FetchProducts(definitions);
    }

    void PublishPrices()
    {
        if (priceFeed == null) return;
        var available = new List<ShopStorePrice>();
        foreach (var pair in prices)
            if (IsCheckoutProductEnabled(pair.Key)) available.Add(pair.Value);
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
        foreach (var pair in prices)
            if (IsCheckoutProductEnabled(pair.Key)) { SetState(GooglePlayTestPurchaseState.Ready); return; }
        SetState(GooglePlayTestPurchaseState.Unavailable);
    }

    void OnProductsFetched(List<Product> fetched)
    {
        if (!IsAuthorized) return;
        foreach (Product product in fetched ?? new List<Product>())
        {
            string id = product?.definition?.id;
            if (!GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _)
                || !product.availableToPurchase || product.metadata == null) continue;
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
        if (IsLiveAuthorized)
        {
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
        fetchingPurchases = false; purchasesFetched = false;
        SetState(pendingOrder != null ? GooglePlayTestPurchaseState.Retry : GooglePlayTestPurchaseState.Unavailable);
    }
    void OnPurchaseDeferred(DeferredOrder order)
    {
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
        return GooglePlayTestGemCatalog.TryGetGems(id, GooglePlayTestGemCatalog.CurrentVersion, out _) ? id : null;
    }

    void OnPurchasePending(PendingOrder order)
    {
        if (!IsAuthorized || order?.Info?.Google == null || order.CartOrdered?.Items() == null) return;
        string productId = ProductIdForOrder(order);
#if PROJECTS_INTERNAL_GOOGLE_BILLING_TEST
        if (IsLiveAuthorized && GooglePlayAccountSwitchPolicy.Classify(productId, order.Info.Google.PurchaseToken,
            order.Info.Google.ObfuscatedAccountId, AccountIdForPlayer(ownerPlayerId)) == GooglePlayOrderOwnership.OtherPlayer)
        {
            // Keep the Play order untouched; its owner can sign back in and recover it.
            foreignPlayOrder = true;
            SetState(GooglePlayTestPurchaseState.Unavailable);
            return;
        }
#endif
        if (productId == null
            || string.IsNullOrEmpty(order.Info.Google.PurchaseToken)
            || order.Info.Google.ObfuscatedAccountId != AccountIdForPlayer(ownerPlayerId))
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
        if (IsLiveAuthorized && order.Info.Google.PurchaseToken == liveSettledToken)
        {
            SetState(GooglePlayTestPurchaseState.Retry);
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
        if (IsLiveAuthorized)
        {
            await ProcessLiveTokenAsync(order.Info.Google.PurchaseToken, expectedGeneration, playerId, ProductIdForOrder(order));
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

    string AccountIdForPlayer(string playerId) => IsLiveAuthorized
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
        if (orders.PendingOrders.Count == 1)
        {
            var fetched = orders.PendingOrders[0];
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
            SetReadyOrUnavailable();
        }
        catch (Exception exception)
        {
            liveJournalPending = true;
            Debug.LogWarning("[GooglePlay] Live purchase recovery unavailable: " + exception.GetType().Name);
            SetState(GooglePlayTestPurchaseState.Unavailable);
        }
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
                if (refresh && IsLiveAuthorized) RequestPurchases();
            }
        }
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
