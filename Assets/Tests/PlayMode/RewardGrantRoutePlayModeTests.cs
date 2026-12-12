#if UNITY_INCLUDE_TESTS
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class RewardGrantRoutePlayModeTests
{
    readonly List<UnityEngine.Object> createdObjects = new();

    [Test]
    public void OpenLootBox_ConsumesPaymentAndGrantsRewardThroughSharedService()
    {
        if (UnityEngine.Object.FindFirstObjectByType<PlayerDataCoordinator>(FindObjectsInactive.Include) != null)
            Assert.Ignore("Run the purchase test in an isolated scene without a PlayerDataCoordinator.");
        CurrencyManager wallet = CreateWallet(gem: 10, gold: 0);
        ResultRewardGrantService grantService = CreateGrantService(wallet);
        RewardItemData goldReward = CreateRewardItem("gold-test", RewardItemType.Gold);
        ShopBoxData box = CreateSingleRewardShopBox("box-test", 3, goldReward, 5);
        ShopBoxManager shopBoxManager = CreateComponent<ShopBoxManager>();
        shopBoxManager.currencyManager = wallet;
        shopBoxManager.normalBoxData = box;
        shopBoxManager.tapitnow = CreateComponent<Button>().gameObject;
        shopBoxManager.tapitnow.SetActive(false);
        ShopManager shopManager = shopBoxManager.gameObject.AddComponent<ShopManager>();
        shopManager.confirmUI = CreateComponent<RectTransform>().gameObject;
        shopManager.confirmUI.SetActive(false);
        SetPrivateField(shopBoxManager, "rewardGrantService", grantService);

        shopBoxManager.OpenBox(box);
        Assert.That(wallet.Gem, Is.EqualTo(10));
        shopManager.ConfirmDailyDealPurchase();
        Assert.That(wallet.Gem, Is.EqualTo(10));
        Assert.That(shopBoxManager.tapitnow.activeSelf, Is.True);
        shopBoxManager.NormalBoxPlayAnim();

        Assert.That(wallet.Gem, Is.EqualTo(7));
        Assert.That(wallet.Gold, Is.EqualTo(5));
    }

    [Test]
    public void ClaimStageReward_GrantsOnceAndMarksTheBoxClaimed()
    {
        CurrencyManager wallet = CreateWallet(gem: 0, gold: 0);
        ResultRewardGrantService grantService = CreateGrantService(wallet);
        RewardItemData goldReward = CreateRewardItem("stage-gold-test", RewardItemType.Gold);
        StageRewardBoxProgressData boxProgress = new()
        {
            boxIndex = 1,
            unlocked = true,
            claimed = false
        };
        InMemoryStageProgressDataStore store = new(new UserStageProgressData
        {
            stages = new List<StageLevelProgressData>
            {
                new StageLevelProgressData
                {
                    stageNumber = 1,
                    stageLevel = 1,
                    rewardBoxes = new List<StageRewardBoxProgressData>
                    {
                        boxProgress,
                        new() { boxIndex = 2 },
                        new() { boxIndex = 3 }
                    }
                }
            }
        });
        StageProgressManager stageProgressManager = CreateComponent<StageProgressManager>();
        stageProgressManager.SetDataStore(store);
        BoxFrame frame = CreateComponent<BoxFrame>();
        SetPrivateField(frame, "rewardGrantService", grantService);
        frame.Refresh(
            stageNumber: 1,
            stageLevel: 1,
            boxIndex: 1,
            boxProgress: boxProgress,
            rewards: new[] { new RewardItemStack(goldReward, 7) },
            stageProgressManager: stageProgressManager);

        frame.OnClickBox();
        frame.OnClickBox();

        Assert.That(wallet.Gold, Is.EqualTo(7));
        Assert.That(boxProgress.claimed, Is.True);
        Assert.That(store.SaveCount, Is.EqualTo(1));
    }

    [Test]
    public void BuyDailyDeal_ChargesOnceGrantsOnceAndRecordsThePurchase()
    {
        CurrencyManager wallet = CreateWallet(gem: 10, gold: 0);
        ResultRewardGrantService grantService = CreateGrantService(wallet);
        RewardItemData goldReward = CreateRewardItem("daily-gold-test", RewardItemType.Gold);
        DailyDealItemDefinition item = CreateDailyDeal("daily-gold-01", goldReward, 5, DailyDealPaymentType.Gem, 4);
        DailydealsDefinition definition = CreateDailyDealsDefinition(item);
        InMemoryDailyDealsStateStore store = new();
        ShopManager shopManager = CreateComponent<ShopManager>();
        SetPrivateField(shopManager, "dailydealsDefinition", definition);
        SetPrivateField(shopManager, "currencyManager", wallet);
        SetPrivateField(shopManager, "rewardGrantService", grantService);
        shopManager.SetStateStore(store);
        shopManager.SetTimeProvider(new FixedDailyDealsTimeProvider(new DateTimeOffset(2026, 9, 26, 0, 0, 0, TimeSpan.Zero)));

        shopManager.OpenDailyDealConfirmation(item);
        shopManager.ConfirmDailyDealPurchase();

        Assert.That(wallet.Gem, Is.EqualTo(6));
        Assert.That(wallet.Gold, Is.EqualTo(5));
        Assert.That(store.Current.purchasedItemIds, Is.EqualTo(new[] { item.ItemId }));

        shopManager.OpenDailyDealConfirmation(item);
        shopManager.ConfirmDailyDealPurchase();

        Assert.That(wallet.Gem, Is.EqualTo(6));
        Assert.That(wallet.Gold, Is.EqualTo(5));
        Assert.That(store.Current.purchasedItemIds, Is.EqualTo(new[] { item.ItemId }));
    }

    [Test]
    public void BuyDailyDeal_WhenCurrencyIsInsufficient_DoesNotGrantOrRecordPurchase()
    {
        CurrencyManager wallet = CreateWallet(gem: 3, gold: 0);
        ResultRewardGrantService grantService = CreateGrantService(wallet);
        RewardItemData goldReward = CreateRewardItem("daily-gold-insufficient-test", RewardItemType.Gold);
        DailyDealItemDefinition item = CreateDailyDeal("daily-gold-02", goldReward, 5, DailyDealPaymentType.Gem, 4);
        DailydealsDefinition definition = CreateDailyDealsDefinition(item);
        InMemoryDailyDealsStateStore store = new();
        ShopManager shopManager = CreateComponent<ShopManager>();
        SetPrivateField(shopManager, "dailydealsDefinition", definition);
        SetPrivateField(shopManager, "currencyManager", wallet);
        SetPrivateField(shopManager, "rewardGrantService", grantService);
        shopManager.SetStateStore(store);
        shopManager.SetTimeProvider(new FixedDailyDealsTimeProvider(new DateTimeOffset(2026, 9, 26, 0, 0, 0, TimeSpan.Zero)));

        shopManager.OpenDailyDealConfirmation(item);
        shopManager.ConfirmDailyDealPurchase();

        Assert.That(wallet.Gem, Is.EqualTo(3));
        Assert.That(wallet.Gold, Is.Zero);
        Assert.That(store.Current.purchasedItemIds, Is.Empty);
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

    CurrencyManager CreateWallet(int gem, int gold)
    {
        CurrencyManager wallet = CreateComponent<CurrencyManager>();
        wallet.SetDataStore(new InMemoryCurrencyDataStore());
        wallet.Load();
        wallet.SetGem(gem);
        wallet.SetGold(gold);
        return wallet;
    }

    ResultRewardGrantService CreateGrantService(CurrencyManager wallet)
    {
        ResultRewardGrantService service = CreateComponent<ResultRewardGrantService>();
        SkillProgressManager skillProgressManager = CreateComponent<SkillProgressManager>();
        SetPrivateField(service, "currencyManager", wallet);
        SetPrivateField(service, "skillProgressManager", skillProgressManager);
        return service;
    }

    ShopBoxData CreateSingleRewardShopBox(string boxId, int gemPrice, RewardItemData reward, int count)
    {
        ShopBoxDropPool dropPool = CreateScriptableObject<ShopBoxDropPool>();
        SetPrivateField(dropPool, "drawCount", 1);
        SetPrivateField(dropPool, "mergeDuplicateItems", false);
        SetPrivateField(dropPool, "entries", new[] { CreateWeightedEntry(reward, count) });

        ShopBoxData box = CreateScriptableObject<ShopBoxData>();
        SetPrivateField(box, "boxId", boxId);
        SetPrivateField(box, "grade", ShopBoxGrade.Normal);
        SetPrivateField(box, "gemPrice", gemPrice);
        SetPrivateField(box, "dropPool", dropPool);
        return box;
    }

    RewardItemData CreateRewardItem(string itemId, RewardItemType itemType)
    {
        RewardItemData item = CreateScriptableObject<RewardItemData>();
        SetPrivateField(item, "itemId", itemId);
        SetPrivateField(item, "itemType", itemType);
        return item;
    }

    WeightedRewardEntry CreateWeightedEntry(RewardItemData reward, int count)
    {
        WeightedRewardEntry entry = new();
        SetPrivateField(entry, "item", reward);
        SetPrivateField(entry, "minCount", count);
        SetPrivateField(entry, "maxCount", count);
        SetPrivateField(entry, "weight", 1);
        return entry;
    }

    DailyDealItemDefinition CreateDailyDeal(
        string itemId,
        RewardItemData reward,
        int rewardCount,
        DailyDealPaymentType paymentType,
        int price)
    {
        DailyDealItemDefinition item = new();
        SetPrivateField(item, "itemId", itemId);
        SetPrivateField(item, "rewardItem", reward);
        SetPrivateField(item, "rewardCount", rewardCount);
        SetPrivateField(item, "paymentType", paymentType);
        SetPrivateField(item, "price", price);
        SetPrivateField(item, "weight", 1);
        SetPrivateField(item, "enabled", true);
        return item;
    }

    DailydealsDefinition CreateDailyDealsDefinition(DailyDealItemDefinition guaranteedItem)
    {
        DailydealsDefinition definition = CreateScriptableObject<DailydealsDefinition>();
        SetPrivateField(definition, "guaranteedItems", new[] { guaranteedItem, null, null });
        SetPrivateField(definition, "randomItems", Array.Empty<DailyDealItemDefinition>());
        return definition;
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

    static void SetPrivateField<T>(object target, string fieldName, T value)
    {
        FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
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

    sealed class InMemoryStageProgressDataStore : IStageProgressDataStore
    {
        UserStageProgressData current;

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
            current = data;
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    sealed class InMemoryDailyDealsStateStore : IDailyDealsStateStore
    {
        public DailyDealsStateData Current { get; private set; }

        public DailyDealsStateData Load()
        {
            return Current;
        }

        public void Save(DailyDealsStateData data)
        {
            Current = data;
        }
    }

    sealed class FixedDailyDealsTimeProvider : IDailyDealsTimeProvider
    {
        public FixedDailyDealsTimeProvider(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
#endif
