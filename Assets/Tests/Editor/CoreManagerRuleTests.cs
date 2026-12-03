#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;

public sealed class CoreManagerRuleTests
{
    readonly List<UnityEngine.Object> createdObjects = new();

    [Test]
    public void HeroPurchaseAndUpgrade_ApplyCostsOnlyWhenTheRulesAreMet()
    {
        HeroData purchasableHero = CreateHero("hero-purchase", 5, HeroData.Rank.Normal);
        HeroData unaffordableHero = CreateHero("hero-unaffordable", 5, HeroData.Rank.Normal);
        HeroManager heroManager = CreateComponent<HeroManager>();
        SetPrivateField(heroManager, "heroDataSO", new[] { purchasableHero, unaffordableHero });

        InMemoryHeroProgressDataStore heroStore = new(new UserHeroCollectionData
        {
            heroes = new List<HeroProgressData>
            {
                new() { heroId = purchasableHero.HeroId, isOwned = false, level = 1, exp = 100 },
                new() { heroId = unaffordableHero.HeroId, isOwned = false, level = 1, exp = 0 }
            }
        });
        HeroProgressManager heroProgressManager = CreateComponent<HeroProgressManager>();
        heroProgressManager.SetDataStore(heroStore);

        CurrencyManager wallet = CreateWallet(gem: 5, gold: 100);
        HeroHomeController heroHome = CreateComponent<HeroHomeController>();
        SetPrivateField(heroHome, "heroManager", heroManager);
        SetPrivateField(heroHome, "currencyManager", wallet);
        SetPrivateField(heroHome, "heroProgressManager", heroProgressManager);

        Assert.That(heroHome.TryPurchaseHero(purchasableHero.HeroId), Is.True);
        Assert.That(wallet.Gem, Is.Zero);
        Assert.That(FindHero(heroStore.Current, purchasableHero.HeroId).isOwned, Is.True);

        Assert.That(heroHome.TryPurchaseHero(purchasableHero.HeroId), Is.False);
        Assert.That(wallet.Gem, Is.Zero);

        Assert.That(heroHome.TryUpgradeHero(purchasableHero.HeroId), Is.True);
        Assert.That(wallet.Gold, Is.Zero);
        Assert.That(FindHero(heroStore.Current, purchasableHero.HeroId).level, Is.EqualTo(2));
        Assert.That(FindHero(heroStore.Current, purchasableHero.HeroId).exp, Is.Zero);

        Assert.That(heroHome.TryUpgradeHero(purchasableHero.HeroId), Is.False);
        Assert.That(wallet.Gold, Is.Zero);
        Assert.That(heroHome.TryPurchaseHero(unaffordableHero.HeroId), Is.False);
        Assert.That(FindHero(heroStore.Current, unaffordableHero.HeroId).isOwned, Is.False);
    }

    [Test]
    public void RuneEquipUnequipFuseAndSell_EnforceInventoryOwnershipRules()
    {
        RuneData gradeOneRune = CreateRune("rune-grade-1", RuneGrade.Grade1, 10, RuneEffectType.AttackFlat);
        RuneData gradeTwoRune = CreateRune("rune-grade-2", RuneGrade.Grade2, 25, RuneEffectType.AttackFlat);
        RuneInventoryCollectionData inventory = new()
        {
            ownedRunes = new OwnedRuneSaveData[RuneManager.MaxOwnedRuneInventoryCount]
        };
        inventory.ownedRunes[0] = new OwnedRuneSaveData { ownedRuneId = "owned-a", runeId = gradeOneRune.RuneId };
        inventory.ownedRunes[1] = new OwnedRuneSaveData { ownedRuneId = "owned-b", runeId = gradeOneRune.RuneId };
        inventory.ownedRunes[2] = new OwnedRuneSaveData { ownedRuneId = "owned-c", runeId = gradeOneRune.RuneId };

        RuneManager runeManager = CreateComponent<RuneManager>();
        runeManager.runeDatas = new[] { gradeOneRune, gradeTwoRune };
        runeManager.SetDataStores(
            new InMemoryRuneEquipDataStore(new RuneEquipCollectionData()),
            new InMemoryRuneInventoryDataStore(inventory));
        runeManager.Load();

        Assert.That(runeManager.TryEquipRune("hero-a", 0, "owned-a"), Is.True);
        Assert.That(runeManager.GetEquippedOwnedRuneId("hero-a", 0), Is.EqualTo("owned-a"));
        Assert.That(runeManager.TryEquipRune("hero-a", 1, "missing"), Is.False);
        Assert.That(runeManager.TryUnequipRune("hero-a", 0), Is.True);
        Assert.That(runeManager.TryUnequipRune("hero-a", 0), Is.False);

        Assert.That(runeManager.TryFuseRunes("owned-a", "owned-b", "owned-c", out OwnedRuneData result), Is.True);
        Assert.That(result, Is.Not.Null);
        Assert.That(result.runeData, Is.SameAs(gradeTwoRune));
        Assert.That(runeManager.InventoryCount, Is.EqualTo(1));
        Assert.That(runeManager.TryFuseRunes(result.ownedRuneId, result.ownedRuneId, "owned-a", out _), Is.False);

        Assert.That(runeManager.TrySellInventoryRune(result.ownedRuneId, out int sellPrice), Is.True);
        Assert.That(sellPrice, Is.EqualTo(25));
        Assert.That(runeManager.InventoryCount, Is.Zero);
        Assert.That(runeManager.TrySellInventoryRune(result.ownedRuneId, out _), Is.False);
    }

