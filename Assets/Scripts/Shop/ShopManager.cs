using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;

public class ShopManager : MonoBehaviour
{
    [Header("Daily Deals")]
    public DailydealsDefinition dailydealsDefinition;
    public Dailydeals dailydeals;
    [SerializeField] private Transform[] guaranteedItemParents = new Transform[DailydealsDefinition.GuaranteedItemCount];
    [SerializeField] private Transform[] randomItemParents = new Transform[DailydealsDefinition.RandomItemCount];
    [SerializeField] private string dailyDealsStateKey = "project_s.shop.daily_deals.state";

    [Header("Purchase Confirmation")]
    public GameObject confirmUI;
    public Button confirmUI_Close;
    public Button confirmUI_Confirm;

    [Header("Purchase Result")]
    public RewardPageColorSet rewardPageColorSet;
    public ItemFrameData itemFrameData;
    [SerializeField] private Transform rewardItemFrameRoot;
    [SerializeField] private ItemReward_Popup itemRewardPopup;
    [SerializeField] private string itemFrameShowTrigger = "Play";

    [Header("Gold Packs (paid with gems)")]
    [SerializeField] private RewardItemData goldRewardItem;

    [Header("Free Gems (daily)")]
    [SerializeField] private RewardItemData gemRewardItem;

    [Header("Services")]
    [SerializeField] private CurrencyManager currencyManager;
    [SerializeField] private ResultRewardGrantService rewardGrantService;
    [SerializeField] private LocalizedFontManager localizedFontManager;
    public TMP_Text time;
    private readonly List<Dailydeals> spawnedDailyDeals = new();
    private readonly List<ItemFrameData> spawnedRewardFrames = new();

    private IDailyDealsTimeProvider timeProvider;
    private IDailyDealsStateStore stateStore;
    private DailyDealsStateData dailyDealsState;
    private DailyDealItemDefinition pendingPurchase;
    private Action pendingBoxPurchase;
    private ShopCurrencyProduct pendingGoldPack;
    private string currentDayKey;
    private float nextDayKeyCheckTime;
    private bool hasAppliedRemoteDailyDealsSnapshot;

    public void PrepareRewardNotifications() => RefreshDailyDealsIfNeeded(false);

    public IEnumerable<DailyDealItemDefinition> DisplayedRewardOffers()
    {
        if (dailyDealsState == null || dailydealsDefinition == null) yield break;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (DailyDealItemDefinition item in dailydealsDefinition.GuaranteedItems)
            if (item != null && seen.Add(item.ItemId)) yield return item;
        if (dailyDealsState.randomItemIds == null) yield break;
        foreach (string id in dailyDealsState.randomItemIds)
            if (seen.Add(id) && dailydealsDefinition.TryGetItem(id, out DailyDealItemDefinition item)) yield return item;
    }

    public bool CanClaimFreeOffer(DailyDealItemDefinition item) =>
        RewardAvailability.IsFreeDeal(item, dailyDealsState)
        && string.Equals(dailyDealsState.dayKey, DailyDealsCalendar.GetDayKey(
            (timeProvider ??= new SystemDailyDealsTimeProvider()).UtcNow), StringComparison.Ordinal)
        && RewardAvailability.CanReceive(item.RewardItem, item.RewardCount);

    public string CurrentDayKey => currentDayKey;
    public DailyDealsStateData CurrentDailyDealsState => dailyDealsState;

    public RemoteDailyDealsState GetDailyDealsSnapshot()
    {
        RefreshDailyDealsIfNeeded(false);
        if (dailyDealsState == null)
        {
            return null;
        }

        return new RemoteDailyDealsState
        {
            schemaVersion = dailyDealsState.schemaVersion,
            dayKey = dailyDealsState.dayKey,
            randomSeed = dailyDealsState.randomSeed,
            randomItemIds = dailyDealsState.randomItemIds != null
                ? (string[])dailyDealsState.randomItemIds.Clone()
                : Array.Empty<string>(),
            purchasedItemIds = dailyDealsState.purchasedItemIds != null
                ? (string[])dailyDealsState.purchasedItemIds.Clone()
                : Array.Empty<string>()
        };
    }

