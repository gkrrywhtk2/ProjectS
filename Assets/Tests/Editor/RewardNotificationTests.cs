#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class RewardNotificationTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<UnityEngine.Object> created = new();
    static readonly FieldInfo SessionState = typeof(BackendSession).GetField("state", BindingFlags.Static | BindingFlags.NonPublic);
    static readonly FieldInfo DotSettings = typeof(RewardRedDot).GetField("settings", BindingFlags.Static | BindingFlags.NonPublic);
    object previousSession;
    object previousDotSettings;
    [SetUp] public void SetUp()
    {
        previousSession = SessionState.GetValue(null); SessionState.SetValue(null, BackendSessionState.Bypassed);
        previousDotSettings = DotSettings.GetValue(null);
        var settings = Asset<RewardNotificationSettings>();
        settings.dotPrefab = Resources.Load<RewardNotificationSettings>("RewardNotificationSettings").dotPrefab;
        DotSettings.SetValue(null, settings);
    }
    [TearDown] public void TearDown()
    {
        foreach (UnityEngine.Object value in created.AsEnumerable().Reverse()) if (value != null) UnityEngine.Object.DestroyImmediate(value);
        created.Clear(); SessionState.SetValue(null, previousSession); DotSettings.SetValue(null, previousDotSettings);
    }
    T Component<T>() where T : Component
    {
        var go = new GameObject(typeof(T).Name, typeof(RectTransform)); go.SetActive(false);
        created.Add(go); var value = go.GetComponent<T>(); return value != null ? value : go.AddComponent<T>();
    }
    T Asset<T>() where T : ScriptableObject { var value = ScriptableObject.CreateInstance<T>(); created.Add(value); return value; }
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
    static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);

    [TestCase(-80)] [TestCase(-2)] [TestCase(-1)]
    public void GemRewardsRemainClaimableWhileWalletHasRefundDebt(int balance)
    {
        var service = Component<RewardNotificationService>();
        var grant = Component<ResultRewardGrantService>();
        var wallet = Component<CurrencyManager>();
        wallet.gem = balance;
        Set(service, "grant", grant);
        Set(service, "currency", wallet);
        Set(grant, "currencyManager", wallet);
        Set(grant, "skillManager", Component<SkillManager>());
        Set(grant, "skillProgressManager", Component<SkillProgressManager>());
        Set(grant, "runeManager", Component<RuneManager>());
        Set(grant, "heroManager", Component<HeroManager>());
        Set(grant, "heroProgressManager", Component<HeroProgressManager>());
        var item = Asset<RewardItemData>();
        Set(item, "itemType", RewardItemType.Gem);
        Assert.That(service.CanReceive(new[] { new RewardItemStack(item, 1) }), Is.True);
    }

    [TestCase(1, 1, 1)] [TestCase(1.5f, 1.5f, 1)] [TestCase(.8f, .8f, 1)]
    [TestCase(2, .6f, .5f)] [TestCase(.5f, 1.8f, 2)] [TestCase(1.5f, 1.5f, .37f)]
    public void EveryBadgeHasTheSameScreenSizeDespiteParentOrCanvasScale(float px, float py, float canvasScale)
    {
        Canvas canvas = Component<Canvas>(); canvas.transform.localScale = Vector3.one * canvasScale;
        var parent = Component<RectTransform>(); parent.SetParent(canvas.transform, false); parent.localScale = new Vector3(px, py, 1);
        RewardRedDot dot = Component<RewardRedDot>(); dot.transform.SetParent(parent, false);
        var settings = Resources.Load<RewardNotificationSettings>("RewardNotificationSettings");
        Assert.That(settings, Is.Not.Null); Assert.That(settings.dotPrefab, Is.Not.Null);
        Call(dot, "Build", settings.dotPrefab); dot.UpdateGeometry();
        RectTransform art = dot.transform.GetChild(0) as RectTransform;
        Vector3[] corners = new Vector3[4]; art.GetWorldCorners(corners);
        Assert.That(Vector3.Distance(corners[0], corners[3]) / canvasScale, Is.EqualTo(RewardNotificationSettings.DotWidth).Within(.001));
        Assert.That(Vector3.Distance(corners[0], corners[1]) / canvasScale, Is.EqualTo(RewardNotificationSettings.DotHeight).Within(.001));
        parent.localScale *= 1.4f; dot.UpdateGeometry(); art.GetWorldCorners(corners);
        Assert.That(Vector3.Distance(corners[0], corners[3]) / canvasScale, Is.EqualTo(44).Within(.001));
        Assert.That(art.GetComponentsInChildren<Graphic>(true).All(x => !x.raycastTarget), Is.True);
        Assert.That(art.GetComponent<CanvasGroup>().blocksRaycasts, Is.False);
        Assert.That(art.Find("Icon").gameObject.activeSelf, Is.False);
        Set(dot, "condition", (Func<bool>)(() => true));
        canvas.gameObject.SetActive(true); parent.gameObject.SetActive(true); dot.gameObject.SetActive(true);
        dot.Refresh(false); Call(dot, "ApplyEmphasis", .22f); art.GetWorldCorners(corners);
        Assert.That(Vector3.Distance(corners[0], corners[3]) / canvasScale, Is.EqualTo(44 * 1.32f).Within(.001));
        Assert.That(Vector3.Distance(corners[0], corners[1]) / canvasScale, Is.EqualTo(RewardNotificationSettings.DotHeight * 1.32f).Within(.001));
        dot.StopEmphasis(); art.GetWorldCorners(corners);
        Assert.That(Vector3.Distance(corners[0], corners[3]) / canvasScale, Is.EqualTo(44).Within(.001));
    }

    [Test] public void AllInstancesUseTheRequestedPrefabWithoutChangingItsAsset()
    {
        var settings = Resources.Load<RewardNotificationSettings>("RewardNotificationSettings");
        Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(settings.dotPrefab)), Is.EqualTo("0a47321b8c23d404982e873a3d1344d2"));
        Assert.That(settings.dotPrefab.GetComponent<RectTransform>().sizeDelta, Is.EqualTo(new Vector2(109, 117)));
    }

    [Test] public void VisitingOrFailingToClaimDoesNotClearBadgeAndReopeningRestoresBaseSize()
    {
        RewardRedDot dot = Component<RewardRedDot>();
        Call(dot, "Build", Resources.Load<RewardNotificationSettings>("RewardNotificationSettings").dotPrefab);
        bool claimable = true; Set(dot, "condition", (Func<bool>)(() => claimable));
        dot.Refresh(false); Assert.That(dot.IsVisible, Is.True);
        Vector3 size = dot.transform.GetChild(0).localScale;
        dot.Refresh(true); Call(dot, "OnDisable"); Call(dot, "OnEnable");
        Assert.That(dot.IsVisible, Is.True);
        Assert.That(dot.transform.GetChild(0).localScale, Is.EqualTo(size));
        claimable = false; dot.Refresh(true); Assert.That(dot.IsVisible, Is.False);
    }

    [TestCase("HeroDetail")] [TestCase("BossStageEntry")]
    [TestCase("UnregisteredWindow")] [TestCase("UnregisteredWindowSeparateCanvas")]
    public void CoveringWindowsHideBadgesWithoutScreenRegistration(string windowName)
    {
        var instance = typeof(RewardNotificationService).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        object previousService = instance.GetValue(null);
        EventSystem previousEvents = EventSystem.current;
        var service = Component<RewardNotificationService>();
        var canvas = Component<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
        var camera = Component<Camera>(); camera.orthographic = true;
        camera.orthographicSize = Screen.height / 2f; camera.transform.position = new Vector3(0, 0, -10);
        var targetTexture = new RenderTexture(Screen.width, Screen.height, 24); created.Add(targetTexture);
        camera.targetTexture = targetTexture; camera.gameObject.SetActive(true); canvas.worldCamera = camera;
        ((RectTransform)canvas.transform).sizeDelta = new Vector2(Screen.width, Screen.height);
        canvas.sortingLayerName = "UI"; canvas.sortingOrder = 30000;
        var raycaster = canvas.gameObject.AddComponent<GraphicRaycaster>(); canvas.gameObject.SetActive(true);
        var registeredRaycasters = new List<BaseRaycaster>();
        if (!RaycasterManager.GetRaycasters().Contains(raycaster)) { RaycasterManager.GetRaycasters().Add(raycaster); registeredRaycasters.Add(raycaster); }
        var events = Component<EventSystem>(); events.gameObject.SetActive(true);
        // EditMode does not run EventSystem's Play Mode lifecycle.
        var eventSystems = (List<EventSystem>)typeof(EventSystem).GetField("m_EventSystems", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        bool registeredEvents = !eventSystems.Contains(events);
        if (registeredEvents) eventSystems.Add(events);
        EventSystem.current = events;
        try
        {
            instance.SetValue(null, service);
            var button = Component<Image>(); button.transform.SetParent(canvas.transform, false);
            var buttonRect = button.rectTransform;
            buttonRect.anchorMin = buttonRect.anchorMax = new Vector2(.5f, 0);
            buttonRect.anchoredPosition = new Vector2(0, 90); buttonRect.sizeDelta = new Vector2(200, 100);
            button.gameObject.SetActive(true);
            RewardRedDot dot = Component<RewardRedDot>(); dot.transform.SetParent(button.transform, false);
            Call(dot, "Build", Resources.Load<RewardNotificationSettings>("RewardNotificationSettings").dotPrefab);
            bool claimable = true; Set(dot, "condition", (Func<bool>)(() => claimable));
            dot.gameObject.SetActive(true); Canvas.ForceUpdateCanvases(); camera.Render(); dot.Refresh(false);
            GameObject artwork = dot.transform.GetChild(0).gameObject;
            Assert.That(artwork.activeSelf, Is.True, "The unobscured button must show its reward. depth=" + button.depth + "; events=" + (EventSystem.current == events));

            GameObject window;
            if (windowName == "HeroDetail" || windowName == "BossStageEntry")
            {
                Scene main = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity"); bool opened = !main.isLoaded;
                if (opened) main = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
                try
                {
                    Transform source = main.GetRootGameObjects().SelectMany(x => windowName == "HeroDetail"
                        ? x.GetComponentsInChildren<HeroDetail>(true).Select(c => c.transform)
                        : x.GetComponentsInChildren<BossStageEntryView>(true).Select(c => c.transform)).Single();
                    window = UnityEngine.Object.Instantiate(source.gameObject, canvas.transform, false); created.Add(window);
                    foreach (Canvas nested in window.GetComponentsInChildren<Canvas>(true))
                        if (nested.overrideSorting) nested.sortingOrder += canvas.sortingOrder;
                }
                finally { if (opened) EditorSceneManager.CloseScene(main, true); }
            }
            else
            {
                var cover = Component<Image>(); cover.transform.SetParent(canvas.transform, false); window = cover.gameObject;
                cover.rectTransform.anchorMin = Vector2.zero; cover.rectTransform.anchorMax = Vector2.one;
                cover.rectTransform.sizeDelta = Vector2.zero;
                if (windowName.EndsWith("SeparateCanvas"))
                {
                    var modalCanvas = window.AddComponent<Canvas>(); modalCanvas.overrideSorting = true;
                    modalCanvas.sortingLayerName = "UI"; modalCanvas.sortingOrder = canvas.sortingOrder + 1;
                    var modalRaycaster = window.AddComponent<GraphicRaycaster>();
                    if (!RaycasterManager.GetRaycasters().Contains(modalRaycaster))
                    { RaycasterManager.GetRaycasters().Add(modalRaycaster); registeredRaycasters.Add(modalRaycaster); }
                }
            }
            window.SetActive(true); Canvas.ForceUpdateCanvases(); camera.Render(); dot.UpdateGeometry();
            Assert.That(artwork.activeSelf, Is.False, windowName + " must hide the background badge.");
            Assert.That(dot.IsVisible, Is.True, "Covering the button must preserve the claimable reward.");
            dot.Refresh(true);
            Assert.That(artwork.activeSelf, Is.False, "Reward refresh must not reveal a background badge.");

            window.SetActive(false); Canvas.ForceUpdateCanvases(); camera.Render(); dot.UpdateGeometry();
            Assert.That(artwork.activeSelf, Is.True, "Closing the window must restore an available reward.");
            var neighbour = Component<Image>(); neighbour.transform.SetParent(canvas.transform, false);
            neighbour.rectTransform.anchorMin = neighbour.rectTransform.anchorMax = new Vector2(.5f, 0);
            neighbour.rectTransform.anchoredPosition = new Vector2(100, 90);
            neighbour.rectTransform.sizeDelta = new Vector2(40, 100); neighbour.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases(); camera.Render(); dot.UpdateGeometry();
            Assert.That(artwork.activeSelf, Is.True, "A neighbouring tab overlapping the dot must not hide its owner's reward.");
            window.SetActive(true); Canvas.ForceUpdateCanvases(); camera.Render(); claimable = false; dot.Refresh(false);
            window.SetActive(false); Canvas.ForceUpdateCanvases(); camera.Render(); dot.UpdateGeometry();
            Assert.That(artwork.activeSelf, Is.False, "An unavailable reward must remain hidden after closing.");
        }
        finally
        {
            camera.targetTexture = null;
            instance.SetValue(null, previousService);
            foreach (BaseRaycaster registered in registeredRaycasters) RaycasterManager.GetRaycasters().Remove(registered);
            if (registeredEvents) eventSystems.Remove(events);
            if (previousEvents != null) EventSystem.current = previousEvents;
        }
    }

    [Test] public void BounceInflatesReboundsThenSettlesWithoutLeavingResidualScale()
    {
        Vector3 peak = RewardRedDot.EvaluateEmphasisScale(.22f);
        Assert.That(peak.x, Is.EqualTo(1.32f).Within(.001));
        Assert.That(RewardRedDot.EvaluateEmphasisScale(.43f).y, Is.LessThan(1));
        Assert.That(RewardRedDot.EvaluateEmphasisScale(.64f).y, Is.GreaterThan(1));
        Assert.That(RewardRedDot.EvaluateEmphasisScale(RewardRedDot.BounceDuration), Is.EqualTo(Vector3.one));
        Assert.That(RewardRedDot.EvaluateEmphasisScale(2), Is.EqualTo(Vector3.one));
    }

    [Test] public void ReducedMotionAndClaimedRewardsImmediatelyRestoreBaseSize()
    {
        RewardRedDot dot = Component<RewardRedDot>();
        Call(dot, "Build", Resources.Load<RewardNotificationSettings>("RewardNotificationSettings").dotPrefab);
        bool claimable = true; Set(dot, "condition", (Func<bool>)(() => claimable));
        dot.gameObject.SetActive(true); dot.Refresh(false);
        Transform art = dot.transform.GetChild(0); Vector3 baseline = art.localScale;
        Call(dot, "ApplyEmphasis", .22f); Assert.That(art.localScale.x, Is.GreaterThan(baseline.x));
        RewardRedDot.ReduceMotion = true;
        Call(dot, "ApplyEmphasis", .22f); Assert.That(art.localScale, Is.EqualTo(baseline));
        RewardRedDot.ReduceMotion = false;
        Call(dot, "ApplyEmphasis", .22f); claimable = false; dot.Refresh(true);
        Assert.That(art.localScale, Is.EqualTo(baseline)); Assert.That(art.gameObject.activeSelf, Is.False);
    }

    [TestCase(BackendSessionState.NotStarted)] [TestCase(BackendSessionState.Maintenance)]
    [TestCase(BackendSessionState.ReadOnly)] [TestCase(BackendSessionState.UpdateRequired)]
    public void BlockedSessionCannotAdvertiseClaims(BackendSessionState state)
    {
        RewardRedDot dot = Component<RewardRedDot>(); Set(dot, "condition", (Func<bool>)(() => true));
        SessionState.SetValue(null, state); dot.Refresh(false); Assert.That(dot.IsVisible, Is.False);
    }

    [TestCase(28, 5, 30, false)] [TestCase(25, 5, 30, true)] [TestCase(30, 1, 30, false)]
    [TestCase(100, 5, 30, false)] [TestCase(int.MaxValue, 1, int.MaxValue, false)]
    [TestCase(999, 1, 1000, true)] [TestCase(1000, 1, 1000, false)]
    public void CapacityUsesTheWholeRewardAndCannotOverflow(int current, int quantity, int max, bool expected) =>
        Assert.That(RewardAvailability.Fits(current, quantity, max), Is.EqualTo(expected));

    [Test] public void MailMustBeSupportedUnclaimedUnexpiredAndHavePositiveQuantity()
    {
        var mail = new RemoteMail { mailId = "m", expiresAt = 101, quantity = 5 };
        Assert.That(RewardAvailability.IsUnclaimedMail(mail, 100), Is.True);
        Assert.That(RewardAvailability.IsUnclaimedMail(mail, 101), Is.False);
        Assert.That(RewardAvailability.CanClaimMail(mail, null, 100), Is.False);
        mail.claimed = true; Assert.That(RewardAvailability.IsUnclaimedMail(mail, 100), Is.False);
        mail.claimed = false; mail.quantity = 0; Assert.That(RewardAvailability.IsUnclaimedMail(mail, 100), Is.False);
    }

    [TestCase(false)] [TestCase(true)]
    public void FailedOrThrowingStageGrantRollsBackWithoutSaving(bool throws)
    {
        var manager = Component<StageProgressManager>(); var store = new StageStore(); manager.SetDataStore(store);
        manager.EnsureLoaded();
        if (throws) Assert.Throws<InvalidOperationException>(() => manager.TryGrantAndClaimRewardBox(1, 1, 1,
            () => throw new InvalidOperationException(), out _));
        else Assert.That(manager.TryGrantAndClaimRewardBox(1, 1, 1, () => false, out _), Is.False);
        Assert.That(store.box.claimed, Is.False); Assert.That(store.saves, Is.Zero);
    }
    [Test] public void StageGrantCommitsOnceAndRejectsReentrantClaims()
    {
        var manager = Component<StageProgressManager>(); var store = new StageStore(); manager.SetDataStore(store);
        int grants = 0;
        Assert.That(manager.TryGrantAndClaimRewardBox(1, 1, 1, () =>
        {
            grants++;
            Assert.That(manager.TryGrantAndClaimRewardBox(1, 1, 1, () => { grants++; return true; }, out _), Is.False);
            return true;
        }, out _), Is.True);
        Assert.That(store.box.claimed, Is.True); Assert.That(grants, Is.EqualTo(1));
        Assert.That(manager.TryGrantAndClaimRewardBox(1, 1, 1, () => { grants++; return true; }, out _), Is.False);
        Assert.That(grants, Is.EqualTo(1));
    }
    [Test] public void NotificationStageReadDoesNotCreateOrPersistProgress()
    {
        var manager = Component<StageProgressManager>(); var store = new StageStore(); manager.SetDataStore(store); manager.EnsureLoaded();
        Assert.That(manager.PeekProgress(5, 9), Is.Null); Assert.That(store.saves, Is.Zero);
    }

    [Test] public void QuestCompletionRewardIsIndependentOfIndividualClaimOrder()
    {
        var root = Component<DailyQuest_Root>(); var catalog = Asset<DailyQuestCatalogSO>(); var reward = Asset<RewardItemData>(); Set(reward, "itemId", "test_reward");
        var definitions = new DailyQuestDefinition[5]; var progress = new DailyQuestProgressData[5];
        for (int i = 0; i < 5; i++)
        {
            definitions[i] = new(); Set(definitions[i], "questId", "q" + i); Set(definitions[i], "title", "Quest " + i); Set(definitions[i], "rewardItem", reward);
            progress[i] = new() { questId = "q" + i, progress = 1 };
        }
        Set(catalog, "quests", definitions); Set(catalog, "allQuestsRewardItem", reward); Set(root, "questCatalog", catalog);
        var state = new DailyQuestStateData { selectedQuestIds = progress.Select(x => x.questId).ToArray(), questProgress = progress };
        Set(root, "currentState", state);
        Assert.That(root.AvailableRewardCount, Is.EqualTo(6));
        state.allQuestsRewardClaimed = true; Assert.That(root.AvailableRewardCount, Is.EqualTo(5));
        progress[0].claimed = true; Assert.That(root.AvailableRewardCount, Is.EqualTo(4));
        foreach (var value in progress) value.claimed = true;
        state.allQuestsRewardClaimed = false; Assert.That(root.AvailableRewardCount, Is.EqualTo(1));
        progress[4].progress = 0; Assert.That(root.AvailableRewardCount, Is.Zero);
    }

    [Test] public void ZeroGoldPriceIsFreeAndPurchasedOfferDisappears()
    {
        var reward = Asset<RewardItemData>(); var offer = new DailyDealItemDefinition();
        Set(offer, "itemId", "zero-gold"); Set(offer, "rewardItem", reward); Set(offer, "paymentType", DailyDealPaymentType.Gold);
        Assert.That(offer.IsFree, Is.True);
        var state = new DailyDealsStateData(); Assert.That(RewardAvailability.IsFreeDeal(offer, state), Is.True);
        state.purchasedItemIds = new[] { offer.ItemId }; Assert.That(RewardAvailability.IsFreeDeal(offer, state), Is.False);
        state.purchasedItemIds = Array.Empty<string>(); Set(offer, "price", 1);
        Assert.That(RewardAvailability.IsFreeDeal(offer, state), Is.False);
    }

    [Test] public void ShopOnlyEnumeratesTodaysSelectedOffers()
    {
        var shop = Component<ShopManager>(); var catalog = Asset<DailydealsDefinition>();
        var a = new DailyDealItemDefinition(); Set(a, "itemId", "a");
        var b = new DailyDealItemDefinition(); Set(b, "itemId", "b");
        Set(catalog, "guaranteedItems", new[] { a }); Set(catalog, "randomItems", new[] { b });
        shop.dailydealsDefinition = catalog;
        Set(shop, "dailyDealsState", new DailyDealsStateData { randomItemIds = Array.Empty<string>() });
        Assert.That(shop.DisplayedRewardOffers().Select(x => x.ItemId), Is.EquivalentTo(new[] { "a" }));
        Set(shop, "dailyDealsState", new DailyDealsStateData { randomItemIds = new[] { "b" } });
        Assert.That(shop.DisplayedRewardOffers().Select(x => x.ItemId), Is.EquivalentTo(new[] { "a", "b" }));
    }

    [Test] public void MainSceneContainsEveryWiredRouteAndOnlyMainStageRewardTableIsUsed()
    {
        Scene scene = SceneManager.GetSceneByPath("Assets/Scenes/Main.unity"); bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene("Assets/Scenes/Main.unity", OpenSceneMode.Additive);
        try
        {
            Transform canvas = scene.GetRootGameObjects().Single(x => x.name == "UIRoot").transform.Find("Canvas");
            foreach (string route in new[] { "Tab_01_BottomFlushMenu/Tab_Robby", "Tab_01_BottomFlushMenu/Tab_Shop",
                "Home_Basic/Group_LeftMenu/Button_DailyBonus", "Home_Basic/Group_LeftMenu/Button_DailyQuest",
                "Home_Basic/Group_RightMenu/Button_Postbox", "Home_Basic/MiddleLayout/Button_Stage" })
                Assert.That(canvas.Find(route), Is.Not.Null, route);
            StageManager manager = scene.GetRootGameObjects().SelectMany(x => x.GetComponentsInChildren<StageManager>(true)).Single();
            Assert.That(manager.StageOverview, Is.EqualTo(canvas.Find("Stages").GetComponent<StageScript>()));
            Assert.That(manager.LevelSelection, Is.EqualTo(canvas.Find("Stages/SELECT LEVEL").GetComponent<SelectLEVEL>()));
            var table = manager.LevelSelection.RewardBoxTable;
            var levels = manager.ProfileGroups.SelectMany(group => group.LevelProfiles).ToArray();
            Assert.That(levels, Is.Not.Empty);
            Assert.That(table.Rewards.Count, Is.EqualTo(levels.Length * StageProgressManager.RewardBoxCount));
            foreach (var level in levels)
                for (int box = 1; box <= StageProgressManager.RewardBoxCount; box++)
                    Assert.That(table.GetRewards(level.StageNumber, level.StageLevel, box), Is.Not.Empty,
                        $"Missing stage reward {level.StageNumber}-{level.StageLevel} box {box}");
            Assert.That(manager.StageOverview.RewardEntryButton, Is.Not.Null);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
    }

    sealed class StageStore : IStageProgressDataStore
    {
        public int saves;
        public readonly StageRewardBoxProgressData box = new() { boxIndex = 1, unlocked = true };
        public Task<bool> ExistsAsync(CancellationToken token = default) => Task.FromResult(true);
        public Task<UserStageProgressData> LoadAsync(CancellationToken token = default) => Task.FromResult(new UserStageProgressData
        { stages = new List<StageLevelProgressData> { new() { stageNumber = 1, stageLevel = 1, rewardBoxes = new List<StageRewardBoxProgressData> { box } } } });
        public Task SaveAsync(UserStageProgressData data, CancellationToken token = default) { saves++; return Task.CompletedTask; }
    }
}
#endif
