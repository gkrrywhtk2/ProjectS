#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Localization.Settings;
using Object = UnityEngine.Object;

public sealed class HeroFragmentRewardTests
{
    const string RewardRoot = "Assets/Scripts/Stage/Result/RewardsItem";
    readonly List<Object> created = new();
    static readonly BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    static IEnumerable<RewardItemData> HeroRewards => AssetDatabase.FindAssets("t:RewardItemData", new[] { RewardRoot })
        .Select(g => AssetDatabase.LoadAssetAtPath<RewardItemData>(AssetDatabase.GUIDToAssetPath(g)))
        .Where(r => r.ItemType == RewardItemType.HeroExp);

    [SetUp] public void Setup() => typeof(BackendSession).GetMethod("ResetForApplicationLaunch", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
    [TearDown] public void Cleanup()
    {
        foreach (var obj in created.AsEnumerable().Reverse()) if (obj != null) Object.DestroyImmediate(obj);
        created.Clear();
    }
    [Test] public void EveryHeroHasOneResolvableFragmentWithAnIcon()
    {
        var heroes = AssetDatabase.FindAssets("t:HeroData").Select(g => AssetDatabase.LoadAssetAtPath<HeroData>(AssetDatabase.GUIDToAssetPath(g))).ToArray();
        var rewards = HeroRewards.ToArray();
        Assert.That(rewards.Length, Is.EqualTo(8));
        Assert.That(rewards.Select(r => r.HeroData), Is.EquivalentTo(heroes));
        Assert.That(rewards.Select(r => r.ItemId).Distinct().Count(), Is.EqualTo(8));
        var catalog = Resources.Load<MailRewardCatalog>("MailRewardCatalog");
        foreach (var reward in rewards)
        {
            Assert.That(reward.ItemId, Is.EqualTo(reward.HeroData.HeroId + "_exp"));
            Assert.That(reward.Icon, Is.Not.Null, reward.ItemId);
            Assert.That(catalog.Find(reward.ItemId), Is.SameAs(reward), reward.ItemId);
        }
        Assert.That(AssetDatabase.AssetPathToGUID(RewardRoot + "/DailyLogin/RewardItem_FunkyExp.asset"), Is.EqualTo("0fd9feefd9664eb4bbed208e12aeafaf"));
    }
    [Test] public void DailyDealsIncludeAllEightFragmentsWithExistingOfferPolicy()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var heroes = HeroRewards.ToArray();
        var offers = catalog.RandomItems.Where(i => i.IsValid && i.RewardItem.ItemType == RewardItemType.HeroExp).ToArray();
        Assert.That(offers.Length, Is.EqualTo(8));
        Assert.That(offers.Select(i => i.RewardItem), Is.EquivalentTo(heroes));
        Assert.That(offers.Select(i => i.ItemId).Distinct().Count(), Is.EqualTo(8));
        foreach (var offer in offers)
        {
            Assert.That(offer.RewardCount, Is.EqualTo(10));
            Assert.That(offer.PaymentType, Is.EqualTo(DailyDealPaymentType.Gem));
            Assert.That(offer.Price, Is.EqualTo(40));
            Assert.That(offer.Weight, Is.EqualTo(1));
            Assert.That(offer.DisplayIcon, Is.Not.Null);
            Assert.That(offer.CreateRewardStack().Item, Is.SameAs(offer.RewardItem));
            Assert.That(offer.CreateRewardStack().Count, Is.EqualTo(10));
        }
        Assert.That(catalog.AreRandomItemIdsValid(new[] { "daily_random_shuriken_piece", "daily_random_disco_ball_piece", "daily_random_fireball_piece" }), Is.True,
            "Adding candidates must preserve existing same-day offers.");
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 300; seed++)
        {
            var selected = catalog.SelectRandomItems(seed);
            Assert.That(selected.Count, Is.EqualTo(3));
            Assert.That(selected.Select(i => i.ItemId).Distinct().Count(), Is.EqualTo(3));
            foreach (var offer in selected) seen.Add(offer.ItemId);
        }
        Assert.That(offers.All(i => seen.Contains(i.ItemId)), Is.True, "Every hero must be reachable by the actual selection method.");
    }
    [Test] public void EditorDailyDealsToolsSelectOnlyHeroOffersAndPreserveOtherPurchases()
    {
        var definition = AssetDatabase.LoadAssetAtPath<DailydealsDefinition>("Assets/Scripts/Shop/DailydealsDefinition.asset");
        var state = new DailyDealsStateData { dayKey = "2026-12-13", randomSeed = 7,
            randomItemIds = new[] { "daily_random_shuriken_piece", "daily_random_disco_ball_piece", "daily_random_fireball_piece" },
            purchasedItemIds = new[] { "daily_dungeon_key_1", "daily_random_hero_hook_exp", "daily_random_hero_soni_exp" } };
        var purchases = state.purchasedItemIds.ToArray();
        foreach (var offer in definition.RandomItems.Where(i => i.IsValid && i.RewardItem.ItemType == RewardItemType.HeroExp))
        {
            Assert.That(ProjectSDailyDealsTestWindow.TrySelectHeroOffers(definition, state, offer.ItemId), Is.True);
            Assert.That(state.randomItemIds[0], Is.EqualTo(offer.ItemId));
            Assert.That(definition.AreRandomItemIdsValid(state.randomItemIds), Is.True);
            Assert.That(state.randomItemIds.Distinct().Count(), Is.EqualTo(3));
            Assert.That(state.purchasedItemIds, Is.EqualTo(purchases));
        }
        Assert.That(state.dayKey, Is.EqualTo("2026-12-13"));
        Assert.That(state.randomSeed, Is.EqualTo(7));
        var selected = state.randomItemIds.ToArray();
        Assert.That(ProjectSDailyDealsTestWindow.TryClearSelectedPurchase(definition, state, "daily_random_hero_hook_exp"), Is.True);
        Assert.That(state.purchasedItemIds, Is.EqualTo(new[] { "daily_dungeon_key_1", "daily_random_hero_soni_exp" }));
        Assert.That(state.randomItemIds, Is.EqualTo(selected));
        Assert.That(ProjectSDailyDealsTestWindow.TryClearSelectedPurchase(definition, state, "daily_dungeon_key_1"), Is.False);
        Assert.That(ProjectSDailyDealsTestWindow.TrySelectHeroOffers(definition, state, "missing"), Is.False);
        Assert.That(state.randomItemIds, Is.EqualTo(selected));
    }
    [TestCase("ko")][TestCase("en")][TestCase("ja")]
    public void ActualRewardTranslationsResolveForEachLocale(string code)
    {
        LocalizationSettings.InitializationOperation.WaitForCompletion();
        var previous = LocalizationSettings.SelectedLocale;
        try
        {
            var locale = LocalizationSettings.AvailableLocales.GetLocale(code);
            Assert.That(locale, Is.Not.Null);
            LocalizationSettings.SelectedLocale = locale;
            foreach (var reward in HeroRewards)
            {
                var name = LocalizationSettings.StringDatabase.GetTable("Reward").GetEntry(reward.LocalizedName.Key);
                var description = LocalizationSettings.StringDatabase.GetTable("Reward").GetEntry(reward.LocalizedDescription.Key);
                Assert.That(name, Is.Not.Null, reward.ItemId);
                Assert.That(description, Is.Not.Null, reward.ItemId);
                Assert.That(reward.ItemName, Is.EqualTo(name.LocalizedValue));
                Assert.That(reward.Description, Is.EqualTo(description.LocalizedValue));
                Assert.That(reward.ItemName, Does.Contain(reward.HeroData.HeroName));
            }
        }
        finally { LocalizationSettings.SelectedLocale = previous; }
    }
    [TestCase("hero_cozic", 10)][TestCase("hero_cozic", 50)][TestCase("hero_cozic", 100)]
    [TestCase("hero_dunk", 10)][TestCase("hero_dunk", 50)][TestCase("hero_dunk", 100)]
    [TestCase("hero_enerzen", 10)][TestCase("hero_enerzen", 50)][TestCase("hero_enerzen", 100)]
    [TestCase("hero_firero", 10)][TestCase("hero_firero", 50)][TestCase("hero_firero", 100)]
    [TestCase("hero_hook", 10)][TestCase("hero_hook", 50)][TestCase("hero_hook", 100)]
    [TestCase("hero_opti", 10)][TestCase("hero_opti", 50)][TestCase("hero_opti", 100)]
    [TestCase("hero_shuri", 10)][TestCase("hero_shuri", 50)][TestCase("hero_shuri", 100)]
    [TestCase("hero_soni", 10)][TestCase("hero_soni", 50)][TestCase("hero_soni", 100)]
    public void SharedGrantAccumulatesOnlyTheTargetWithoutUnlockingAndSurvivesReload(string heroId, int count)
    {
        var reward = HeroRewards.Single(r => r.HeroData.HeroId == heroId);
        var heroes = HeroRewards.Select(r => r.HeroData).ToArray();
        var data = new UserHeroCollectionData { heroes = heroes.Select(h => new HeroProgressData {
            heroId = h.HeroId, isOwned = h.HeroId == "hero_shuri", level = 1, exp = 10 }).ToList(), selectedHeroId = "hero_shuri" };
        var store = new HeroStore(data);
        var progress = Component<HeroProgressManager>(); progress.SetDataStore(store);
        var manager = Component<HeroManager>(); Set(manager, "applyOnAwake", false); Set(manager, "heroDataSO", heroes);
        var grant = Component<ResultRewardGrantService>();
        Set(grant, "heroManager", manager); Set(grant, "heroProgressManager", progress);
        Set(grant, "skillProgressManager", Component<SkillProgressManager>());
        Assert.That(grant.CanGrant(new[] { new RewardItemStack(reward, count) }), Is.True);
        // Exercise the shared dispatch without requesting a save of any open editor scene's managers.
        typeof(ResultRewardGrantService).GetMethod("Grant", Fields, null, new[] { typeof(RewardItemStack) }, null)
            .Invoke(grant, new object[] { new RewardItemStack(reward, count) });
        progress.Save(heroes);
        var reloaded = new HeroProgressService(store).Load(heroes);
        foreach (var hero in reloaded.heroes)
        {
            Assert.That(hero.exp, Is.EqualTo(hero.heroId == heroId ? 10 + count : 10));
            Assert.That(hero.isOwned, Is.EqualTo(hero.heroId == "hero_shuri"));
            Assert.That(hero.level, Is.EqualTo(1));
        }
        Assert.That(reloaded.selectedHeroId, Is.EqualTo("hero_shuri"));
    }
    [Test] public void OneTimeStageClaimCanRetryFailureThenGrantsFragmentsOnlyOnce()
    {
        var reward = HeroRewards.Single(r => r.HeroData.HeroId == "hero_hook");
        var heroes = new[] { reward.HeroData };
        var data = new UserHeroCollectionData { heroes = new List<HeroProgressData> { new() { heroId = "hero_hook", level = 1, exp = 1 } } };
        var service = new HeroProgressService(new HeroStore(data));
        var box = new StageRewardBoxProgressData { boxIndex = 1, unlocked = true };
        var stages = Component<StageProgressManager>();
        stages.SetDataStore(new StageStore(new UserStageProgressData { stages = new List<StageLevelProgressData> {
            new() { stageNumber = 1, stageLevel = 1, rewardBoxes = new List<StageRewardBoxProgressData> { box } } } }));
        Assert.That(stages.TryGrantAndClaimRewardBox(1, 1, 1, () => false, out _), Is.False);
        Assert.That(box.claimed, Is.False);
        Assert.That(stages.TryGrantAndClaimRewardBox(1, 1, 1, () => service.TryAddExp(heroes, "hero_hook", 9), out _), Is.True);
        Assert.That(stages.TryGrantAndClaimRewardBox(1, 1, 1, () => service.TryAddExp(heroes, "hero_hook", 9), out _), Is.False);
        Assert.That(service.GetProgress(heroes, "hero_hook").exp, Is.EqualTo(10));
        Assert.That(service.GetProgress(heroes, "hero_hook").isOwned, Is.False);
    }
    [Test] public void TemporaryNormalPoolCanDrawRegisteredHeroFragmentsWithMatchingDisplayedOdds()
    {
        var first = HeroRewards.Single(r => r.HeroData.HeroId == "hero_hook");
        var second = HeroRewards.Single(r => r.HeroData.HeroId == "hero_shuri");
        var pool = ScriptableObject.CreateInstance<ShopBoxDropPool>(); created.Add(pool);
        WeightedRewardEntry Entry(RewardItemData item, ShopBoxRewardTier tier, int count)
        {
            var entry = new WeightedRewardEntry(); Set(entry, "item", item); Set(entry, "tier", tier);
            Set(entry, "minCount", count); Set(entry, "maxCount", count); Set(entry, "weight", 1);
            return entry;
        }
        Set(pool, "useTiers", true);
        Set(pool, "entries", new[] { Entry(first, ShopBoxRewardTier.Tier1, 3), Entry(second, ShopBoxRewardTier.Tier2, 7) });
        var odds = new List<ShopBoxDropProbability>(); ShopBoxDropProbability.Collect(pool, odds);
        Assert.That(odds.Select(o => o.Probability), Is.EqualTo(new[] { .5, .5 }));
        var previous = UnityEngine.Random.state;
        try
        {
            UnityEngine.Random.InitState(271828);
            var draws = pool.RollRewards(20, false);
            Assert.That(draws.Count, Is.EqualTo(20));
            Assert.That(draws.Select(d => d.Item).Distinct(), Is.EquivalentTo(new[] { first, second }));
            Assert.That(draws.All(d => d.Count == (d.Item == first ? 3 : 7)), Is.True);
        }
        finally { UnityEngine.Random.state = previous; }
    }
    [Test] public void OverflowIncludingDuplicateStacksFailsBeforeAnyGrant()
    {
        var reward = HeroRewards.Single(r => r.HeroData.HeroId == "hero_hook");
        var heroes = new[] { reward.HeroData };
        var data = new UserHeroCollectionData { heroes = new List<HeroProgressData> { new() { heroId = "hero_hook", level = 1, exp = 999999 } } };
        var progress = Component<HeroProgressManager>(); progress.SetDataStore(new HeroStore(data));
        var manager = Component<HeroManager>(); Set(manager, "heroDataSO", heroes);
        var grant = Component<ResultRewardGrantService>(); Set(grant, "heroManager", manager); Set(grant, "heroProgressManager", progress);
        Set(grant, "skillProgressManager", Component<SkillProgressManager>());
        Assert.That(grant.CanGrant(new[] { new RewardItemStack(reward, 1), new RewardItemStack(reward, 1) }, false), Is.False);
        Assert.That(progress.TryAddExp(heroes, "hero_hook", int.MaxValue), Is.False);
        Assert.That(progress.GetProgress(heroes, "hero_hook").exp, Is.EqualTo(999999));
        Assert.That(progress.TryAddExp(heroes, "hero_hook", 1), Is.True);
        Assert.That(progress.GetProgress(heroes, "hero_hook").exp, Is.EqualTo(HeroProgressService.MaxStoredExp));
    }
    [Test] public void ExportIncludesHeroTargetsAndRejectsMissingTargetsOrSemanticDuplicates()
    {
        var settings = AssetDatabase.LoadAssetAtPath<BackendContentExportSettings>("Assets/BackendContent/BackendContentExportSettings.asset");
        var doc = BackendContentExporter.BuildDocument(settings);
        Assert.That(BackendContentExporter.Validate(doc), Is.Empty);
        var reward = doc.rewardItems.Single(r => r.itemId == "hero_hook_exp");
        Assert.That(reward.heroId, Is.EqualTo("hero_hook"));
        reward.heroId = "missing-hero";
        Assert.That(BackendContentExporter.Validate(doc).Any(e => e.Contains("hero_hook_exp") && e.Contains("missing-hero")), Is.True);
        var same = typeof(BackendContentExporter).GetMethod("HasSameRewardSemantics", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(same.Invoke(null, new object[] {
            new RewardItemContentExport { itemType = "HeroExp", heroId = "hero_hook" },
            new RewardItemContentExport { itemType = "HeroExp", heroId = "hero_shuri" } }), Is.EqualTo(false));
    }
    T Component<T>() where T : Component
    {
        var go = new GameObject(typeof(T).Name); go.SetActive(false); created.Add(go); return go.AddComponent<T>();
    }
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Fields).SetValue(obj, value);
    sealed class HeroStore : IHeroProgressDataStore
    {
        UserHeroCollectionData data;
        public HeroStore(UserHeroCollectionData value) => data = value;
        public Task<UserHeroCollectionData> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(JsonUtility.FromJson<UserHeroCollectionData>(JsonUtility.ToJson(data)));
        public Task SaveAsync(UserHeroCollectionData value, CancellationToken cancellationToken = default) { data = value; return Task.CompletedTask; }
    }
    sealed class StageStore : IStageProgressDataStore
    {
        readonly UserStageProgressData data;
        public StageStore(UserStageProgressData value) => data = value;
        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<UserStageProgressData> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(data);
        public Task SaveAsync(UserStageProgressData value, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
#endif
