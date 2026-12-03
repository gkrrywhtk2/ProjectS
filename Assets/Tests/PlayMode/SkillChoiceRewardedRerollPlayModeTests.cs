#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class SkillChoiceRewardedRerollPlayModeTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    static FieldInfo Pipeline(string field) => typeof(RewardedAdPipeline).GetField(field, Static);
    readonly Dictionary<FieldInfo, object> saved = new();
    readonly List<UnityEngine.Object> assets = new();
    GameObject root, choiceObject;
    ChoiceSkillManager choice;
    SkillChoiceRewardedReroll ad;
    GameStateManager state;
    MonsterManager monsters;
    SkillTraitUpgradeManager upgrades;
    BossLevelTestSkillRuntime runtime;
    Transform frameRoot;
    StageSpawnProfile profile;
    ShopBoxRewardedAdPlayModeTests.CallbackAdClient client;
    IRewardedAdEntitlementProvider previousProvider;
    object initialization;
    string directory;
    float oldTimeScale;

    [SetUp]
    public void SetUp()
    {
        oldTimeScale = Time.timeScale;
        foreach (var pair in new[] {
            (typeof(BackendSession), "state"), (typeof(BackendSession), "handshakeResult"),
            (typeof(CombatSessionContext), "owner"), (typeof(CombatSessionContext), "<EntryPending>k__BackingField"),
            (typeof(CombatSessionContext), "<Generation>k__BackingField"),
            (typeof(RewardedAdSettings), "cachedSettings"), (typeof(RewardedAdSettings), "loadAttempted") })
        {
            FieldInfo field = pair.Item1.GetField(pair.Item2, Static);
            saved.Add(field, field.GetValue(null));
        }
        foreach (string name in new[] { "cachedAd", "preparedPlacement", "loadRequest", "initialization", "activeShow", "loadedAt", "retryAfter" })
            saved.Add(Pipeline(name), Pipeline(name).GetValue(null));
        previousProvider = (IRewardedAdEntitlementProvider)typeof(RewardedAdEntitlements).GetField("provider", Static).GetValue(null);
        RewardedAdEntitlements.SetProvider(null);
        typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.Bypassed);
        typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null, null);
        typeof(CombatSessionContext).GetField("owner", Static).SetValue(null, null);
        CombatSessionContext.EntryPending = false;
        directory = Path.Combine(Path.GetTempPath(), "skill-reroll-ad-" + Guid.NewGuid().ToString("N"));
        root = new GameObject("SkillRerollAdTest"); root.SetActive(false);
        state = root.AddComponent<GameStateManager>(); Set(state, "currentState", GameState.Playing);
        root.AddComponent<StageProgressManager>().SetDataStore(new LocalStageProgressDataStore(directory));
        monsters = root.AddComponent<MonsterManager>(); monsters.enabled = false;
        Set(monsters, "gameStateManager", state);
        profile = ScriptableObject.CreateInstance<StageSpawnProfile>(); assets.Add(profile);
        Set(profile, "skillChoiceRerollCount", 2); Set(monsters, "currentSpawnProfile", profile);

        runtime = root.AddComponent<BossLevelTestSkillRuntime>();
        var skills = root.AddComponent<SkillManager>();
        var definition = ScriptableObject.CreateInstance<SkillDefinitionSO>(); assets.Add(definition);
        var slot = new SkillManager.RuntimeSkillSlot();
        Set(slot, "skillDefinition", definition); Set(slot, "runtimeManager", runtime); slot.SetState(true, true);
        Assert.That(skills.RegisterSkill(slot), Is.True);
        upgrades = root.AddComponent<SkillTraitUpgradeManager>();
        Set(upgrades, "skillManager", skills); Set(upgrades, "skillTraitStates", new List<SkillTraitState> { new() });
        var templateObject = new GameObject("FrameTemplate", typeof(RectTransform)); templateObject.transform.SetParent(root.transform);
        var template = templateObject.AddComponent<RandomSkillFrame>();
        Set(template, "useUiBorderEffect", false); Set(template, "useCardEffects", false);
        choiceObject = new GameObject("Choice", typeof(RectTransform));
        choiceObject.transform.SetParent(root.transform); choiceObject.SetActive(false);
        choice = choiceObject.AddComponent<ChoiceSkillManager>();
        ad = choiceObject.AddComponent<SkillChoiceRewardedReroll>();
        Set(choice, "gameStateManager", state); Set(choice, "monsterManager", monsters);
        Set(choice, "skillManager", skills); Set(choice, "skillTraitUpgradeManager", upgrades);
        Set(choice, "randomSkillFrame_Prefab", template); Set(choice, "rerollAd", ad); Set(ad, "choice", choice);
        frameRoot = new GameObject("Frames", typeof(RectTransform)).transform; frameRoot.SetParent(choiceObject.transform);
        Set(choice, "frameRoot", frameRoot);
        var button = new GameObject("Reroll", typeof(RectTransform), typeof(Button)); button.transform.SetParent(choiceObject.transform);
        choice.resetButton_advertise = button.GetComponent<Button>();
        root.SetActive(true);

        MobileAdsEventExecutor.Initialize();
        client = new ShopBoxRewardedAdPlayModeTests.CallbackAdClient();
        var native = (RewardedAd)Activator.CreateInstance(typeof(RewardedAd), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { client }, null);
        Pipeline("cachedAd").SetValue(null, native);
        Pipeline("preparedPlacement").SetValue(null, new RewardedAdPlacement("some-other-slot", RewardedAdSettings.Load().ActiveAdUnitId));
        Pipeline("loadRequest").SetValue(null, null); Pipeline("activeShow").SetValue(null, null);
        Pipeline("loadedAt").SetValue(null, Time.realtimeSinceStartupAsDouble); Pipeline("retryAfter").SetValue(null, 0d);
        initialization = Task.FromResult(false); // No SDK initialization or network on subsequent preparation.
        Pipeline("initialization").SetValue(null, initialization);
        if (UnityEngine.Object.FindFirstObjectByType<SkillDamageRuntimeCache>() == null)
            assets.Add(SkillDamageRuntimeCache.Instance.gameObject);
    }

    [TearDown]
    public void TearDown()
    {
        UnityEngine.Object.DestroyImmediate(root);
        RewardedAdEntitlements.SetProvider(null);
        ((RewardedAd)Pipeline("cachedAd").GetValue(null))?.Destroy();
        foreach (var value in saved) value.Key.SetValue(null, value.Value);
        foreach (var asset in assets) UnityEngine.Object.DestroyImmediate(asset);
        assets.Clear(); saved.Clear();
        if (previousProvider != null) RewardedAdEntitlements.SetProvider(previousProvider);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Time.timeScale = oldTimeScale;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ViewingOnlyRerollsAndConsumesOneStageUseAfterEarningAndClosing(bool earned)
    {
        choice.GenerateChoiceFrames();
        Assert.That(choice.RemainingRerolls, Is.EqualTo(2));
        Assert.That(ad.CanInteract, Is.True);
        Transform original = frameRoot.GetChild(0);
        TraitUpgradeCandidate candidate = upgrades.CurrentCandidates[0];
        Task viewing = ad.WatchAdAsync();
        await ad.WatchAdAsync(); // A second click cannot show or consume another ad.
        Assert.That(client.Shows, Is.EqualTo(1));
        Assert.That(choice.RemainingRerolls, Is.EqualTo(2));
        Assert.That(choice.resetButton_advertise.interactable, Is.False);
        Assert.That(choice.ApplyCandidate(candidate), Is.False);
        if (earned)
        {
            client.Earn(); client.Earn();
            await Task.Yield();
            Assert.That(choice.RemainingRerolls, Is.EqualTo(2), "Wait for dismissal before replacing the visible cards.");
        }
        client.Close();
        await Finish(viewing);
        Assert.That(choice.RemainingRerolls, Is.EqualTo(earned ? 1 : 2));
        Assert.That(frameRoot.GetChild(frameRoot.childCount - 1) == original, Is.EqualTo(!earned));
        Assert.That(state.IsPaused, Is.True);
        Assert.That(Time.timeScale, Is.Zero);
        Assert.That(runtime.AppliedCount, Is.Zero, "Rerolling never selects a skill.");
        Assert.That(Pipeline("initialization").GetValue(null), Is.SameAs(initialization));
    }

    [TestCase("close")]
    [TestCase("reset_same_stage")]
    [TestCase("replace_profile")]
    [TestCase("account")]
    [TestCase("handshake")]
    [TestCase("tutorial")]
    [TestCase("entry")]
    [TestCase("clear")]
    [TestCase("game_over")]
    public async Task LateEarnedCallbacksCannotRerollAnotherChoiceRunOrAccount(string change)
    {
        choice.GenerateChoiceFrames();
        Task viewing = ad.WatchAdAsync();
        if (change == "close") { choice.CancelChoiceEvent(); choice.GenerateChoiceFrames(); }
        if (change == "reset_same_stage") { choice.ResetRerollRuntimeState(); choice.GenerateChoiceFrames(); }
        if (change == "replace_profile")
        {
            var next = ScriptableObject.CreateInstance<StageSpawnProfile>(); assets.Add(next);
            Set(next, "skillChoiceRerollCount", 4); Set(monsters, "currentSpawnProfile", next);
        }
        if (change == "account") typeof(BackendSession).GetField("state", Static).SetValue(null, BackendSessionState.NotStarted);
        if (change == "handshake") typeof(BackendSession).GetField("handshakeResult", Static).SetValue(null,
            new RemoteGuestBootstrapResult(new RemotePlayerBootstrapResponse(), new RemoteEconomySnapshotResponse(),
                new RemoteBootstrapServerStateValidation(RemoteBootstrapServerStateStatus.ServerStateReady, false, true)));
        if (change == "tutorial") typeof(CombatSessionContext).GetField("owner", Static).SetValue(null, new object());
        if (change == "entry") CombatSessionContext.EntryPending = true;
        if (change == "clear") state.ClearGame();
        if (change == "game_over") state.GameOver();
        int remaining = choice.RemainingRerolls;
        Transform current = frameRoot.GetChild(frameRoot.childCount - 1);
        client.Complete(true);
        await Finish(viewing);
        Assert.That(choice.RemainingRerolls, Is.EqualTo(remaining));
        Assert.That(frameRoot.GetChild(frameRoot.childCount - 1), Is.SameAs(current));
        if (change == "clear") Assert.That(state.IsClear, Is.True);
        if (change == "game_over") Assert.That(state.IsGameOver, Is.True);
    }

    [Test]
    public async Task AdRemovalUsesStageQuotaAcrossChoicesAndResetsForANewRunWithoutAnAdId()
    {
        RewardedAdEntitlements.SetProvider(new AdRemoval());
        typeof(RewardedAdSettings).GetField("cachedSettings", Static).SetValue(null, null);
        typeof(RewardedAdSettings).GetField("loadAttempted", Static).SetValue(null, true);
        choice.GenerateChoiceFrames();
        for (int index = 0; index < 2; index++)
        {
            await ad.WatchAdAsync();
            Assert.That(choice.RemainingRerolls, Is.EqualTo(1 - index));
            Assert.That(state.IsPaused, Is.True);
            Assert.That(choice.ApplyCandidate(upgrades.CurrentCandidates[0]), Is.True);
            choice.GenerateChoiceFrames();
            Assert.That(choice.RemainingRerolls, Is.EqualTo(1 - index));
        }
        await ad.WatchAdAsync();
        Assert.That(choice.RemainingRerolls, Is.Zero);
        Assert.That(choice.resetButton_advertise.gameObject.activeSelf, Is.False);
        choice.ResetRerollRuntimeState(); choice.GenerateChoiceFrames();
        Assert.That(choice.RemainingRerolls, Is.EqualTo(2));
        Assert.That(profile.SkillChoiceRerollCount, Is.EqualTo(2), "Never mutate the Stage SO.");
        Assert.That(client.Shows, Is.Zero);
        Assert.That(Pipeline("initialization").GetValue(null), Is.SameAs(initialization));
    }

    [Test]
    public async Task LoadingOrClosedChoicesCannotConsumeQuotaOrStartAnSdkRequest()
    {
        object loading = new();
        Pipeline("cachedAd").SetValue(null, null); Pipeline("loadRequest").SetValue(null, loading);
        choice.GenerateChoiceFrames();
        Assert.That(ad.CanInteract, Is.False);
        await ad.WatchAdAsync();
        Assert.That(choice.RemainingRerolls, Is.EqualTo(2));
        choice.CancelChoiceEvent();
        foreach (var blocked in new[] { GameState.Ready, GameState.Playing, GameState.Paused, GameState.Clear, GameState.GameOver })
        {
            state.SetState(blocked);
            ad.PrepareAd(); await ad.WatchAdAsync();
            Assert.That(ad.CanInteract, Is.False);
        }
        Assert.That(client.Shows, Is.Zero);
        Assert.That(Pipeline("loadRequest").GetValue(null), Is.SameAs(loading));
        Assert.That(Pipeline("initialization").GetValue(null), Is.SameAs(initialization));
    }

    [Test]
    public async Task AStageWithZeroRerollsHidesTheButtonAndNeverStartsAnAd()
    {
        Set(profile, "skillChoiceRerollCount", 0);
        choice.GenerateChoiceFrames();
        ad.PrepareAd(); await ad.WatchAdAsync();
        Assert.That(choice.MaxRerolls, Is.Zero);
        Assert.That(choice.RemainingRerolls, Is.Zero);
        Assert.That(choice.resetButton_advertise.gameObject.activeSelf, Is.False);
        Assert.That(client.Shows, Is.Zero);
        Assert.That(Pipeline("initialization").GetValue(null), Is.SameAs(initialization));
    }

    static async Task Finish(Task task)
    {
        Assert.That(await Task.WhenAny(task, Task.Delay(10000)), Is.SameAs(task));
        await task;
    }

    sealed class AdRemoval : IRewardedAdEntitlementProvider
    {
        public event Action Changed { add { } remove { } }
        public bool IsResolved => true;
        public bool IsOwned => true;
        public bool CanSkipAd(string placementId) => placementId == SkillChoiceRewardedReroll.PlacementId;
    }
}
#endif