    [Test]
    public void RuneFusionChargesGoldOnlyWhenTheRecipeSucceeds()
    {
        RuneData gradeOne = CreateRune("cost-grade-1", RuneGrade.Grade1, 0, RuneEffectType.AttackFlat);
        RuneData gradeTwo = CreateRune("cost-grade-2", RuneGrade.Grade2, 0, RuneEffectType.AttackFlat);
        RuneInventoryCollectionData inventory = new();
        inventory.ownedRunes[0] = new OwnedRuneSaveData { ownedRuneId = "cost-a", runeId = gradeOne.RuneId };
        inventory.ownedRunes[1] = new OwnedRuneSaveData { ownedRuneId = "cost-b", runeId = gradeOne.RuneId };
        inventory.ownedRunes[2] = new OwnedRuneSaveData { ownedRuneId = "cost-c", runeId = gradeOne.RuneId };
        RuneManager manager = CreateComponent<RuneManager>();
        manager.runeDatas = new[] { gradeOne, gradeTwo };
        manager.SetDataStores(new InMemoryRuneEquipDataStore(new RuneEquipCollectionData()), new InMemoryRuneInventoryDataStore(inventory));
        manager.Load();
        CurrencyManager wallet = CreateWallet(gem: 0, gold: 100);

        Assert.IsFalse(manager.TryFuseRunesWithGold("cost-a", "cost-b", "cost-c", wallet, 101, out _));
        Assert.AreEqual(100, wallet.Gold);
        Assert.IsFalse(manager.TryFuseRunesWithGold("cost-a", "cost-b", "missing", wallet, 40, out _));
        Assert.AreEqual(100, wallet.Gold);
        Assert.IsTrue(manager.TryFuseRunesWithGold("cost-a", "cost-b", "cost-c", wallet, 40, out var result));
        Assert.AreEqual(60, wallet.Gold);
        Assert.That(result.runeData, Is.SameAs(gradeTwo));
        Assert.AreEqual(1, manager.GetInventoryOwnedRunesSnapshot().Count);
    }

    [Test]
    public void StageClearAndClaim_UnlockOnlyEligibleBoxesAndPreventDuplicateClaims()
    {
        InMemoryStageProgressDataStore store = new(new UserStageProgressData());
        StageProgressManager stageProgressManager = CreateComponent<StageProgressManager>();
        stageProgressManager.SetDataStore(store);

        stageProgressManager.RecordStageClear(1, 1, currentHealth: 50f, maxHealth: 100f);
        StageLevelProgressData progress = stageProgressManager.GetProgress(1, 1);

        Assert.That(progress.cleared, Is.True);
        Assert.That(progress.rewardBoxes[0].unlocked, Is.True);
        Assert.That(progress.rewardBoxes[1].unlocked, Is.True);
        Assert.That(progress.rewardBoxes[2].unlocked, Is.False);

        Assert.That(stageProgressManager.TryClaimRewardBox(1, 1, 3, out StageRewardBoxProgressData lockedBox), Is.False);
        Assert.That(lockedBox.claimed, Is.False);
        Assert.That(stageProgressManager.TryClaimRewardBox(1, 1, 1, out StageRewardBoxProgressData claimedBox), Is.True);
        Assert.That(claimedBox.claimed, Is.True);
        Assert.That(stageProgressManager.TryClaimRewardBox(1, 1, 1, out _), Is.False);
        Assert.That(store.SaveCount, Is.EqualTo(2));
    }

