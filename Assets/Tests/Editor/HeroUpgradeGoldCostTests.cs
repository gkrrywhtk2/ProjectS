#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class HeroUpgradeGoldCostTests
{
    [SetUp]
    public void SetUp() => ServerBalanceCache.ResetForTests();

    [TearDown]
    public void TearDown() => ServerBalanceCache.ResetForTests();

    [Test]
    public void ShippedCsvMatchesLegacyInspectorDefaults()
    {
        TextAsset asset = HeroUpgradeGoldCostTable.LoadDefaultAsset();
        Assert.IsNotNull(asset, "Resources/Tables/HeroUpgradeGoldCost.csv is missing.");
        Assert.IsTrue(HeroUpgradeGoldCostTable.TryParse(asset.text, out Dictionary<string, HeroUpgradeGoldCostTable.Entry> entries));
        AssertEntry(entries, "Normal", 100, 20);
        AssertEntry(entries, "Rare", 150, 30);
        AssertEntry(entries, "Epic", 200, 40);
        AssertEntry(entries, "Legend", 300, 50);
    }

    [Test]
    public void ParserAcceptsExcelOutputWithBomCrlfBlankRowsAndComments()
    {
        string csv = "﻿rank,baseGoldCost,increaseGoldCostPerLevel\r\n# comment\r\nnormal,\"110\",25\r\n,,\r\n";
        Assert.IsTrue(HeroUpgradeGoldCostTable.TryParse(csv, out Dictionary<string, HeroUpgradeGoldCostTable.Entry> entries));
        AssertEntry(entries, "Normal", 110, 25);
    }

    [Test]
    public void ParserRejectsNonNumericValuesAndEmptyInput()
    {
        Assert.IsFalse(HeroUpgradeGoldCostTable.TryParse("rank,baseGoldCost,increaseGoldCostPerLevel\nNormal,abc,20", out _));
        Assert.IsFalse(HeroUpgradeGoldCostTable.TryParse("   ", out _));
        Assert.IsFalse(HeroUpgradeGoldCostTable.TryParse("rank,baseGoldCost,increaseGoldCostPerLevel", out _));
    }

    [Test]
    public void ServerBalanceCacheReturnsPublishedCostByRankAndLevel()
    {
        Assert.IsFalse(ServerBalanceCache.TryGetHeroUpgradeGold("Normal", 1, out _));
        ServerBalanceCache.Apply(new RemoteBalanceSnapshot
        {
            version = 3,
            heroUpgradeGold = new[]
            {
                new RemoteHeroUpgradeGoldTable { rank = "Normal", costs = new[] { 100, 555, 140 } },
            },
        });

        Assert.AreEqual(3, ServerBalanceCache.Version);
        Assert.IsTrue(ServerBalanceCache.TryGetHeroUpgradeGold("Normal", 2, out int cost));
        Assert.AreEqual(555, cost);
        Assert.IsFalse(ServerBalanceCache.TryGetHeroUpgradeGold("Normal", 4, out _), "levels past the table fall back to local values");
        Assert.IsFalse(ServerBalanceCache.TryGetHeroUpgradeGold("Rare", 1, out _));
        Assert.IsFalse(ServerBalanceCache.TryGetHeroUpgradeGold("Normal", 0, out _));
    }

    [Test]
    public void AbsentOrEmptyServerBalanceNeverErasesKnownValues()
    {
        ServerBalanceCache.Apply(new RemoteBalanceSnapshot
        {
            version = 2,
            heroUpgradeGold = new[] { new RemoteHeroUpgradeGoldTable { rank = "Epic", costs = new[] { 321 } } },
        });
        ServerBalanceCache.Apply(null);
        ServerBalanceCache.Apply(new RemoteBalanceSnapshot { version = 9 });
        Assert.IsTrue(ServerBalanceCache.TryGetHeroUpgradeGold("Epic", 1, out int cost));
        Assert.AreEqual(321, cost);
        Assert.AreEqual(2, ServerBalanceCache.Version);
    }

    [Test]
    public void BalanceSnapshotParsesTheServerArrayShape()
    {
        const string json = "{\"version\":4,\"heroUpgradeGold\":[{\"rank\":\"Legend\",\"costs\":[300,350,400]}]}";
        RemoteBalanceSnapshot snapshot = JsonUtility.FromJson<RemoteBalanceSnapshot>(json);
        ServerBalanceCache.Apply(snapshot);
        Assert.IsTrue(ServerBalanceCache.TryGetHeroUpgradeGold("Legend", 3, out int cost));
        Assert.AreEqual(400, cost);
    }

    [Test]
    public void BoxUpgradeCostAndSettingsAreReadFromTheServerShape()
    {
        const string json = "{\"version\":5,\"boxUpgradeGold\":[1000,2222,1200],"
            + "\"settings\":[{\"key\":\"profile_rename_gem_cost\",\"value\":450},{\"key\":\"energy_max\",\"value\":40}]}";
        ServerBalanceCache.Apply(JsonUtility.FromJson<RemoteBalanceSnapshot>(json));

        Assert.IsTrue(ServerBalanceCache.TryGetBoxUpgradeGold(2, out int cost));
        Assert.AreEqual(2222, cost);
        Assert.IsFalse(ServerBalanceCache.TryGetBoxUpgradeGold(4, out _), "past the table falls back to the local formula");
        Assert.AreEqual(2222, BoxProgressManager.GetUpgradeCostForLevel(2));
        Assert.AreEqual(450, ServerBalanceCache.GetSetting(ServerBalanceCache.ProfileRenameGemCostKey, 300));
        Assert.AreEqual(40, ServerBalanceCache.GetSetting(ServerBalanceCache.EnergyMaxKey, 30));
        Assert.AreEqual(5, ServerBalanceCache.GetSetting(ServerBalanceCache.StageEntryEnergyCostKey, 5), "unpublished keys use the fallback");
    }

    [Test]
    public void RuneFusionCostsUseFiveSourceLevelsAndAllowZero()
    {
        ServerBalanceCache.Apply(JsonUtility.FromJson<RemoteBalanceSnapshot>(
            "{\"runeFusionGold\":[0,100,250,500,1000]}"));
        for (int level = 1; level <= 5; level++)
        {
            Assert.IsTrue(ServerBalanceCache.TryGetRuneFusionGold(level, out int gold));
            Assert.AreEqual(new[] { 0, 100, 250, 500, 1000 }[level - 1], gold);
        }
        Assert.IsFalse(ServerBalanceCache.TryGetRuneFusionGold(0, out _));
        Assert.IsFalse(ServerBalanceCache.TryGetRuneFusionGold(6, out _));
        Assert.Throws<System.ArgumentException>(() => ServerBalanceCache.ApplyRuneFusionGold(new[] { 1, -1, 3, 4, 5 }));
        ServerBalanceCache.ApplyRuneFusionGold(null);
        Assert.IsTrue(ServerBalanceCache.TryGetRuneFusionGold(5, out int oldServerCost));
        Assert.AreEqual(0, oldServerCost);
    }

    [Test]
    public void PartialBalanceUpdateKeepsOtherKnownTables()
    {
        ServerBalanceCache.Apply(new RemoteBalanceSnapshot
        {
            version = 1,
            heroUpgradeGold = new[] { new RemoteHeroUpgradeGoldTable { rank = "Rare", costs = new[] { 150 } } },
        });
        ServerBalanceCache.Apply(new RemoteBalanceSnapshot { version = 2, boxUpgradeGold = new[] { 1500 } });
        Assert.IsTrue(ServerBalanceCache.TryGetHeroUpgradeGold("Rare", 1, out int hero));
        Assert.AreEqual(150, hero);
        Assert.IsTrue(ServerBalanceCache.TryGetBoxUpgradeGold(1, out int box));
        Assert.AreEqual(1500, box);
    }

    static void AssertEntry(Dictionary<string, HeroUpgradeGoldCostTable.Entry> entries, string rank, int baseCost, int increase)
    {
        Assert.IsTrue(entries.TryGetValue(rank, out HeroUpgradeGoldCostTable.Entry entry), rank);
        Assert.AreEqual(baseCost, entry.BaseGoldCost, rank);
        Assert.AreEqual(increase, entry.IncreaseGoldCostPerLevel, rank);
    }
}
#endif