    public void ApplyRemoteDailyDealsSnapshot(RemoteDailyDealsState state)
    {
        if (state == null)
        {
            return;
        }

        hasAppliedRemoteDailyDealsSnapshot = true;
        dailyDealsState = new DailyDealsStateData
        {
            schemaVersion = Math.Max(1, state.schemaVersion),
            dayKey = state.dayKey ?? string.Empty,
            randomSeed = state.randomSeed,
            randomItemIds = state.randomItemIds != null
                ? (string[])state.randomItemIds.Clone()
                : Array.Empty<string>(),
            purchasedItemIds = state.purchasedItemIds != null
                ? (string[])state.purchasedItemIds.Clone()
                : Array.Empty<string>()
        };
        currentDayKey = string.Empty;
        RefreshDailyDealsIfNeeded(true);
    }

    private void Awake()
    {
        timeProvider = new SystemDailyDealsTimeProvider();
        stateStore = new PlayerPrefsDailyDealsStateStore(dailyDealsStateKey);
        CacheReferences();
        RefreshDailyDealsResetTime();
    }

    private void OnEnable()
    {
        LocalizationSettings.SelectedLocaleChanged += HandleLocaleChanged;
        CacheReferences();
        SubscribeConfirmationButtons();
        RefreshDailyDealsIfNeeded(false);
        RenderDailyDeals();
        StartCoroutine(RevealFreeOffer());
        RefreshDailyDealsResetTime();
    }

    System.Collections.IEnumerator RevealFreeOffer()
    {
        yield return null;
        var menu = FindFirstObjectByType<BottomFlushMenuControl>(FindObjectsInactive.Include);
        if (menu != null && menu.IsShopCurrencyShortcut) yield break;
        ScrollRect scroll = GetComponentInChildren<ScrollRect>();
        foreach (Dailydeals card in GetComponentsInChildren<Dailydeals>())
            if (card != null && CanClaimFreeOffer(card.Definition))
            {
                RewardScrollFocus.Reveal(scroll, card.transform as RectTransform);
                yield break;
            }
    }

    private void Start()
    {
        if (string.IsNullOrEmpty(currentDayKey))
        {
            RefreshDailyDealsIfNeeded(false);
        }
    }

    private void Update()
    {
        if (Time.unscaledTime < nextDayKeyCheckTime)
        {
            return;
        }

        nextDayKeyCheckTime = Time.unscaledTime + 1f;
        RefreshDailyDealsIfNeeded(false);
        RefreshDailyDealsResetTime();
    }

    private void OnDisable()
    {
        CloseDailyDealConfirmation();
        LocalizationSettings.SelectedLocaleChanged -= HandleLocaleChanged;
        UnsubscribeConfirmationButtons();
    }

    private void HandleLocaleChanged(Locale _) => RefreshDailyDealsResetTime();

    private void OnDestroy()
    {
        pendingBoxPurchase = null;
        UnsubscribeConfirmationButtons();
    }

    public void SetTimeProvider(IDailyDealsTimeProvider provider)
    {
        timeProvider = provider ?? new SystemDailyDealsTimeProvider();
        currentDayKey = null;
        RefreshDailyDealsIfNeeded(false);
        RefreshDailyDealsResetTime();
    }

    public void SetStateStore(IDailyDealsStateStore store)
    {
        stateStore = store ?? new PlayerPrefsDailyDealsStateStore(dailyDealsStateKey);
        dailyDealsState = null;
        currentDayKey = null;
        RefreshDailyDealsIfNeeded(false);
        RefreshDailyDealsResetTime();
    }

    public void RefreshDailyDeals()
    {
        RefreshDailyDealsIfNeeded(false);
        RenderDailyDeals();
        RefreshDailyDealsResetTime();
    }

    [ContextMenu("Reset Daily Deal Purchases (Testing)")]
    public void ResetDailyDealPurchasesForTesting()
    {
        RefreshDailyDealsIfNeeded(false);
        if (dailyDealsState == null)
        {
            return;
        }

        dailyDealsState.purchasedItemIds = Array.Empty<string>();
        SaveDailyDealsState();
        CloseDailyDealConfirmation();
        RenderDailyDeals();
    }

    public void OpenDailyDealConfirmation(DailyDealItemDefinition item)
    {
        if (item == null || !item.IsValid || IsPurchased(item.ItemId))
        {
            return;
        }

        pendingPurchase = item;
        pendingGoldPack = null;
        pendingBoxPurchase = null;

        if (confirmUI == null)
        {
            Debug.LogWarning("[ShopManager] Confirm UI reference is missing.", this);
            return;
        }

        confirmUI.SetActive(true);
        confirmUI.transform.SetAsLastSibling();
    }