    [Test]
    public void BoxUpgradeWithGold_RejectsInsufficientCurrencyAndMaxLevel()
    {
        BoxProgressManager boxProgressManager = CreateComponent<BoxProgressManager>();
        boxProgressManager.SetDataStore(new InMemoryBoxProgressDataStore(new BoxProgressData { level = 1 }));
        boxProgressManager.Load(fillHealth: false);
        CurrencyManager wallet = CreateWallet(gem: 0, gold: BoxProgressManager.BaseUpgradeCost);

        Assert.That(boxProgressManager.TryUpgradeWithGold(wallet), Is.True);
        Assert.That(boxProgressManager.Level, Is.EqualTo(2));
        Assert.That(wallet.Gold, Is.Zero);

        Assert.That(boxProgressManager.TryUpgradeWithGold(wallet), Is.False);
        Assert.That(boxProgressManager.Level, Is.EqualTo(2));

        boxProgressManager.SetLevel(BoxProgressManager.MaxLevel, fillHealth: false);
        wallet.SetGold(BoxProgressManager.BaseUpgradeCost);
        Assert.That(boxProgressManager.TryUpgradeWithGold(wallet), Is.False);
        Assert.That(boxProgressManager.Level, Is.EqualTo(BoxProgressManager.MaxLevel));
        Assert.That(wallet.Gold, Is.EqualTo(BoxProgressManager.BaseUpgradeCost));
    }

    [TestCase(0, 30)]
    [TestCase(8, 30)]
    [TestCase(30, 30)]
    [TestCase(10, 45)]
    public async Task EnergyRefillPersistsTheCurrentMaximumAndClearsRecoveryTime(int energy, int maximum)
    {
        GameObject root = new("Energy refill test");
        createdObjects.Add(root);
        root.SetActive(false);
        CurrencyManager wallet = root.AddComponent<CurrencyManager>();
        InMemoryCurrencyDataStore store = new();
        await store.SaveAsync(new CurrencyData
        {
            nowEnerge = energy, energeRecoveryTimeRemained = 120,
            gold = 123, gem = 45, dungeonKey = 2
        });
        wallet.SetDataStore(store);
        SetPrivateField(wallet, "maxEnerge", maximum);

        wallet.RefillEnergyToMax();

        Assert.That(wallet.NowEnerge, Is.EqualTo(maximum));
        Assert.That(wallet.EnergeRecoveryTimeRemained, Is.Zero);
        CurrencyData saved = await store.LoadAsync();
        Assert.That(saved.nowEnerge, Is.EqualTo(maximum));
        Assert.That(saved.energeRecoveryTimeRemained, Is.Zero);
        Assert.That(saved.gold, Is.EqualTo(123));
        Assert.That(saved.gem, Is.EqualTo(45));
        Assert.That(saved.dungeonKey, Is.EqualTo(2));
    }

    [TearDown]
    public void TearDown()
    {
        for (int index = createdObjects.Count - 1; index >= 0; index--)
        {
            if (createdObjects[index] != null)
            {
                UnityEngine.Object.DestroyImmediate(createdObjects[index]);
            }
        }

        createdObjects.Clear();
    }

    HeroData CreateHero(string heroId, int price, HeroData.Rank rank)
    {
        HeroData hero = CreateScriptableObject<HeroData>();
        SetPrivateField(hero, "heroId", heroId);
        hero.price = price;
        hero.rank = rank;
        return hero;
    }

