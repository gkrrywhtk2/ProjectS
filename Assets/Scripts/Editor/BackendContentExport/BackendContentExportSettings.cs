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
    [Tooltip("새 서버 게스트가 생성될 때 한 번만 적용되는 불변 초기값 계약입니다.")]
    public NewPlayerBaselineExport newPlayerBaseline = NewPlayerBaselineExport.CreateDefault();
    [Tooltip("이 경로 아래의 StageSpawnProfile만 서버 콘텐츠로 export합니다. 레거시/실험용 프로필은 제외합니다.")]
    public List<string> stageProfilePathPrefixes = CreateDefaultStageProfilePathPrefixes();
    public string outputRelativePath = "Docs/BackendContent/content.v1.json";

    private void OnValidate()
    {
        contentSchemaVersion = Mathf.Max(1, contentSchemaVersion);
        heroProgression ??= HeroProgressionExport.CreateDefault();
        heroProgression.Normalize();
        newPlayerBaseline ??= NewPlayerBaselineExport.CreateDefault();
        newPlayerBaseline.Normalize();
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
            "Assets/Scripts/Stage/StageProfile/Stage1/",
            "Assets/Scripts/Stage/StageProfile/Stage2/",
            "Assets/Scripts/Stage/StageProfile/Stage3/",
            "Assets/Scripts/Stage/StageProfile/Stage4/",
            "Assets/Scripts/Stage/StageProfile/Stage5/",
            "Assets/Scripts/Stage/DailyDungeon/"
        };
    }
}

[Serializable]
public sealed class NewPlayerBaselineExport
{
    [Min(1)] public int version = NewPlayerBaselineV2.Version;
    public string displayName = NewPlayerBaselineV2.DefaultDisplayName;
    public string equippedProfileIconId = NewPlayerBaselineV2.DefaultEquippedProfileIconId;
    public bool tutorialComplete = NewPlayerBaselineV2.InitialTutorialComplete;
    [Min(0)] public int initialGold = NewPlayerBaselineV2.InitialGold;
    [Min(0)] public int initialGem = NewPlayerBaselineV2.InitialGem;
    [Min(0)] public int initialNormalKey = NewPlayerBaselineV2.InitialNormalKey;
    [Min(0)] public int initialEpicKey = NewPlayerBaselineV2.InitialEpicKey;
    [Min(0)] public int initialDungeonKey = NewPlayerBaselineV2.InitialDungeonKey;
    [Min(0)] public int initialEnergy = NewPlayerBaselineV2.InitialEnergy;
    [Min(1)] public int defaultMaxEnergy = NewPlayerBaselineV2.DefaultMaxEnergy;
    [Min(1)] public int energyRecoverySeconds = NewPlayerBaselineV2.EnergyRecoverySeconds;
    public string defaultSelectedHeroId = NewPlayerBaselineV2.DefaultSelectedHeroId;
    [Min(1)] public int defaultHeroLevel = NewPlayerBaselineV2.DefaultHeroLevel;
    [Min(1)] public int minimumSkillLevel = NewPlayerBaselineV2.MinimumSkillLevel;
    public bool stageProgressStartsEmpty = NewPlayerBaselineV2.InitialStageProgressIsEmpty;
    [Min(0)] public int initialRuneInstanceCount = NewPlayerBaselineV2.InitialRuneInstanceCount;
    [Min(BoxProgressManager.MinLevel)] public int defaultBoxLevel = NewPlayerBaselineV2.InitialBoxLevel;
    public string defaultBoxSkinId = NewPlayerBaselineV2.DefaultBoxSkinId;

    public static NewPlayerBaselineExport CreateDefault()
    {
        return new NewPlayerBaselineExport();
    }

    public void Normalize()
    {
        version = Mathf.Max(1, version);
        displayName ??= string.Empty;
        equippedProfileIconId ??= string.Empty;
        defaultSelectedHeroId ??= string.Empty;
        initialGold = Mathf.Max(0, initialGold);
        initialGem = Mathf.Max(0, initialGem);
        initialNormalKey = Mathf.Max(0, initialNormalKey);
        initialEpicKey = Mathf.Max(0, initialEpicKey);
        initialDungeonKey = Mathf.Max(0, initialDungeonKey);
        defaultMaxEnergy = Mathf.Max(1, defaultMaxEnergy);
        initialEnergy = Mathf.Clamp(initialEnergy, 0, defaultMaxEnergy);
        energyRecoverySeconds = Mathf.Max(1, energyRecoverySeconds);
        defaultHeroLevel = Mathf.Max(1, defaultHeroLevel);
        minimumSkillLevel = Mathf.Max(1, minimumSkillLevel);
        initialRuneInstanceCount = Mathf.Max(0, initialRuneInstanceCount);
        defaultBoxLevel = BoxProgressManager.ClampLevel(defaultBoxLevel);
        defaultBoxSkinId ??= string.Empty;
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