    public static bool IsGemGoldPack(ShopCurrencyProduct product) => product != null && product.isEnabled
        && product.payment == ShopCurrencyPayment.Gem && product.rewardCurrency == ShopCurrencyReward.Gold
        && product.gemCost > 0 && product.TotalAmount > 0;

    public static bool IsFreeGemProduct(ShopCurrencyProduct product) => product != null && product.isEnabled
        && product.payment == ShopCurrencyPayment.Free && product.rewardCurrency == ShopCurrencyReward.Gem
        && product.dailyPurchaseLimit > 0 && product.TotalAmount > 0
        && !string.IsNullOrWhiteSpace(product.productId);

    // Claims reuse the server-validated per-placement daily counters of the rewarded ads (KST day key).
    public static string FreeGemPlacementId(ShopCurrencyProduct product) => "shop_free_" + product.productId;

    string TodayKey => DailyDealsCalendar.GetDayKey(currencyManager != null ? currencyManager.ResourceUtcNow : DateTimeOffset.UtcNow);

    public bool IsFreeGemClaimed(ShopCurrencyProduct product)
    {
        if (!IsFreeGemProduct(product)) return false;
        CacheReferences();
        return currencyManager != null
            && currencyManager.GetRewardedAdsRemaining(FreeGemPlacementId(product), TodayKey, product.dailyPurchaseLimit) == 0;
    }

    bool claimingFreeGems;