    RuneData CreateRune(string runeId, RuneGrade grade, int sellPrice, RuneEffectType effectType)
    {
        RuneData rune = CreateScriptableObject<RuneData>();
        SetPrivateField(rune, "runeId", runeId);
        SetPrivateField(rune, "grade", grade);
        SetPrivateField(rune, "sellPrice", sellPrice);
        SetPrivateField(rune, "effects", new List<RuneEffect> { CreateRuneEffect(effectType) });
        return rune;
    }

    static RuneEffect CreateRuneEffect(RuneEffectType effectType)
    {
        object boxedEffect = new RuneEffect();
        SetPrivateField(boxedEffect, "effectType", effectType);
        SetPrivateField(boxedEffect, "value", 1f);
        SetPrivateField(boxedEffect, "skillId", 0);
        return (RuneEffect)boxedEffect;
    }

    CurrencyManager CreateWallet(int gem, int gold)
    {
        CurrencyManager wallet = CreateComponent<CurrencyManager>();
        wallet.SetDataStore(new InMemoryCurrencyDataStore());
        wallet.Load();
        wallet.SetGem(gem);
        wallet.SetGold(gold);
        return wallet;
    }

    T CreateComponent<T>() where T : Component
    {
        GameObject gameObject = new(typeof(T).Name);
        createdObjects.Add(gameObject);
        return gameObject.AddComponent<T>();
    }

    T CreateScriptableObject<T>() where T : ScriptableObject
    {
        T item = ScriptableObject.CreateInstance<T>();
        createdObjects.Add(item);
        return item;
    }

    static HeroProgressData FindHero(UserHeroCollectionData data, string heroId)
    {
        foreach (HeroProgressData hero in data.heroes)
        {
            if (hero != null && string.Equals(hero.heroId, heroId, StringComparison.Ordinal))
            {
                return hero;
            }
        }

        return null;
    }

    static void SetPrivateField<T>(object target, string fieldName, T value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field '{fieldName}' on {target.GetType().Name}");
        field.SetValue(target, value);
    }

    sealed class InMemoryCurrencyDataStore : ICurrencyDataStore
    {
        CurrencyData current = new();

        public Task<CurrencyData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(current);
        }

        public Task SaveAsync(CurrencyData data, CancellationToken cancellationToken = default)
        {
            current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryHeroProgressDataStore : IHeroProgressDataStore
    {
        public InMemoryHeroProgressDataStore(UserHeroCollectionData initial)
        {
            Current = initial;
        }

        public UserHeroCollectionData Current { get; private set; }

        public Task<UserHeroCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Current);
        }

        public Task SaveAsync(UserHeroCollectionData data, CancellationToken cancellationToken = default)
        {
            Current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryRuneEquipDataStore : IRuneEquipDataStore
    {
        RuneEquipCollectionData current;

        public InMemoryRuneEquipDataStore(RuneEquipCollectionData initial)
        {
            current = initial;
        }

        public Task<RuneEquipCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(current);
        }

        public Task SaveAsync(RuneEquipCollectionData data, CancellationToken cancellationToken = default)
        {
            current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryRuneInventoryDataStore : IRuneInventoryDataStore
    {
        RuneInventoryCollectionData current;

        public InMemoryRuneInventoryDataStore(RuneInventoryCollectionData initial)
        {
            current = initial;
        }

        public Task<RuneInventoryCollectionData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(current);
        }

        public Task SaveAsync(RuneInventoryCollectionData data, CancellationToken cancellationToken = default)
        {
            current = data;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryStageProgressDataStore : IStageProgressDataStore
    {
        readonly UserStageProgressData current;

        public InMemoryStageProgressDataStore(UserStageProgressData initial)
        {
            current = initial;
        }

        public int SaveCount { get; private set; }
        public bool Exists => true;

        public Task<bool> ExistsAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Exists);
        }

        public Task<UserStageProgressData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(current);
        }

        public Task SaveAsync(UserStageProgressData data, CancellationToken cancellationToken = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryBoxProgressDataStore : IBoxProgressDataStore
    {
        BoxProgressData current;

        public InMemoryBoxProgressDataStore(BoxProgressData initial)
        {
            current = initial;
        }

        public Task<BoxProgressData> LoadAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(current);
        }

        public Task SaveAsync(BoxProgressData data, CancellationToken cancellationToken = default)
        {
            current = data;
            return Task.CompletedTask;
        }
    }
}
#endif
