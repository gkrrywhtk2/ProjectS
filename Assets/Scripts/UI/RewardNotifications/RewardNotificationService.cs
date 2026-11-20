using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Unity.Profiling;

/// <summary>Scene-lifetime reward state. Does not depend on any popup being enabled.</summary>
[DefaultExecutionOrder(1000)]
public sealed class RewardNotificationService : MonoBehaviour
{
    static readonly ProfilerMarker RecalculateMarker = new("ProjectS.RewardNotifications.Recalculate");
    public static RewardNotificationService Instance { get; private set; }
    public int AttendanceCount { get; private set; }
    public int QuestCount { get; private set; }
    public int ShopCount { get; private set; }
    public int MailCount { get; private set; }
    public int StoredMailCount { get; private set; }
    public int StageCount => stageRewards.Count;
    public int LobbyCount => AttendanceCount + QuestCount + MailCount + StageCount;
    public IReadOnlyList<StageRewardBoxRewardEntry> StageRewards => stageRewards;
    public event Action Changed;

    DailyLoginBonus attendance;
    DailyQuest_Root quests;
    ShopManager shop;
    MailUI mailbox;
    MailRewardCatalog mailCatalog;
    StageManager stages;
    StageProgressManager stageProgress;
    ResultRewardGrantService grant;
    CurrencyManager currency;
    RuneManager runes;
    HeroManager heroes;
    HeroProgressManager heroProgress;
    SkillManager skills;
    SkillProgressManager skillProgress;
    GameStateManager gameState;
    BottomFlushMenuControl tabs;
    RemoteEconomyCoordinator coordinator;
    Transform canvas;
    Transform loading, rewardModal;
    RewardPageColorSet rewardPage;
    readonly List<StageRewardBoxRewardEntry> stageRewards = new();
    readonly Dictionary<string, string> blockedMails = new(StringComparer.Ordinal);
    RemoteMail[] mails = Array.Empty<RemoteMail>();
    RemotePlayerDataStore mailStore;
    CancellationTokenSource lifetime;
    CancellationTokenSource mailRequest;
    double mailLoadedAt = double.NegativeInfinity, nextMailFetch, nextTick;
    long mailServerNow;
    int mailRevision, sessionGeneration;
    bool dirty = true, paused, installed;
    bool wasDeferred;
    string dayKey;
    int lastStageNumber, lastStageLevel;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        SceneManager.sceneLoaded -= SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        SceneManager.sceneLoaded += SceneLoaded;
        for (int i = 0; i < SceneManager.sceneCount; i++) Install(SceneManager.GetSceneAt(i));
    }

    static void SceneLoaded(Scene scene, LoadSceneMode _) => Install(scene);

    public static RewardNotificationService Install(Scene scene)
    {
        if (!Application.isPlaying || scene.name != "Main") return null;
        // Direct editor entry into Main is redirected through BackendStartup.
        // Do not bind that temporary scene or create its persistent coordinator.
        if (!BackendSession.CanEnterGameplay
            && ProjectSBackendSettings.LoadFromResources()?.RequiresSuccessfulHandshakeForCurrentBuild == true)
            return null;
        if (Instance != null) return Instance;
        var go = new GameObject("RewardNotifications");
        SceneManager.MoveGameObjectToScene(go, scene);
        var service = go.AddComponent<RewardNotificationService>();
        service.Initialize(scene);
        return service;
    }

    static T Find<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    void Initialize(Scene scene)
    {
        Instance = this;
        attendance = Find<DailyLoginBonus>(scene);
        quests = Find<DailyQuest_Root>(scene);
        shop = Find<ShopManager>(scene);
        mailbox = Find<MailUI>(scene);
        stages = Find<StageManager>(scene);
        stageProgress = Find<StageProgressManager>(scene);
        grant = Find<ResultRewardGrantService>(scene);
        currency = Find<CurrencyManager>(scene);
        runes = Find<RuneManager>(scene);
        heroes = Find<HeroManager>(scene);
        heroProgress = Find<HeroProgressManager>(scene);
        skills = Find<SkillManager>(scene);
        skillProgress = Find<SkillProgressManager>(scene);
        rewardPage = Find<ShopBoxManager>(scene)?.rewardPage;
        gameState = Find<GameStateManager>(scene);
        tabs = Find<BottomFlushMenuControl>(scene);
        coordinator = RemoteEconomyCoordinator.GetOrCreate();
        canvas = tabs != null ? tabs.GetComponentInParent<Canvas>(true)?.transform : null;
        mailCatalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        loading = canvas?.Find("Common_Loading");
        rewardModal = canvas?.Find("Reward_Open");
        BindMainUI();
        if (mailbox != null) mailbox.MailsChanged += AcceptMailSnapshot;
        if (currency != null)
        {
            currency.GoldChanged += OnCurrencyChanged;
            currency.GemChanged += OnCurrencyChanged;
            currency.NormalKeyChanged += OnCurrencyChanged;
            currency.EpicKeyChanged += OnCurrencyChanged;
            currency.DungeonKeyChanged += OnCurrencyChanged;
            currency.EnergeChanged += OnEnergyChanged;
        }
        if (runes != null) runes.RuneInventoryChanged += OnInventoryChanged;
        BackendSession.StateChanged += OnSessionChanged;
        installed = true;
        OnSessionChanged(BackendSession.State);
    }

    void BindMainUI()
    {
        if (canvas == null) return;
        Bind("Tab_01_BottomFlushMenu/Tab_Robby", () => LobbyCount > 0, 90);
        Bind("Tab_01_BottomFlushMenu/Tab_Shop", () => ShopCount > 0, 40);
        Bind("Home_Basic/Group_LeftMenu/Button_DailyBonus", () => AttendanceCount > 0, 20);
        Bind("Home_Basic/Group_LeftMenu/Button_DailyQuest", () => QuestCount > 0, 10);
        Bind("Home_Basic/Group_RightMenu/Button_Postbox", () => MailCount > 0, 5);
        Bind("Home_Basic/MiddleLayout/Button_Stage", () => StageCount > 0, 50);
        // Explicitly retire demo badges; do not scan and disable unrelated NEW indicators.
        foreach (string path in new[] {
            "Tab_01_BottomFlushMenu/Tab_Ability/Alert_Dot_01_Red",
            "Tab_01_BottomFlushMenu/Tab_Hero/Alert_Dot_01_Red",
            "Tab_01_BottomFlushMenu/Tab_Contents/Alert_Dot_01_Red",
            "Hero_HomeAndRune/BottomMenu/Heroes/Alert_Num",
            "Hero_HomeAndRune/BottomMenu/Inventory/Alert_Num",
            "Home_Basic/Group_RightMenu/Button_Setting/Alert_Circle_l_Icon_Red",
            "Home_Basic/Group_RightMenu/Button_Setting/Alert_Dot_Red" })
            Hide(canvas.Find(path));
        Transform post = canvas.Find("Home_Basic/Group_RightMenu/Button_Postbox");
        var oldMailBadge = post != null ? post.GetComponent<MailUnreadBadge>() : null;
        if (oldMailBadge != null) oldMailBadge.enabled = false;
        Hide(post?.Find("Alert_Num"));

        if (stages != null)
        {
            StageScript overview = stages.StageOverview;
            if (overview != null)
            {
                RewardRedDot.Bind(overview.RewardEntryButton?.transform,
                    () => HasStageReward(stages.CurrentStageNumber, 0, 0), 50);
                RewardRedDot.Bind(overview.PreviousButton?.transform,
                    () => HasStageReward(stages.CurrentStageNumber, 0, -1), 50);
                RewardRedDot.Bind(overview.NextButton?.transform,
                    () => HasStageReward(stages.CurrentStageNumber, 0, 1), 50);
            }
            SelectLEVEL levels = stages.LevelSelection;
            if (levels != null)
            {
                RewardRedDot.Bind(levels.LeftButton?.transform,
                    () => HasStageReward(stages.CurrentStageNumber, stages.CurrentStageLevel, -1), 50);
                RewardRedDot.Bind(levels.RightButton?.transform,
                    () => HasStageReward(stages.CurrentStageNumber, stages.CurrentStageLevel, 1), 50);
            }
        }
    }

    void Bind(string path, Func<bool> predicate, int priority, Vector2? inset = null)
    {
        Transform target = canvas.Find(path);
        if (target == null) { Debug.LogWarning($"[RewardNotifications] Missing UI route: {path}", this); return; }
        Hide(target.Find("Alert_Dot_01_Red"));
        Hide(target.Find("Alert_Num"));
        RewardRedDot.Bind(target, predicate, priority, inset);
    }
    static void Hide(Transform target) { if (target != null) target.gameObject.SetActive(false); }
    public static void Invalidate() { if (Instance != null) Instance.dirty = true; }
    void OnCurrencyChanged(int _) { blockedMails.Clear(); Invalidate(); }
    void OnEnergyChanged(int _, int __) => OnCurrencyChanged(0);
    void OnInventoryChanged() => OnCurrencyChanged(0);

    void OnSessionChanged(BackendSessionState state)
    {
        sessionGeneration++;
        lifetime?.Cancel();
        lifetime?.Dispose();
        lifetime = new CancellationTokenSource();
        CancelMailRequest();
        mails = Array.Empty<RemoteMail>();
        blockedMails.Clear();
        mailStore = null;
        mailLoadedAt = double.NegativeInfinity;
        nextMailFetch = nextTick = 0;
        mailRevision++;
        dayKey = null;
        attendance?.ResetRewardNotificationState();
        if (state == BackendSessionState.Ready)
            attendance?.AdoptRewardNotificationState(BackendSession.EconomySnapshot?.dailyLogin
                ?? coordinator.CurrentSnapshot?.dailyLogin);
        Invalidate();
    }

    bool InCombat => gameState != null && !gameState.IsReady;
    bool DeferLobbyWork => InCombat || StageEntryLoading.IsVisible || CombatSessionContext.SuppressLobbyPresentation;
    bool CanEmphasize => !DeferLobbyWork && !paused && (loading == null || !loading.gameObject.activeInHierarchy)
        && (rewardModal == null || !rewardModal.gameObject.activeInHierarchy)
        && (rewardPage == null || !rewardPage.gameObject.activeInHierarchy);

    public bool CanEmphasizeView(Transform view)
    {
        return CanEmphasize && view != null
            && RewardNotificationVisibility.IsUnoccluded(view.parent as RectTransform);
    }

    void Update()
    {
        if (!installed || paused) return;
        if (DeferLobbyWork) { wasDeferred = true; return; }
        wasDeferred = false;
        RefreshDueLobbyData();
    }

    void RefreshDueLobbyData()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (stages != null && (lastStageNumber != stages.CurrentStageNumber || lastStageLevel != stages.CurrentStageLevel))
        {
            lastStageNumber = stages.CurrentStageNumber;
            lastStageLevel = stages.CurrentStageLevel;
            dirty = true;
        }
        if (now < nextTick) return;
        nextTick = now + 1;
        dirty = true; // Expiry and cached-state freshness; never performs a per-frame scene search.
        if (!BackendSession.CanEnterGameplay || PlayerAccountReset.IsBlocking) return;
        string today = DailyDealsCalendar.GetDayKey(DateTimeOffset.UtcNow);
        if (dayKey != today)
        {
            dayKey = today;
            quests?.PrepareRewardNotifications();
            shop?.PrepareRewardNotifications();
        }
        if (InCombat) return;
        attendance?.PrepareRewardNotifications(lifetime.Token);
        if (now >= nextMailFetch && BackendSession.State == BackendSessionState.Ready
            && (mailbox == null || !mailbox.isActiveAndEnabled)) RequestMailRefresh();
    }

    void LateUpdate()
    {
        if (!installed || paused) return;
        if (DeferLobbyWork) { wasDeferred = true; return; }
        // An async cover can close after Update. Consume the overdue timer before
        // flushing dirty state here, so next Update does not repeat the same refresh.
        if (wasDeferred) { wasDeferred = false; RefreshDueLobbyData(); }
        if (!dirty || (coordinator != null && coordinator.IsApplyingSnapshot)) return;
        dirty = false;
        Recalculate();
        RewardRedDot.RefreshAll(CanEmphasize);
        Changed?.Invoke();
    }

    void Recalculate()
    {
        using var scope = RecalculateMarker.Auto();
        AttendanceCount = QuestCount = ShopCount = MailCount = StoredMailCount = 0;
        stageRewards.Clear();
        if (!BackendSession.CanEnterGameplay || PlayerAccountReset.IsBlocking) return;
        AttendanceCount = attendance != null && attendance.HasAvailableReward ? 1 : 0;
        QuestCount = quests != null ? quests.AvailableRewardCount : 0;
        if (shop != null)
            foreach (DailyDealItemDefinition item in shop.DisplayedRewardOffers())
                if (shop.CanClaimFreeOffer(item)) ShopCount++;
        StageRewardBoxTable table = stages?.LevelSelection?.RewardBoxTable;
        if (table != null && stages.ProfileGroups != null && stageProgress != null)
        {
            var seen = new HashSet<(int, int, int)>();
            foreach (StageProfileGroup group in stages.ProfileGroups)
            {
                if (group?.LevelProfiles == null) continue;
                foreach (StageSpawnProfile profile in group.LevelProfiles)
                {
                    if (profile == null || !PlayerContentGate.CanAccess(profile) || !stageProgress.IsStageUnlocked(profile)) continue;
                    var progress = stageProgress.PeekProgress(profile.StageNumber, profile.StageLevel);
                    if (progress?.rewardBoxes == null) continue;
                    foreach (StageRewardBoxRewardEntry entry in table.Rewards)
                    {
                        if (entry == null || entry.StageNumber != profile.StageNumber || entry.StageLevel != profile.StageLevel) continue;
                        foreach (StageRewardBoxProgressData box in progress.rewardBoxes)
                            if (box != null && box.boxIndex == entry.BoxIndex && box.unlocked && !box.claimed
                                && CanReceive(entry.Rewards) && seen.Add((entry.StageNumber, entry.StageLevel, entry.BoxIndex)))
                                stageRewards.Add(entry);
                    }
                }
            }
            stageRewards.Sort((a, b) => a.StageNumber != b.StageNumber ? a.StageNumber.CompareTo(b.StageNumber)
                : a.StageLevel != b.StageLevel ? a.StageLevel.CompareTo(b.StageLevel) : a.BoxIndex.CompareTo(b.BoxIndex));
        }
        if (BackendSession.State != BackendSessionState.Ready || Time.realtimeSinceStartupAsDouble - mailLoadedAt > 300) return;
        foreach (RemoteMail mail in mails)
        {
            if (!RewardAvailability.IsUnclaimedMail(mail, MailServerNow)) continue;
            if (RewardAvailability.CanClaimMail(mail, mailCatalog?.Find(mail.itemId), MailServerNow)) MailCount++;
            else StoredMailCount++;
        }
    }

    public bool HasStageReward(int region, int level, int direction)
    {
        foreach (StageRewardBoxRewardEntry reward in stageRewards)
        {
            if (level == 0)
            {
                int comparison = reward.StageNumber.CompareTo(region);
                if (Math.Sign(comparison) == Math.Sign(direction)) return true;
            }
            else if (reward.StageNumber == region && Math.Sign(reward.StageLevel.CompareTo(level)) == Math.Sign(direction)) return true;
        }
        return false;
    }

    public bool CanReceive(IReadOnlyList<RewardItemStack> rewards, bool mail = false)
    {
        if (grant == null || !BackendSession.CanEnterGameplay || rewards == null || rewards.Count == 0) return false;
        int energy = currency != null ? currency.NowEnerge : 0;
        foreach (RewardItemStack stack in rewards)
        {
            if (!stack.IsValid) return false;
            if (mail)
            {
                int maxQuantity = stack.Item.ItemType == RewardItemType.Rune ? 10
                    : stack.Item.ItemType == RewardItemType.Energe ? 30 : 1_000_000;
                if (stack.Count > maxQuantity) return false;
            }
            // Gem debt is a legitimate wallet balance. Do not use negative
            // numbers as the sentinel for a missing currency manager here.
            if (stack.Item.ItemType == RewardItemType.Gem
                && (currency == null || stack.Count <= 0 || (long)currency.Gem + stack.Count > 1_000_000_000))
                return false;
            int current = stack.Item.ItemType switch
            {
                RewardItemType.Gold => currency != null ? currency.Gold : -1,
                RewardItemType.NormalKey => currency != null ? currency.NormalKey : -1,
                RewardItemType.EpicKey => currency != null ? currency.EpicKey : -1,
                RewardItemType.DungeonKey => currency != null ? currency.DungeonKey : -1,
                _ => -2
            };
            if (current != -2 && !RewardAvailability.Fits(current, stack.Count, 1_000_000_000)) return false;
            if (mail && stack.Item.ItemType == RewardItemType.SkillPiece)
            {
                if (stack.Item.SkillDefinition == null || skills == null || skillProgress == null) return false;
                var progress = skillProgress.GetProgress(skills.GetSkillDefinitions(), stack.Item.SkillDefinition.SkillId);
                if (progress == null || !RewardAvailability.Fits(progress.exp, stack.Count, 1_000_000)) return false;
            }
            if (mail && stack.Item.ItemType == RewardItemType.HeroExp)
            {
                if (stack.Item.HeroData == null || heroes == null || heroProgress == null) return false;
                var progress = heroProgress.GetProgress(heroes.HeroDataSO, stack.Item.HeroData.HeroId);
                if (progress == null || !RewardAvailability.Fits(progress.exp, stack.Count, 1_000_000)) return false;
            }
            if (stack.Item.ItemType == RewardItemType.Energe)
            {
                // Mail's backend limit is 30 even though purchased energy can exceed the recovery cap.
                int maximum = mail ? NewPlayerBaselineV2.DefaultMaxEnergy : CurrencyManager.MaxStoredEnergy;
                if (currency == null || !RewardAvailability.Fits(energy, stack.Count, maximum)) return false;
                energy += stack.Count;
            }
            if (stack.Item.ItemType == RewardItemType.Rune && mail)
            {
                var snapshot = coordinator.CurrentSnapshot ?? BackendSession.EconomySnapshot;
                if (snapshot?.runes?.migrationStatus != "COMPLETE") return false;
                int total = runes != null ? runes.GetInventoryOwnedRunesSnapshot().Count : RuneManager.MaxOwnedRuneInventoryCount;
                if (runes != null)
                    foreach (HeroRuneEquipData hero in runes.HeroRuneEquipData)
                        if (hero?.equippedRunes != null)
                            foreach (OwnedRuneData rune in hero.equippedRunes) if (rune?.runeData != null) total++;
                if (!RewardAvailability.Fits(total, stack.Count, RuneManager.MaxOwnedRuneInventoryCount)) return false;
            }
        }
        if (mail)
        {
            // Player EXP is committed by the server progression transaction;
            // the local grant service must never manufacture account EXP.
            List<RewardItemStack> localRewards = null;
            for (int index = 0; index < rewards.Count; index++)
                if (rewards[index].Item.ItemType == RewardItemType.PlayerExp)
                { localRewards = new List<RewardItemStack>(); break; }
            if (localRewards != null)
            {
                foreach (var reward in rewards)
                    if (reward.Item.ItemType != RewardItemType.PlayerExp) localRewards.Add(reward);
                return BackendSession.State == BackendSessionState.Ready
                    && (localRewards.Count == 0 || grant.CanGrant(localRewards, logWarnings: false));
            }
        }
        return grant.CanGrant(rewards, logWarnings: false);
    }

    public long MailServerNow => double.IsNegativeInfinity(mailLoadedAt) ? 0
        : mailServerNow + (long)Math.Max(0, Time.realtimeSinceStartupAsDouble - mailLoadedAt);
    public bool IsMailBlocked(string id) => id != null && blockedMails.ContainsKey(id);
    public void RecordMailFailure(string id, string error)
    {
        if (id != null && (error == "MAIL_REWARD_FULL" || error == "INVENTORY_FULL" || error == "REWARD_OVERFLOW"
            || error == "MAIL_ITEM_UNSUPPORTED" || error == "MAIL_REWARD_INVALID" || error == "RUNE_STATE_REQUIRED"))
        { blockedMails[id] = error; Invalidate(); }
    }
    public static bool IsCapacityError(string code) => code == "MAIL_REWARD_FULL" || code == "INVENTORY_FULL" || code == "REWARD_OVERFLOW";

    void AcceptMailSnapshot(RemoteMailListResponse response)
    {
        if (BackendSession.State != BackendSessionState.Ready || response?.items == null) return;
        CancelMailRequest();
        mails = response.items;
        mailServerNow = response.serverNow > 0 ? response.serverNow : DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        mailLoadedAt = Time.realtimeSinceStartupAsDouble;
        mailRevision++;
        nextMailFetch = mailLoadedAt + 60;
        Invalidate();
    }

    void RequestMailRefresh()
    {
        if (mailRequest != null || lifetime == null) return;
        nextMailFetch = Time.realtimeSinceStartupAsDouble + 60;
        mailRequest = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        _ = FetchMailAsync(mailRequest, sessionGeneration, mailRevision);
    }

    async Task FetchMailAsync(CancellationTokenSource request, int generation, int revision)
    {
        try
        {
            mailStore ??= new RemotePlayerDataStore(ProjectSBackendSettings.LoadFromResources());
            var response = await mailStore.LoadMailAsync(request.Token, showLoading: false);
            if (request.IsCancellationRequested || this == null || generation != sessionGeneration || revision != mailRevision) return;
            AcceptMailSnapshot(response);
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            if (!request.IsCancellationRequested) Debug.LogWarning($"[RewardNotifications] Mail refresh failed: {exception.Message}", this);
        }
        finally
        {
            if (ReferenceEquals(mailRequest, request)) mailRequest = null;
            request.Dispose();
        }
    }

    public void MailboxOpened() { CancelMailRequest(); mailRevision++; }
    void CancelMailRequest() { mailRequest?.Cancel(); mailRequest = null; }
    void OnApplicationPause(bool value)
    {
        paused = value;
        if (value) CancelMailRequest();
        else { nextMailFetch = nextTick = 0; Invalidate(); }
    }
    void OnApplicationFocus(bool focused)
    {
        if (focused) { nextMailFetch = nextTick = 0; Invalidate(); }
    }
    void OnDestroy()
    {
        if (!installed) return;
        BackendSession.StateChanged -= OnSessionChanged;
        if (mailbox != null) mailbox.MailsChanged -= AcceptMailSnapshot;
        if (currency != null)
        {
            currency.GoldChanged -= OnCurrencyChanged;
            currency.GemChanged -= OnCurrencyChanged;
            currency.NormalKeyChanged -= OnCurrencyChanged;
            currency.EpicKeyChanged -= OnCurrencyChanged;
            currency.DungeonKeyChanged -= OnCurrencyChanged;
            currency.EnergeChanged -= OnEnergyChanged;
        }
        if (runes != null) runes.RuneInventoryChanged -= OnInventoryChanged;
        lifetime?.Cancel(); lifetime?.Dispose(); CancelMailRequest();
        if (Instance == this) Instance = null;
    }
}
