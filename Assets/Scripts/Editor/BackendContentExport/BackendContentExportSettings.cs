using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(
    fileName = "BackendContentExportSettings",
    menuName = "ProjectS/Backend/Content Export Settings")]
public sealed class BackendContentExportSettings : ScriptableObject
{
    [Min(1)] public int contentSchemaVersion = 1;
    public string releaseId = "development";
    [Tooltip("HeroHomeController의 Progression 값과 반드시 같아야 합니다.")]
    public HeroProgressionExport heroProgression = HeroProgressionExport.CreateDefault();
    [Tooltip("이 경로 아래의 StageSpawnProfile만 서버 콘텐츠로 export합니다. 레거시/실험용 프로필은 제외합니다.")]
    public List<string> stageProfilePathPrefixes = CreateDefaultStageProfilePathPrefixes();
    public string outputRelativePath = "Docs/BackendContent/content.v1.json";

    private void OnValidate()
    {
        contentSchemaVersion = Mathf.Max(1, contentSchemaVersion);
        heroProgression ??= HeroProgressionExport.CreateDefault();
        heroProgression.Normalize();
        stageProfilePathPrefixes ??= CreateDefaultStageProfilePathPrefixes();

        if (stageProfilePathPrefixes.Count == 0)
        {
            stageProfilePathPrefixes = CreateDefaultStageProfilePathPrefixes();
        }

        if (string.IsNullOrWhiteSpace(releaseId))
        {
            releaseId = "development";
        }

        if (string.IsNullOrWhiteSpace(outputRelativePath))
        {
            outputRelativePath = "Docs/BackendContent/content.v1.json";
        }
    }

    public static List<string> CreateDefaultStageProfilePathPrefixes()
    {
        return new List<string>
        {
            "Assets/Scripts/Stage/StageProfile/Stage",
            "Assets/Scripts/Stage/DailyDungeon/"
        };
    }
}

[Serializable]
public sealed class HeroProgressionExport
{
    [Min(1)] public int maxLevel = 10;
    [Min(1)] public int expPerLevel = 100;
    public List<HeroRankUpgradeCostExport> rankUpgradeCosts = new();

    public static HeroProgressionExport CreateDefault()
    {
        return new HeroProgressionExport
        {
            maxLevel = 10,
            expPerLevel = 100,
            rankUpgradeCosts = new List<HeroRankUpgradeCostExport>
            {
                new() { rank = HeroData.Rank.Normal.ToString(), baseGoldCost = 100, increaseGoldCostPerLevel = 20 },
                new() { rank = HeroData.Rank.Rare.ToString(), baseGoldCost = 150, increaseGoldCostPerLevel = 30 },
                new() { rank = HeroData.Rank.Epic.ToString(), baseGoldCost = 200, increaseGoldCostPerLevel = 40 },
                new() { rank = HeroData.Rank.Legend.ToString(), baseGoldCost = 300, increaseGoldCostPerLevel = 50 }
            }
        };
    }

    public void Normalize()
    {
        maxLevel = Mathf.Max(1, maxLevel);
        expPerLevel = Mathf.Max(1, expPerLevel);
        rankUpgradeCosts ??= new List<HeroRankUpgradeCostExport>();

        if (rankUpgradeCosts.Count == 0)
        {
            rankUpgradeCosts = CreateDefault().rankUpgradeCosts;
        }

        for (int index = 0; index < rankUpgradeCosts.Count; index++)
        {
            rankUpgradeCosts[index]?.Normalize();
        }
    }
}

[Serializable]
public sealed class HeroRankUpgradeCostExport
{
    public string rank;
    [Min(0)] public int baseGoldCost;
    [Min(0)] public int increaseGoldCostPerLevel;

    public void Normalize()
    {
        baseGoldCost = Mathf.Max(0, baseGoldCost);
        increaseGoldCostPerLevel = Mathf.Max(0, increaseGoldCostPerLevel);
    }
}