    public async void ClaimFreeGems(ShopCurrencyProduct product)
    {
        if (claimingFreeGems || !IsFreeGemProduct(product)) return;
        CacheReferences();
        if (currencyManager == null || rewardGrantService == null || gemRewardItem == null)
        {
            Debug.LogWarning("[ShopManager] Free gem references are missing.", this);
            return;
        }

        string placement = FreeGemPlacementId(product);
        string day = TodayKey;
        var reward = new RewardItemStack(gemRewardItem, product.TotalAmount);
        if (!reward.IsValid || !currencyManager.CanRecordRewardedAdClaim(placement, day, product.dailyPurchaseLimit)
            || !rewardGrantService.CanGrant(new[] { reward })) return;

        claimingFreeGems = true;
        UiAudioTicket audioTicket = UiAudioFeedback.Begin();
        try
        {
            if (!rewardGrantService.TryGrant(new[] { reward }, requestSave: false)) return;
            if (!currencyManager.TryRecordRewardedAdClaim(placement, day, product.dailyPurchaseLimit))
            {
                Debug.LogError($"[ShopManager] Free gem claim could not be recorded: {product.productId}", this);
                return;
            }

            RewardNotificationService.Invalidate();
            try
            {
                await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
            }
            catch (Exception exception)
            {
                // The reward and today's claim are already applied locally; a later save carries them.
                Debug.LogWarning($"[ShopManager] Snapshot save failed: {exception.Message}", this);
            }

            if (this == null) return;
            ShowPurchaseResult(reward);
            if (isActiveAndEnabled) UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, audioTicket);
        }
        finally { claimingFreeGems = false; }
    }

    public void OpenGoldPackConfirmation(ShopCurrencyProduct product)
    {
        if (!IsGemGoldPack(product)) return;
        pendingPurchase = null;
        pendingGoldPack = product;
        pendingBoxPurchase = null;
        if (confirmUI == null)
        {
            Debug.LogWarning("[ShopManager] Confirm UI reference is missing.", this);
            return;
        }

        confirmUI.SetActive(true);
        confirmUI.transform.SetAsLastSibling();
    }

    public void OpenBoxPurchaseConfirmation(Action confirmPurchase)
    {
        if (!isActiveAndEnabled || confirmPurchase == null || confirmUI == null)
        {
            Debug.LogWarning("[ShopManager] Box purchase confirmation is unavailable.", this);
            return;
        }

        pendingPurchase = null;
        pendingGoldPack = null;
        pendingBoxPurchase = confirmPurchase;
        confirmUI.SetActive(true);
        confirmUI.transform.SetAsLastSibling();
    }

    public void CloseDailyDealConfirmation()
    {
        pendingPurchase = null;
        pendingGoldPack = null;
        pendingBoxPurchase = null;

        if (confirmUI != null)
        {
            confirmUI.SetActive(false);
        }
    }

    public async void ConfirmDailyDealPurchase()
    {
        if (pendingBoxPurchase != null)
        {
            Action confirmPurchase = pendingBoxPurchase;
            CloseDailyDealConfirmation();
            confirmPurchase();
            return;
        }

        UiAudioTicket audioTicket = UiAudioFeedback.Begin();
        if (pendingGoldPack != null)
        {
            await ConfirmGoldPackPurchaseAsync(audioTicket);
            return;
        }

        DailyDealItemDefinition item = pendingPurchase;
        if (item == null)
        {
            CloseDailyDealConfirmation();
            return;
        }

        if (!item.IsValid || IsPurchased(item.ItemId))
        {
            CloseDailyDealConfirmation();
            return;
        }

        CacheReferences();

        if (rewardGrantService == null)
        {
            Debug.LogWarning("[ShopManager] ResultRewardGrantService reference is missing.", this);
            return;
        }

        RewardItemStack reward = item.CreateRewardStack();
        if (!reward.IsValid)
        {
            Debug.LogWarning($"[ShopManager] Daily deal reward is invalid: {item.ItemId}", this);
            return;
        }

        if (!rewardGrantService.CanGrant(new[] { reward }))
        {
            Debug.LogWarning($"[ShopManager] Daily deal reward cannot be granted: {item.ItemId}", this);
            return;
        }

        if (!TrySpendPayment(item))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            Debug.Log($"[ShopManager] Not enough currency for daily deal: {item.ItemId}", this);
            return;
        }

        if (!rewardGrantService.TryGrant(new[] { reward }))
        {
            RefundPayment(item);
            Debug.LogError($"[ShopManager] Daily deal reward grant failed after payment. Payment was refunded: {item.ItemId}", this);
            return;
        }

        MarkPurchased(item.ItemId);
        RewardNotificationService.Invalidate();
        SaveDailyDealsState();
        CloseDailyDealConfirmation();
        RenderDailyDeals();

        try
        {
            await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
        }
        catch (Exception exception)
        {
            // The payment and reward are already applied. Keep the result visible if saving fails.
            Debug.LogWarning($"[ShopManager] Snapshot save failed: {exception.Message}", this);
        }

        if (this == null)
        {
            return;
        }

        ShowPurchaseResult(reward);
        if (isActiveAndEnabled) UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, audioTicket);
    }

    private async System.Threading.Tasks.Task ConfirmGoldPackPurchaseAsync(UiAudioTicket audioTicket)
    {
        ShopCurrencyProduct product = pendingGoldPack;
        if (!IsGemGoldPack(product))
        {
            CloseDailyDealConfirmation();
            return;
        }

        CacheReferences();
        if (currencyManager == null || rewardGrantService == null || goldRewardItem == null)
        {
            Debug.LogWarning("[ShopManager] Gold pack purchase references are missing.", this);
            return;
        }

        var reward = new RewardItemStack(goldRewardItem, product.TotalAmount);
        if (!reward.IsValid || !rewardGrantService.CanGrant(new[] { reward }))
        {
            Debug.LogWarning($"[ShopManager] Gold pack reward cannot be granted: {product.productId}", this);
            return;
        }

        int cost = product.gemCost;
        if (!currencyManager.TrySpendGem(cost))
        {
            ToastMessage.Instance?.ShowNotEnoughCurrency();
            Debug.Log($"[ShopManager] Not enough gems for gold pack: {product.productId}", this);
            return;
        }

        if (!rewardGrantService.TryGrant(new[] { reward }))
        {
            currencyManager.AddGem(cost);
            Debug.LogError($"[ShopManager] Gold pack grant failed after payment. Payment was refunded: {product.productId}", this);
            return;
        }

        RewardNotificationService.Invalidate();
        CloseDailyDealConfirmation();

        try
        {
            await PlayerDataCoordinator.RequestServerSnapshotSaveAsync(RemotePlayerSnapshotSaveTrigger.ItemPurchased);
        }
        catch (Exception exception)
        {
            // The payment and reward are already applied. Keep the result visible if saving fails.
            Debug.LogWarning($"[ShopManager] Snapshot save failed: {exception.Message}", this);
        }

        if (this == null) return;
        ShowPurchaseResult(reward);
        if (isActiveAndEnabled) UiAudioFeedback.Present(ProjectS.Audio.SoundId.PurchaseSuccess, audioTicket);
    }

    private void RefreshDailyDealsIfNeeded(bool _)
    {
        if (dailydealsDefinition == null)
        {
            return;
        }

        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled
            && !hasAppliedRemoteDailyDealsSnapshot)
        {
            RemoteEconomySnapshotResponse economySnapshot = RemoteEconomyCoordinator.GetOrCreate().CurrentSnapshot
                ?? BackendSession.EconomySnapshot;
            if (economySnapshot?.dailyDeals != null)
            {
                ApplyRemoteDailyDealsSnapshot(economySnapshot.dailyDeals);
            }
        }

        if (timeProvider == null)
        {
            timeProvider = new SystemDailyDealsTimeProvider();
        }

        if (stateStore == null)
        {
            stateStore = new PlayerPrefsDailyDealsStateStore(dailyDealsStateKey);
        }

        if (dailyDealsState == null && !BackendSession.UsesServerOnlyStorage)
        {
            dailyDealsState = stateStore.Load();
        }

        string dayKey = DailyDealsCalendar.GetDayKey(timeProvider.UtcNow);
        bool shouldCreateNewState = dailyDealsState == null
            || !string.Equals(dailyDealsState.dayKey, dayKey, StringComparison.Ordinal)
            || !dailydealsDefinition.AreRandomItemIdsValid(dailyDealsState.randomItemIds);
        bool shouldRender = string.IsNullOrEmpty(currentDayKey)
            || !string.Equals(currentDayKey, dayKey, StringComparison.Ordinal);

        if (shouldCreateNewState)
        {
            dailyDealsState = CreateNewState(dayKey);
            SaveDailyDealsState();
            shouldRender = true;

            if (!string.IsNullOrEmpty(currentDayKey) && !string.Equals(currentDayKey, dayKey, StringComparison.Ordinal))
            {
                CloseDailyDealConfirmation();
            }
        }

        currentDayKey = dayKey;
        if (shouldRender) RewardNotificationService.Invalidate();
        if (shouldRender && isActiveAndEnabled)
        {
            RenderDailyDeals();
        }
    }

    private void RefreshDailyDealsResetTime()
    {
        if (time == null)
        {
            return;
        }

        if (timeProvider == null)
        {
            timeProvider = new SystemDailyDealsTimeProvider();
        }

        TimeSpan remaining = DailyDealsCalendar.GetTimeUntilNextReset(timeProvider.UtcNow);
        time.text = ShopLocalization.ResetRemaining(remaining);
    }

    private DailyDealsStateData CreateNewState(string dayKey)
    {
        int seed = Guid.NewGuid().GetHashCode();
        List<DailyDealItemDefinition> randomItems = dailydealsDefinition.SelectRandomItems(seed);
        string[] randomItemIds = new string[randomItems.Count];

        for (int i = 0; i < randomItems.Count; i++)
        {
            randomItemIds[i] = randomItems[i].ItemId;
        }

        if (randomItems.Count != DailydealsDefinition.RandomItemCount)
        {
            Debug.LogWarning(
                $"[ShopManager] Daily Deals random pool has only {randomItems.Count} valid unique item(s). " +
                $"{DailydealsDefinition.RandomItemCount} item(s) are required.",
                this);
        }

        return new DailyDealsStateData
        {
            schemaVersion = 1,
            dayKey = dayKey,
            randomSeed = seed,
            randomItemIds = randomItemIds,
            purchasedItemIds = new string[0]
        };
    }

    private void RenderDailyDeals()
    {
        if (dailydealsDefinition == null || dailydeals == null || dailyDealsState == null)
        {
            SetGeneratedDailyDealsActive(false);
            return;
        }

        for (int i = 0; i < DailydealsDefinition.GuaranteedItemCount; i++)
        {
            DailyDealItemDefinition item = dailydealsDefinition.GetGuaranteedItem(i);
            Transform parent = GetParent(guaranteedItemParents, i);
            BindOrSpawnDailyDeal(item, parent, i);
        }

        int randomItemIdCount = dailyDealsState.randomItemIds?.Length ?? 0;
        for (int i = 0; i < DailydealsDefinition.RandomItemCount; i++)
        {
            DailyDealItemDefinition item = null;
            if (i < randomItemIdCount)
            {
                dailydealsDefinition.TryGetItem(dailyDealsState.randomItemIds[i], out item);
            }

            Transform parent = GetParent(randomItemParents, i);
            BindOrSpawnDailyDeal(item, parent, i);
        }
    }

    private void BindOrSpawnDailyDeal(DailyDealItemDefinition item, Transform parent, int slotIndex)
    {
        Dailydeals existingCard = FindExistingDailyDealCard(parent, slotIndex);
        if (existingCard != null)
        {
            existingCard.gameObject.SetActive(item != null && item.IsValid);
            if (item != null && item.IsValid)
            {
                existingCard.Bind(
                    item,
                    this,
                    IsPurchased(item.ItemId),
                    dailydealsDefinition.ColorPalette,
                    dailydealsDefinition.GetPriceIcon(item.PaymentType));
                ApplyLocalizedFonts(existingCard);
            }

            return;
        }

        if (item == null || !item.IsValid)
        {
            return;
        }

        if (parent == null)
        {
            Debug.LogWarning($"[ShopManager] Daily deal parent is missing for item: {item.ItemId}", this);
            return;
        }

        Dailydeals card = Instantiate(dailydeals, parent, false);
        card.Bind(
            item,
            this,
            IsPurchased(item.ItemId),
            dailydealsDefinition.ColorPalette,
            dailydealsDefinition.GetPriceIcon(item.PaymentType));
        ApplyLocalizedFonts(card);
        spawnedDailyDeals.Add(card);
    }

    private static Dailydeals FindExistingDailyDealCard(Transform parent, int slotIndex)
    {
        if (parent == null)
        {
            return null;
        }

        Dailydeals directCard = parent.GetComponent<Dailydeals>();
        if (directCard != null)
        {
            return directCard;
        }

        int cardIndex = 0;
        for (int i = 0; i < parent.childCount; i++)
        {
            Dailydeals childCard = parent.GetChild(i).GetComponent<Dailydeals>();
            if (childCard == null)
            {
                continue;
            }

            if (cardIndex == slotIndex)
            {
                return childCard;
            }

            cardIndex++;
        }

        return null;
    }

    private void SetGeneratedDailyDealsActive(bool isActive)
    {
        for (int i = spawnedDailyDeals.Count - 1; i >= 0; i--)
        {
            Dailydeals card = spawnedDailyDeals[i];
            if (card == null)
            {
                spawnedDailyDeals.RemoveAt(i);
                continue;
            }

            card.gameObject.SetActive(isActive);
        }
    }

    private void ApplyLocalizedFonts(Dailydeals card)
    {
        if (localizedFontManager != null && card != null)
        {
            localizedFontManager.ApplyFonts(card.transform);
        }
    }

    private void ShowPurchaseResult(RewardItemStack reward)
    {
        if (rewardPageColorSet != null)
        {
            rewardPageColorSet.ApplyNormal();
            rewardPageColorSet.gameObject.SetActive(true);
        }

        ClearRewardFrames();

        if (itemFrameData == null)
        {
            Debug.LogWarning("[ShopManager] ItemFrameData prefab reference is missing.", this);
            return;
        }

        Transform parent = GetRewardItemFrameRoot();
        if (parent == null)
        {
            Debug.LogWarning("[ShopManager] Reward item frame root reference is missing.", this);
            return;
        }

        ItemFrameData frame = Instantiate(itemFrameData, parent, false);
        if (itemRewardPopup != null)
        {
            frame.SetItemRewardPopup(itemRewardPopup);
        }

        frame.Bind(reward);
        frame.gameObject.SetActive(true);
        frame.PlayShowAnimation(itemFrameShowTrigger, true);
        spawnedRewardFrames.Add(frame);
    }

    private void ClearRewardFrames()
    {
        ItemFrameData.ClearDisplayedFrames(GetRewardItemFrameRoot(), spawnedRewardFrames);
    }

    private Transform GetRewardItemFrameRoot()
    {
        if (rewardItemFrameRoot != null)
        {
            return rewardItemFrameRoot;
        }

        if (rewardPageColorSet == null)
        {
            return null;
        }

        ItemFrameData existingFrame = rewardPageColorSet.GetComponentInChildren<ItemFrameData>(true);
        if (existingFrame != null)
        {
            rewardItemFrameRoot = existingFrame.transform.parent;
            return rewardItemFrameRoot;
        }

        return rewardPageColorSet.transform;
    }

    private bool TrySpendPayment(DailyDealItemDefinition item)
    {
        if (item == null || item.IsFree)
        {
            return true;
        }

        if (currencyManager == null)
        {
            Debug.LogWarning("[ShopManager] CurrencyManager reference is missing.", this);
            return false;
        }

        switch (item.PaymentType)
        {
            case DailyDealPaymentType.Gem:
                return currencyManager.TrySpendGem(item.Price);
            case DailyDealPaymentType.Gold:
                return currencyManager.TrySpendGold(item.Price);
            default:
                return true;
        }
    }

    private bool IsPurchased(string itemId)
    {
        if (dailyDealsState?.purchasedItemIds == null || string.IsNullOrWhiteSpace(itemId))
        {
            return false;
        }

        for (int i = 0; i < dailyDealsState.purchasedItemIds.Length; i++)
        {
            if (string.Equals(dailyDealsState.purchasedItemIds[i], itemId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void RefundPayment(DailyDealItemDefinition item)
    {
        if (item == null || item.IsFree || currencyManager == null)
        {
            return;
        }

        switch (item.PaymentType)
        {
            case DailyDealPaymentType.Gem:
                currencyManager.AddGem(item.Price);
                break;
            case DailyDealPaymentType.Gold:
                currencyManager.AddGold(item.Price);
                break;
        }

        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet);
    }

    private void MarkPurchased(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId) || IsPurchased(itemId))
        {
            return;
        }

        List<string> purchasedItems = dailyDealsState?.purchasedItemIds != null
            ? new List<string>(dailyDealsState.purchasedItemIds)
            : new List<string>();
        purchasedItems.Add(itemId);
        dailyDealsState.purchasedItemIds = purchasedItems.ToArray();
    }

    private void SaveDailyDealsState()
    {
        if (RemoteEconomyCoordinator.IsDeferredSnapshotSaveEnabled)
        {
            return;
        }

        stateStore?.Save(dailyDealsState);
        PlayerDataCoordinator.TryRequestSave(PlayerDataDomain.Wallet);
    }

    private void SubscribeConfirmationButtons()
    {
        if (confirmUI_Close != null)
        {
            confirmUI_Close.onClick.RemoveListener(CloseDailyDealConfirmation);
            confirmUI_Close.onClick.AddListener(CloseDailyDealConfirmation);
        }

        if (confirmUI_Confirm != null)
        {
            confirmUI_Confirm.onClick.RemoveListener(ConfirmDailyDealPurchase);
            confirmUI_Confirm.onClick.AddListener(ConfirmDailyDealPurchase);
        }
    }

    private void UnsubscribeConfirmationButtons()
    {
        if (confirmUI_Close != null)
        {
            confirmUI_Close.onClick.RemoveListener(CloseDailyDealConfirmation);
        }

        if (confirmUI_Confirm != null)
        {
            confirmUI_Confirm.onClick.RemoveListener(ConfirmDailyDealPurchase);
        }
    }

    private void CacheReferences()
    {
        if (currencyManager == null)
        {
            currencyManager = FindFirstObjectByType<CurrencyManager>();
        }

        if (rewardGrantService == null)
        {
            rewardGrantService = FindFirstObjectByType<ResultRewardGrantService>();
        }

        if (rewardPageColorSet == null)
        {
            rewardPageColorSet = FindFirstObjectByType<RewardPageColorSet>(FindObjectsInactive.Include);
        }

        if (itemRewardPopup == null)
        {
            itemRewardPopup = FindFirstObjectByType<ItemReward_Popup>(FindObjectsInactive.Include);
        }

        if (localizedFontManager == null)
        {
            localizedFontManager = GetComponentInParent<LocalizedFontManager>();
            if (localizedFontManager == null)
            {
                localizedFontManager = FindFirstObjectByType<LocalizedFontManager>();
            }
        }
    }

    private static Transform GetParent(Transform[] parents, int index)
    {
        return parents != null && index >= 0 && index < parents.Length
            ? parents[index]
            : null;
    }
}
